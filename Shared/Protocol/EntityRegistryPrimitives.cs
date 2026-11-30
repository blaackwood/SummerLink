using System;
using System.Collections.Generic;

namespace MscCoop.Protocol
{
    /// <summary>
    /// Allocates session-scoped entity IDs on the host.
    /// The upper 32 bits identify the session; the lower 32 bits are a monotonic counter.
    /// IDs are deliberately independent from Unity instance IDs.
    /// </summary>
    public sealed class NetworkEntityIdAllocator
    {
        private readonly uint _sessionNonce;
        private uint _nextCounter;

        public NetworkEntityIdAllocator(uint sessionNonce)
        {
            if (sessionNonce == 0)
                throw new ArgumentOutOfRangeException("sessionNonce", "Session nonce must be non-zero.");

            _sessionNonce = sessionNonce;
            _nextCounter = 1;
        }

        public ulong Allocate()
        {
            if (_nextCounter == 0)
                throw new InvalidOperationException("Network entity ID space exhausted for this session.");

            uint counter = _nextCounter;
            _nextCounter = unchecked(_nextCounter + 1);
            return ((ulong)_sessionNonce << 32) | counter;
        }
    }

    /// <summary>
    /// Bounded per-peer interaction command deduplication.
    /// The host should register a command before applying its side effects.
    /// </summary>
    /// <summary>
    /// Sliding-window interaction command deduplication, tracked independently per peer.
    /// Command IDs must be monotonically increasing for each sender.
    /// </summary>
    public sealed class InteractionCommandDeduplicator
    {
        private readonly int _windowSize;
        private readonly Dictionary<ulong, ulong> _highestByPeer =
            new Dictionary<ulong, ulong>();
        private readonly Dictionary<ulong, ulong> _seenWindowByPeer =
            new Dictionary<ulong, ulong>();

        public InteractionCommandDeduplicator(int windowSize)
        {
            if (windowSize < 1 || windowSize > 64)
                throw new ArgumentOutOfRangeException("windowSize", "Window size must be between 1 and 64.");
            _windowSize = windowSize;
        }

        public bool TryRegister(ulong peerSteamId, ulong commandId)
        {
            if (peerSteamId == 0 || commandId == 0)
                return false;

            ulong highest;
            ulong seen;
            if (!_highestByPeer.TryGetValue(peerSteamId, out highest))
            {
                _highestByPeer.Add(peerSteamId, commandId);
                _seenWindowByPeer.Add(peerSteamId, 1UL);
                return true;
            }

            seen = _seenWindowByPeer[peerSteamId];
            if (commandId > highest)
            {
                ulong delta = commandId - highest;
                if (delta >= (ulong)_windowSize)
                    seen = 1UL;
                else
                    seen = (seen << (int)delta) | 1UL;

                _highestByPeer[peerSteamId] = commandId;
                _seenWindowByPeer[peerSteamId] = seen;
                return true;
            }

            ulong distance = highest - commandId;
            if (distance >= (ulong)_windowSize)
                return false;

            ulong mask = 1UL << (int)distance;
            if ((seen & mask) != 0)
                return false;

            _seenWindowByPeer[peerSteamId] = seen | mask;
            return true;
        }

        public void RemovePeer(ulong peerSteamId)
        {
            _highestByPeer.Remove(peerSteamId);
            _seenWindowByPeer.Remove(peerSteamId);
        }

        public void Clear()
        {
            _highestByPeer.Clear();
            _seenWindowByPeer.Clear();
        }
    }
    public enum EntityApplyResult
    {
        Applied = 0,
        DuplicateOrStale = 1,
        WrongAuthority = 2,
        InvalidState = 3
    }

    /// <summary>
    /// Stores the latest accepted authoritative state for each network entity.
    /// Call only after the caller has authenticated the host/authority identity.
    /// </summary>
    public sealed class EntityStateStore
    {
        private readonly Dictionary<ulong, EntityStatePayload> _states =
            new Dictionary<ulong, EntityStatePayload>();

        public int Count { get { return _states.Count; } }

        public EntityApplyResult TryApply(EntityStatePayload incoming, ulong expectedAuthoritySteamId)
        {
            if (incoming == null || incoming.EntityId == 0 || incoming.Revision == 0 ||
                incoming.AuthoritySteamId == 0 || expectedAuthoritySteamId == 0)
            {
                return EntityApplyResult.InvalidState;
            }
            try
            {
                ProtocolMessages.EncodeEntityState(incoming);
            }
            catch (Exception)
            {
                return EntityApplyResult.InvalidState;
            }

            if (incoming.AuthoritySteamId != expectedAuthoritySteamId)
                return EntityApplyResult.WrongAuthority;

            EntityStatePayload current;
            if (_states.TryGetValue(incoming.EntityId, out current) &&
                !IsNewerRevision(incoming.Revision, current.Revision))
            {
                return EntityApplyResult.DuplicateOrStale;
            }

            _states[incoming.EntityId] = Clone(incoming);
            return EntityApplyResult.Applied;
        }

        public bool TryGet(ulong entityId, out EntityStatePayload value)
        {
            EntityStatePayload stored;
            if (_states.TryGetValue(entityId, out stored))
            {
                value = Clone(stored);
                return true;
            }

            value = null;
            return false;
        }

        public bool Remove(ulong entityId)
        {
            return _states.Remove(entityId);
        }

        public void Clear()
        {
            _states.Clear();
        }

        private static bool IsNewerRevision(uint candidate, uint previous)
        {
            return unchecked((int)(candidate - previous)) > 0;
        }

        private static EntityStatePayload Clone(EntityStatePayload source)
        {
            EntityStatePayload copy = new EntityStatePayload();
            copy.EntityId = source.EntityId;
            copy.Revision = source.Revision;
            copy.AuthoritySteamId = source.AuthoritySteamId;
            copy.EntityKind = source.EntityKind;
            copy.Flags = source.Flags;
            copy.PositionX = source.PositionX;
            copy.PositionY = source.PositionY;
            copy.PositionZ = source.PositionZ;
            copy.RotationX = source.RotationX;
            copy.RotationY = source.RotationY;
            copy.RotationZ = source.RotationZ;
            copy.RotationW = source.RotationW;
            copy.ScaleX = source.ScaleX;
            copy.ScaleY = source.ScaleY;
            copy.ScaleZ = source.ScaleZ;
            copy.VelocityX = source.VelocityX;
            copy.VelocityY = source.VelocityY;
            copy.VelocityZ = source.VelocityZ;
            return copy;
        }
    }
}
