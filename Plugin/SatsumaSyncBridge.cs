using System;
using System.Reflection;
using System.Collections.Generic;
using MscCoop.Protocol;
using Steamworks;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Host-authoritative Satsuma snapshot bridge.
    /// The guest does not simulate a second copy of the car: it follows the host's
    /// rigidbody pose, wheel pivots/meshes and driveline state.
    /// </summary>
    public sealed class SatsumaSyncBridge
    {
        private const ulong SatsumaVehicleId = 0x53415453554D4101UL;
        private const float SendInterval = 0.05f;
        private const int MaximumWheels = VehicleStatePayload.MaximumWheels;

        private readonly EntityFrameSender _send;
        private readonly EntityFrameUnicastSender _sendToPeer;

        private Type _carControllerType;
        private Type _carDynamicsType;
        private Type _wheelType;
        private Type _steeringWheelType;
        private Type _playMakerFsmType;
        private bool _typesResolved;

        private Component _controller;
        private Component _dynamics;
        private Component _steeringWheel;
        private Transform _steeringWheelTransform;
        private Transform _vehicleRoot;
        private Rigidbody _body;
        private object _drivetrain;
        private Component[] _wheels = new Component[0];
        private Transform[] _wheelModels = new Transform[0];

        private bool _remoteMode;
        private bool _controllerWasEnabled;
        private bool _dynamicsWasEnabled;
        private bool _steeringWheelWasEnabled;
        private bool[] _wheelWasEnabled = new bool[0];
        private bool _bodyWasKinematic;
        private bool _bodyUsedGravity;
        private RigidbodyInterpolation _bodyInterpolation;

        private float _sendTimer;
        private uint _sendSequence;
        private uint _lastReceivedSequence;
        private bool _hasReceivedSequence;
        private VehicleStatePayload _latestState;
        private bool _hasLatestState;
        private VehicleInputPayload _latestRemoteInput;
        private bool _hasRemoteInput;
        private uint _lastInputSequence;
        private float _lastInputReceivedTime;
        private ulong _remoteDriverSteamId;
        private bool _remoteDriverOverride;
        private bool _controllerWasEnabledForRemoteDriver;
        private float _inputSendTimer;
        private uint _inputSequence;
        private bool _localDriverControlRequested;
        private readonly Dictionary<string, string> _fsmStateCache = new Dictionary<string, string>();
        private readonly Dictionary<string, byte[]> _fsmVariableCache = new Dictionary<string, byte[]>();
        private readonly Dictionary<ulong, uint> _lastFsmSequenceByPeer = new Dictionary<ulong, uint>();
        private uint _fsmSendSequence;
        private float _fsmScanTimer;
        private float _fsmVariableScanTimer;
        private const float FsmVariableScanInterval = 0.20f;
        private const int MaxFsmVariableUpdatesPerScan = 3;
        private int _fsmCount;
        private bool _applyingRemoteFsmEvent;
        private readonly Dictionary<Transform, uint> _vehiclePartIds = new Dictionary<Transform, uint>();
        private readonly Dictionary<uint, Transform> _vehiclePartsById = new Dictionary<uint, Transform>();
        private readonly Dictionary<uint, string> _vehiclePartPaths = new Dictionary<uint, string>();
        private readonly Dictionary<uint, VehiclePartStatePayload> _lastSentPartStates = new Dictionary<uint, VehiclePartStatePayload>();
        private readonly Dictionary<uint, VehiclePartStatePayload> _removedVehicleParts = new Dictionary<uint, VehiclePartStatePayload>();
        private readonly Dictionary<uint, uint> _lastReceivedPartSequences = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, VehiclePartStatePayload> _pendingPartStates = new Dictionary<uint, VehiclePartStatePayload>();
        private float _partScanTimer;
        private uint _partStateSequence;
        private Transform[] _cachedVehiclePartTransforms = new Transform[0];
        private Transform _cachedPartRoot;
        private float _nextPartHierarchyRefreshTime;
        private Component[] _cachedVehicleFsms = new Component[0];
        private Transform _cachedFsmRoot;
        private float _nextFsmHierarchyRefreshTime;
        private readonly List<Transform> _deadVehiclePartsScratch = new List<Transform>();
        private readonly Dictionary<ulong, PendingVehicleSnapshot> _pendingVehicleSnapshots =
            new Dictionary<ulong, PendingVehicleSnapshot>();

        private sealed class PendingVehicleSnapshot
        {
            public byte[] VehicleStateBytes;
            public bool VehicleStateSent;
            public readonly List<KeyValuePair<Transform, uint>> Parts =
                new List<KeyValuePair<Transform, uint>>();
            public readonly List<uint> TombstoneIds = new List<uint>();
            public int PartIndex;
            public int TombstoneIndex;
            public float NextSendAt;
        }

        private const int InitialVehiclePartBatchSize = 12;
        private const float InitialVehiclePartBatchInterval = 0.03f;

        public string Status { get; private set; }
        public string LastError { get; private set; }
        public string DriverPrompt { get; private set; }
        public bool VehicleResolved { get { return _controller != null && _vehicleRoot != null; } }
        public GameObject VehicleRootObject { get { return VehicleResolved ? _vehicleRoot.gameObject : null; } }
        public int FsmCount { get { return _fsmCount; } }

        public SatsumaSyncBridge(EntityFrameSender sender, EntityFrameUnicastSender sendToPeer)
        {
            if (sender == null) throw new ArgumentNullException("sender");
            if (sendToPeer == null) throw new ArgumentNullException("sendToPeer");
            _send = sender;
            _sendToPeer = sendToPeer;
            Status = "Waiting for Satsuma in gameplay scene.";
            LastError = String.Empty;
            DriverPrompt = String.Empty;
        }
        public void Update(float deltaTime, bool isHost, bool connected, Transform localPlayerRoot)
        {
            if (!connected)
            {
                Disconnect();
                return;
            }

            if (String.Equals(Application.loadedLevelName, "MainMenu", StringComparison.OrdinalIgnoreCase))
            {
                RestoreRemoteDriverControl();
                RestoreRemotePhysics();
                Status = "Satsuma sync waits for a gameplay scene.";
                return;
            }

            if (!ResolveVehicle())
                return;

            // Both peers publish local Satsuma PlayMaker transitions; guest events are validated and relayed by the host.
            ScanVehicleFsmEvents(deltaTime);

            if (isHost)
            {
                if (_remoteMode) RestoreRemotePhysics();
                ApplyRemoteDriverInput();
                ScanVehiclePartStates(deltaTime);

                _sendTimer += deltaTime;
                if (_sendTimer >= SendInterval)
                {
                    _sendTimer = 0f;
                    SendHostSnapshot();
                }
            }
            else
            {
                if (_hasLatestState)
                {
                    EnterRemotePhysicsMode();
                    ApplyLatestState(deltaTime);
                }
                SendGuestInput(deltaTime, localPlayerRoot);
            }
        }
        public bool ReceiveVehicleState(ulong senderSteamId, byte[] bytes, ulong hostSteamId)
        {
            if (hostSteamId == 0 || senderSteamId != hostSteamId)
                return false;

            VehicleStatePayload payload;
            try
            {
                payload = ProtocolMessages.DecodeVehicleState(bytes);
            }
            catch (Exception ex)
            {
                LastError = "Rejected Satsuma state: " + ex.Message;
                return false;
            }

            if (payload.VehicleId != SatsumaVehicleId)
                return false;

            if (_hasReceivedSequence && !IsNewerSequence(payload.Sequence, _lastReceivedSequence))
                return false;

            if (!ResolveVehicle())
                return false;

            _lastReceivedSequence = payload.Sequence;
            _hasReceivedSequence = true;
            _latestState = payload;
            _hasLatestState = true;
            return true;
        }

        public bool ReceiveVehiclePartState(ulong senderSteamId, byte[] bytes, ulong hostSteamId)
        {
            if (hostSteamId == 0 || senderSteamId != hostSteamId) return false;
            VehiclePartStatePayload state;
            try { state = ProtocolMessages.DecodeVehiclePartState(bytes); }
            catch (Exception ex) { LastError = "Rejected Satsuma part state: " + ex.Message; return false; }
            if (state.VehicleId != SatsumaVehicleId || !ResolveVehicle()) return false;

            uint previous;
            if (_lastReceivedPartSequences.TryGetValue(state.PartId, out previous) &&
                !IsNewerSequence(state.Sequence, previous)) return false;
            VehiclePartStatePayload pending;
            if (_pendingPartStates.TryGetValue(state.PartId, out pending) &&
                !IsNewerSequence(state.Sequence, pending.Sequence)) return false;

            if (!ApplyVehiclePartState(state))
            {
                _pendingPartStates[state.PartId] = state;
                return true;
            }
            FlushPendingVehiclePartStates();
            return true;
        }

        private bool ApplyVehiclePartState(VehiclePartStatePayload state)
        {
            if ((state.Flags & VehiclePartStatePayload.Destroyed) != 0)
            {
                Transform destroyed;
                if (!_vehiclePartsById.TryGetValue(state.PartId, out destroyed) || destroyed == null)
                    destroyed = ResolvePartByPath(state.PartPath);
                if (destroyed != null && destroyed != _vehicleRoot)
                    UnityEngine.Object.Destroy(destroyed.gameObject);
                if (destroyed != null) _vehiclePartIds.Remove(destroyed);
                _vehiclePartsById.Remove(state.PartId);
                _vehiclePartPaths[state.PartId] = state.PartPath;
                _lastReceivedPartSequences[state.PartId] = state.Sequence;
                _pendingPartStates.Remove(state.PartId);
                return true;
            }
            Transform part;
            if (!_vehiclePartsById.TryGetValue(state.PartId, out part) || part == null)
            {
                RegisterVehicleParts();
                if (!_vehiclePartsById.TryGetValue(state.PartId, out part) || part == null)
                    part = ResolvePartByPath(state.PartPath);
                if (part == null) return false;

                uint oldId;
                if (_vehiclePartIds.TryGetValue(part, out oldId) && oldId != state.PartId)
                {
                    _vehiclePartsById.Remove(oldId);
                    _vehiclePartPaths.Remove(oldId);
                    _lastReceivedPartSequences.Remove(oldId);
                    _vehiclePartIds.Remove(part);
                }
                _vehiclePartIds[part] = state.PartId;
                _vehiclePartsById[state.PartId] = part;
                _vehiclePartPaths[state.PartId] = state.PartPath;
            }

            bool worldPose = (state.Flags & VehiclePartStatePayload.WorldPose) != 0;
            Transform parent = null;
            if (state.ParentPartId == 0) parent = _vehicleRoot;
            else if (state.ParentPartId != UInt32.MaxValue)
            {
                if (!_vehiclePartsById.TryGetValue(state.ParentPartId, out parent) || parent == null)
                    return false;
            }

            if (part == _vehicleRoot || parent == part || (parent != null && parent.IsChildOf(part)))
                return false;
            if (part.parent != parent) part.SetParent(parent, worldPose);
            if (worldPose)
            {
                part.position = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                part.rotation = new Quaternion(state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                part.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
            }
            else
            {
                part.localPosition = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                part.localRotation = new Quaternion(state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                part.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
            }
            bool active = (state.Flags & VehiclePartStatePayload.Active) != 0;
            if (part.gameObject.activeSelf != active) part.gameObject.SetActive(active);
            _lastReceivedPartSequences[state.PartId] = state.Sequence;
            _pendingPartStates.Remove(state.PartId);
            return true;
        }

        private void FlushPendingVehiclePartStates()
        {
            bool madeProgress = true;
            int passes = 0;
            while (madeProgress && _pendingPartStates.Count > 0 && passes < 32)
            {
                madeProgress = false;
                passes++;
                List<uint> ids = new List<uint>(_pendingPartStates.Keys);
                for (int i = 0; i < ids.Count; i++)
                {
                    VehiclePartStatePayload state;
                    if (!_pendingPartStates.TryGetValue(ids[i], out state) || state == null) continue;
                    if (!ApplyVehiclePartState(state)) continue;
                    madeProgress = true;
                }
            }
        }
        public bool ReceiveVehicleInput(
            ulong senderSteamId, byte[] bytes, bool localIsHost, ulong peerSteamId)
        {
            if (!localIsHost || peerSteamId == 0 || senderSteamId != peerSteamId)
                return false;

            VehicleInputPayload payload;
            try { payload = ProtocolMessages.DecodeVehicleInput(bytes); }
            catch (Exception ex)
            {
                LastError = "Rejected Satsuma driver input: " + ex.Message;
                return false;
            }
            if (payload.VehicleId != SatsumaVehicleId) return false;

            bool wantsDriver = (payload.Flags & (byte)VehicleInputFlags.DriverActive) != 0;
            float now = Time.realtimeSinceStartup;
            if (wantsDriver)
            {
                if (_remoteDriverSteamId != 0 && _remoteDriverSteamId != senderSteamId &&
                    now - _lastInputReceivedTime <= 1.0f)
                    return false;
                if (_remoteDriverSteamId != senderSteamId)
                {
                    _hasRemoteInput = false;
                    _latestRemoteInput = null;
                    _lastInputSequence = 0;
                }
                _remoteDriverSteamId = senderSteamId;
            }
            else
            {
                if (_remoteDriverSteamId == senderSteamId)
                {
                    _remoteDriverSteamId = 0;
                    _hasRemoteInput = false;
                    _latestRemoteInput = null;
                    _lastInputSequence = 0;
                    _lastInputReceivedTime = now;
                    RestoreRemoteDriverControl();
                    return true;
                }
                return _remoteDriverSteamId == 0;
            }

            if (_hasRemoteInput && !IsNewerSequence(payload.Sequence, _lastInputSequence))
                return false;
            _lastInputSequence = payload.Sequence;
            _latestRemoteInput = payload;
            _hasRemoteInput = true;
            _lastInputReceivedTime = now;
            return true;
        }
        public byte[] ReissueVehicleFsmEventForRelay(byte[] bytes)
        {
            VehicleFsmEventPayload payload = ProtocolMessages.DecodeVehicleFsmEvent(bytes);
            _fsmSendSequence = unchecked(_fsmSendSequence + 1);
            if (_fsmSendSequence == 0) _fsmSendSequence = 1;
            payload.Sequence = _fsmSendSequence;
            return ProtocolMessages.EncodeVehicleFsmEvent(payload);
        }
        public bool ReceiveVehicleFsmEvent(ulong senderSteamId, byte[] bytes, ulong peerSteamId)
        {
            if (peerSteamId == 0 || senderSteamId != peerSteamId)
                return false;

            VehicleFsmEventPayload payload;
            try
            {
                payload = ProtocolMessages.DecodeVehicleFsmEvent(bytes);
            }
            catch (Exception ex)
            {
                LastError = "Rejected Satsuma PlayMaker event: " + ex.Message;
                return false;
            }

            if (payload.VehicleId != SatsumaVehicleId)
                return false;

            uint previous;
            if (_lastFsmSequenceByPeer.TryGetValue(senderSteamId, out previous) &&
                !IsNewerSequence(payload.Sequence, previous))
                return false;

            if (!ResolveVehicle() || _playMakerFsmType == null)
                return false;

            Transform target = ResolveFsmTransform(payload.FsmPath);
            if (target == null)
            {
                LastError = "Satsuma FSM path not found: " + payload.FsmPath;
                return false;
            }

            Component[] sameObjectFsms = target.GetComponents(_playMakerFsmType);
            if (payload.FsmIndex >= sameObjectFsms.Length)
            {
                LastError = "Satsuma FSM component index is not present: " + payload.FsmPath;
                return false;
            }

            Component fsm = sameObjectFsms[payload.FsmIndex];
            if (fsm == null) return false;

            string key = MakeFsmKey(payload.FsmPath, payload.FsmIndex);
            _applyingRemoteFsmEvent = true;
            try
            {
                PlayMakerVariableCodec.Apply(fsm, payload.EventData);
                if (!String.IsNullOrEmpty(payload.EventName) &&
                    !SendFsmEvent(fsm, payload.EventName))
                {
                    LastError = "PlayMaker did not accept event " + payload.EventName;
                    return false;
                }
            }
            finally
            {
                _applyingRemoteFsmEvent = false;
            }

            _lastFsmSequenceByPeer[senderSteamId] = payload.Sequence;
            RefreshVehicleFsmBaselines();
            LastError = String.Empty;
            return true;
        }
        public void DisconnectPeer(ulong steamId)
        {
            if (steamId == 0) return;
            _pendingVehicleSnapshots.Remove(steamId);
            _lastFsmSequenceByPeer.Remove(steamId);
            if (_remoteDriverSteamId == steamId)
            {
                _remoteDriverSteamId = 0;
                _hasRemoteInput = false;
                _latestRemoteInput = null;
                RestoreRemoteDriverControl();
            }
        }

        public bool SendFullSnapshotToPeer(ulong peerId, EntityFrameUnicastSender sendToPeer)
        {
            if (peerId == 0 || sendToPeer == null || !ResolveVehicle())
                return false;
            PendingVehicleSnapshot pending;
            if (!_pendingVehicleSnapshots.TryGetValue(peerId, out pending) || pending == null)
            {
                try
                {
                    pending = new PendingVehicleSnapshot();
                    pending.VehicleStateBytes = ProtocolMessages.EncodeVehicleState(BuildHostState());
                    RegisterVehicleParts(true);
                    foreach (KeyValuePair<Transform, uint> pair in _vehiclePartIds)
                        pending.Parts.Add(pair);
                    foreach (KeyValuePair<uint, VehiclePartStatePayload> removed in _removedVehicleParts)
                        pending.TombstoneIds.Add(removed.Key);
                    _pendingVehicleSnapshots[peerId] = pending;
                }
                catch (Exception ex)
                {
                    LastError = "Could not prepare initial Satsuma snapshot for " + peerId + ": " + ex.Message;
                    return false;
                }
            }
            float now = Time.realtimeSinceStartup;
            if (now < pending.NextSendAt) return false;
            if (!pending.VehicleStateSent)
            {
                if (!sendToPeer(peerId, MessageType.VehicleState, pending.VehicleStateBytes,
                    EP2PSend.k_EP2PSendReliable))
                {
                    pending.NextSendAt = now + InitialVehiclePartBatchInterval;
                    return false;
                }
                pending.VehicleStateSent = true;
            }
            int budget = InitialVehiclePartBatchSize;
            while (budget > 0 && pending.PartIndex < pending.Parts.Count)
            {
                KeyValuePair<Transform, uint> entry = pending.Parts[pending.PartIndex];
                if (entry.Key == null) { pending.PartIndex++; continue; }
                string knownPath;
                if (!_vehiclePartPaths.TryGetValue(entry.Value, out knownPath))
                {
                    pending.PartIndex++;
                    continue;
                }
                VehiclePartStatePayload part = BuildPartState(entry.Key, entry.Value);
                if (part == null) { pending.PartIndex++; continue; }
                _partStateSequence = unchecked(_partStateSequence + 1);
                if (_partStateSequence == 0) _partStateSequence = 1;
                part.Sequence = _partStateSequence;
                byte[] bytes = ProtocolMessages.EncodeVehiclePartState(part);
                if (!sendToPeer(peerId, MessageType.VehiclePartState, bytes,
                    EP2PSend.k_EP2PSendReliable))
                {
                    pending.NextSendAt = now + InitialVehiclePartBatchInterval;
                    return false;
                }
                pending.PartIndex++;
                budget--;
            }
            while (budget > 0 && pending.TombstoneIndex < pending.TombstoneIds.Count)
            {
                uint id = pending.TombstoneIds[pending.TombstoneIndex];
                VehiclePartStatePayload original;
                if (!_removedVehicleParts.TryGetValue(id, out original) || original == null)
                {
                    pending.TombstoneIndex++;
                    continue;
                }
                VehiclePartStatePayload tombstone = new VehiclePartStatePayload();
                tombstone.VehicleId = original.VehicleId;
                tombstone.PartId = original.PartId;
                tombstone.ParentPartId = original.ParentPartId;
                tombstone.PartPath = original.PartPath;
                tombstone.Flags = original.Flags;
                _partStateSequence = unchecked(_partStateSequence + 1);
                if (_partStateSequence == 0) _partStateSequence = 1;
                tombstone.Sequence = _partStateSequence;
                byte[] bytes = ProtocolMessages.EncodeVehiclePartState(tombstone);
                if (!sendToPeer(peerId, MessageType.VehiclePartState, bytes,
                    EP2PSend.k_EP2PSendReliable))
                {
                    pending.NextSendAt = now + InitialVehiclePartBatchInterval;
                    return false;
                }
                pending.TombstoneIndex++;
                budget--;
            }
            if (pending.PartIndex < pending.Parts.Count ||
                pending.TombstoneIndex < pending.TombstoneIds.Count)
            {
                pending.NextSendAt = now + InitialVehiclePartBatchInterval;
                return false;
            }
            _pendingVehicleSnapshots.Remove(peerId);
            LastError = String.Empty;
            return true;
        }
        public void Disconnect()
        {
            RestoreRemoteDriverControl();
            RestoreRemotePhysics();
            _hasLatestState = false;
            _hasReceivedSequence = false;
            _lastReceivedSequence = 0;
            _sendSequence = 0;
            _sendTimer = 0f;
            _inputSendTimer = 0f;
            _localDriverControlRequested = false;
            DriverPrompt = String.Empty;
            _hasRemoteInput = false;
            _remoteDriverSteamId = 0;
            _lastInputSequence = 0;
            _latestRemoteInput = null;
            _fsmStateCache.Clear();
            _fsmVariableCache.Clear();
            _lastFsmSequenceByPeer.Clear();
            _pendingVehicleSnapshots.Clear();
            _cachedVehiclePartTransforms = new Transform[0];
            _cachedPartRoot = null;
            _cachedFsmRoot = null;
            _cachedVehicleFsms = new Component[0];
            _nextPartHierarchyRefreshTime = 0f;
            _nextFsmHierarchyRefreshTime = 0f;
            _deadVehiclePartsScratch.Clear();
            _fsmSendSequence = 0;
            _fsmScanTimer = 0f;
            _fsmVariableScanTimer = 0f;
            _fsmCount = 0;
            _lastSentPartStates.Clear();
            _removedVehicleParts.Clear();
            _lastReceivedPartSequences.Clear();
            _pendingPartStates.Clear();
            _partScanTimer = 0f;
            _partStateSequence = 0;
            Status = "Satsuma sync disconnected.";
        }

        private bool ResolveVehicle()
        {
            if (_controller != null && _vehicleRoot != null && _body != null)
                return true;

            ResolveTypes();
            if (_carControllerType == null)
            {
                Status = "CarController type is not loaded.";
                return false;
            }

            UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(_carControllerType);
            Component selected = null;
            int selectedScore = -1;
            int usableCount = 0;

            for (int i = 0; i < found.Length; i++)
            {
                Component candidate = found[i] as Component;
                if (candidate == null) continue;
                usableCount++;
                string path = GetHierarchyPath(candidate.transform);
                int score = path.IndexOf("satsuma", StringComparison.OrdinalIgnoreCase) >= 0 ? 100 : 0;
                if (candidate.gameObject.name.IndexOf("satsuma", StringComparison.OrdinalIgnoreCase) >= 0)
                    score += 50;
                if (GetFieldValue(candidate, "allWheels") is Array)
                    score += 5;

                if (score > selectedScore)
                {
                    selectedScore = score;
                    selected = candidate;
                }
            }

            if (selected == null || (selectedScore < 100 && usableCount > 1))
            {
                Status = "Waiting for a uniquely identifiable Satsuma CarController.";
                return false;
            }

            if (_controller != selected)
            {
                _fsmStateCache.Clear();
                _fsmVariableCache.Clear();
                _lastFsmSequenceByPeer.Clear();
                _vehiclePartIds.Clear();
                _vehiclePartsById.Clear();
                _vehiclePartPaths.Clear();
                _lastSentPartStates.Clear();
                _lastReceivedPartSequences.Clear();
            _pendingPartStates.Clear();
            }
            _controller = selected;
            _vehicleRoot = GetFieldValue(_controller, "myTransform") as Transform;
            if (_vehicleRoot == null)
                _vehicleRoot = _controller.transform;

            RegisterVehicleParts();
            _dynamics = GetFieldValue(_controller, "cardynamics") as Component;
            if (_dynamics == null && _carDynamicsType != null)
                _dynamics = FindComponentInHierarchy(_vehicleRoot, _carDynamicsType);

            _body = GetFieldValue(_controller, "body") as Rigidbody;
            if (_body == null)
                _body = GetFieldValue(_dynamics, "body") as Rigidbody;
            if (_body == null)
                _body = _vehicleRoot.GetComponent<Rigidbody>();
            if (_body == null)
                _body = _vehicleRoot.GetComponentInParent<Rigidbody>();
            if (_body == null)
                _body = _vehicleRoot.GetComponentInChildren<Rigidbody>();

            _drivetrain = GetFieldValue(_controller, "drivetrain");
            if (_drivetrain == null)
                _drivetrain = GetFieldValue(_dynamics, "drivetrain");

            _steeringWheel = GetFieldValue(_dynamics, "steeringWheel") as Component;
            if (_steeringWheel == null && _steeringWheelType != null)
                _steeringWheel = FindComponentInHierarchy(_vehicleRoot, _steeringWheelType);
            _steeringWheelTransform = GetFieldValue(_steeringWheel, "myTransform") as Transform;
            if (_steeringWheelTransform == null && _steeringWheel != null)
                _steeringWheelTransform = _steeringWheel.transform;

            ResolveWheels();

            if (_body == null)
            {
                Status = "Satsuma detected, but no rigidbody was found.";
                _controller = null;
                _vehicleRoot = null;
                return false;
            }

            Status = "Satsuma detected: " + _vehicleRoot.name +
                " / wheels " + _wheels.Length + " / drivetrain " +
                (_drivetrain != null ? "yes" : "no");
            Debug.Log("[MSC Coop] " + Status);
            return true;
        }

        private void ResolveTypes()
        {
            if (_typesResolved) return;
            _typesResolved = true;
            _carControllerType = FindLoadedType("CarController");
            _carDynamicsType = FindLoadedType("CarDynamics");
            _wheelType = FindLoadedType("Wheel");
            _steeringWheelType = FindLoadedType("SteeringWheel");
            _playMakerFsmType = FindLoadedType("HutongGames.PlayMaker.PlayMakerFSM");
            if (_playMakerFsmType == null) _playMakerFsmType = FindLoadedType("PlayMakerFSM");
        }

        private void ResolveWheels()
        {
            Array array = GetFieldValue(_controller, "allWheels") as Array;
            if (array != null && array.Length > 0)
            {
                int count = Math.Min(array.Length, MaximumWheels);
                _wheels = new Component[count];
                for (int i = 0; i < count; i++)
                    _wheels[i] = array.GetValue(i) as Component;
            }
            else if (_wheelType != null)
            {
                Component[] found = _vehicleRoot.GetComponentsInChildren(_wheelType);
                int count = Math.Min(found.Length, MaximumWheels);
                _wheels = new Component[count];
                Array.Copy(found, _wheels, count);
            }
            else
            {
                _wheels = new Component[0];
            }

            _wheelModels = new Transform[_wheels.Length];
            for (int i = 0; i < _wheels.Length; i++)
                _wheelModels[i] = GetWheelModelTransform(_wheels[i]);
        }

        private Transform ResolvePartByPath(string path)
        {
            if (_vehicleRoot == null || String.IsNullOrEmpty(path)) return null;
            string[] segments = path.Split('/');
            Transform current = _vehicleRoot;
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i];
                int open = segment.LastIndexOf('[');
                int close = segment.LastIndexOf(']');
                string name = segment;
                int wantedIndex = -1;
                if (open > 0 && close == segment.Length - 1 &&
                    Int32.TryParse(segment.Substring(open + 1, close - open - 1), out wantedIndex))
                    name = segment.Substring(0, open);

                Transform next = null;
                if (wantedIndex >= 0 && wantedIndex < current.childCount &&
                    current.GetChild(wantedIndex).name == name)
                    next = current.GetChild(wantedIndex);
                else
                {
                    int matches = 0;
                    for (int child = 0; child < current.childCount; child++)
                    {
                        Transform candidate = current.GetChild(child);
                        if (candidate.name != name) continue;
                        next = candidate;
                        matches++;
                    }
                    if (matches != 1)
                        return ResolvePartByUniqueName(segments[segments.Length - 1]);
                }
                current = next;
            }
            return current == _vehicleRoot ? null : current;
        }

        private Transform ResolvePartByUniqueName(string segment)
        {
            if (_vehicleRoot == null || String.IsNullOrEmpty(segment)) return null;
            int open = segment.LastIndexOf('[');
            int close = segment.LastIndexOf(']');
            string wantedName = segment;
            if (open > 0 && close == segment.Length - 1)
                wantedName = segment.Substring(0, open);
            RegisterVehicleParts();
            Transform match = null;
            for (int i = 0; i < _cachedVehiclePartTransforms.Length; i++)
            {
                Transform candidate = _cachedVehiclePartTransforms[i];
                if (candidate == null || candidate == _vehicleRoot ||
                    !String.Equals(candidate.name, wantedName, StringComparison.Ordinal))
                    continue;
                if (match != null && match != candidate) return null;
                match = candidate;
            }
            return match;
        }

        private void RegisterVehicleParts()
        {
            RegisterVehicleParts(false);
        }

        private void RegisterVehicleParts(bool forceRefresh)
        {
            if (_vehicleRoot == null) return;
            float now = Time.realtimeSinceStartup;
            if (forceRefresh || _cachedPartRoot != _vehicleRoot ||
                _cachedVehiclePartTransforms == null || now >= _nextPartHierarchyRefreshTime)
            {
                _cachedPartRoot = _vehicleRoot;
                _cachedVehiclePartTransforms = _vehicleRoot.GetComponentsInChildren<Transform>(true);
                if (_cachedVehiclePartTransforms == null)
                    _cachedVehiclePartTransforms = new Transform[0];
                _nextPartHierarchyRefreshTime = now + 1.0f;
            }
            Transform[] all = _cachedVehiclePartTransforms;
            for (int i = 0; i < all.Length; i++)
            {
                Transform part = all[i];
                if (part == null || part == _vehicleRoot || _vehiclePartIds.ContainsKey(part)) continue;
                string path = GetStablePartPath(_vehicleRoot, part);
                if (String.IsNullOrEmpty(path)) continue;
                uint id = HashPartPath(path);
                if (id == 0 || id == UInt32.MaxValue) continue;
                Transform collision;
                if (_vehiclePartsById.TryGetValue(id, out collision) && collision != part) continue;
                _vehiclePartIds[part] = id;
                _vehiclePartsById[id] = part;
                _vehiclePartPaths[id] = path;
                _removedVehicleParts.Remove(id);
            }
        }
        private void ScanVehiclePartStates(float deltaTime)
        {
            _partScanTimer += deltaTime;
            if (_partScanTimer < 0.20f) return;
            _partScanTimer = 0f;
            RegisterVehicleParts();
            List<Transform> dead = _deadVehiclePartsScratch;
            dead.Clear();
            foreach (KeyValuePair<Transform, uint> pair in _vehiclePartIds)
            {
                Transform part = pair.Key;
                if (part == null)
                {
                    dead.Add(part);
                    string path;
                    if (_vehiclePartPaths.TryGetValue(pair.Value, out path) && !String.IsNullOrEmpty(path) &&
                        !_removedVehicleParts.ContainsKey(pair.Value))
                    {
                        VehiclePartStatePayload tombstone = new VehiclePartStatePayload();
                        tombstone.VehicleId = SatsumaVehicleId;
                        tombstone.PartId = pair.Value;
                        tombstone.ParentPartId = UInt32.MaxValue;
                        tombstone.PartPath = path;
                        tombstone.Flags = VehiclePartStatePayload.Destroyed;
                        tombstone.Sequence = 1;
                        _partStateSequence = unchecked(_partStateSequence + 1);
                        if (_partStateSequence == 0) _partStateSequence = 1;
                        tombstone.Sequence = _partStateSequence;
                        byte[] tombstoneBytes = ProtocolMessages.EncodeVehiclePartState(tombstone);
                        _removedVehicleParts[pair.Value] = tombstone;
                        _lastSentPartStates.Remove(pair.Value);
                        _vehiclePartsById.Remove(pair.Value);
                        if (_send == null || !_send(MessageType.VehiclePartState,
                            tombstoneBytes, EP2PSend.k_EP2PSendReliable))
                            LastError = "Destroyed Satsuma part retained for next peer snapshot: " + pair.Value;
                    }
                    continue;
                }
                VehiclePartStatePayload state = BuildPartState(part, pair.Value);
                if (state == null) continue;
                VehiclePartStatePayload previous;
                bool hasPrevious = _lastSentPartStates.TryGetValue(state.PartId, out previous);
                if (hasPrevious && !PartStateChanged(previous, state)) continue;
                _partStateSequence = unchecked(_partStateSequence + 1);
                if (_partStateSequence == 0) _partStateSequence = 1;
                state.Sequence = _partStateSequence;
                try
                {
                    // Changed part transforms represent persistent interactions such as
                    // tightened fasteners and installed battery components; do not drop them.
                    if (_send != null && _send(MessageType.VehiclePartState,
                        ProtocolMessages.EncodeVehiclePartState(state), EP2PSend.k_EP2PSendReliable))
                        _lastSentPartStates[state.PartId] = state;
                }
                catch (Exception ex) { LastError = "Could not send Satsuma part " + state.PartId + ": " + ex.Message; }
            }
            for (int i = 0; i < dead.Count; i++) _vehiclePartIds.Remove(dead[i]);
        }

        private VehiclePartStatePayload BuildPartState(Transform part, uint id)
        {
            if (part == null || _vehicleRoot == null) return null;
            VehiclePartStatePayload state = new VehiclePartStatePayload();
            state.VehicleId = SatsumaVehicleId;
            state.PartId = id;
            state.PartPath = _vehiclePartPaths[id];
            state.ParentPartId = UInt32.MaxValue;
            bool worldPose = false;
            Transform parent = part.parent;
            if (parent == _vehicleRoot) state.ParentPartId = 0;
            else if (parent != null)
            {
                uint parentId;
                if (_vehiclePartIds.TryGetValue(parent, out parentId)) state.ParentPartId = parentId;
                else worldPose = true;
            }
            else worldPose = true;

            Vector3 position, scale;
            Quaternion rotation;
            if (worldPose)
            {
                state.Flags |= VehiclePartStatePayload.WorldPose;
                position = part.position; rotation = part.rotation; scale = part.lossyScale;
            }
            else
            {
                position = part.localPosition; rotation = part.localRotation; scale = part.localScale;
            }
            state.PositionX = position.x; state.PositionY = position.y; state.PositionZ = position.z;
            state.RotationX = rotation.x; state.RotationY = rotation.y;
            state.RotationZ = rotation.z; state.RotationW = rotation.w;
            state.ScaleX = Mathf.Max(0.001f, Mathf.Abs(scale.x));
            state.ScaleY = Mathf.Max(0.001f, Mathf.Abs(scale.y));
            state.ScaleZ = Mathf.Max(0.001f, Mathf.Abs(scale.z));
            if (part.gameObject.activeSelf) state.Flags |= VehiclePartStatePayload.Active;
            return state;
        }

        private static bool PartStateChanged(VehiclePartStatePayload a, VehiclePartStatePayload b)
        {
            if (a.ParentPartId != b.ParentPartId || a.Flags != b.Flags) return true;
            Vector3 pa = new Vector3(a.PositionX, a.PositionY, a.PositionZ);
            Vector3 pb = new Vector3(b.PositionX, b.PositionY, b.PositionZ);
            Vector3 sa = new Vector3(a.ScaleX, a.ScaleY, a.ScaleZ);
            Vector3 sb = new Vector3(b.ScaleX, b.ScaleY, b.ScaleZ);
            Quaternion qa = new Quaternion(a.RotationX, a.RotationY, a.RotationZ, a.RotationW);
            Quaternion qb = new Quaternion(b.RotationX, b.RotationY, b.RotationZ, b.RotationW);
            return (pa - pb).sqrMagnitude > 0.000004f ||
                (sa - sb).sqrMagnitude > 0.000004f || Quaternion.Angle(qa, qb) > 0.25f;
        }

        private static string GetStablePartPath(Transform root, Transform part)
        {
            if (root == null || part == null || root == part) return String.Empty;
            List<string> segments = new List<string>();
            Transform current = part;
            int depth = 0;
            while (current != null && current != root && depth < 64)
            {
                segments.Add(current.name + "[" + current.GetSiblingIndex().ToString() + "]");
                current = current.parent;
                depth++;
            }
            if (current != root) return String.Empty;
            segments.Reverse();
            return String.Join("/", segments.ToArray());
        }

        private static uint HashPartPath(string path)
        {
            uint hash = 2166136261;
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(path ?? String.Empty);
            for (int i = 0; i < bytes.Length; i++) { hash ^= bytes[i]; hash *= 16777619; }
            return hash;
        }
        private void SendHostSnapshot()
        {
            if (_send == null || _body == null || _controller == null)
                return;

            try
            {
                VehicleStatePayload state = BuildHostState();
                if (state == null) return;
                byte[] bytes = ProtocolMessages.EncodeVehicleState(state);
                if (!_send(MessageType.VehicleState, bytes, EP2PSend.k_EP2PSendUnreliableNoDelay))
                    LastError = "Steam did not accept the latest Satsuma snapshot.";
            }
            catch (Exception ex)
            {
                LastError = "Could not build Satsuma snapshot: " + ex.Message;
            }
        }

        private VehicleStatePayload BuildHostState()
        {
            VehicleStatePayload state = new VehicleStatePayload();
            state.VehicleId = SatsumaVehicleId;
            _sendSequence = unchecked(_sendSequence + 1);
            if (_sendSequence == 0) _sendSequence = 1;
            state.Sequence = _sendSequence;

            Vector3 position = _body != null ? _body.position : _vehicleRoot.position;
            Quaternion rotation = _body != null ? _body.rotation : _vehicleRoot.rotation;
            Vector3 velocity = _body != null ? _body.velocity : Vector3.zero;
            Vector3 angularVelocity = _body != null ? _body.angularVelocity : Vector3.zero;

            state.PositionX = position.x;
            state.PositionY = position.y;
            state.PositionZ = position.z;
            state.RotationX = rotation.x;
            state.RotationY = rotation.y;
            state.RotationZ = rotation.z;
            state.RotationW = rotation.w;
            state.VelocityX = velocity.x;
            state.VelocityY = velocity.y;
            state.VelocityZ = velocity.z;
            state.AngularVelocityX = angularVelocity.x;
            state.AngularVelocityY = angularVelocity.y;
            state.AngularVelocityZ = angularVelocity.z;

            state.Gear = (sbyte)Mathf.Clamp(GetInteger(_drivetrain, "gear", 0), -1, 6);
            state.Rpm = Mathf.Clamp(GetFloat(_drivetrain, "rpm", 0f), 0f, 20000f);
            state.Throttle = Mathf.Clamp(GetFloat(_controller, "throttleInput", 0f), -1.5f, 1.5f);
            state.Brake = Mathf.Clamp(GetFloat(_controller, "brakeInput", 0f), 0f, 1.5f);
            state.Steering = Mathf.Clamp(GetFloat(_controller, "steerInput", 0f), -360f, 360f);
            state.Clutch = Mathf.Clamp(GetFloat(_controller, "clutchInput", GetFloat(_drivetrain, "clutchPosition", 0f)), 0f, 1.5f);
            state.Handbrake = Mathf.Clamp(GetFloat(_controller, "handbrakeInput", 0f), 0f, 1.5f);

            bool engineRunning = GetBoolean(_drivetrain, "startEngine") ||
                GetBoolean(_drivetrain, "engineRunning") ||
                GetBoolean(_drivetrain, "engineStarted");
            if (engineRunning) state.Flags |= (byte)VehicleStateFlags.EngineRunning;
            if (state.Handbrake > 0.5f) state.Flags |= (byte)VehicleStateFlags.HandbrakeActive;
            if (state.Brake > 0.05f) state.Flags |= (byte)VehicleStateFlags.BrakeLightsOn;

            state.SteeringWheelRotationW = 1f;
            if (_steeringWheelTransform != null)
            {
                state.Flags |= (byte)VehicleStateFlags.HasSteeringWheel;
                Vector3 localPosition = _steeringWheelTransform.localPosition;
                Quaternion localRotation = _steeringWheelTransform.localRotation;
                state.SteeringWheelPositionX = localPosition.x;
                state.SteeringWheelPositionY = localPosition.y;
                state.SteeringWheelPositionZ = localPosition.z;
                state.SteeringWheelRotationX = localRotation.x;
                state.SteeringWheelRotationY = localRotation.y;
                state.SteeringWheelRotationZ = localRotation.z;
                state.SteeringWheelRotationW = localRotation.w;
            }

            int wheelCount = Math.Min(_wheels.Length, MaximumWheels);
            state.Wheels = new VehicleWheelPayload[wheelCount];
            for (int i = 0; i < wheelCount; i++)
            {
                Component wheelComponent = _wheels[i];
                if (wheelComponent == null)
                {
                    state.Wheels[i] = CreateDefaultWheelState();
                    continue;
                }

                Transform pivot = wheelComponent.transform;
                Transform model = _wheelModels[i] != null ? _wheelModels[i] : pivot;
                VehicleWheelPayload wheel = new VehicleWheelPayload();

                wheel.PivotLocalPositionX = pivot.localPosition.x;
                wheel.PivotLocalPositionY = pivot.localPosition.y;
                wheel.PivotLocalPositionZ = pivot.localPosition.z;
                wheel.PivotLocalRotationX = pivot.localRotation.x;
                wheel.PivotLocalRotationY = pivot.localRotation.y;
                wheel.PivotLocalRotationZ = pivot.localRotation.z;
                wheel.PivotLocalRotationW = pivot.localRotation.w;

                wheel.ModelLocalPositionX = model.localPosition.x;
                wheel.ModelLocalPositionY = model.localPosition.y;
                wheel.ModelLocalPositionZ = model.localPosition.z;
                wheel.ModelLocalRotationX = model.localRotation.x;
                wheel.ModelLocalRotationY = model.localRotation.y;
                wheel.ModelLocalRotationZ = model.localRotation.z;
                wheel.ModelLocalRotationW = model.localRotation.w;

                wheel.AngularVelocity = Mathf.Clamp(GetFloat(wheelComponent, "angularVelocity", 0f), -2000f, 2000f);
                wheel.Steering = Mathf.Clamp(GetFloat(wheelComponent, "steering", 0f), -360f, 360f);
                wheel.SuspensionCompression = Mathf.Clamp(GetFloat(wheelComponent, "compression", 0f), -10f, 10f);
                state.Wheels[i] = wheel;
            }

            return state;
        }

        private static VehicleWheelPayload CreateDefaultWheelState()
        {
            VehicleWheelPayload wheel = new VehicleWheelPayload();
            wheel.PivotLocalRotationW = 1f;
            wheel.ModelLocalRotationW = 1f;
            return wheel;
        }

        private void ScanVehicleFsmEvents(float deltaTime)
        {
            if (_applyingRemoteFsmEvent || _vehicleRoot == null || _playMakerFsmType == null)
                return;

            _fsmScanTimer += deltaTime;
            if (_fsmScanTimer < 0.10f) return;
            _fsmScanTimer = 0f;

            _fsmVariableScanTimer += deltaTime;
            bool scanVariables = _fsmVariableScanTimer >= FsmVariableScanInterval;
            if (scanVariables) _fsmVariableScanTimer = 0f;

            Component[] fsms = GetCachedVehicleFsms(false);
            _fsmCount = fsms == null ? 0 : fsms.Length;
            if (fsms == null) return;

            int variableUpdatesSent = 0;
            for (int i = 0; i < fsms.Length; i++)
            {
                Component fsm = fsms[i];
                if (fsm == null) continue;

                string path = GetRelativeFsmPath(_vehicleRoot, fsm.transform);
                int localIndex = GetLocalFsmIndex(fsm);
                if (localIndex < 0 || localIndex > UInt16.MaxValue) continue;

                string key = MakeFsmKey(path, (ushort)localIndex);
                string currentState = GetActiveFsmState(fsm);
                string previousState;
                if (!_fsmStateCache.TryGetValue(key, out previousState))
                {
                    _fsmStateCache[key] = currentState;
                    _fsmVariableCache[key] = PlayMakerVariableCodec.Capture(fsm);
                    continue;
                }

                if (!String.Equals(previousState, currentState, StringComparison.Ordinal))
                {
                    string eventName = GetLastFsmEventName(fsm);
                    if (!String.IsNullOrEmpty(eventName))
                    {
                        byte[] eventData = PlayMakerVariableCodec.Capture(fsm);
                        if (SendVehicleFsmPayload(path, (ushort)localIndex,
                            eventName, currentState, eventData))
                            RefreshVehicleFsmBaselines();
                        // If the send fails, leave this transition to retry next scan.
                        return;
                    }
                    _fsmStateCache[key] = currentState;
                }
                else
                {
                    _fsmStateCache[key] = currentState;
                }

                if (!scanVariables || variableUpdatesSent >= MaxFsmVariableUpdatesPerScan)
                    continue;

                byte[] currentVariables = PlayMakerVariableCodec.Capture(fsm);
                byte[] previousVariables;
                if (!_fsmVariableCache.TryGetValue(key, out previousVariables))
                {
                    _fsmVariableCache[key] = currentVariables;
                    continue;
                }
                if (ByteArraysEqual(previousVariables, currentVariables))
                    continue;

                // Variable-only updates keep bolts, battery and engine controls in sync
                // even when the PlayMaker FSM remains in the same active state.
                if (SendVehicleFsmPayload(path, (ushort)localIndex,
                    String.Empty, currentState, currentVariables))
                {
                    _fsmVariableCache[key] = currentVariables;
                    variableUpdatesSent++;
                }
            }
        }
        private Component[] GetCachedVehicleFsms(bool forceRefresh)
        {
            if (_vehicleRoot == null || _playMakerFsmType == null)
                return new Component[0];
            float now = Time.realtimeSinceStartup;
            if (forceRefresh || _cachedFsmRoot != _vehicleRoot ||
                _cachedVehicleFsms == null || now >= _nextFsmHierarchyRefreshTime)
            {
                _cachedFsmRoot = _vehicleRoot;
                _cachedVehicleFsms = _vehicleRoot.GetComponentsInChildren(_playMakerFsmType, true);
                if (_cachedVehicleFsms == null) _cachedVehicleFsms = new Component[0];
                _nextFsmHierarchyRefreshTime = now + 1.0f;
            }
            return _cachedVehicleFsms;
        }

        private void RefreshVehicleFsmBaselines()
        {
            if (_vehicleRoot == null || _playMakerFsmType == null) return;
            _fsmStateCache.Clear();
            _fsmVariableCache.Clear();
            Component[] fsms = GetCachedVehicleFsms(false);
            _fsmCount = fsms == null ? 0 : fsms.Length;
            if (fsms == null) return;
            for (int i = 0; i < fsms.Length; i++)
            {
                Component fsm = fsms[i];
                if (fsm == null) continue;
                string path = GetRelativeFsmPath(_vehicleRoot, fsm.transform);
                int index = GetLocalFsmIndex(fsm);
                if (index < 0 || index > UInt16.MaxValue) continue;
                string key = MakeFsmKey(path, (ushort)index);
                _fsmStateCache[key] = GetActiveFsmState(fsm);
                _fsmVariableCache[key] = PlayMakerVariableCodec.Capture(fsm);
            }
        }
        private void SendVehicleFsmEvent(string path, ushort componentIndex,
            string eventName, string stateName, Component fsm)
        {
            if (String.IsNullOrEmpty(eventName)) return;
            SendVehicleFsmPayload(path, componentIndex, eventName, stateName,
                PlayMakerVariableCodec.Capture(fsm));
        }

        private bool SendVehicleFsmPayload(string path, ushort componentIndex,
            string eventName, string stateName, byte[] eventData)
        {
            if (_send == null) return false;
            try
            {
                VehicleFsmEventPayload payload = new VehicleFsmEventPayload();
                payload.VehicleId = SatsumaVehicleId;
                _fsmSendSequence = unchecked(_fsmSendSequence + 1);
                if (_fsmSendSequence == 0) _fsmSendSequence = 1;
                payload.Sequence = _fsmSendSequence;
                payload.FsmIndex = componentIndex;
                payload.FsmPath = String.IsNullOrEmpty(path) ? "." : path;
                payload.EventName = eventName ?? String.Empty;
                payload.StateName = stateName ?? String.Empty;
                payload.EventData = eventData ?? new byte[0];
                return _send(MessageType.VehicleFsmEvent,
                    ProtocolMessages.EncodeVehicleFsmEvent(payload),
                    EP2PSend.k_EP2PSendReliable);
            }
            catch (Exception ex)
            {
                LastError = "Could not send Satsuma PlayMaker snapshot: " + ex.Message;
                return false;
            }
        }

        private static bool ByteArraysEqual(byte[] left, byte[] right)
        {
            if (System.Object.ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }
        private Transform ResolveFsmTransform(string path)
        {
            if (_vehicleRoot == null) return null;
            if (String.IsNullOrEmpty(path) || path == ".")
                return _vehicleRoot;

            string[] segments = path.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (String.IsNullOrEmpty(segments[i]) || segments[i] == "." || segments[i] == "..")
                    return null;
            }

            Transform resolved = _vehicleRoot.Find(path);
            if (resolved == null || (resolved != _vehicleRoot && !resolved.IsChildOf(_vehicleRoot)))
                return null;
            return resolved;
        }

        private static string GetRelativeFsmPath(Transform root, Transform target)
        {
            if (root == null || target == null || root == target)
                return ".";
            List<string> names = new List<string>();
            Transform current = target;
            int depth = 0;
            while (current != null && current != root && depth < 32)
            {
                names.Add(current.name);
                current = current.parent;
                depth++;
            }
            if (current != root) return ".";
            names.Reverse();
            return String.Join("/", names.ToArray());
        }

        private static int GetLocalFsmIndex(Component fsm)
        {
            if (fsm == null) return -1;
            Component[] components = fsm.gameObject.GetComponents(fsm.GetType());
            for (int i = 0; i < components.Length; i++)
                if (components[i] == fsm) return i;
            return -1;
        }

        private static string MakeFsmKey(string path, ushort index)
        {
            return (String.IsNullOrEmpty(path) ? "." : path) + "#" + index.ToString();
        }

        private static string GetActiveFsmState(Component fsm)
        {
            object active = GetMemberValue(fsm, "ActiveStateName");
            if (active != null) return Convert.ToString(active);
            object inner = GetMemberValue(fsm, "Fsm");
            active = GetMemberValue(inner, "ActiveStateName");
            if (active != null) return Convert.ToString(active);
            active = GetMemberValue(inner, "ActiveState");
            object name = GetMemberValue(active, "Name");
            return name == null ? String.Empty : Convert.ToString(name);
        }

        private static string GetLastFsmEventName(Component fsm)
        {
            object inner = GetMemberValue(fsm, "Fsm");
            object transition = GetMemberValue(inner, "LastTransition");
            if (transition == null) transition = GetMemberValue(fsm, "LastTransition");
            object eventName = GetMemberValue(transition, "EventName");
            if (eventName != null) return Convert.ToString(eventName);
            object fsmEvent = GetMemberValue(transition, "FsmEvent");
            object name = GetMemberValue(fsmEvent, "Name");
            if (name != null) return Convert.ToString(name);
            eventName = GetMemberValue(fsm, "LastEventName");
            return eventName == null ? String.Empty : Convert.ToString(eventName);
        }

        private static object GetMemberValue(object target, string name)
        {
            if (target == null) return null;
            object value = GetFieldValue(target, name);
            if (value != null) return value;
            try
            {
                PropertyInfo property = target.GetType().GetProperty(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (property != null && property.CanRead)
                    return property.GetValue(target, null);
            }
            catch { }
            return null;
        }

        private static bool SendFsmEvent(Component fsm, string eventName)
        {
            if (fsm == null || String.IsNullOrEmpty(eventName)) return false;
            Type type = fsm.GetType();
            MethodInfo method = type.GetMethod("SendEvent",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new Type[] { typeof(string) }, null);
            if (method != null)
            {
                method.Invoke(fsm, new object[] { eventName });
                return true;
            }

            object inner = GetMemberValue(fsm, "Fsm");
            if (inner == null) return false;
            method = inner.GetType().GetMethod("SendEvent",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new Type[] { typeof(string) }, null);
            if (method == null) return false;
            method.Invoke(inner, new object[] { eventName });
            return true;
        }
        private void SendGuestInput(float deltaTime, Transform localPlayerRoot)
        {
            if (_send == null || _controller == null) return;
            _inputSendTimer += deltaTime;
            if (_inputSendTimer < SendInterval) return;
            _inputSendTimer = 0f;

            Transform controlPoint = _steeringWheelTransform != null
                ? _steeringWheelTransform
                : _vehicleRoot;
            bool nearDriverSeat = localPlayerRoot != null && controlPoint != null &&
                Vector3.Distance(localPlayerRoot.position, controlPoint.position) <= 2.6f;

            if (Input.GetKeyDown(KeyCode.G) && nearDriverSeat)
            {
                _localDriverControlRequested = !_localDriverControlRequested;
                Status = _localDriverControlRequested
                    ? "Guest driver control active (G to release)."
                    : "Guest driver control released.";
            }
            if (!nearDriverSeat)
                _localDriverControlRequested = false;
            DriverPrompt = String.Empty;

            VehicleInputPayload input = new VehicleInputPayload();
            input.VehicleId = SatsumaVehicleId;
            _inputSequence = unchecked(_inputSequence + 1);
            if (_inputSequence == 0) _inputSequence = 1;
            input.Sequence = _inputSequence;
            input.Gear = (sbyte)Mathf.Clamp(GetInteger(_drivetrain, "gear", 0), -1, 6);

            if (_localDriverControlRequested)
            {
                input.Flags |= (byte)VehicleInputFlags.DriverActive;
                input.Throttle = Mathf.Clamp(GetFloat(_controller, "throttleInput", 0f), -1.5f, 1.5f);
                input.Brake = Mathf.Clamp(GetFloat(_controller, "brakeInput", 0f), 0f, 1.5f);
                input.Steering = Mathf.Clamp(GetFloat(_controller, "steerInput", 0f), -360f, 360f);
                input.Clutch = Mathf.Clamp(GetFloat(_controller, "clutchInput", 0f), 0f, 1.5f);
                input.Handbrake = Mathf.Clamp(GetFloat(_controller, "handbrakeInput", 0f), 0f, 1.5f);
                if (GetBoolean(_controller, "startEngineInput") ||
                    GetFloat(_controller, "startEngineInput", 0f) > 0.5f)
                    input.Flags |= (byte)VehicleInputFlags.StartEnginePressed;
            }

            try
            {
                _send(MessageType.VehicleInput,
                    ProtocolMessages.EncodeVehicleInput(input),
                    EP2PSend.k_EP2PSendUnreliableNoDelay);
            }
            catch (Exception ex)
            {
                LastError = "Could not send Satsuma driver input: " + ex.Message;
            }
        }

        private void ApplyRemoteDriverInput()
        {
            bool fresh = _hasRemoteInput &&
                (Time.realtimeSinceStartup - _lastInputReceivedTime) <= 0.45f;
            bool active = fresh && _latestRemoteInput != null &&
                (_latestRemoteInput.Flags & (byte)VehicleInputFlags.DriverActive) != 0;

            if (!fresh && _remoteDriverSteamId != 0)
            {
                _remoteDriverSteamId = 0;
                _hasRemoteInput = false;
            }
            if (!active)
            {
                RestoreRemoteDriverControl();
                return;
            }

            Behaviour controllerBehaviour = _controller as Behaviour;
            if (!_remoteDriverOverride)
            {
                _controllerWasEnabledForRemoteDriver =
                    controllerBehaviour != null && controllerBehaviour.enabled;
                if (controllerBehaviour != null) controllerBehaviour.enabled = false;
                _remoteDriverOverride = true;
                Status = "Guest is driving the host-authoritative Satsuma.";
            }

            VehicleInputPayload input = _latestRemoteInput;
            SetFieldValue(_controller, "throttleInput", input.Throttle);
            SetFieldValue(_controller, "brakeInput", input.Brake);
            SetFieldValue(_controller, "steerInput", input.Steering);
            SetFieldValue(_controller, "clutchInput", input.Clutch);
            SetFieldValue(_controller, "handbrakeInput", input.Handbrake);
            SetFieldValue(_controller, "startEngineInput",
                (input.Flags & (byte)VehicleInputFlags.StartEnginePressed) != 0);
            SetFieldValue(_drivetrain, "gear", input.Gear);
            SetFieldValue(_drivetrain, "clutchPosition", input.Clutch);
        }

        private void RestoreRemoteDriverControl()
        {
            if (!_remoteDriverOverride) return;
            Behaviour controllerBehaviour = _controller as Behaviour;
            if (controllerBehaviour != null)
                controllerBehaviour.enabled = _controllerWasEnabledForRemoteDriver;
            _remoteDriverOverride = false;
            Status = "Host driver controls restored.";
        }
        private void EnterRemotePhysicsMode()
        {
            if (_remoteMode) return;
            _remoteMode = true;

            Behaviour controllerBehaviour = _controller as Behaviour;
            Behaviour dynamicsBehaviour = _dynamics as Behaviour;
            Behaviour steeringBehaviour = _steeringWheel as Behaviour;

            _controllerWasEnabled = controllerBehaviour != null && controllerBehaviour.enabled;
            _dynamicsWasEnabled = dynamicsBehaviour != null && dynamicsBehaviour.enabled;
            _steeringWheelWasEnabled = steeringBehaviour != null && steeringBehaviour.enabled;

            if (_body != null)
            {
                _bodyWasKinematic = _body.isKinematic;
                _bodyUsedGravity = _body.useGravity;
                _bodyInterpolation = _body.interpolation;
                _body.isKinematic = true;
                _body.useGravity = false;
                _body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            if (controllerBehaviour != null) controllerBehaviour.enabled = false;
            if (dynamicsBehaviour != null) dynamicsBehaviour.enabled = false;
            if (steeringBehaviour != null) steeringBehaviour.enabled = false;

            _wheelWasEnabled = new bool[_wheels.Length];
            for (int i = 0; i < _wheels.Length; i++)
            {
                Behaviour wheelBehaviour = _wheels[i] as Behaviour;
                _wheelWasEnabled[i] = wheelBehaviour != null && wheelBehaviour.enabled;
                if (wheelBehaviour != null) wheelBehaviour.enabled = false;
            }

            Status = "Guest following host-authoritative Satsuma.";
        }

        private void ApplyLatestState(float deltaTime)
        {
            if (_latestState == null || _body == null)
                return;

            VehicleStatePayload state = _latestState;
            Vector3 targetPosition = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
            Quaternion targetRotation = new Quaternion(state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
            Vector3 targetVelocity = new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ);
            Vector3 targetAngularVelocity = new Vector3(
                state.AngularVelocityX, state.AngularVelocityY, state.AngularVelocityZ);

            float blend = Mathf.Clamp01(deltaTime * 18f);
            Vector3 blendedPosition = Vector3.Lerp(_body.position, targetPosition, blend);
            Quaternion blendedRotation = Quaternion.Slerp(_body.rotation, targetRotation, blend);
            _body.MovePosition(blendedPosition);
            _body.MoveRotation(blendedRotation);
            _body.velocity = targetVelocity;
            _body.angularVelocity = targetAngularVelocity;

            int wheelCount = Math.Min(_wheels.Length, state.Wheels == null ? 0 : state.Wheels.Length);
            for (int i = 0; i < wheelCount; i++)
            {
                Component wheelComponent = _wheels[i];
                VehicleWheelPayload wheel = state.Wheels[i];
                if (wheelComponent == null || wheel == null) continue;

                Transform pivot = wheelComponent.transform;
                pivot.localPosition = Vector3.Lerp(
                    pivot.localPosition,
                    new Vector3(wheel.PivotLocalPositionX, wheel.PivotLocalPositionY, wheel.PivotLocalPositionZ),
                    blend);
                pivot.localRotation = Quaternion.Slerp(
                    pivot.localRotation,
                    new Quaternion(wheel.PivotLocalRotationX, wheel.PivotLocalRotationY,
                        wheel.PivotLocalRotationZ, wheel.PivotLocalRotationW), blend);

                Transform model = _wheelModels[i] != null ? _wheelModels[i] : pivot;
                if (model != pivot)
                {
                    model.localPosition = Vector3.Lerp(
                        model.localPosition,
                        new Vector3(wheel.ModelLocalPositionX, wheel.ModelLocalPositionY, wheel.ModelLocalPositionZ),
                        blend);
                    model.localRotation = Quaternion.Slerp(
                        model.localRotation,
                        new Quaternion(wheel.ModelLocalRotationX, wheel.ModelLocalRotationY,
                            wheel.ModelLocalRotationZ, wheel.ModelLocalRotationW), blend);
                }

                SetFieldValue(wheelComponent, "angularVelocity", wheel.AngularVelocity);
                SetFieldValue(wheelComponent, "steering", wheel.Steering);
                SetFieldValue(wheelComponent, "compression", wheel.SuspensionCompression);
            }

            if (_steeringWheelTransform != null &&
                (state.Flags & (byte)VehicleStateFlags.HasSteeringWheel) != 0)
            {
                _steeringWheelTransform.localPosition = Vector3.Lerp(
                    _steeringWheelTransform.localPosition,
                    new Vector3(state.SteeringWheelPositionX, state.SteeringWheelPositionY,
                        state.SteeringWheelPositionZ), blend);
                _steeringWheelTransform.localRotation = Quaternion.Slerp(
                    _steeringWheelTransform.localRotation,
                    new Quaternion(state.SteeringWheelRotationX, state.SteeringWheelRotationY,
                        state.SteeringWheelRotationZ, state.SteeringWheelRotationW), blend);
            }

            SetFieldValue(_controller, "throttleInput", state.Throttle);
            SetFieldValue(_controller, "brakeInput", state.Brake);
            SetFieldValue(_controller, "steerInput", state.Steering);
            SetFieldValue(_controller, "clutchInput", state.Clutch);
            SetFieldValue(_controller, "handbrakeInput", state.Handbrake);
            SetFieldValue(_drivetrain, "rpm", state.Rpm);
            SetFieldValue(_drivetrain, "gear", state.Gear);
            SetFieldValue(_drivetrain, "startEngine",
                (state.Flags & (byte)VehicleStateFlags.EngineRunning) != 0);
            SetFieldValue(_drivetrain, "clutchPosition", state.Clutch);
            SetFieldValue(_drivetrain, "throttle", state.Throttle);
        }

        private void RestoreRemotePhysics()
        {
            if (!_remoteMode) return;
            _remoteMode = false;

            Behaviour controllerBehaviour = _controller as Behaviour;
            Behaviour dynamicsBehaviour = _dynamics as Behaviour;
            Behaviour steeringBehaviour = _steeringWheel as Behaviour;
            if (controllerBehaviour != null) controllerBehaviour.enabled = _controllerWasEnabled;
            if (dynamicsBehaviour != null) dynamicsBehaviour.enabled = _dynamicsWasEnabled;
            if (steeringBehaviour != null) steeringBehaviour.enabled = _steeringWheelWasEnabled;

            for (int i = 0; i < _wheels.Length && i < _wheelWasEnabled.Length; i++)
            {
                Behaviour wheelBehaviour = _wheels[i] as Behaviour;
                if (wheelBehaviour != null) wheelBehaviour.enabled = _wheelWasEnabled[i];
            }

            if (_body != null)
            {
                _body.isKinematic = _bodyWasKinematic;
                _body.useGravity = _bodyUsedGravity;
                _body.interpolation = _bodyInterpolation;
            }
            Status = "Satsuma local physics restored.";
        }

        private static Transform GetWheelModelTransform(Component wheel)
        {
            Transform modelTransform = GetFieldValue(wheel, "modelTransform") as Transform;
            if (modelTransform != null) return modelTransform;
            object model = GetFieldValue(wheel, "model");
            GameObject modelObject = model as GameObject;
            if (modelObject != null) return modelObject.transform;
            Component modelComponent = model as Component;
            if (modelComponent != null) return modelComponent.transform;
            return wheel != null ? wheel.transform : null;
        }

        private static Component FindComponentInHierarchy(Transform root, Type type)
        {
            if (root == null || type == null) return null;
            Component[] components = root.GetComponentsInChildren(type);
            if (components != null && components.Length > 0)
                return components[0];
            return null;
        }

        private static Type FindLoadedType(string name)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(name, false);
                if (type != null) return type;
            }
            return null;
        }

        private static string GetHierarchyPath(Transform value)
        {
            string result = String.Empty;
            Transform current = value;
            int depth = 0;
            while (current != null && depth < 20)
            {
                result = current.name + "/" + result;
                current = current.parent;
                depth++;
            }
            return result;
        }

        private static FieldInfo FindField(object target, string name)
        {
            if (target == null || String.IsNullOrEmpty(name)) return null;
            Type type = target.GetType();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            while (type != null)
            {
                FieldInfo field = type.GetField(name, flags);
                if (field != null) return field;
                type = type.BaseType;
            }
            return null;
        }

        private static object GetFieldValue(object target, string name)
        {
            FieldInfo field = FindField(target, name);
            if (field == null) return null;
            try { return field.GetValue(target); }
            catch { return null; }
        }

        private static void SetFieldValue(object target, string name, object value)
        {
            FieldInfo field = FindField(target, name);
            if (field == null) return;
            try
            {
                object converted = value;
                Type targetType = field.FieldType;
                if (targetType.IsEnum)
                    converted = Enum.ToObject(targetType, Convert.ToInt32(value));
                else if (value != null && !targetType.IsAssignableFrom(value.GetType()))
                    converted = Convert.ChangeType(value, targetType);
                field.SetValue(target, converted);
            }
            catch { }
        }

        private static float GetFloat(object target, string name, float fallback)
        {
            object value = GetFieldValue(target, name);
            if (value == null) return fallback;
            try
            {
                float result = Convert.ToSingle(value);
                return !Single.IsNaN(result) && !Single.IsInfinity(result) ? result : fallback;
            }
            catch { return fallback; }
        }

        private static int GetInteger(object target, string name, int fallback)
        {
            object value = GetFieldValue(target, name);
            if (value == null) return fallback;
            try { return Convert.ToInt32(value); }
            catch { return fallback; }
        }

        private static bool GetBoolean(object target, string name)
        {
            object value = GetFieldValue(target, name);
            if (value == null) return false;
            try { return Convert.ToBoolean(value); }
            catch { return false; }
        }

        private static bool IsNewerSequence(uint candidate, uint previous)
        {
            return unchecked((int)(candidate - previous)) > 0;
        }
    }
}