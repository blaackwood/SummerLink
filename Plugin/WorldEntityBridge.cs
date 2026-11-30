using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Steamworks;
using UnityEngine;
using MscCoop.Protocol;

namespace MscCoop.Plugin
{
    public delegate bool EntityFrameSender(MessageType type, byte[] payload, EP2PSend mode);
    public delegate bool EntityFrameUnicastSender(ulong peerId, MessageType type, byte[] payload, EP2PSend mode);

    /// <summary>
    /// First runtime bridge for dynamic objects created through UniqueObjectManager.
    /// The host owns spawn/despawn and transform state. The guest keeps visual replicas until it is granted an ownership lease.
    /// Only the current lease holder publishes authoritative physics state.
    /// </summary>
    public sealed class WorldEntityBridge
    {
        private const float ScanInterval = 0.20f;
        private const float StateInterval = 0.05f;
        private const float RemoteBlendSpeed = 16.0f;
        private const float ExistingObjectMatchDistance = 1.5f;
        private const int MaxSpawnsPerScan = 4;
        private const int MaxStatesPerTick = 8;

        private readonly EntityFrameSender _send;
        private readonly EntityFrameUnicastSender _sendToPeer;
        private readonly List<HostEntity> _hostEntities = new List<HostEntity>();
        private readonly List<GameObject> _knownHostObjects = new List<GameObject>();
        private readonly Dictionary<ulong, RemoteEntity> _remoteEntities =
            new Dictionary<ulong, RemoteEntity>();
        private readonly EntityStateStore _remoteStateStore = new EntityStateStore();
        private readonly EntityAuthorityLeaseStore _authorityStore = new EntityAuthorityLeaseStore();
        private readonly InteractionCommandDeduplicator _ownershipCommandLedger = new InteractionCommandDeduplicator(64);
        private readonly Dictionary<ulong, PendingOwnershipCommand> _pendingOwnershipCommands =
            new Dictionary<ulong, PendingOwnershipCommand>();

        private bool _sessionActive;
        private bool _isHost;
        private ulong _localSteamId;
        private ulong _peerSteamId;
        private string _sceneName = String.Empty;
        private float _scanTimer;
        private float _stateTimer;
        private int _nextStateIndex;
        private ulong _nextOwnershipCommandId = 1;

        private bool _managerResolved;
        private float _managerRetryTimer;
        private Type _managerType;
        private FieldInfo _createdObjectsField;
        private MethodInfo _findPrefabMethod;
        private MethodInfo _instantiatePrefabMethod;
        private MethodInfo _destroyObjectMethod;

        private NetworkEntityIdAllocator _idAllocator;

        private const float FsmScanInterval = 0.05f;
        private float _fsmScanTimer;
        private ulong _nextFsmEventId = 1;
        private readonly InteractionCommandDeduplicator _fsmEventLedger =
            new InteractionCommandDeduplicator(64);
        private readonly Dictionary<string, string> _fsmStateCache =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, EntityFsmComponentCache> _fsmComponentCache =
            new Dictionary<ulong, EntityFsmComponentCache>();
        private readonly List<EntityFsmEventPayload> _pendingFsmEvents =
            new List<EntityFsmEventPayload>();

        private Type _playMakerFsmType;
        private PropertyInfo _playMakerFsmProperty;
        private PropertyInfo _playMakerFsmNameProperty;
        private PropertyInfo _playMakerActiveStateNameProperty;
        private PropertyInfo _fsmLastTransitionProperty;
        private PropertyInfo _transitionEventNameProperty;
        private MethodInfo _fsmHasEventMethod;
        private MethodInfo _playMakerSendEventMethod;
        private bool _playMakerApiResolved;


        public string Status { get; private set; }
        public string LastError { get; private set; }
        public bool SessionActive { get { return _sessionActive; } }
        public int HostEntityCount { get { return _hostEntities.Count; } }
        public int RemoteEntityCount { get { return _remoteEntities.Count; } }

        private sealed class HostEntity
        {
            public GameObject Object;
            public string PrefabKey;
            public ulong EntityId;
            public uint Revision;
            public Rigidbody Body;
            public Rigidbody[] Bodies;
            public bool[] OriginalKinematic;
        }

        private sealed class RemoteEntity
        {
            public GameObject Object;
            public string PrefabKey;
            public Vector3 TargetPosition;
            public Quaternion TargetRotation;
            public Vector3 TargetScale;
            public uint Revision;
            public bool CreatedByBridge;
            public Rigidbody[] Bodies;
            public bool[] OriginalKinematic;
            public bool HasActiveFlag;
            public ulong AuthoritySteamId;
            public bool LocalAuthority;
        }
        private sealed class PendingOwnershipCommand
        {
            public ulong EntityId;
            public OwnershipTransferAction Action;
        }

        private sealed class EntityFsmComponentCache
        {
            public GameObject Root;
            public Component[] Components;
            public float RefreshAt;
        }

        public WorldEntityBridge(EntityFrameSender sender, EntityFrameUnicastSender sendToPeer)
        {
            if (sender == null) throw new ArgumentNullException("sender");
            if (sendToPeer == null) throw new ArgumentNullException("sendToPeer");
            _send = sender;
            _sendToPeer = sendToPeer;
            Status = "Waiting for a connected gameplay session.";
            LastError = String.Empty;
        }
        public void Update(
            bool ready,
            bool isHost,
            ulong localSteamId,
            ulong peerSteamId,
            string sceneName,
            float deltaTime)
        {
            bool gameplayScene = !String.IsNullOrEmpty(sceneName) &&
                !String.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase);

            if (!ready || !gameplayScene || localSteamId == 0 || (!isHost && peerSteamId == 0))
            {
                if (_sessionActive)
                {
                    Reset(false);
                }
                return;
            }

            bool newSession = !_sessionActive ||
                _isHost != isHost ||
                (_isHost && _localSteamId != localSteamId) ||
                _peerSteamId != peerSteamId ||
                !String.Equals(_sceneName, sceneName, StringComparison.Ordinal);

            if (newSession)
            {
                if (_sessionActive)
                {
                    Reset(!String.Equals(_sceneName, sceneName, StringComparison.Ordinal));
                }

                BeginSession(isHost, localSteamId, peerSteamId, sceneName);
            }
            else if (!_isHost && _localSteamId == 0)
            {
                _localSteamId = localSteamId;
            }

            if (!EnsureManager(deltaTime))
            {
                Status = "Waiting for UniqueObjectManager.";
                return;
            }

            IList createdObjects = GetCreatedObjects();
            if (createdObjects == null)
            {
                Status = "UniqueObjectManager createdObjects list is unavailable.";
                return;
            }

            if (_isHost)
            {
                _scanTimer += deltaTime;
                if (_scanTimer >= ScanInterval)
                {
                    _scanTimer = 0f;
                    ScanHostObjects(createdObjects);
                }

                _stateTimer += deltaTime;
                if (_stateTimer >= StateInterval)
                {
                    _stateTimer = 0f;
                    SendHostEntityStates();
                }

                Status = "Host object sync: " + _hostEntities.Count + " tracked.";
            }
            else
            {
                UpdateRemoteEntities(deltaTime);
                _stateTimer += deltaTime;
                if (_stateTimer >= StateInterval)
                {
                    _stateTimer = 0f;
                    SendGuestOwnedStates();
                }
                Status = "Guest object sync: " + _remoteEntities.Count + " replicas.";
            }
            _fsmScanTimer += deltaTime;
            if (_fsmScanTimer >= FsmScanInterval)
            {
                _fsmScanTimer = 0f;
                ScanFsmTransitions();
            }
        }

