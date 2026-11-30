using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MscCoop.Protocol;
using Steamworks;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Host-authoritative replication for non-dynamic scene PlayMaker FSMs:
    /// doors, switches, appliances and other static interactive props.
    /// Dynamic UniqueObjectManager entities and the Satsuma use their own bridges.
    /// </summary>
    internal sealed class StaticFsmSyncBridge
    {
        private const float ScanInterval = 0.20f;
        private const int SnapshotPacketsPerFrame = 12;
        private const int DiscoveryPacketsPerFrame = 8;
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private sealed class CachedSceneFsm
        {
            public Component Component;
            public string Path;
            public ushort ComponentIndex;
        }
        private sealed class PendingSnapshot
        {
            public List<SceneFsmEventPayload> Items;
            public int Index;
            public uint Revision;
        }

        private readonly EntityFrameSender _send;
        private readonly EntityFrameUnicastSender _sendToPeer;
        private readonly WorldEntityBridge _worldBridge;
        private readonly Dictionary<string, string> _lastStates = new Dictionary<string, string>();
        private readonly Dictionary<ulong, uint> _lastSequenceByPeer = new Dictionary<ulong, uint>();
        private readonly Dictionary<ulong, PendingSnapshot> _snapshots = new Dictionary<ulong, PendingSnapshot>();
        private readonly Dictionary<string, SceneFsmEventPayload> _pendingDiscoveryStates = new Dictionary<string, SceneFsmEventPayload>();
        private readonly Queue<string> _pendingDiscoveryOrder = new Queue<string>();

        private Type _fsmType;
        private bool _typeResolved;
        private bool _applyingRemote;
        private float _scanTimer;
        private float _sceneFsmCacheTimer;
        private Component[] _cachedSceneFsms;
        private CachedSceneFsm[] _cachedSceneEntries;
        private uint _outgoingSequence;
        private uint _sceneStateRevision;
        private string _sceneName = String.Empty;

        public string Status { get; private set; }
        public string LastError { get; private set; }
        public int TrackedFsmCount { get { return _lastStates.Count; } }

        public StaticFsmSyncBridge(
            EntityFrameSender sender,
            EntityFrameUnicastSender sendToPeer,
            WorldEntityBridge worldBridge)
        {
            if (sender == null) throw new ArgumentNullException("sender");
            if (sendToPeer == null) throw new ArgumentNullException("sendToPeer");
            _send = sender;
            _sendToPeer = sendToPeer;
            _worldBridge = worldBridge;
            Status = "Waiting for gameplay scene FSMs.";
            LastError = String.Empty;
        }

        public void Update(bool isHost, bool connected, string sceneName, float deltaTime)
        {
            if (!connected || String.IsNullOrEmpty(sceneName) ||
                String.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase))
            {
                Status = "Static scene FSM sync waiting for a connected gameplay session.";
                return;
            }

            if (!String.Equals(_sceneName, sceneName, StringComparison.Ordinal))
            {
                _sceneName = sceneName;
                _lastStates.Clear();
                _lastSequenceByPeer.Clear();
                _snapshots.Clear();
                _scanTimer = 0f;
                _sceneFsmCacheTimer = 0f;
                _cachedSceneFsms = null;
                _cachedSceneEntries = null;
                _sceneStateRevision = unchecked(_sceneStateRevision + 1);
                if (_sceneStateRevision == 0) _sceneStateRevision = 1;
            }

            if (!ResolveFsmType())
            {
                Status = "PlayMaker FSM type not found.";
                return;
            }

            _sceneFsmCacheTimer += deltaTime;
            if (_cachedSceneFsms == null || _sceneFsmCacheTimer >= 1.0f)
            {
                _cachedSceneFsms = FindSceneFsms();
                _cachedSceneEntries = BuildSceneFsmCache(_cachedSceneFsms);
                _sceneFsmCacheTimer = 0f;
            }

            _scanTimer += deltaTime;
            if (_scanTimer < ScanInterval) return;
            _scanTimer = 0f;

            CachedSceneFsm[] entries = _cachedSceneEntries ??
                BuildSceneFsmCache(_cachedSceneFsms ?? FindSceneFsms());
            int tracked = 0;
            int sent = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                CachedSceneFsm entry = entries[i];
                Component component = entry == null ? null : entry.Component;
                if (component == null || component.gameObject == null ||
                    !component.gameObject.activeInHierarchy) continue;
                string path = entry.Path;
                ushort componentIndex = entry.ComponentIndex;

                string state = GetActiveState(component);
                if (String.IsNullOrEmpty(state)) continue;
                string key = MakeKey(path, componentIndex);
                tracked++;

                string previous;
                if (!_lastStates.TryGetValue(key, out previous))
                {
                    _lastStates[key] = state;
                    if (isHost)
                        QueueDiscoveryState(key, path, componentIndex, component, state);
                    continue;
                }
                if (String.Equals(previous, state, StringComparison.Ordinal))
                    continue;
                if (_pendingDiscoveryStates.ContainsKey(key))
                {
                    _lastStates[key] = state;
                    QueueDiscoveryState(key, path, componentIndex, component, state);
                    continue;
                }

                SceneFsmEventPayload payload = new SceneFsmEventPayload();
                payload.ObjectPath = path;
                payload.ComponentIndex = componentIndex;
                payload.EventName = GetLastEventName(component);
                if (!HasEvent(component, payload.EventName))
                    payload.EventName = String.Empty;
                payload.StateName = state;
                payload.EventData = PlayMakerVariableCodec.Capture(component);
                payload.Sequence = NextSequence();
                _sceneStateRevision = unchecked(_sceneStateRevision + 1);
                if (_sceneStateRevision == 0) _sceneStateRevision = 1;
                _lastStates[key] = state;

                try
                {
                    byte[] bytes = ProtocolMessages.EncodeSceneFsmEvent(payload);
                    if (_send(MessageType.SceneFsmEvent, bytes, EP2PSend.k_EP2PSendReliable))
                    {
                        _lastStates[key] = state;
                        sent++;
                    }
                    else
                    {
                        LastError = "Steam did not accept a static scene FSM event for " + path;
                    }
                }
                catch (Exception ex)
                {
                    LastError = "Could not publish static FSM event for " + path + ": " + ex.Message;
                }
            }

            sent += FlushPendingDiscoveryStates();
            Status = "Static scene FSMs tracked: " + tracked + " / events sent: " + sent;
        }

        private void QueueDiscoveryState(string key, string path, ushort componentIndex,
            Component component, string state)
        {
            SceneFsmEventPayload payload;
            if (!_pendingDiscoveryStates.TryGetValue(key, out payload))
            {
                payload = new SceneFsmEventPayload();
                payload.ObjectPath = path;
                payload.ComponentIndex = componentIndex;
                payload.EventName = String.Empty;
                _pendingDiscoveryStates[key] = payload;
                _pendingDiscoveryOrder.Enqueue(key);
            }
            payload.StateName = state;
            payload.EventData = PlayMakerVariableCodec.Capture(component);
            _sceneStateRevision = unchecked(_sceneStateRevision + 1);
            if (_sceneStateRevision == 0) _sceneStateRevision = 1;
        }

        private int FlushPendingDiscoveryStates()
        {
            int sent = 0;
            while (_pendingDiscoveryOrder.Count > 0 && sent < DiscoveryPacketsPerFrame)
            {
                string key = _pendingDiscoveryOrder.Peek();
                SceneFsmEventPayload payload;
                if (!_pendingDiscoveryStates.TryGetValue(key, out payload))
                {
                    _pendingDiscoveryOrder.Dequeue();
                    continue;
                }
                payload.Sequence = NextSequence();
                byte[] bytes;
                try { bytes = ProtocolMessages.EncodeSceneFsmEvent(payload); }
                catch (Exception ex)
                {
                    LastError = "Static FSM discovery snapshot encoding failed: " + ex.Message;
                    _pendingDiscoveryOrder.Dequeue();
                    _pendingDiscoveryStates.Remove(key);
                    continue;
                }
                if (!_send(MessageType.SceneFsmEvent, bytes, EP2PSend.k_EP2PSendReliable))
                    break;
                _pendingDiscoveryOrder.Dequeue();
                _pendingDiscoveryStates.Remove(key);
                sent++;
            }
            return sent;
        }
        public bool ReceiveEvent(ulong senderSteamId, byte[] bytes, bool localIsHost, ulong peerSteamId)
        {
            if (senderSteamId == 0 || peerSteamId == 0 || senderSteamId != peerSteamId)
                return false;

            SceneFsmEventPayload payload;
            try { payload = ProtocolMessages.DecodeSceneFsmEvent(bytes); }
            catch (Exception ex)
            {
                LastError = "Rejected static scene FSM packet: " + ex.Message;
                return false;
            }

            if (IsEconomyFsmPath((payload.ObjectPath ?? String.Empty).ToLowerInvariant()))
                return false;
            uint previous;
            if (_lastSequenceByPeer.TryGetValue(senderSteamId, out previous) &&
                !IsNewerSequence(payload.Sequence, previous))
                return false;

            if (!ApplyPayload(payload))
                return false;

            _lastSequenceByPeer[senderSteamId] = payload.Sequence;
            _sceneStateRevision = unchecked(_sceneStateRevision + 1);
            if (_sceneStateRevision == 0) _sceneStateRevision = 1;
            LastError = String.Empty;
            return true;
        }

        public byte[] ReissueForRelay(byte[] bytes)
        {
            SceneFsmEventPayload payload = ProtocolMessages.DecodeSceneFsmEvent(bytes);
            payload.Sequence = NextSequence();
            return ProtocolMessages.EncodeSceneFsmEvent(payload);
        }

        public void ResetSession()
        {
            _lastStates.Clear();
            _lastSequenceByPeer.Clear();
            _snapshots.Clear();
            _pendingDiscoveryStates.Clear();
            _pendingDiscoveryOrder.Clear();
            _sceneName = String.Empty;
            _scanTimer = 0f;
            _sceneFsmCacheTimer = 0f;
            _cachedSceneFsms = null;
            _cachedSceneEntries = null;
            _outgoingSequence = 0;
            _sceneStateRevision = 0;
            LastError = String.Empty;
            Status = "Static scene FSM sync reset.";
        }

        public void DisconnectPeer(ulong steamId)
        {
            if (steamId == 0) return;
            _lastSequenceByPeer.Remove(steamId);
            _snapshots.Remove(steamId);
        }

        public bool SendSnapshotToPeer(ulong peerId)
        {
            if (peerId == 0 || _sendToPeer == null || !ResolveFsmType())
                return false;

            PendingSnapshot snapshot;
            if (!_snapshots.TryGetValue(peerId, out snapshot))
            {
                snapshot = new PendingSnapshot();
                snapshot.Items = CaptureSnapshot();
                snapshot.Index = 0;
                snapshot.Revision = _sceneStateRevision;
                _snapshots[peerId] = snapshot;
            }

            int sentThisFrame = 0;
            while (snapshot.Index < snapshot.Items.Count &&
                sentThisFrame < SnapshotPacketsPerFrame)
            {
                SceneFsmEventPayload payload = snapshot.Items[snapshot.Index];
                payload.Sequence = NextSequence();
                byte[] bytes;
                try { bytes = ProtocolMessages.EncodeSceneFsmEvent(payload); }
                catch (Exception ex)
                {
                    LastError = "Static FSM snapshot encoding failed: " + ex.Message;
                    snapshot.Index++;
                    continue;
                }

                if (!_sendToPeer(peerId, MessageType.SceneFsmEvent, bytes, EP2PSend.k_EP2PSendReliable))
                    return false;
                snapshot.Index++;
                sentThisFrame++;
            }

            if (snapshot.Index >= snapshot.Items.Count)
            {
                if (snapshot.Revision != _sceneStateRevision)
                {
                    snapshot.Items = CaptureSnapshot();
                    snapshot.Index = 0;
                    snapshot.Revision = _sceneStateRevision;
                    if (snapshot.Items.Count > 0) return false;
                }
                _snapshots.Remove(peerId);
                return true;
            }
            return false;
        }

        private List<SceneFsmEventPayload> CaptureSnapshot()
        {
            List<SceneFsmEventPayload> result = new List<SceneFsmEventPayload>();
            CachedSceneFsm[] entries = _cachedSceneEntries ??
                BuildSceneFsmCache(_cachedSceneFsms ?? FindSceneFsms());
            for (int i = 0; i < entries.Length; i++)
            {
                CachedSceneFsm entry = entries[i];
                Component component = entry == null ? null : entry.Component;
                if (component == null || component.gameObject == null ||
                    !component.gameObject.activeInHierarchy) continue;
                string path = entry.Path;
                string state = GetActiveState(component);
                ushort componentIndex = entry.ComponentIndex;
                if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(state))
                    continue;

                SceneFsmEventPayload payload = new SceneFsmEventPayload();
                payload.ObjectPath = path;
                payload.ComponentIndex = componentIndex;
                payload.EventName = String.Empty;
                payload.StateName = state;
                payload.EventData = PlayMakerVariableCodec.Capture(component);
                result.Add(payload);
            }
            return result;
        }

        private bool ApplyPayload(SceneFsmEventPayload payload)
        {
            Component component = FindSceneFsm(payload.ObjectPath, payload.ComponentIndex);
            if (component == null)
            {
                LastError = "Static FSM path not found: " + payload.ObjectPath;
                return false;
            }

            _applyingRemote = true;
            try
            {
                PlayMakerVariableCodec.Apply(component, payload.EventData);
                bool applied;
                if (!String.IsNullOrEmpty(payload.EventName))
                {
                    if (!HasEvent(component, payload.EventName))
                    {
                        LastError = "Static FSM event is not defined: " + payload.EventName;
                        return false;
                    }
                    applied = SendEvent(component, payload.EventName);
                }
                else
                {
                    applied = SetActiveState(component, payload.StateName);
                }

                if (!applied)
                {
                    LastError = "Could not apply static FSM state/event at " + payload.ObjectPath;
                    return false;
                }
                _lastStates[MakeKey(payload.ObjectPath, payload.ComponentIndex)] = payload.StateName;
                return true;
            }
            catch (Exception ex)
            {
                LastError = "Static FSM apply failed at " + payload.ObjectPath + ": " + ex.Message;
                return false;
            }
            finally
            {
                _applyingRemote = false;
            }
        }

        private bool ResolveFsmType()
        {
            if (_typeResolved) return _fsmType != null;
            _typeResolved = true;
            _fsmType = FindType("HutongGames.PlayMaker.PlayMakerFSM");
            if (_fsmType == null) _fsmType = FindType("PlayMakerFSM");
            return _fsmType != null;
        }

        private static Type FindType(string fullName)
        {
            Type type = Type.GetType(fullName);
            if (type != null) return type;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    type = assemblies[i].GetType(fullName, false);
                    if (type != null) return type;
                }
                catch { }
            }
            return null;
        }

        private Component[] FindSceneFsms()
        {
            UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(_fsmType);
            List<Component> components = new List<Component>();
            for (int i = 0; i < found.Length; i++)
            {
                Component component = found[i] as Component;
                if (component != null) components.Add(component);
            }
            GameObject spawnerRoot = GameObject.Find("Spawner");
            if (spawnerRoot != null)
            {
                Component[] spawnerComponents = spawnerRoot.GetComponentsInChildren(_fsmType, true);
                for (int i = 0; i < spawnerComponents.Length; i++)
                {
                    Component component = spawnerComponents[i] as Component;
                    if (component != null && !components.Contains(component))
                        components.Add(component);
                }
            }
            return components.ToArray();
        }

        private CachedSceneFsm[] BuildSceneFsmCache(Component[] components)
        {
            if (components == null || components.Length == 0)
                return new CachedSceneFsm[0];

            List<CachedSceneFsm> entries = new List<CachedSceneFsm>(components.Length);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (!IsEligible(component)) continue;
                string path = GetScenePath(component.transform);
                int index = GetComponentIndex(component);
                if (String.IsNullOrEmpty(path) || index < 0 || index > UInt16.MaxValue)
                    continue;
                CachedSceneFsm entry = new CachedSceneFsm();
                entry.Component = component;
                entry.Path = path;
                entry.ComponentIndex = (ushort)index;
                entries.Add(entry);
            }
            return entries.ToArray();
        }

        private bool IsEligible(Component component)
        {
            if (component == null || component.gameObject == null)
                return false;
            bool spawnerFsm = IsSpawnerHierarchy(component.transform);
            if (!component.gameObject.activeInHierarchy && !spawnerFsm)
                return false;

            Transform transform = component.transform;
            if (_worldBridge != null && _worldBridge.IsTrackedEntityTransform(transform))
                return false;

            string path = GetScenePath(transform);
            if (String.IsNullOrEmpty(path)) return false;
            string lower = path.ToLowerInvariant();
            if (IsEconomyFsmPath(lower)) return false;

            if (lower.Contains("satsuma") || lower.Contains("jonnez") || lower.Contains("boat") ||
                lower.Contains("hayosiko") || lower.Contains("ferndale") || lower.Contains("tatra") ||
                lower.Contains("combine") || lower.Contains("tractor") || lower.Contains("ruscko"))
                return false;

            bool mailOrOrder = lower.Contains("letter") || lower.Contains("mail") ||
                lower.Contains("order");
            if (!mailOrOrder && !spawnerFsm &&
                (lower.Contains("player") || lower.Contains("remote") || lower.Contains("msc_coop")))
                return false;
            return true;
        }

        private static bool IsSpawnerHierarchy(Transform transform)
        {
            Transform current = transform;
            while (current != null)
            {
                if (String.Equals(current.name, "Spawner", StringComparison.OrdinalIgnoreCase))
                    return true;
                current = current.parent;
            }
            return false;
        }

        private static bool IsEconomyFsmPath(string lowerPath)
        {
            if (String.IsNullOrEmpty(lowerPath)) return false;
            return lowerPath.Contains("money[") ||
                lowerPath.Contains("cash[") ||
                lowerPath.Contains("paycheck[") ||
                lowerPath.Contains("payday[") ||
                lowerPath.Contains("payout[") ||
                lowerPath.Contains("jobreward[") ||
                lowerPath.Contains("slotmachine[") ||
                lowerPath.Contains("ventti[") ||
                lowerPath.Contains("inspectionfee[") ||
                lowerPath.Contains("bill[");
        }

        private Component FindSceneFsm(string path, ushort index)
        {
            Component[] fsms = _cachedSceneFsms ?? FindSceneFsms();
            Component found = FindSceneFsmIn(fsms, path, index);
            if (found != null) return found;

            // An order-letter FSM can activate after the last global cache refresh.
            _cachedSceneFsms = FindSceneFsms();
            _cachedSceneEntries = BuildSceneFsmCache(_cachedSceneFsms);
            return FindSceneFsmIn(_cachedSceneFsms, path, index);
        }

        private Component FindSceneFsmIn(Component[] fsms, string path, ushort index)
        {
            if (fsms == null) return null;
            for (int i = 0; i < fsms.Length; i++)
            {
                Component candidate = fsms[i];
                if (candidate == null) continue;
                if (!String.Equals(GetScenePath(candidate.transform), path, StringComparison.Ordinal))
                    continue;
                Component[] same = candidate.gameObject.GetComponents(_fsmType);
                if (index < same.Length)
                    return same[index];
            }
            return null;
        }

        private int GetComponentIndex(Component component)
        {
            if (component == null) return -1;
            Component[] same = component.gameObject.GetComponents(_fsmType);
            for (int i = 0; i < same.Length; i++)
                if (same[i] == component) return i;
            return -1;
        }

        private static string GetScenePath(Transform transform)
        {
            if (transform == null) return String.Empty;
            List<string> segments = new List<string>();
            Transform current = transform;
            int depth = 0;
            while (current != null && depth < 64)
            {
                segments.Add(current.name + "[" + current.GetSiblingIndex().ToString() + "]");
                current = current.parent;
                depth++;
            }
            segments.Reverse();
            string path = String.Join("/", segments.ToArray());
            return Encoding.UTF8.GetByteCount(path) <= SceneFsmEventPayload.MaximumPathBytes
                ? path : String.Empty;
        }

        private static string MakeKey(string path, ushort componentIndex)
        {
            return path + "#" + componentIndex.ToString();
        }

        private static string GetActiveState(Component component)
        {
            object active = GetMemberValue(component, "ActiveStateName");
            if (active != null) return Convert.ToString(active);
            object inner = GetMemberValue(component, "Fsm");
            active = GetMemberValue(inner, "ActiveStateName");
            if (active != null) return Convert.ToString(active);
            active = GetMemberValue(inner, "ActiveState");
            object name = GetMemberValue(active, "Name");
            return name == null ? String.Empty : Convert.ToString(name);
        }

        private static string GetLastEventName(Component component)
        {
            object inner = GetMemberValue(component, "Fsm");
            object transition = GetMemberValue(inner, "LastTransition");
            if (transition == null) transition = GetMemberValue(component, "LastTransition");
            object eventName = GetMemberValue(transition, "EventName");
            if (eventName != null) return Convert.ToString(eventName);
            object fsmEvent = GetMemberValue(transition, "FsmEvent");
            object name = GetMemberValue(fsmEvent, "Name");
            return name == null ? String.Empty : Convert.ToString(name);
        }

        private static bool HasEvent(Component component, string eventName)
        {
            if (component == null || String.IsNullOrEmpty(eventName)) return false;
            object inner = GetMemberValue(component, "Fsm");
            bool found;
            if (InvokeBoolean(component, "HasEvent", eventName, out found)) return found;
            if (inner != null && InvokeBoolean(inner, "HasEvent", eventName, out found)) return found;
            return true;
        }

        private static bool InvokeBoolean(object target, string methodName, string argument, out bool result)
        {
            result = false;
            if (target == null) return false;
            MethodInfo method = target.GetType().GetMethod(methodName, Flags, null, new Type[] { typeof(string) }, null);
            if (method == null || method.ReturnType != typeof(bool)) return false;
            result = (bool)method.Invoke(target, new object[] { argument });
            return true;
        }

        private static bool SendEvent(Component component, string eventName)
        {
            if (component == null || String.IsNullOrEmpty(eventName)) return false;
            if (InvokeVoid(component, "SendEvent", eventName)) return true;
            object inner = GetMemberValue(component, "Fsm");
            return inner != null && InvokeVoid(inner, "SendEvent", eventName);
        }

        private static bool InvokeVoid(object target, string methodName, string argument)
        {
            if (target == null) return false;
            MethodInfo method = target.GetType().GetMethod(methodName, Flags, null, new Type[] { typeof(string) }, null);
            if (method == null) return false;
            method.Invoke(target, new object[] { argument });
            return true;
        }

        private static bool SetActiveState(Component component, string stateName)
        {
            if (component == null || String.IsNullOrEmpty(stateName)) return false;

            // My Summer Car ships PlayMaker 1.6.0: PlayMakerFSM exposes ChangeState(string).
            if (InvokeVoid(component, "ChangeState", stateName)) return true;

            object inner = GetMemberValue(component, "Fsm");
            if (inner == null) return false;

            // Fsm exposes GetState(string) and SwitchState(FsmState).
            object state = InvokeObject(inner, "GetState", stateName);
            if (state != null)
            {
                if (InvokeTypedVoid(inner, "SwitchState", state)) return true;
                if (InvokeTypedVoid(inner, "EnterState", state)) return true;
            }

            // Fallback for builds where the FSM exposes an assignable ActiveState property.
            try
            {
                PropertyInfo active = inner.GetType().GetProperty("ActiveState", Flags);
                if (active != null && active.CanWrite && state != null &&
                    active.PropertyType.IsInstanceOfType(state))
                {
                    active.SetValue(inner, state, null);
                    MethodInfo update = inner.GetType().GetMethod("UpdateStateChanges", Flags,
                        null, Type.EmptyTypes, null);
                    if (update != null) update.Invoke(inner, null);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static object InvokeObject(object target, string methodName, string argument)
        {
            if (target == null) return null;
            MethodInfo method = target.GetType().GetMethod(methodName, Flags, null,
                new Type[] { typeof(string) }, null);
            if (method == null) return null;
            try { return method.Invoke(target, new object[] { argument }); }
            catch { return null; }
        }

        private static bool InvokeTypedVoid(object target, string methodName, object argument)
        {
            if (target == null || argument == null) return false;
            Type[] signatures = new Type[] { argument.GetType() };
            MethodInfo method = target.GetType().GetMethod(methodName, Flags, null, signatures, null);
            if (method == null) return false;
            method.Invoke(target, new object[] { argument });
            return true;
        }
        private static object GetMemberValue(object target, string name)
        {
            if (target == null) return null;
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name, Flags | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    try { return field.GetValue(target); } catch { }
                }
                type = type.BaseType;
            }
            try
            {
                PropertyInfo property = target.GetType().GetProperty(name, Flags);
                if (property != null && property.CanRead && property.GetIndexParameters().Length == 0)
                    return property.GetValue(target, null);
            }
            catch { }
            return null;
        }

        private uint NextSequence()
        {
            _outgoingSequence = unchecked(_outgoingSequence + 1);
            if (_outgoingSequence == 0) _outgoingSequence = 1;
            return _outgoingSequence;
        }

        private static bool IsNewerSequence(uint value, uint previous)
        {
            return value != previous && unchecked((int)(value - previous)) > 0;
        }
    }
}
