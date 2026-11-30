using System;
using System.Collections.Generic;
using System.IO;
using HutongGames.PlayMaker;
using UnityEngine;

namespace MscCoop.Plugin
{
    internal delegate bool SummerLinkFeatureSender(byte kind, byte[] payload, bool reliable);

    /// <summary>
    /// Small WreckMP extension channel for visual-only player animation and boat audio.
    /// Vehicle Rigidbody ownership and physics remain entirely with WreckMP.
    /// </summary>
    internal sealed class SummerLinkFeatureSync
    {
        private const byte AnimationFrame = 0xF1;
        private const byte BoatAudioFrame = 0xF2;
        private const byte HoistAngleFrame = 0xF3;
        private const float AnimationSendInterval = 0.12f;
        private const float AnimationHeartbeat = 0.50f;
        private const float BoatAudioSendInterval = 0.20f;
        private const float AudioDriftCorrection = 0.25f;
        private const float HoistSendInterval = 0.10f;
        private const float HoistAngleTolerance = 0.01f;

        private sealed class LocalAudioTrack
        {
            public AudioSource Source;
            public string Path;
            public int ComponentIndex;
            public string ClipName;
        }

        private readonly SummerLinkFeatureSender _send;
        private readonly Dictionary<ulong, byte> _remoteAnimation = new Dictionary<ulong, byte>();
        private readonly Dictionary<ulong, uint> _remoteAnimationSequence = new Dictionary<ulong, uint>();
        private readonly Dictionary<ulong, GameObject> _lastRemoteModels = new Dictionary<ulong, GameObject>();
        private readonly Dictionary<ulong, byte> _lastAppliedAnimation = new Dictionary<ulong, byte>();
        private readonly Dictionary<string, ulong> _boatAudioOwners = new Dictionary<string, ulong>(StringComparer.Ordinal);
        private readonly Dictionary<string, LocalAudioTrack> _localAudioTracks = new Dictionary<string, LocalAudioTrack>(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioSource> _remoteAudioSources = new Dictionary<string, AudioSource>(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioClip> _audioClips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly HashSet<string> _audioSeenThisScan = new HashSet<string>(StringComparer.Ordinal);

        private float _animationTimer;
        private float _animationHeartbeat;
        private float _audioTimer;
        private float _clipRefreshTimer;
        private Vector3 _lastPlayerPosition;
        private float _lastPlayerSampleTime;
        private bool _hasPlayerSample;
        private byte _lastSentAnimation = 255;
        private uint _animationSequence;
        private bool _loggedNoRemoteAnimation;
        private bool _loggedNoBoat;
        private bool _applyingRemoteAudio;
        private PlayMakerFSM _hoistUsageFsm;
        private FsmFloat _hoistAngle;
        private Transform _hoistArm;
        private float _hoistResolveTimer;
        private float _hoistSendTimer;
        private float _lastSentHoistAngle;
        private bool _hasSentHoistAngle;
        private uint _hoistSequence;
        private readonly Dictionary<ulong, uint> _remoteHoistSequence = new Dictionary<ulong, uint>();
        private bool _foodDiagnosticsDone;

        public SummerLinkFeatureSync(SummerLinkFeatureSender sender)
        {
            if (sender == null) throw new ArgumentNullException("sender");
            _send = sender;
        }

        public void Update(float deltaTime, bool isHost, ulong localSteamId, ulong hostSteamId,
            Transform localPlayerRoot, Dictionary<ulong, string> members, SummerLinkTransport transport)
        {
            if (localSteamId == 0 || members == null || transport == null || members.Count < 2)
                return;

            UpdateLocalAnimation(deltaTime, localSteamId, localPlayerRoot);
            UpdateBoatAudio(deltaTime, localSteamId);
            UpdateHoistAngle(deltaTime, localSteamId);
            if (!_foodDiagnosticsDone)
            {
                _foodDiagnosticsDone = true;
                DumpCookingTargetsOnce();
            }
            ApplyRemoteAnimations(members, localSteamId, transport);
            _clipRefreshTimer += deltaTime;
            if (_clipRefreshTimer >= 5.0f)
            {
                _clipRefreshTimer = 0f;
                _audioClips.Clear();
            }
        }

        public bool Receive(ulong senderSteamId, byte kind, byte[] payload, bool localIsHost,
            ulong localSteamId, ulong hostSteamId, Dictionary<ulong, string> members,
            SummerLinkTransport transport)
        {
            if (payload == null || payload.Length == 0 || members == null ||
                senderSteamId == 0 || senderSteamId == localSteamId || !members.ContainsKey(senderSteamId))
                return false;

            try
            {
                if (kind == HoistAngleFrame)
                {
                    using (MemoryStream stream = new MemoryStream(payload, false))
                    using (BinaryReader reader = new BinaryReader(stream))
                    {
                        ulong owner = reader.ReadUInt64();
                        uint sequence = reader.ReadUInt32();
                        float angle = reader.ReadSingle();
                        if (stream.Position != stream.Length || owner == 0 ||
                            Single.IsNaN(angle) || Single.IsInfinity(angle) ||
                            angle < -720f || angle > 720f)
                            return false;
                        if (localIsHost)
                        {
                            if (owner != senderSteamId) return false;
                        }
                        else if (senderSteamId != hostSteamId || !members.ContainsKey(owner))
                        {
                            return false;
                        }

                        uint previous;
                        if (_remoteHoistSequence.TryGetValue(owner, out previous) &&
                            !IsNewerSequence(sequence, previous))
                            return false;
                        if (!ApplyHoistAngle(angle))
                            return false;
                        _remoteHoistSequence[owner] = sequence;
                        return true;
                    }
                }

                if (kind == AnimationFrame)
                {
                    using (MemoryStream stream = new MemoryStream(payload, false))
                    using (BinaryReader reader = new BinaryReader(stream))
                    {
                        ulong owner = reader.ReadUInt64();
                        uint sequence = reader.ReadUInt32();
                        byte state = reader.ReadByte();
                        if (stream.Position != stream.Length || owner == 0 || state > 3)
                            return false;
                        if (localIsHost)
                        {
                            if (owner != senderSteamId) return false;
                        }
                        else
                        {
                            if (senderSteamId != hostSteamId || !members.ContainsKey(owner))
                                return false;
                        }

                        uint previous;
                        if (_remoteAnimationSequence.TryGetValue(owner, out previous) &&
                            !IsNewerSequence(sequence, previous))
                            return false;
                        _remoteAnimationSequence[owner] = sequence;
                        _remoteAnimation[owner] = state;
                        return true;
                    }
                }

                if (kind == BoatAudioFrame)
                {
                    using (MemoryStream stream = new MemoryStream(payload, false))
                    using (BinaryReader reader = new BinaryReader(stream))
                    {
                        ulong owner = reader.ReadUInt64();
                        string path = reader.ReadString();
                        int componentIndex = reader.ReadInt32();
                        string clipName = reader.ReadString();
                        bool playing = reader.ReadBoolean();
                        float time = reader.ReadSingle();
                        float pitch = reader.ReadSingle();
                        float volume = reader.ReadSingle();
                        bool loop = reader.ReadBoolean();
                        float spatialBlend = reader.ReadSingle();

                        if (stream.Position != stream.Length || owner == 0 ||
                            path.Length > 512 || clipName.Length > 128 ||
                            componentIndex < 0 || componentIndex > 32 ||
                            Single.IsNaN(time) || Single.IsInfinity(time) ||
                            Single.IsNaN(pitch) || Single.IsInfinity(pitch) ||
                            Single.IsNaN(volume) || Single.IsInfinity(volume) ||
                            Single.IsNaN(spatialBlend) || Single.IsInfinity(spatialBlend))
                            return false;

                        if (localIsHost)
                        {
                            if (owner != senderSteamId) return false;
                        }
                        else
                        {
                            if (senderSteamId != hostSteamId || !members.ContainsKey(owner))
                                return false;
                        }

                        ApplyBoatAudio(owner, path, componentIndex, clipName, playing,
                            time, pitch, volume, loop, spatialBlend);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Feature sync packet rejected: " + ex.Message);
            }
            return false;
        }

        public void Clear()
        {
            _remoteAnimation.Clear();
            _remoteAnimationSequence.Clear();
            _lastRemoteModels.Clear();
            _lastAppliedAnimation.Clear();
            _boatAudioOwners.Clear();
            _localAudioTracks.Clear();
            _remoteAudioSources.Clear();
            _audioSeenThisScan.Clear();
            _hasPlayerSample = false;
            _lastSentAnimation = 255;
            _animationSequence = 0;
            _animationTimer = 0f;
            _animationHeartbeat = 0f;
            _audioTimer = 0f;
            _remoteHoistSequence.Clear();
            _hoistUsageFsm = null;
            _hoistAngle = null;
            _hoistArm = null;
            _hoistResolveTimer = 0f;
            _hoistSendTimer = 0f;
            _hasSentHoistAngle = false;
            _foodDiagnosticsDone = false;
        }

        private void UpdateHoistAngle(float deltaTime, ulong localSteamId)
        {
            if (_hoistAngle == null || _hoistArm == null)
            {
                _hoistResolveTimer += deltaTime;
                if (_hoistResolveTimer < 1.0f) return;
                _hoistResolveTimer = 0f;
                if (!ResolveHoist()) return;
            }

            _hoistSendTimer += deltaTime;
            if (_hoistSendTimer < HoistSendInterval) return;
            _hoistSendTimer = 0f;

            float angle = _hoistAngle.Value;
            if (Single.IsNaN(angle) || Single.IsInfinity(angle) ||
                (_hasSentHoistAngle && Mathf.Abs(angle - _lastSentHoistAngle) < HoistAngleTolerance))
                return;

            _hoistSequence = unchecked(_hoistSequence + 1);
            if (_hoistSequence == 0) _hoistSequence = 1;

            try
            {
                byte[] payload;
                using (MemoryStream stream = new MemoryStream())
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    writer.Write(localSteamId);
                    writer.Write(_hoistSequence);
                    writer.Write(angle);
                    writer.Flush();
                    payload = stream.ToArray();
                }
                if (_send(HoistAngleFrame, payload, true))
                {
                    _lastSentHoistAngle = angle;
                    _hasSentHoistAngle = true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Hoist angle send failed: " + ex.Message);
            }
        }

        private bool ResolveHoist()
        {
            _hoistUsageFsm = null;
            _hoistAngle = null;
            _hoistArm = null;

            GameObject hoist = GameObject.Find("ITEMS/motor hoist(itemx)");
            if (hoist == null) return false;

            Transform pumpTrigger = hoist.transform.Find("Pump/Trigger");
            Transform arm = hoist.transform.Find("motorhoist_arm");
            if (pumpTrigger == null || arm == null)
                return false;

            PlayMakerFSM[] fsms = pumpTrigger.GetComponents<PlayMakerFSM>();
            for (int i = 0; i < fsms.Length; i++)
            {
                PlayMakerFSM fsm = fsms[i];
                if (fsm == null || !String.Equals(fsm.FsmName, "Usage", StringComparison.Ordinal))
                    continue;
                FsmFloat angle = fsm.FsmVariables.FindFsmFloat("Angle");
                if (angle == null) continue;

                _hoistUsageFsm = fsm;
                _hoistAngle = angle;
                _hoistArm = arm;
                _lastSentHoistAngle = angle.Value;
                _hasSentHoistAngle = false;
                Debug.Log("[MSC Coop] Engine hoist angle channel ready.");
                return true;
            }
            return false;
        }

        private bool ApplyHoistAngle(float angle)
        {
            if (_hoistAngle == null || _hoistArm == null)
                ResolveHoist();
            if (_hoistAngle == null || _hoistArm == null)
                return false;

            _hoistAngle.Value = angle;
            Vector3 euler = _hoistArm.localEulerAngles;
            euler.x = angle;
            _hoistArm.localEulerAngles = euler;
            _lastSentHoistAngle = angle;
            _hasSentHoistAngle = true;
            _hoistSendTimer = 0f;
            return true;
        }

        // One-time probe of cookable-item and cooking-station PlayMaker names, used
        // to build a specific state codec instead of guessing at food temperature fields.
        private void DumpCookingTargetsOnce()
        {
            try
            {
                PlayMakerFSM[] fsms = UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>();
                int logged = 0;
                for (int i = 0; i < fsms.Length && logged < 80; i++)
                {
                    PlayMakerFSM fsm = fsms[i];
                    if (fsm == null || fsm.gameObject == null) continue;
                    string path = GetHierarchyPath(fsm.transform);
                    string probe = (path + "/" + fsm.gameObject.name + "/" + fsm.FsmName).ToLowerInvariant();
                    if (probe.IndexOf("sausage", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("makkara", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("food", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("grill", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("stove", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("cook", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("bbq", StringComparison.Ordinal) < 0 &&
                        probe.IndexOf("hotplate", StringComparison.Ordinal) < 0)
                        continue;

                    Debug.Log("[MSC Coop] COOK_DIAG path=" + path +
                        " fsm=" + fsm.FsmName + " state=" + fsm.ActiveStateName +
                        " object=" + fsm.gameObject.name + " vars=[" + GetFsmVariableSummary(fsm) + "]");
                    logged++;
                }
                Debug.Log("[MSC Coop] COOK_DIAG scan complete; matching FSMs=" + logged);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] COOK_DIAG failed: " + ex.Message);
            }
        }

        private static string GetFsmVariableSummary(PlayMakerFSM fsm)
        {
            try
            {
                object variables = fsm == null ? null : fsm.FsmVariables;
                if (variables == null) return String.Empty;
                System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance;
                List<string> summary = new List<string>();
                System.Reflection.PropertyInfo[] properties = variables.GetType().GetProperties(flags);
                for (int p = 0; p < properties.Length; p++)
                {
                    if (!properties[p].PropertyType.IsArray) continue;
                    Array array = properties[p].GetValue(variables, null) as Array;
                    if (array == null) continue;
                    for (int i = 0; i < array.Length; i++)
                    {
                        object variable = array.GetValue(i);
                        if (variable == null) continue;
                        Type type = variable.GetType();
                        object name = ReadReflectedMember(variable, "Name", flags);
                        if (name == null || String.IsNullOrEmpty(name.ToString())) continue;
                        object value = ReadReflectedMember(variable, "Value", flags);
                        string valueText = String.Empty;
                        if (value != null)
                        {
                            Type valueType = value.GetType();
                            if (valueType.IsPrimitive || valueType.IsEnum || value is string)
                                valueText = "=" + value.ToString();
                        }
                        summary.Add(name.ToString() + ":" + type.Name + valueText);
                        if (summary.Count >= 80) return String.Join(";", summary.ToArray());
                    }
                }
                return String.Join(";", summary.ToArray());
            }
            catch (Exception ex)
            {
                return "variable-dump-error:" + ex.GetType().Name;
            }
        }

        private static object ReadReflectedMember(object target, string name,
            System.Reflection.BindingFlags flags)
        {
            if (target == null) return null;
            Type type = target.GetType();
            System.Reflection.PropertyInfo property = type.GetProperty(name, flags);
            if (property != null)
            {
                try { return property.GetValue(target, null); } catch { }
            }
            System.Reflection.FieldInfo field = type.GetField(name, flags);
            if (field != null)
            {
                try { return field.GetValue(target); } catch { }
            }
            return null;
        }
        private static string GetHierarchyPath(Transform target)
        {
            if (target == null) return String.Empty;
            List<string> names = new List<string>();
            Transform current = target;
            int depth = 0;
            while (current != null && depth < 32)
            {
                names.Add(current.name);
                current = current.parent;
                depth++;
            }
            names.Reverse();
            return String.Join("/", names.ToArray());
        }
        private void UpdateLocalAnimation(float deltaTime, ulong localSteamId, Transform playerRoot)
        {
            if (playerRoot == null || playerRoot.gameObject == null ||
                !playerRoot.gameObject.activeInHierarchy)
            {
                _hasPlayerSample = false;
                return;
            }

            _animationTimer += deltaTime;
            _animationHeartbeat += deltaTime;
            if (_animationTimer < AnimationSendInterval)
                return;
            _animationTimer = 0f;

            float now = Time.realtimeSinceStartup;
            float speed = 0f;
            Vector3 position = playerRoot.position;
            if (_hasPlayerSample)
            {
                float elapsed = now - _lastPlayerSampleTime;
                if (elapsed > 0.001f && elapsed < 1.0f)
                {
                    Vector3 delta = position - _lastPlayerPosition;
                    speed = new Vector2(delta.x, delta.z).magnitude / elapsed;
                }
            }
            _lastPlayerPosition = position;
            _lastPlayerSampleTime = now;
            _hasPlayerSample = true;

            byte state = speed < 0.20f ? (byte)0 : (speed > 2.25f ? (byte)2 : (byte)1);
            CharacterController controller = playerRoot.GetComponent<CharacterController>();
            if (controller != null && controller.height < 1.35f && state != 0)
                state = 3;

            if (state == _lastSentAnimation && _animationHeartbeat < AnimationHeartbeat)
                return;

            _animationHeartbeat = 0f;
            _lastSentAnimation = state;
            _animationSequence = unchecked(_animationSequence + 1);
            if (_animationSequence == 0) _animationSequence = 1;

            try
            {
                byte[] payload;
                using (MemoryStream stream = new MemoryStream())
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    writer.Write(localSteamId);
                    writer.Write(_animationSequence);
                    writer.Write(state);
                    writer.Flush();
                    payload = stream.ToArray();
                }
                _send(AnimationFrame, payload, false);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Player animation state send failed: " + ex.Message);
            }
        }

        private void ApplyRemoteAnimations(Dictionary<ulong, string> members,
            ulong localSteamId, SummerLinkTransport transport)
        {
            foreach (KeyValuePair<ulong, byte> pair in _remoteAnimation)
            {
                ulong steamId = pair.Key;
                if (steamId == localSteamId || !members.ContainsKey(steamId))
                    continue;

                GameObject model = transport.GetPlayerModel(steamId);
                if (model == null)
                    continue;

                GameObject previousModel;
                byte previousState;
                bool modelChanged = !_lastRemoteModels.TryGetValue(steamId, out previousModel) ||
                    previousModel != model;
                bool stateChanged = !_lastAppliedAnimation.TryGetValue(steamId, out previousState) ||
                    previousState != pair.Value;
                if (!modelChanged && !stateChanged)
                    continue;

                _lastRemoteModels[steamId] = model;
                _lastAppliedAnimation[steamId] = pair.Value;
                if (!ApplyAnimationToModel(model, pair.Value) && !_loggedNoRemoteAnimation)
                {
                    _loggedNoRemoteAnimation = true;
                    Debug.LogWarning("[MSC Coop] O modelo do jogador remoto nao oferece animacoes compativeis.");
                }
            }

            List<ulong> departed = new List<ulong>();
            foreach (KeyValuePair<ulong, byte> pair in _remoteAnimation)
                if (!members.ContainsKey(pair.Key)) departed.Add(pair.Key);
            for (int i = 0; i < departed.Count; i++)
            {
                _remoteAnimation.Remove(departed[i]);
                _remoteAnimationSequence.Remove(departed[i]);
                _lastRemoteModels.Remove(departed[i]);
                _lastAppliedAnimation.Remove(departed[i]);
            }
        }

        private static bool ApplyAnimationToModel(GameObject model, byte state)
        {
            bool applied = false;
            float speed = state == 2 ? 2.0f : (state == 1 ? 1.0f : 0.0f);

            Animator[] animators = model.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                Animator animator = animators[i];
                if (animator == null) continue;
                if (!animator.enabled) animator.enabled = true;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                AnimatorControllerParameter[] parameters = animator.parameters;
                bool driven = false;
                for (int p = 0; p < parameters.Length; p++)
                {
                    AnimatorControllerParameter parameter = parameters[p];
                    string name = parameter.name.ToLowerInvariant();
                    if (parameter.type == AnimatorControllerParameterType.Float &&
                        (name == "speed" || name == "movespeed" || name == "movement" || name == "velocity"))
                    {
                        animator.SetFloat(parameter.name, speed);
                        driven = true;
                    }
                    else if (parameter.type == AnimatorControllerParameterType.Bool)
                    {
                        if (name == "iswalking" || name == "walking" || name == "walk")
                        {
                            animator.SetBool(parameter.name, state == 1);
                            driven = true;
                        }
                        else if (name == "isrunning" || name == "running" || name == "run" || name == "sprinting")
                        {
                            animator.SetBool(parameter.name, state == 2);
                            driven = true;
                        }
                        else if (name == "ismoving" || name == "moving")
                        {
                            animator.SetBool(parameter.name, state == 1 || state == 2 || state == 3);
                            driven = true;
                        }
                        else if (name == "isidle" || name == "idle")
                        {
                            animator.SetBool(parameter.name, state == 0);
                            driven = true;
                        }
                        else if (name == "iscrouching" || name == "crouching" || name == "crouch")
                        {
                            animator.SetBool(parameter.name, state == 3);
                            driven = true;
                        }
                    }
                }

                if (!driven && animator.runtimeAnimatorController != null)
                {
                    string desired = state == 2 ? "run" : (state == 1 ? "walk" :
                        (state == 3 ? "crouch" : "idle"));
                    int hash = Animator.StringToHash("Base Layer." + desired);
                    if (animator.HasState(0, hash))
                    {
                        animator.CrossFade(hash, 0.15f);
                        driven = true;
                    }
                }
                applied |= driven;
            }

            Animation[] animations = model.GetComponentsInChildren<Animation>(true);
            for (int i = 0; i < animations.Length; i++)
            {
                Animation animation = animations[i];
                if (animation == null) continue;
                if (!animation.enabled) animation.enabled = true;

                string desired = state == 2 ? "run" : (state == 1 ? "walk" :
                    (state == 3 ? "crouch" : "stand"));
                string match = FindAnimationClip(animation, desired);
                if (String.IsNullOrEmpty(match) && state == 0)
                    match = FindAnimationClip(animation, "idle");
                if (String.IsNullOrEmpty(match) && state == 3)
                    match = FindAnimationClip(animation, "walk");
                if (String.IsNullOrEmpty(match) && state == 2)
                    match = FindAnimationClip(animation, "walk");
                if (String.IsNullOrEmpty(match))
                    continue;

                AnimationState clip = animation[match];
                if (clip != null)
                {
                    clip.speed = speed > 0f ? speed : 1f;
                    if (!animation.IsPlaying(match))
                        animation.CrossFade(match, 0.15f);
                    applied = true;
                }
            }
            return applied;
        }

        private static string FindAnimationClip(Animation animation, string token)
        {
            if (animation == null || String.IsNullOrEmpty(token)) return null;
            foreach (AnimationState state in animation)
            {
                if (state == null) continue;
                if (state.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return state.name;
            }
            return null;
        }

        private void UpdateBoatAudio(float deltaTime, ulong localSteamId)
        {
            _audioTimer += deltaTime;
            if (_audioTimer < BoatAudioSendInterval)
                return;
            _audioTimer = 0f;
            _remoteHoistSequence.Clear();
            _hoistUsageFsm = null;
            _hoistAngle = null;
            _hoistArm = null;
            _hoistResolveTimer = 0f;
            _hoistSendTimer = 0f;
            _hasSentHoistAngle = false;
            _foodDiagnosticsDone = false;

            GameObject boat = GameObject.Find("BOAT");
            if (boat == null)
            {
                if (!_loggedNoBoat) _loggedNoBoat = true;
                return;
            }

            AudioSource[] sources = boat.GetComponentsInChildren<AudioSource>(true);
            _audioSeenThisScan.Clear();

            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource source = sources[i];
                if (source == null || source.clip == null)
                    continue;

                string path = GetRelativePath(boat.transform, source.transform);
                if (String.IsNullOrEmpty(path)) continue;
                AudioSource[] same = source.gameObject.GetComponents<AudioSource>();
                int componentIndex = FindReferenceIndex(same, source);
                if (componentIndex < 0) continue;
                string key = path + "#" + componentIndex.ToString();
                _audioSeenThisScan.Add(key);

                ulong owner;
                if (_boatAudioOwners.TryGetValue(key, out owner) && owner != localSteamId)
                    continue;

                if (!source.enabled || !source.isPlaying || source.mute || source.volume <= 0.001f)
                    continue;

                LocalAudioTrack track;
                if (!_localAudioTracks.TryGetValue(key, out track))
                {
                    track = new LocalAudioTrack();
                    track.Source = source;
                    track.Path = path;
                    track.ComponentIndex = componentIndex;
                    track.ClipName = source.clip.name;
                    _localAudioTracks[key] = track;
                }
                track.Source = source;
                track.ClipName = source.clip.name;
                SendBoatAudio(localSteamId, path, componentIndex, source.clip.name, true,
                    source.time, source.pitch, source.volume, source.loop, source.spatialBlend);
                _boatAudioOwners[key] = localSteamId;
            }

            List<string> stopped = new List<string>();
            foreach (KeyValuePair<string, LocalAudioTrack> pair in _localAudioTracks)
            {
                LocalAudioTrack track = pair.Value;
                if (track == null || track.Source == null || !track.Source.isPlaying)
                {
                    if (_boatAudioOwners.ContainsKey(pair.Key) && _boatAudioOwners[pair.Key] == localSteamId)
                    {
                        SendBoatAudio(localSteamId, track == null ? String.Empty : track.Path,
                            track == null ? 0 : track.ComponentIndex,
                            track == null ? String.Empty : track.ClipName,
                            false, 0f, 1f, 0f, false, 1f);
                        _boatAudioOwners.Remove(pair.Key);
                    }
                    stopped.Add(pair.Key);
                }
            }
            for (int i = 0; i < stopped.Count; i++)
                _localAudioTracks.Remove(stopped[i]);
        }

        private void SendBoatAudio(ulong ownerSteamId, string path, int componentIndex, string clipName,
            bool playing, float time, float pitch, float volume, bool loop, float spatialBlend)
        {
            if (String.IsNullOrEmpty(path) || path.Length > 512 ||
                String.IsNullOrEmpty(clipName) || clipName.Length > 128)
                return;

            try
            {
                byte[] payload;
                using (MemoryStream stream = new MemoryStream())
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    writer.Write(ownerSteamId);
                    writer.Write(path);
                    writer.Write(componentIndex);
                    writer.Write(clipName);
                    writer.Write(playing);
                    writer.Write(time);
                    writer.Write(pitch);
                    writer.Write(volume);
                    writer.Write(loop);
                    writer.Write(spatialBlend);
                    writer.Flush();
                    payload = stream.ToArray();
                }
                _send(BoatAudioFrame, payload, !playing);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Boat audio state send failed: " + ex.Message);
            }
        }

        private void ApplyBoatAudio(ulong ownerSteamId, string path, int componentIndex,
            string clipName, bool playing, float time, float pitch, float volume, bool loop, float spatialBlend)
        {
            GameObject boat = GameObject.Find("BOAT");
            if (boat == null) return;

            string key = path + "#" + componentIndex.ToString();
            AudioSource source;
            if (!_remoteAudioSources.TryGetValue(key, out source) || source == null)
            {
                Transform target = FindRelativePath(boat.transform, path);
                if (target == null)
                {
                    Debug.LogWarning("[MSC Coop] Boat audio target not found: " + path);
                    return;
                }
                AudioSource[] same = target.GetComponents<AudioSource>();
                if (componentIndex < same.Length)
                    source = same[componentIndex];
                else
                {
                    source = target.gameObject.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.spatialBlend = 1f;
                }
                _remoteAudioSources[key] = source;
            }
            if (source == null) return;

            _boatAudioOwners[key] = ownerSteamId;
            _applyingRemoteAudio = true;
            try
            {
                if (!playing)
                {
                    if (source.isPlaying) source.Stop();
                    _boatAudioOwners.Remove(key);
                    _localAudioTracks.Remove(key);
                    return;
                }

                AudioClip clip = source.clip;
                if (clip == null || !String.Equals(clip.name, clipName, StringComparison.Ordinal))
                {
                    clip = FindAudioClip(clipName);
                    if (clip != null) source.clip = clip;
                }
                if (source.clip == null)
                {
                    Debug.LogWarning("[MSC Coop] Boat audio clip not found locally: " + clipName);
                    return;
                }

                source.enabled = true;
                source.mute = false;
                source.loop = loop;
                source.volume = Mathf.Clamp01(volume);
                source.pitch = Mathf.Clamp(pitch, -3f, 3f);
                source.spatialBlend = Mathf.Clamp01(spatialBlend);
                if (!source.isPlaying)
                {
                    if (source.clip.length > 0.01f)
                        source.time = Mathf.Clamp(time, 0f, Mathf.Max(0f, source.clip.length - 0.01f));
                    source.Play();
                }
                else if (source.clip.length > 0.01f)
                {
                    float targetTime = Mathf.Clamp(time, 0f, Mathf.Max(0f, source.clip.length - 0.01f));
                    if (Mathf.Abs(source.time - targetTime) > AudioDriftCorrection)
                        source.time = targetTime;
                }
            }
            finally
            {
                _applyingRemoteAudio = false;
            }
        }

        private AudioClip FindAudioClip(string clipName)
        {
            AudioClip cached;
            if (_audioClips.TryGetValue(clipName, out cached) && cached != null)
                return cached;

            UnityEngine.Object[] objects = Resources.FindObjectsOfTypeAll(typeof(AudioClip));
            for (int i = 0; i < objects.Length; i++)
            {
                AudioClip clip = objects[i] as AudioClip;
                if (clip != null && String.Equals(clip.name, clipName, StringComparison.Ordinal))
                {
                    _audioClips[clipName] = clip;
                    return clip;
                }
            }
            _audioClips[clipName] = null;
            return null;
        }

        private static string GetRelativePath(Transform root, Transform target)
        {
            if (root == null || target == null || (target != root && !target.IsChildOf(root)))
                return null;
            if (target == root) return String.Empty;

            List<string> parts = new List<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                parts.Add(current.GetSiblingIndex().ToString());
                current = current.parent;
            }
            parts.Reverse();
            return String.Join("/", parts.ToArray());
        }

        private static Transform FindRelativePath(Transform root, string path)
        {
            if (root == null) return null;
            if (String.IsNullOrEmpty(path)) return root;
            string[] parts = path.Split('/');
            Transform current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                int index;
                if (!Int32.TryParse(parts[i], out index) || index < 0 || index >= current.childCount)
                    return null;
                current = current.GetChild(index);
            }
            return current;
        }

        private static int FindReferenceIndex(Component[] components, Component target)
        {
            if (components == null || target == null) return -1;
            for (int i = 0; i < components.Length; i++)
                if (components[i] == target) return i;
            return -1;
        }

        private static bool IsNewerSequence(uint value, uint previous)
        {
            return value != previous && unchecked((int)(value - previous)) > 0;
        }
    }
}