        private void BeginSession(bool isHost, ulong localSteamId, ulong peerSteamId, string sceneName)
        {
            _sessionActive = true;
            _isHost = isHost;
            _localSteamId = localSteamId;
            _peerSteamId = peerSteamId;
            _sceneName = sceneName ?? String.Empty;
            _scanTimer = ScanInterval;
            _stateTimer = StateInterval;
            _nextStateIndex = 0;
            _hostEntities.Clear();
            _knownHostObjects.Clear();
            _remoteEntities.Clear();
            _remoteStateStore.Clear();
            _authorityStore.Clear();
            _ownershipCommandLedger.Clear();
            _pendingOwnershipCommands.Clear();
            _fsmEventLedger.Clear();
            _fsmStateCache.Clear();
            _fsmComponentCache.Clear();
            _pendingFsmEvents.Clear();
            _nextFsmEventId = 1;
            _fsmScanTimer = 0f;
            _nextOwnershipCommandId = 1;

            if (_isHost)
            {
                uint nonce = unchecked((uint)DateTime.UtcNow.Ticks);
                if (nonce == 0) nonce = 1;
                _idAllocator = new NetworkEntityIdAllocator(nonce);
                Status = "Host object sync is starting.";
            }
            else
            {
                _idAllocator = null;
                Status = "Waiting for host object snapshot.";
            }

            LastError = String.Empty;
        }

        public void Disconnect()
        {
            if (_sessionActive && _isHost && _localSteamId != 0)
            {
                List<ulong> owners = new List<ulong>();
                for (int i = 0; i < _hostEntities.Count; i++)
                {
                    EntityAuthoritySnapshot snapshot;
                    if (_authorityStore.TryGet(_hostEntities[i].EntityId, out snapshot) &&
                        snapshot.AuthoritySteamId != _localSteamId && !owners.Contains(snapshot.AuthoritySteamId))
                        owners.Add(snapshot.AuthoritySteamId);
                }
                for (int i = 0; i < owners.Count; i++) DisconnectPeer(owners[i]);
            }
            if (_sessionActive) Reset(false);
        }
        public void DisconnectPeer(ulong peerSteamId)
        {
            if (!_sessionActive || !_isHost || peerSteamId == 0 || _localSteamId == 0)
                return;
            List<EntityAuthoritySnapshot> reclaimed = _authorityStore.ReclaimPeer(peerSteamId, _localSteamId);
            for (int i = 0; i < reclaimed.Count; i++)
            {
                HostEntity entity = FindHostEntity(reclaimed[i].EntityId);
                if (entity == null) continue;
                entity.Revision = reclaimed[i].Revision;
                SetHostPhysicsAuthority(entity, true);
                EntityStatePayload reclaimedState = CaptureHostState(entity, reclaimed[i].Revision);
                reclaimedState.Revision = reclaimed[i].Revision;
                reclaimedState.AuthoritySteamId = _localSteamId;
                _send(MessageType.EntityState, ProtocolMessages.EncodeEntityState(reclaimedState),
                    EP2PSend.k_EP2PSendReliable);
            }
        }
        private void Reset(bool sceneUnloading)
        {
            if (!sceneUnloading)
            {
                List<RemoteEntity> remote = new List<RemoteEntity>(_remoteEntities.Values);
                for (int i = 0; i < remote.Count; i++)
                {
                    CleanupRemoteEntity(remote[i], false);
                }
            }

            _hostEntities.Clear();
            _knownHostObjects.Clear();
            _remoteEntities.Clear();
            _remoteStateStore.Clear();
            _authorityStore.Clear();
            _ownershipCommandLedger.Clear();
            _pendingOwnershipCommands.Clear();
            _fsmEventLedger.Clear();
            _fsmStateCache.Clear();
            _fsmComponentCache.Clear();
            _pendingFsmEvents.Clear();
            _nextFsmEventId = 1;
            _fsmScanTimer = 0f;
            _idAllocator = null;
            _sessionActive = false;
            _scanTimer = 0f;
            _stateTimer = 0f;
            _nextStateIndex = 0;
            Status = "World synchronization is idle.";
        }

        private bool EnsureManager(float deltaTime)
        {
            if (_managerType != null &&
                _createdObjectsField != null &&
                _findPrefabMethod != null &&
                _instantiatePrefabMethod != null &&
                _destroyObjectMethod != null)
            {
                return true;
            }

            _managerRetryTimer += deltaTime;
            if (_managerRetryTimer < 1.0f && _managerResolved)
            {
                return false;
            }

            _managerRetryTimer = 0f;
            _managerResolved = true;
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    if (assemblies[i].GetName().Name == "Assembly-CSharp")
                    {
                        _managerType = assemblies[i].GetType("UniqueObjectManager", false);
                        break;
                    }
                }

                if (_managerType == null)
                {
                    LastError = "UniqueObjectManager type was not found in Assembly-CSharp.";
                    return false;
                }

                BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                _createdObjectsField = _managerType.GetField("createdObjects", flags);
                _findPrefabMethod = _managerType.GetMethod(
                    "FindPrefabWithName", flags, null, new Type[] { typeof(string) }, null);
                _instantiatePrefabMethod = _managerType.GetMethod(
                    "InstantiatePrefab", flags, null,
                    new Type[] { typeof(string), typeof(Vector3), typeof(Quaternion) }, null);
                _destroyObjectMethod = _managerType.GetMethod(
                    "DestroyObject", flags, null, new Type[] { typeof(GameObject) }, null);

                if (_createdObjectsField == null ||
                    _findPrefabMethod == null ||
                    _instantiatePrefabMethod == null ||
                    _destroyObjectMethod == null)
                {
                    LastError = "UniqueObjectManager is missing one or more expected methods/fields.";
                    _managerType = null;
                    return false;
                }

