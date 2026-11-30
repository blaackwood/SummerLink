using System;
using System.Collections.Generic;

namespace MscCoop.Protocol
{
    public enum OwnershipTransferAction : byte
    {
        Acquire = 1,
        Release = 2
    }

    public enum OwnershipTransferResult
    {
        Granted = 0,
        InvalidRequest = 1,
        EntityNotFound = 2,
        RevisionConflict = 3,
        NotAuthority = 4
    }

    public sealed class EntityAuthoritySnapshot
    {
        public ulong EntityId;
        public uint Revision;
        public ulong AuthoritySteamId;

        public EntityAuthoritySnapshot Clone()
        {
            EntityAuthoritySnapshot copy = new EntityAuthoritySnapshot();
            copy.EntityId = EntityId;
            copy.Revision = Revision;
            copy.AuthoritySteamId = AuthoritySteamId;
            return copy;
        }
    }

    /// <summary>
    /// Host-side single-writer authority leases for shared entities.
    /// The host begins as the owner. A connected peer may temporarily acquire
    /// one entity at a time; the current owner alone may publish newer state.
    /// Transfer requests are optimistic and must name the current revision.
    /// </summary>
    public sealed class EntityAuthorityLeaseStore
    {
        private readonly Dictionary<ulong, EntityAuthoritySnapshot> _entities =
            new Dictionary<ulong, EntityAuthoritySnapshot>();

        public int Count { get { return _entities.Count; } }

        public bool Register(ulong entityId, uint revision, ulong initialAuthoritySteamId)
        {
            if (entityId == 0 || revision == 0 || initialAuthoritySteamId == 0 ||
                _entities.ContainsKey(entityId))
            {
                return false;
            }

            EntityAuthoritySnapshot value = new EntityAuthoritySnapshot();
            value.EntityId = entityId;
            value.Revision = revision;
            value.AuthoritySteamId = initialAuthoritySteamId;
            _entities.Add(entityId, value);
            return true;
        }

        public bool TryGet(ulong entityId, out EntityAuthoritySnapshot snapshot)
        {
            EntityAuthoritySnapshot value;
            if (_entities.TryGetValue(entityId, out value))
            {
                snapshot = value.Clone();
                return true;
            }

            snapshot = null;
            return false;
        }

        public OwnershipTransferResult TryTransfer(
            ulong entityId,
            ulong requesterSteamId,
            uint expectedRevision,
            ulong hostSteamId,
            OwnershipTransferAction action,
            out EntityAuthoritySnapshot snapshot)
        {
            snapshot = null;
            if (entityId == 0 || requesterSteamId == 0 || hostSteamId == 0 ||
                requesterSteamId == hostSteamId)
            {
                return OwnershipTransferResult.InvalidRequest;
            }

            EntityAuthoritySnapshot current;
            if (!_entities.TryGetValue(entityId, out current))
            {
                return OwnershipTransferResult.EntityNotFound;
            }

            if (expectedRevision != 0 && current.Revision != expectedRevision)
            {
                snapshot = current.Clone();
                return OwnershipTransferResult.RevisionConflict;
            }

            ulong nextAuthority;
            if (action == OwnershipTransferAction.Acquire)
            {
                if (current.AuthoritySteamId != hostSteamId)
                {
                    snapshot = current.Clone();
                    return OwnershipTransferResult.NotAuthority;
                }
                nextAuthority = requesterSteamId;
            }
            else if (action == OwnershipTransferAction.Release)
            {
                if (current.AuthoritySteamId != requesterSteamId)
                {
                    snapshot = current.Clone();
                    return OwnershipTransferResult.NotAuthority;
                }
                nextAuthority = hostSteamId;
            }
            else
            {
                snapshot = current.Clone();
                return OwnershipTransferResult.InvalidRequest;
            }

            uint nextRevision = unchecked(current.Revision + 1);
            if (nextRevision == 0) nextRevision = 1;

            current.Revision = nextRevision;
            current.AuthoritySteamId = nextAuthority;
            snapshot = current.Clone();
            return OwnershipTransferResult.Granted;
        }

        public EntityApplyResult TryApplyAuthoritativeState(EntityStatePayload state)
        {
            if (state == null || state.EntityId == 0 || state.Revision == 0 ||
                state.AuthoritySteamId == 0)
            {
                return EntityApplyResult.InvalidState;
            }

            try
            {
                ProtocolMessages.EncodeEntityState(state);
            }
            catch (Exception)
            {
                return EntityApplyResult.InvalidState;
            }

            EntityAuthoritySnapshot current;
            if (!_entities.TryGetValue(state.EntityId, out current))
            {
                return EntityApplyResult.InvalidState;
            }

            if (state.AuthoritySteamId != current.AuthoritySteamId)
            {
                return EntityApplyResult.WrongAuthority;
            }

            if (!IsNewerRevision(state.Revision, current.Revision))
            {
                return EntityApplyResult.DuplicateOrStale;
            }

            current.Revision = state.Revision;
            return EntityApplyResult.Applied;
        }

        public bool Remove(ulong entityId)
        {
            return _entities.Remove(entityId);
        }

        public void Clear()
        {
            _entities.Clear();
        }

        /// <summary>
        /// Reclaims entities held by a disconnected peer. The caller must restore
        /// their physics bodies and publish each returned host-authority snapshot.
        /// </summary>
        public List<EntityAuthoritySnapshot> ReclaimPeer(
            ulong peerSteamId, ulong hostSteamId)
        {
            List<EntityAuthoritySnapshot> reclaimed = new List<EntityAuthoritySnapshot>();
            if (peerSteamId == 0 || hostSteamId == 0 || peerSteamId == hostSteamId)
                return reclaimed;

            foreach (EntityAuthoritySnapshot current in _entities.Values)
            {
                if (current.AuthoritySteamId != peerSteamId) continue;

                uint nextRevision = unchecked(current.Revision + 1);
                if (nextRevision == 0) nextRevision = 1;
                current.Revision = nextRevision;
                current.AuthoritySteamId = hostSteamId;
                reclaimed.Add(current.Clone());
            }

            return reclaimed;
        }

        private static bool IsNewerRevision(uint candidate, uint previous)
        {
            return unchecked((int)(candidate - previous)) > 0;
        }
    }
}