                LastError = String.Empty;
                Debug.Log("[MSC Coop] UniqueObjectManager reflection bridge is ready.");
                return true;
            }
            catch (Exception ex)
            {
                LastError = "UniqueObjectManager reflection: " + ex.Message;
                _managerType = null;
                return false;
            }
        }

        private IList GetCreatedObjects()
        {
            try
            {
                return _createdObjectsField.GetValue(null) as IList;
            }
            catch (Exception ex)
            {
                LastError = "Could not read createdObjects: " + ex.Message;
                return null;
            }
        }

        private bool IsPlayerOrVehicleHierarchy(GameObject gameObject)
        {
            Component[] components = gameObject.GetComponentsInChildren<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null) continue;

                string typeName = component.GetType().Name;
                if (String.Equals(typeName, "MA_PlayerControl", StringComparison.Ordinal) ||
                    String.Equals(typeName, "MA_PlayerSpawnerControl", StringComparison.Ordinal) ||
                    String.Equals(typeName, "CarController", StringComparison.Ordinal) ||
                    String.Equals(typeName, "CarDynamics", StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private string ResolvePrefabKey(GameObject gameObject)
        {
            if (gameObject == null) return null;

            string key = gameObject.name;
            const string cloneSuffix = "(Clone)";
            if (key.EndsWith(cloneSuffix, StringComparison.Ordinal))
            {
                key = key.Substring(0, key.Length - cloneSuffix.Length).Trim();
            }

            if (String.IsNullOrEmpty(key) || key.Length > 64)
            {
                return null;
            }

            try
            {
                GameObject prefab = _findPrefabMethod.Invoke(null, new object[] { key }) as GameObject;
                return prefab != null ? key : null;
            }
            catch (Exception ex)
            {
                LastError = "Prefab lookup failed for " + key + ": " + ex.Message;
                return null;
            }
        }

        private void ScanHostObjects(IList createdObjects)
        {
            // Detect host-side removals first so the guest can destroy the matching instance.
            for (int i = _knownHostObjects.Count - 1; i >= 0; i--)
            {
                if (!ContainsReference(createdObjects, _knownHostObjects[i]))
                {
                    _knownHostObjects.RemoveAt(i);
                }
            }

            for (int i = _hostEntities.Count - 1; i >= 0; i--)
            {
                HostEntity tracked = _hostEntities[i];
                if (!ContainsReference(createdObjects, tracked.Object))
                {
                    if (SendHostDespawn(tracked, (byte)EntityDespawnReason.Destroyed))
                    {
                        _authorityStore.Remove(tracked.EntityId);
                        RemoveKnownHostObject(tracked.Object);
                        RemoveEntityFsmState(tracked.EntityId);
                        _hostEntities.RemoveAt(i);
                    }
                }
            }

            int sent = 0;
            for (int i = 0; i < createdObjects.Count && sent < MaxSpawnsPerScan; i++)
            {
                GameObject gameObject = createdObjects[i] as GameObject;
                if (gameObject == null || ContainsReference(_knownHostObjects, gameObject))
                {
                    continue;
                }

                if (IsPlayerOrVehicleHierarchy(gameObject))
                {
                    // Player rigs and vehicles have separate synchronization systems.
                    // Never freeze or clone them through the generic loose-object bridge.
                    _knownHostObjects.Add(gameObject);
                    continue;
                }

                string prefabKey = ResolvePrefabKey(gameObject);
                if (String.IsNullOrEmpty(prefabKey))
                {
                    // Unknown names are marked once instead of rescanning them every frame.
                    _knownHostObjects.Add(gameObject);
                    continue;
                }

                if (TrySendHostSpawn(gameObject, prefabKey))
                {
                    _knownHostObjects.Add(gameObject);
                    sent++;
                }
            }
        }

        private bool TrySendHostSpawn(GameObject gameObject, string prefabKey)
        {
            try
            {
                HostEntity entity = new HostEntity();
                entity.Object = gameObject;
                entity.PrefabKey = prefabKey;
                entity.EntityId = _idAllocator.Allocate();
                entity.Revision = 1;
                entity.Bodies = gameObject.GetComponentsInChildren<Rigidbody>();
                entity.OriginalKinematic = new bool[entity.Bodies.Length];
                for (int bodyIndex = 0; bodyIndex < entity.Bodies.Length; bodyIndex++)
                {
                    if (entity.Bodies[bodyIndex] != null)
                        entity.OriginalKinematic[bodyIndex] = entity.Bodies[bodyIndex].isKinematic;
                }
                entity.Body = entity.Bodies.Length > 0 ? entity.Bodies[0] : null;

                EntityStatePayload state = CaptureHostState(entity, 1);
                EntitySpawnPayload spawn = new EntitySpawnPayload();
                spawn.PrefabKey = prefabKey;
                spawn.InitialState = state;

                byte[] payload = ProtocolMessages.EncodeEntitySpawn(spawn);
                if (!_send(MessageType.EntitySpawn, payload, EP2PSend.k_EP2PSendReliable))
                {
                    return false;
                }

                if (!_authorityStore.Register(entity.EntityId, entity.Revision, _localSteamId))
                    throw new InvalidOperationException("Could not register host authority for new entity.");
                _hostEntities.Add(entity);
                SeedEntityFsmStates(entity.EntityId, entity.Object);
                Debug.Log("[MSC Coop] Shared object spawned: " + prefabKey + " / " + entity.EntityId);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Could not publish spawn for " + prefabKey + ": " + ex.Message;
                Debug.LogWarning("[MSC Coop] " + LastError);
                return false;
            }
        }

        private EntityStatePayload CaptureHostState(HostEntity entity, uint revision)
        {
            Transform transform = entity.Object.transform;
            EntityStatePayload state = new EntityStatePayload();
            state.EntityId = entity.EntityId;
            state.Revision = revision;
            state.AuthoritySteamId = _localSteamId;
            state.EntityKind = (byte)NetworkEntityKind.MovableObject;
            state.Flags = entity.Object.activeSelf ? (byte)NetworkEntityFlags.Active : (byte)NetworkEntityFlags.None;
            state.PositionX = transform.position.x;
            state.PositionY = transform.position.y;
            state.PositionZ = transform.position.z;
            state.RotationX = transform.rotation.x;
            state.RotationY = transform.rotation.y;
            state.RotationZ = transform.rotation.z;
            state.RotationW = transform.rotation.w;
            state.ScaleX = transform.localScale.x;
            state.ScaleY = transform.localScale.y;
            state.ScaleZ = transform.localScale.z;

            if (entity.Body != null)
            {
                Vector3 velocity = entity.Body.velocity;
                if (velocity.magnitude > 5000f)
                {
                    velocity = Vector3.zero;
                }
                state.Flags |= (byte)NetworkEntityFlags.HasVelocity;
                if (entity.Body.isKinematic)
                {
                    state.Flags |= (byte)NetworkEntityFlags.Kinematic;
                }
                state.VelocityX = velocity.x;
                state.VelocityY = velocity.y;
                state.VelocityZ = velocity.z;
            }

            return state;
        }

        private void SendHostEntityStates()
        {
            if (_hostEntities.Count == 0) return;

            int sent = 0;
            int attempts = 0;
            while (sent < MaxStatesPerTick && attempts < _hostEntities.Count)
            {
                if (_nextStateIndex >= _hostEntities.Count)
                {
                    _nextStateIndex = 0;
                }

                HostEntity entity = _hostEntities[_nextStateIndex];
                _nextStateIndex++;
                attempts++;

                if (entity.Object == null)
                {
                    continue;
                }

                EntityAuthoritySnapshot authority;
                if (!_authorityStore.TryGet(entity.EntityId, out authority) ||
                    authority.AuthoritySteamId != _localSteamId)
                {
                    continue;
                }

                uint nextRevision = unchecked(entity.Revision + 1);
                if (nextRevision == 0) nextRevision = 1;

                try
                {
                    EntityStatePayload state = CaptureHostState(entity, nextRevision);
                    byte[] payload = ProtocolMessages.EncodeEntityState(state);
                    if (_send(MessageType.EntityState, payload, EP2PSend.k_EP2PSendUnreliable))
                    {
                        if (_authorityStore.TryApplyAuthoritativeState(state) == EntityApplyResult.Applied)
                        {
                            entity.Revision = nextRevision;
                            sent++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    LastError = "Could not publish object state: " + ex.Message;
                }
            }
        }

        private bool SendHostDespawn(HostEntity entity, byte reason)
        {
            try
            {
                EntityDespawnPayload payload = new EntityDespawnPayload();
                payload.EntityId = entity.EntityId;
                payload.Revision = unchecked(entity.Revision + 1);
                if (payload.Revision == 0) payload.Revision = 1;
                payload.AuthoritySteamId = _localSteamId;
                payload.Reason = reason;
                return _send(
                    MessageType.EntityDespawn,
                    ProtocolMessages.EncodeEntityDespawn(payload),
                    EP2PSend.k_EP2PSendReliable);
            }
            catch (Exception ex)
            {
                LastError = "Could not publish entity despawn: " + ex.Message;
                return false;
            }
        }

        public bool IsTrackedEntityTransform(Transform transform)
        {
            if (transform == null) return false;
            for (int i = 0; i < _hostEntities.Count; i++)
            {
                HostEntity entity = _hostEntities[i];
                if (entity == null || entity.Object == null) continue;
                Transform root = entity.Object.transform;
                if (transform == root || transform.IsChildOf(root)) return true;
            }
            foreach (KeyValuePair<ulong, RemoteEntity> pair in _remoteEntities)
            {
                RemoteEntity entity = pair.Value;
                if (entity == null || entity.Object == null) continue;
                Transform root = entity.Object.transform;
                if (transform == root || transform.IsChildOf(root)) return true;
            }
            return false;
        }
        public bool SendSnapshotToPeer(ulong peerId)
        {
            if (!_sessionActive || !_isHost || peerId == 0 || _sendToPeer == null)
                return false;
            if (!EnsureManager(0f)) return false;
            IList createdObjects = GetCreatedObjects();
            if (createdObjects == null) return false;
            ScanHostObjects(createdObjects);
            for (int i = 0; i < _hostEntities.Count; i++)
            {
                HostEntity entity = _hostEntities[i];
                if (entity.Object == null) continue;
                EntityAuthoritySnapshot authority;
                if (!_authorityStore.TryGet(entity.EntityId, out authority)) continue;
                EntityStatePayload state = CaptureHostState(entity, authority.Revision);
                state.Revision = authority.Revision;
                state.AuthoritySteamId = authority.AuthoritySteamId;
                EntitySpawnPayload spawn = new EntitySpawnPayload();
                spawn.PrefabKey = entity.PrefabKey;
                spawn.InitialState = state;
                byte[] bytes = ProtocolMessages.EncodeEntitySpawn(spawn);
                if (!_sendToPeer(peerId, MessageType.EntitySpawn, bytes, EP2PSend.k_EP2PSendReliable))
                    return false;
            }
            return true;
        }
        public bool ReceiveSpawn(ulong senderSteamId, byte[] bytes, bool localIsHost, ulong hostSteamId, string sceneName)
        {
            if (localIsHost || hostSteamId == 0 || senderSteamId != hostSteamId ||
                String.IsNullOrEmpty(sceneName) ||
                String.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            EnsureGuestSession(hostSteamId, sceneName);
            if (!EnsureManager(1.0f))
            {
                LastError = "UniqueObjectManager is not ready to receive a spawn.";
                return false;
            }
            try
            {
                EntitySpawnPayload spawn = ProtocolMessages.DecodeEntitySpawn(bytes);
                EntityStatePayload state = spawn.InitialState;
                if (state.AuthoritySteamId == 0 || _remoteEntities.ContainsKey(state.EntityId))
                {
                    return false;
                }

                if (_remoteStateStore.TryApply(state, state.AuthoritySteamId) != EntityApplyResult.Applied)
                {
                    return false;
                }

                GameObject localObject = FindMatchingLocalObject(spawn.PrefabKey, state);
                bool createdByBridge = false;
                if (localObject == null)
                {
                    Vector3 position = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                    Quaternion rotation = new Quaternion(
                        state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                    localObject = _instantiatePrefabMethod.Invoke(
                        null, new object[] { spawn.PrefabKey, position, rotation }) as GameObject;
                    createdByBridge = true;
                }

                if (localObject == null)
                {
                    _remoteStateStore.Remove(state.EntityId);
                    LastError = "Could not resolve or instantiate remote prefab: " + spawn.PrefabKey;
                    return false;
                }


                localObject.transform.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
                RemoteEntity remote = new RemoteEntity();
                remote.Object = localObject;
                remote.PrefabKey = spawn.PrefabKey;
                remote.CreatedByBridge = createdByBridge;
                remote.Revision = state.Revision;
                remote.AuthoritySteamId = state.AuthoritySteamId;
                remote.LocalAuthority = state.AuthoritySteamId == _localSteamId;
                remote.TargetPosition = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                remote.TargetScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
                remote.TargetRotation = new Quaternion(
                    state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                remote.HasActiveFlag = (state.Flags & (byte)NetworkEntityFlags.Active) != 0;
                SetRemotePhysicsOwnership(remote);
                localObject.transform.position = remote.TargetPosition;
                localObject.transform.rotation = remote.TargetRotation;
                localObject.transform.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
                localObject.SetActive(remote.HasActiveFlag);
                _remoteEntities.Add(state.EntityId, remote);
                SeedEntityFsmStates(state.EntityId, localObject);

                Debug.Log("[MSC Coop] Received shared object: " + spawn.PrefabKey + " / " + state.EntityId);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Rejected entity spawn: " + ex.Message;
                Debug.LogWarning("[MSC Coop] " + LastError);
                return false;
            }
        }

        public bool ReceiveState(ulong senderSteamId, byte[] bytes, bool localIsHost, ulong peerSteamId)
        {
            if (peerSteamId == 0 || senderSteamId != peerSteamId)
                return false;

            try
            {
                EntityStatePayload state = ProtocolMessages.DecodeEntityState(bytes);
                if (localIsHost)
                {
                    if (!_sessionActive || !_isHost) return false;
                    HostEntity hostEntity = FindHostEntity(state.EntityId);
                    if (hostEntity == null || hostEntity.Object == null) return false;

                    if (_authorityStore.TryApplyAuthoritativeState(state) != EntityApplyResult.Applied)
                        return false;

                    hostEntity.Revision = state.Revision;
                    hostEntity.Object.transform.position = new Vector3(
                        state.PositionX, state.PositionY, state.PositionZ);
                    hostEntity.Object.transform.rotation = new Quaternion(
                        state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                    hostEntity.Object.transform.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
                    bool active = (state.Flags & (byte)NetworkEntityFlags.Active) != 0;
                    if (hostEntity.Object.activeSelf != active)
                        hostEntity.Object.SetActive(active);

                    if (hostEntity.Body != null &&
                        (state.Flags & (byte)NetworkEntityFlags.HasVelocity) != 0)
                    {
                        hostEntity.Body.velocity = new Vector3(
                            state.VelocityX, state.VelocityY, state.VelocityZ);
                    }
                    return true;
                }

                if (state.AuthoritySteamId == 0)
                    return false;

                EnsureGuestSession(peerSteamId, Application.loadedLevelName);
                if (!EnsureManager(1.0f))
                    return false;

                RemoteEntity remote;
                if (!_remoteEntities.TryGetValue(state.EntityId, out remote) || remote.Object == null)
                    return false;

                if (_remoteStateStore.TryApply(state, state.AuthoritySteamId) != EntityApplyResult.Applied)
                    return false;

                remote.Revision = state.Revision;
                remote.AuthoritySteamId = state.AuthoritySteamId;
                remote.LocalAuthority = state.AuthoritySteamId == _localSteamId;
                SetRemotePhysicsAuthority(remote, remote.LocalAuthority);
                remote.TargetPosition = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                remote.TargetScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
                remote.TargetRotation = new Quaternion(
                    state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                remote.HasActiveFlag = (state.Flags & (byte)NetworkEntityFlags.Active) != 0;
                if (remote.Object.activeSelf != remote.HasActiveFlag)
                    remote.Object.SetActive(remote.HasActiveFlag);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Rejected entity state: " + ex.Message;
                return false;
            }
        }
        public bool ReceiveDespawn(ulong senderSteamId, byte[] bytes, bool localIsHost, ulong hostSteamId)
        {
            if (localIsHost || hostSteamId == 0 || senderSteamId != hostSteamId)
            {
                return false;
            }

            EnsureGuestSession(hostSteamId, Application.loadedLevelName);
            if (!EnsureManager(1.0f))
            {
                return false;
            }

            try
            {
                EntityDespawnPayload despawn = ProtocolMessages.DecodeEntityDespawn(bytes);
                if (despawn.AuthoritySteamId != hostSteamId)
                {
                    return false;
                }

                RemoteEntity remote;
                EntityStatePayload current;
                if (!_remoteEntities.TryGetValue(despawn.EntityId, out remote) ||
                    !_remoteStateStore.TryGet(despawn.EntityId, out current) ||
                    !IsNewerRevision(despawn.Revision, current.Revision))
                {
                    return false;
                }

                CleanupRemoteEntity(remote, true);
                _remoteEntities.Remove(despawn.EntityId);
                RemoveEntityFsmState(despawn.EntityId);
                _remoteStateStore.Remove(despawn.EntityId);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Rejected entity despawn: " + ex.Message;
                return false;
            }
        }

        public bool ReceiveInteractionCommand(
            ulong senderSteamId, byte[] bytes, bool localIsHost, ulong peerSteamId)
        {
            if (!localIsHost || !_sessionActive || !_isHost || peerSteamId == 0 ||
                senderSteamId != peerSteamId)
                return false;

            InteractionCommandPayload command;
            try
            {
                command = ProtocolMessages.DecodeInteractionCommand(bytes);
            }
            catch (Exception ex)
            {
                LastError = "Rejected malformed ownership command: " + ex.Message;
                return false;
            }

            InteractionResultPayload result = new InteractionResultPayload();
            result.CommandId = command.CommandId;
            result.ResultCode = (byte)InteractionResultCode.Rejected;
            result.Data = new byte[0];

            if (!_ownershipCommandLedger.TryRegister(senderSteamId, command.CommandId))
            {
                result.ResultCode = (byte)InteractionResultCode.Rejected;
                _sendToPeer(senderSteamId, MessageType.InteractionResult, ProtocolMessages.EncodeInteractionResult(result),
                    EP2PSend.k_EP2PSendReliable);
                return false;
            }

            OwnershipTransferAction action;
            if (command.ActionCode == OwnershipAcquireActionCode)
                action = OwnershipTransferAction.Acquire;
            else if (command.ActionCode == OwnershipReleaseActionCode)
                action = OwnershipTransferAction.Release;
            else
            {
                result.ResultCode = (byte)InteractionResultCode.InvalidAction;
                _sendToPeer(senderSteamId, MessageType.InteractionResult, ProtocolMessages.EncodeInteractionResult(result),
                    EP2PSend.k_EP2PSendReliable);
                return true;
            }

            HostEntity existingEntity = FindHostEntity(command.EntityId);
            if (existingEntity == null || existingEntity.Object == null)
            {
                result.ResultCode = (byte)InteractionResultCode.EntityNotFound;
                return _sendToPeer(senderSteamId, MessageType.InteractionResult, ProtocolMessages.EncodeInteractionResult(result),
                    EP2PSend.k_EP2PSendReliable);
            }
            EntityAuthoritySnapshot snapshot;
            OwnershipTransferResult transfer = _authorityStore.TryTransfer(
                command.EntityId, senderSteamId, command.ExpectedRevision,
                _localSteamId, action, out snapshot);

            if (transfer == OwnershipTransferResult.Granted)
            {
                HostEntity entity = existingEntity;
                entity.Revision = snapshot.Revision;
                SetHostPhysicsAuthority(entity, snapshot.AuthoritySteamId == _localSteamId);
                EntityStatePayload authorityState = CaptureHostState(entity, snapshot.Revision);
                authorityState.Revision = snapshot.Revision;
                authorityState.AuthoritySteamId = snapshot.AuthoritySteamId;
                _send(MessageType.EntityState, ProtocolMessages.EncodeEntityState(authorityState),
                    EP2PSend.k_EP2PSendReliable);
                result.ResultCode = (byte)InteractionResultCode.Accepted;
                result.ResultingRevision = snapshot.Revision;
            }
            else if (transfer == OwnershipTransferResult.RevisionConflict)
            {
                result.ResultCode = (byte)InteractionResultCode.RevisionConflict;
                if (snapshot != null) result.ResultingRevision = snapshot.Revision;
            }
            else if (transfer == OwnershipTransferResult.NotAuthority)
            {
                result.ResultCode = (byte)InteractionResultCode.NotAuthority;
                if (snapshot != null) result.ResultingRevision = snapshot.Revision;
            }
            else if (transfer == OwnershipTransferResult.EntityNotFound)
            {
                result.ResultCode = (byte)InteractionResultCode.EntityNotFound;
            }
            else
            {
                result.ResultCode = (byte)InteractionResultCode.InvalidAction;
            }

            return _sendToPeer(senderSteamId, MessageType.InteractionResult,
                ProtocolMessages.EncodeInteractionResult(result), EP2PSend.k_EP2PSendReliable);
        }

        public bool ReceiveInteractionResult(
            ulong senderSteamId, byte[] bytes, bool localIsHost, ulong hostSteamId)
        {
            if (localIsHost || !_sessionActive || _isHost || hostSteamId == 0 ||
                senderSteamId != hostSteamId)
                return false;

            try
            {
                InteractionResultPayload result = ProtocolMessages.DecodeInteractionResult(bytes);
                PendingOwnershipCommand pending;
                if (!_pendingOwnershipCommands.TryGetValue(result.CommandId, out pending))
                    return false;
                _pendingOwnershipCommands.Remove(result.CommandId);

                RemoteEntity remote;
                if (!_remoteEntities.TryGetValue(pending.EntityId, out remote) || remote.Object == null)
                    return false;

                if (result.ResultCode == (byte)InteractionResultCode.Accepted)
                {
                    remote.AuthoritySteamId = pending.Action == OwnershipTransferAction.Acquire
                        ? _localSteamId : hostSteamId;
                    remote.Revision = result.ResultingRevision;
                    remote.LocalAuthority = remote.AuthoritySteamId == _localSteamId;
                    SetRemotePhysicsAuthority(remote, remote.LocalAuthority);
                    if (remote.LocalAuthority)
                        FlushPendingFsmEvents(pending.EntityId);
                    else
                        ClearPendingFsmEvents(pending.EntityId);
                    Status = remote.LocalAuthority
                        ? "Object control granted. Use the game's normal interaction controls."
                        : "Object returned to host authority.";
                }
                else
                {
                    Status = "Object control request rejected (" + result.ResultCode + ").";
                    if (result.ResultingRevision != 0)
                        remote.Revision = result.ResultingRevision;
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Rejected ownership result: " + ex.Message;
                return false;
            }
        }

        public byte[] ReissueEntityFsmEventForRelay(byte[] bytes)
        {
            EntityFsmEventPayload payload = ProtocolMessages.DecodeEntityFsmEvent(bytes);
            if (_nextFsmEventId == 0) _nextFsmEventId = 1;
            payload.EventId = _nextFsmEventId;
            _nextFsmEventId = unchecked(_nextFsmEventId + 1);
            return ProtocolMessages.EncodeEntityFsmEvent(payload);
        }
        public bool ReceiveEntityFsmEvent(
            ulong senderSteamId, byte[] bytes, bool localIsHost, ulong peerSteamId)
        {
            if (peerSteamId == 0 || senderSteamId != peerSteamId)
                return false;

            EntityFsmEventPayload payload;
            try
            {
                payload = ProtocolMessages.DecodeEntityFsmEvent(bytes);
            }
            catch (Exception ex)
            {
                LastError = "Rejected malformed PlayMaker event: " + ex.Message;
                return false;
            }

            if (localIsHost)
            {
                if (!_sessionActive || !_isHost) return false;
                EntityAuthoritySnapshot authority;
                if (!_authorityStore.TryGet(payload.EntityId, out authority) ||
                    authority.AuthoritySteamId != senderSteamId)
                    return false;

                HostEntity entity = FindHostEntity(payload.EntityId);
                if (entity == null || entity.Object == null) return false;
                if (!_fsmEventLedger.TryRegister(senderSteamId, payload.EventId))
                    return false;
                if (!ApplyEntityFsmEvent(entity.Object, payload))
                    return false;

                RefreshEntityFsmStates(payload.EntityId, entity.Object);
                return true;
            }

            if (!_sessionActive || _isHost || senderSteamId != _peerSteamId)
                return false;

            RemoteEntity remote;
            if (!_remoteEntities.TryGetValue(payload.EntityId, out remote) ||
                remote.Object == null ||
                remote.LocalAuthority ||
                remote.AuthoritySteamId == 0)
                return false;

            if (!_fsmEventLedger.TryRegister(senderSteamId, payload.EventId))
                return false;
            if (!ApplyEntityFsmEvent(remote.Object, payload))
                return false;

            RefreshEntityFsmStates(payload.EntityId, remote.Object);
            return true;
        }

        private bool EnsurePlayMakerApi()
        {
            if (_playMakerApiResolved)
                return _playMakerFsmType != null &&
                    _playMakerFsmProperty != null &&
                    _playMakerFsmNameProperty != null &&
                    _playMakerActiveStateNameProperty != null &&
                    _fsmLastTransitionProperty != null &&
                    _transitionEventNameProperty != null &&
                    _fsmHasEventMethod != null &&
                    _playMakerSendEventMethod != null;

            _playMakerApiResolved = true;
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    _playMakerFsmType = assemblies[i].GetType("PlayMakerFSM", false);
                    if (_playMakerFsmType != null) break;
                }

                if (_playMakerFsmType == null)
                {
                    LastError = "PlayMakerFSM type is not loaded.";
                    return false;
                }

                BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                _playMakerFsmProperty = _playMakerFsmType.GetProperty("Fsm", flags);
                _playMakerFsmNameProperty = _playMakerFsmType.GetProperty("FsmName", flags);
                _playMakerActiveStateNameProperty = _playMakerFsmType.GetProperty("ActiveStateName", flags);
                _playMakerSendEventMethod = _playMakerFsmType.GetMethod(
                    "SendEvent", flags, null, new Type[] { typeof(string) }, null);

                if (_playMakerFsmProperty == null ||
                    _playMakerFsmNameProperty == null ||
                    _playMakerActiveStateNameProperty == null ||
                    _playMakerSendEventMethod == null)
                {
                    LastError = "PlayMakerFSM does not expose the expected event/state API.";
                    return false;
                }

                Type fsmType = _playMakerFsmProperty.PropertyType;
                _fsmLastTransitionProperty = fsmType.GetProperty("LastTransition", flags);
                _fsmHasEventMethod = fsmType.GetMethod(
                    "HasEvent", flags, null, new Type[] { typeof(string) }, null);

                if (_fsmLastTransitionProperty == null || _fsmHasEventMethod == null)
                {
                    LastError = "PlayMaker Fsm is missing LastTransition or HasEvent.";
                    return false;
                }

                Type transitionType = _fsmLastTransitionProperty.PropertyType;
                _transitionEventNameProperty = transitionType.GetProperty("EventName", flags);
                if (_transitionEventNameProperty == null)
                {
                    LastError = "PlayMaker FsmTransition is missing EventName.";
                    return false;
                }

                Debug.Log("[MSC Coop] PlayMaker event synchronization API resolved.");
                return true;
            }
            catch (Exception ex)
            {
                LastError = "PlayMaker reflection setup failed: " + ex.Message;
                return false;
            }
        }

        private Component[] GetPlayMakerComponents(GameObject root)
        {
            if (root == null || !EnsurePlayMakerApi()) return new Component[0];
            try
            {
                return root.GetComponentsInChildren(_playMakerFsmType);
            }
            catch (Exception ex)
            {
                LastError = "Could not enumerate PlayMaker components: " + ex.Message;
                return new Component[0];
            }
        }

        private Component[] GetCachedPlayMakerComponents(ulong entityId, GameObject root)
        {
            if (root == null) return new Component[0];
            EntityFsmComponentCache cache;
            float now = Time.realtimeSinceStartup;
            if (!_fsmComponentCache.TryGetValue(entityId, out cache) ||
                cache == null || cache.Root != root || cache.Components == null ||
                now >= cache.RefreshAt)
            {
                cache = new EntityFsmComponentCache();
                cache.Root = root;
                cache.Components = GetPlayMakerComponents(root);
                cache.RefreshAt = now + 1.0f;
                _fsmComponentCache[entityId] = cache;
            }
            return cache.Components;
        }
        private bool TryReadPlayMakerComponent(
            Component component, out object fsm, out string fsmName,
            out string stateName, out string eventName)
        {
            fsm = null;
            fsmName = String.Empty;
            stateName = String.Empty;
            eventName = String.Empty;
            if (component == null || !EnsurePlayMakerApi()) return false;

            try
            {
                fsm = _playMakerFsmProperty.GetValue(component, null);
                fsmName = _playMakerFsmNameProperty.GetValue(component, null) as string;
                stateName = _playMakerActiveStateNameProperty.GetValue(component, null) as string;
                if (fsm == null || String.IsNullOrEmpty(fsmName)) return false;

                object transition = _fsmLastTransitionProperty.GetValue(fsm, null);
                if (transition != null)
                    eventName = _transitionEventNameProperty.GetValue(transition, null) as string;
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Could not read PlayMaker state: " + ex.Message;
                return false;
            }
        }

        private bool PlayMakerHasEvent(object fsm, string eventName)
        {
            if (fsm == null || String.IsNullOrEmpty(eventName)) return false;
            try
            {
                object result = _fsmHasEventMethod.Invoke(fsm, new object[] { eventName });
                return result is bool && (bool)result;
            }
            catch { return false; }
        }

        private string FsmCacheKey(ulong entityId, int componentIndex)
        {
            return entityId.ToString("X16") + ":" + componentIndex.ToString();
        }

        private void SeedEntityFsmStates(ulong entityId, GameObject root)
        {
            Component[] components = GetCachedPlayMakerComponents(entityId, root);
            for (int i = 0; i < components.Length && i <= Byte.MaxValue; i++)
            {
                object fsm;
                string fsmName, stateName, eventName;
                if (TryReadPlayMakerComponent(components[i], out fsm, out fsmName, out stateName, out eventName))
                    _fsmStateCache[FsmCacheKey(entityId, i)] = stateName ?? String.Empty;
            }
        }

        private void RefreshEntityFsmStates(ulong entityId, GameObject root)
        {
            SeedEntityFsmStates(entityId, root);
            ClearPendingFsmEvents(entityId);
        }

        private void RemoveEntityFsmState(ulong entityId)
        {
            _fsmComponentCache.Remove(entityId);
            string prefix = entityId.ToString("X16") + ":";
            List<string> remove = new List<string>();
            foreach (string key in _fsmStateCache.Keys)
                if (key.StartsWith(prefix, StringComparison.Ordinal)) remove.Add(key);
            for (int i = 0; i < remove.Count; i++) _fsmStateCache.Remove(remove[i]);
            ClearPendingFsmEvents(entityId);
        }

        private void QueuePendingFsmEvent(EntityFsmEventPayload payload)
        {
            if (payload == null) return;
            if (_pendingFsmEvents.Count >= 128)
                _pendingFsmEvents.RemoveAt(0);
            _pendingFsmEvents.Add(payload);
        }

        private void ClearPendingFsmEvents(ulong entityId)
        {
            for (int i = _pendingFsmEvents.Count - 1; i >= 0; i--)
                if (_pendingFsmEvents[i].EntityId == entityId)
                    _pendingFsmEvents.RemoveAt(i);
        }

        private void FlushPendingFsmEvents(ulong entityId)
        {
            for (int i = 0; i < _pendingFsmEvents.Count;)
            {
                EntityFsmEventPayload pending = _pendingFsmEvents[i];
                if (pending.EntityId != entityId)
                {
                    i++;
                    continue;
                }

                if (SendEntityFsmEvent(pending))
                    _pendingFsmEvents.RemoveAt(i);
                else
                    i++;
            }
        }

        private bool SendEntityFsmEvent(EntityFsmEventPayload payload)
        {
            if (payload == null || !_sessionActive || (!_isHost && _peerSteamId == 0)) return false;
            if (_nextFsmEventId == 0) _nextFsmEventId = 1;
            payload.EventId = _nextFsmEventId;
            _nextFsmEventId = unchecked(_nextFsmEventId + 1);

            try
            {
                return _send(
                    MessageType.EntityFsmEvent,
                    ProtocolMessages.EncodeEntityFsmEvent(payload),
                    EP2PSend.k_EP2PSendReliable);
            }
            catch (Exception ex)
            {
                LastError = "Could not send PlayMaker event: " + ex.Message;
                return false;
            }
        }

        private void CaptureEntityFsmTransitions(
            ulong entityId, GameObject root, bool localAuthority, bool queueWithoutAuthority)
        {
            Component[] components = GetCachedPlayMakerComponents(entityId, root);
            for (int i = 0; i < components.Length && i <= Byte.MaxValue; i++)
            {
                object fsm;
                string fsmName, stateName, eventName;
                if (!TryReadPlayMakerComponent(components[i], out fsm, out fsmName, out stateName, out eventName))
                    continue;

                string key = FsmCacheKey(entityId, i);
                string previousState;
                if (!_fsmStateCache.TryGetValue(key, out previousState))
                {
                    _fsmStateCache[key] = stateName ?? String.Empty;
                    continue;
                }

                string currentState = stateName ?? String.Empty;
                if (String.Equals(previousState, currentState, StringComparison.Ordinal))
                    continue;

                if (!String.IsNullOrEmpty(eventName) && PlayMakerHasEvent(fsm, eventName))
                {
                    EntityFsmEventPayload payload = new EntityFsmEventPayload();
                    payload.EntityId = entityId;
                    payload.ComponentIndex = (byte)i;
                    payload.FsmName = fsmName;
                    payload.EventName = eventName;
                    payload.EventData = PlayMakerVariableCodec.Capture(components[i]);

                    if (localAuthority)
                    {
                        if (!SendEntityFsmEvent(payload))
                            QueuePendingFsmEvent(payload);
                    }
                    else if (queueWithoutAuthority)
                    {
                        // A guest can press the normal pickup/use control before the
                        // Steam ownership grant returns. Queue the local FSM transition
                        // and commit it only after the host grants this entity's lease.
                        QueuePendingFsmEvent(payload);
                    }
                }

                _fsmStateCache[key] = currentState;
            }
        }

        private void ScanFsmTransitions()
        {
            if (!EnsurePlayMakerApi()) return;

            if (_isHost)
            {
                for (int i = 0; i < _hostEntities.Count; i++)
                {
                    HostEntity entity = _hostEntities[i];
                    if (entity == null || entity.Object == null) continue;
                    EntityAuthoritySnapshot authority;
                    bool localAuthority = _authorityStore.TryGet(entity.EntityId, out authority) &&
                        authority.AuthoritySteamId == _localSteamId;
                    CaptureEntityFsmTransitions(entity.EntityId, entity.Object, localAuthority, false);
                }
                return;
            }

            foreach (KeyValuePair<ulong, RemoteEntity> pair in _remoteEntities)
            {
                RemoteEntity remote = pair.Value;
                if (remote == null || remote.Object == null) continue;
                bool localAuthority = remote.LocalAuthority &&
                    remote.AuthoritySteamId == _localSteamId;
                CaptureEntityFsmTransitions(
                    pair.Key, remote.Object, localAuthority,
                    !localAuthority && remote.AuthoritySteamId == _peerSteamId);
                if (localAuthority)
                    FlushPendingFsmEvents(pair.Key);
            }
        }

        private Component FindPlayMakerComponent(GameObject root, byte componentIndex, string fsmName)
        {
            Component[] components = GetPlayMakerComponents(root);
            if (componentIndex < components.Length && components[componentIndex] != null)
            {
                object fsm;
                string candidateName, stateName, eventName;
                if (TryReadPlayMakerComponent(components[componentIndex], out fsm,
                    out candidateName, out stateName, out eventName) &&
                    String.Equals(candidateName, fsmName, StringComparison.Ordinal))
                    return components[componentIndex];
            }

            Component match = null;
            int matches = 0;
            for (int i = 0; i < components.Length; i++)
            {
                object fsm;
                string candidateName, stateName, eventName;
                if (TryReadPlayMakerComponent(components[i], out fsm,
                    out candidateName, out stateName, out eventName) &&
                    String.Equals(candidateName, fsmName, StringComparison.Ordinal))
                {
                    match = components[i];
                    matches++;
                }
            }
            return matches == 1 ? match : null;
        }

        private bool ApplyEntityFsmEvent(GameObject root, EntityFsmEventPayload payload)
        {
            if (payload == null || !EnsurePlayMakerApi()) return false;
            Component component = FindPlayMakerComponent(root, payload.ComponentIndex, payload.FsmName);
            if (component == null) return false;

            object fsm;
            string fsmName, stateName, lastEvent;
            if (!TryReadPlayMakerComponent(component, out fsm, out fsmName, out stateName, out lastEvent))
                return false;
            if (!PlayMakerHasEvent(fsm, payload.EventName))
                return false;

            try
            {
                PlayMakerVariableCodec.Apply(component, payload.EventData);
                _playMakerSendEventMethod.Invoke(component, new object[] { payload.EventName });
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Could not apply PlayMaker event " + payload.EventName + ": " + ex.Message;
                return false;
            }
        }

        public bool TryAcquireLookedAtObjectOwnership()
        {
            if (!_sessionActive || _isHost || _localSteamId == 0 || _peerSteamId == 0)
                return false;

            Camera camera = Camera.main;
            if (camera == null) return false;
            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 5.0f) || hit.collider == null)
                return false;

            foreach (KeyValuePair<ulong, RemoteEntity> pair in _remoteEntities)
            {
                RemoteEntity remote = pair.Value;
                if (remote.Object == null) continue;
                Transform target = hit.collider.transform;
                Transform root = remote.Object.transform;
                if (target != root && !target.IsChildOf(root)) continue;

                if (remote.AuthoritySteamId == _localSteamId)
                    return true;
                if (remote.AuthoritySteamId == _peerSteamId)
                    return RequestOwnership(pair.Key, OwnershipTransferAction.Acquire);
                return false;
            }
            return false;
        }


        public bool TryToggleLookedAtObjectOwnership()
        {
            if (!_sessionActive || _isHost || _localSteamId == 0 || _peerSteamId == 0)
                return false;

            Camera camera = Camera.main;
            if (camera == null) return false;

            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 5.0f) || hit.collider == null)
                return false;

            foreach (KeyValuePair<ulong, RemoteEntity> pair in _remoteEntities)
            {
                RemoteEntity remote = pair.Value;
                if (remote.Object == null) continue;
                Transform target = hit.collider.transform;
                Transform root = remote.Object.transform;
                if (target != root && !target.IsChildOf(root)) continue;

                if (remote.AuthoritySteamId == _localSteamId)
                    return RequestOwnership(pair.Key, OwnershipTransferAction.Release);
                if (remote.AuthoritySteamId == _peerSteamId)
                    return RequestOwnership(pair.Key, OwnershipTransferAction.Acquire);
                return false;
            }
            return false;
        }

        private bool RequestOwnership(ulong entityId, OwnershipTransferAction action)
        {
            if (!_sessionActive || _isHost || _peerSteamId == 0 || _localSteamId == 0)
                return false;

            RemoteEntity remote;
            if (!_remoteEntities.TryGetValue(entityId, out remote) || remote.Object == null)
                return false;

            if (action == OwnershipTransferAction.Acquire &&
                remote.AuthoritySteamId != _peerSteamId)
                return false;
            if (action == OwnershipTransferAction.Release &&
                remote.AuthoritySteamId != _localSteamId)
                return false;

            // A final reliable transform is sent before release so the host receives the
            // last held position before it takes physics ownership back.
            if (action == OwnershipTransferAction.Release &&
                !SendGuestEntityState(remote, EP2PSend.k_EP2PSendReliable))
                return false;

            ulong commandId = _nextOwnershipCommandId++;
            if (commandId == 0)
            {
                commandId = _nextOwnershipCommandId++;
                if (commandId == 0) _nextOwnershipCommandId = 1;
            }

            InteractionCommandPayload command = new InteractionCommandPayload();
            command.CommandId = commandId;
            command.EntityId = entityId;
            command.ExpectedRevision = action == OwnershipTransferAction.Release ? remote.Revision : 0;
            command.ActionCode = action == OwnershipTransferAction.Acquire
                ? OwnershipAcquireActionCode : OwnershipReleaseActionCode;
            command.Data = new byte[0];

            PendingOwnershipCommand pending = new PendingOwnershipCommand();
            pending.EntityId = entityId;
            pending.Action = action;
            _pendingOwnershipCommands[commandId] = pending;

            bool sent = _send(MessageType.InteractionCommand,
                ProtocolMessages.EncodeInteractionCommand(command), EP2PSend.k_EP2PSendReliable);
            if (!sent)
            {
                _pendingOwnershipCommands.Remove(commandId);
                return false;
            }

            Status = action == OwnershipTransferAction.Acquire
                ? "Requesting control of the selected object..."
                : "Returning object control to host...";
            return true;
        }

        private bool SendGuestEntityState(RemoteEntity remote, EP2PSend mode)
        {
            if (remote == null || remote.Object == null || !remote.LocalAuthority)
                return false;

            try
            {
                uint nextRevision = unchecked(remote.Revision + 1);
                if (nextRevision == 0) nextRevision = 1;

                EntityStatePayload state = new EntityStatePayload();
                state.EntityId = FindRemoteEntityId(remote);
                state.Revision = nextRevision;
                state.AuthoritySteamId = _localSteamId;
                state.EntityKind = (byte)NetworkEntityKind.MovableObject;
                state.Flags = remote.Object.activeSelf
                    ? (byte)NetworkEntityFlags.Active : (byte)NetworkEntityFlags.None;
                Transform transform = remote.Object.transform;
                state.PositionX = transform.position.x;
                state.PositionY = transform.position.y;
                state.PositionZ = transform.position.z;
                state.RotationX = transform.rotation.x;
                state.RotationY = transform.rotation.y;
                state.RotationZ = transform.rotation.z;
                state.RotationW = transform.rotation.w;
            state.ScaleX = transform.localScale.x;
            state.ScaleY = transform.localScale.y;
            state.ScaleZ = transform.localScale.z;

                if (remote.Bodies != null && remote.Bodies.Length > 0 && remote.Bodies[0] != null)
                {
                    Rigidbody body = remote.Bodies[0];
                    Vector3 velocity = body.velocity;
                    if (velocity.magnitude > 5000f) velocity = Vector3.zero;
                    state.Flags |= (byte)NetworkEntityFlags.HasVelocity;
                    if (body.isKinematic) state.Flags |= (byte)NetworkEntityFlags.Kinematic;
                    state.VelocityX = velocity.x;
                    state.VelocityY = velocity.y;
                    state.VelocityZ = velocity.z;
                }

                if (!_send(MessageType.EntityState, ProtocolMessages.EncodeEntityState(state), mode))
                    return false;

                remote.Revision = nextRevision;
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Could not send guest-owned object state: " + ex.Message;
                return false;
            }
        }

        private ulong FindRemoteEntityId(RemoteEntity remote)
        {
            foreach (KeyValuePair<ulong, RemoteEntity> pair in _remoteEntities)
            {
                if (System.Object.ReferenceEquals(pair.Value, remote))
                    return pair.Key;
            }
            return 0;
        }

        private void SendGuestOwnedStates()
        {
            foreach (RemoteEntity remote in _remoteEntities.Values)
            {
                if (remote.LocalAuthority)
                    SendGuestEntityState(remote, EP2PSend.k_EP2PSendUnreliable);
            }
        }

        private HostEntity FindHostEntity(ulong entityId)
        {
            for (int i = 0; i < _hostEntities.Count; i++)
            {
                if (_hostEntities[i].EntityId == entityId)
                    return _hostEntities[i];
            }
            return null;
        }

        private void SetHostPhysicsAuthority(HostEntity entity, bool localAuthority)
        {
            if (entity == null || entity.Bodies == null) return;
            int count = Math.Min(entity.Bodies.Length,
                entity.OriginalKinematic == null ? 0 : entity.OriginalKinematic.Length);
            for (int i = 0; i < count; i++)
            {
                if (entity.Bodies[i] != null)
                    entity.Bodies[i].isKinematic = localAuthority
                        ? entity.OriginalKinematic[i] : true;
            }
        }

        private const ushort OwnershipAcquireActionCode = 0xF001;
        private const ushort OwnershipReleaseActionCode = 0xF002;
        private void EnsureGuestSession(ulong hostSteamId, string sceneName)
        {
            if (_sessionActive && !_isHost && _peerSteamId == hostSteamId &&
                String.Equals(_sceneName, sceneName, StringComparison.Ordinal))
            {
                return;
            }

            if (_sessionActive)
            {
                Reset(false);
            }

            BeginSession(false, 0, hostSteamId, sceneName);
            // The guest has no host-authoritative allocator of its own.
            _localSteamId = 0;
        }

        private GameObject FindMatchingLocalObject(string prefabKey, EntityStatePayload state)
        {
            IList createdObjects = GetCreatedObjects();
            if (createdObjects == null) return null;

            Vector3 target = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
            GameObject best = null;
            float bestDistance = Single.MaxValue;
            float secondBestDistance = Single.MaxValue;
            int candidateCount = 0;

            for (int i = 0; i < createdObjects.Count; i++)
            {
                GameObject candidate = createdObjects[i] as GameObject;
                if (candidate == null || IsAlreadyMapped(candidate))
                {
                    continue;
                }

                string candidateKey = ResolvePrefabKey(candidate);
                if (!String.Equals(candidateKey, prefabKey, StringComparison.Ordinal))
                {
                    continue;
                }

                candidateCount++;
                float distance = (candidate.transform.position - target).sqrMagnitude;
                if (distance < bestDistance)
                {
                    secondBestDistance = bestDistance;
                    best = candidate;
                    bestDistance = distance;
                }
                else if (distance < secondBestDistance)
                {
                    secondBestDistance = distance;
                }
            }

            // If exactly one local instance has this prefab key, reuse it even when
            // the host has moved it far away. With duplicates, only adopt a nearby
            // candidate; otherwise spawning is safer than binding the wrong item.
            if (candidateCount == 1)
            {
                return best;
            }

            float threshold = ExistingObjectMatchDistance * ExistingObjectMatchDistance;
            return best != null && bestDistance <= threshold ? best : null;
        }

        private bool IsAlreadyMapped(GameObject gameObject)
        {
            foreach (RemoteEntity remote in _remoteEntities.Values)
            {
                if (System.Object.ReferenceEquals(remote.Object, gameObject))
                {
                    return true;
                }
            }
            return false;
        }

        private void SetRemotePhysicsOwnership(RemoteEntity remote)
        {
            remote.Bodies = remote.Object.GetComponentsInChildren<Rigidbody>();
            remote.OriginalKinematic = new bool[remote.Bodies.Length];

            for (int i = 0; i < remote.Bodies.Length; i++)
            {
                Rigidbody body = remote.Bodies[i];
                if (body == null) continue;
                remote.OriginalKinematic[i] = body.isKinematic;
                // The host remains the sole physics authority for this shared object.
                body.isKinematic = true;
            }
        }

        private void SetRemotePhysicsAuthority(RemoteEntity remote, bool localAuthority)
        {
            if (remote == null || remote.Object == null) return;
            if (remote.Bodies == null || remote.OriginalKinematic == null)
            {
                remote.Bodies = remote.Object.GetComponentsInChildren<Rigidbody>();
                remote.OriginalKinematic = new bool[remote.Bodies.Length];
                for (int i = 0; i < remote.Bodies.Length; i++)
                    if (remote.Bodies[i] != null) remote.OriginalKinematic[i] = remote.Bodies[i].isKinematic;
            }
            int count = Math.Min(remote.Bodies.Length, remote.OriginalKinematic.Length);
            for (int i = 0; i < count; i++)
            {
                if (remote.Bodies[i] == null) continue;
                remote.Bodies[i].isKinematic = localAuthority ? remote.OriginalKinematic[i] : true;
                if (!localAuthority) remote.Bodies[i].velocity = Vector3.zero;
            }
            remote.LocalAuthority = localAuthority;
        }
        private void UpdateRemoteEntities(float deltaTime)
        {
            float blend = Mathf.Clamp01(deltaTime * RemoteBlendSpeed);
            foreach (RemoteEntity remote in _remoteEntities.Values)
            {
                if (remote.Object == null || remote.LocalAuthority) continue;
                remote.Object.transform.position = Vector3.Lerp(
                    remote.Object.transform.position, remote.TargetPosition, blend);
                remote.Object.transform.rotation = Quaternion.Slerp(
                    remote.Object.transform.rotation, remote.TargetRotation, blend);
                remote.Object.transform.localScale = Vector3.Lerp(remote.Object.transform.localScale, remote.TargetScale, blend);
            }
        }

        private void CleanupRemoteEntity(RemoteEntity remote, bool authoritativeDespawn)
        {
            if (remote == null || remote.Object == null) return;

            if (authoritativeDespawn || remote.CreatedByBridge)
            {
                DestroyGameObject(remote.Object);
                return;
            }

            if (remote.Bodies != null && remote.OriginalKinematic != null)
            {
                int count = Math.Min(remote.Bodies.Length, remote.OriginalKinematic.Length);
                for (int i = 0; i < count; i++)
                {
                    if (remote.Bodies[i] != null)
                    {
                        remote.Bodies[i].isKinematic = remote.OriginalKinematic[i];
                    }
                }
            }
        }

        private void DestroyGameObject(GameObject gameObject)
        {
            try
            {
                if (_destroyObjectMethod != null)
                {
                    _destroyObjectMethod.Invoke(null, new object[] { gameObject });
                }
                else
                {
                    UnityEngine.Object.Destroy(gameObject);
                }
            }
            catch (Exception ex)
            {
                LastError = "UniqueObjectManager.DestroyObject failed: " + ex.Message;
                UnityEngine.Object.Destroy(gameObject);
            }
        }

        private void RemoveKnownHostObject(GameObject gameObject)
        {
            for (int i = _knownHostObjects.Count - 1; i >= 0; i--)
            {
                if (System.Object.ReferenceEquals(_knownHostObjects[i], gameObject))
                {
                    _knownHostObjects.RemoveAt(i);
                }
            }
        }

        private static bool ContainsReference(IList list, GameObject gameObject)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (System.Object.ReferenceEquals(list[i], gameObject))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ContainsReference(List<GameObject> list, GameObject gameObject)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (System.Object.ReferenceEquals(list[i], gameObject))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsNewerRevision(uint candidate, uint previous)
        {
            return unchecked((int)(candidate - previous)) > 0;
        }
    }
}
