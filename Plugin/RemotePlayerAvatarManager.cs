using System;
using System.Collections.Generic;
using MscCoop.Protocol;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Renders one independent remote character replica per Steam identity.
    /// The source model is cloned locally; only pose, animation state and skin ID travel over the network.
    /// </summary>
    internal sealed class RemotePlayerAvatarManager
    {
        private sealed class Replica
        {
            public GameObject Root;
            public Animator[] Animators = new Animator[0];
            public Animation[] LegacyAnimations = new Animation[0];
            public Vector3 TargetPosition;
            public Quaternion TargetRotation = Quaternion.identity;
            public byte AnimationState;
            public byte SkinId = 255;
            public byte AppliedSkinId = 255;
            public float NextSkinRetry;
            public bool RealModel;
        }

        private readonly Dictionary<ulong, Replica> _replicas = new Dictionary<ulong, Replica>();
        private readonly List<ulong> _remove = new List<ulong>();
        public int Count { get { return _replicas.Count; } }
        public string Status { get; private set; }

        public RemotePlayerAvatarManager()
        {
            Status = "No remote players.";
        }

        public void Update(
            Transform localPlayerRoot,
            IDictionary<ulong, PlayerStatePayload> states,
            IDictionary<ulong, float> lastSeen,
            ulong localSteamId,
            float deltaTime)
        {
            _remove.Clear();
            foreach (KeyValuePair<ulong, Replica> pair in _replicas)
            {
                float seen;
                if (states == null || !states.ContainsKey(pair.Key) ||
                    lastSeen == null || !lastSeen.TryGetValue(pair.Key, out seen) ||
                    Time.realtimeSinceStartup - seen > 12f)
                    _remove.Add(pair.Key);
            }
            for (int i = 0; i < _remove.Count; i++)
                DestroyReplica(_remove[i]);

            if (states == null)
            {
                Status = "No remote player states.";
                return;
            }

            int visible = 0;
            foreach (KeyValuePair<ulong, PlayerStatePayload> pair in states)
            {
                ulong steamId = pair.Key;
                if (steamId == 0 || steamId == localSteamId || pair.Value == null)
                    continue;

                float seen;
                if (lastSeen == null || !lastSeen.TryGetValue(steamId, out seen) ||
                    Time.realtimeSinceStartup - seen > 12f)
                    continue;

                Replica replica;
                if (!_replicas.TryGetValue(steamId, out replica) || replica.Root == null)
                {
                    replica = CreateReplica(localPlayerRoot, pair.Value);
                    if (replica == null) continue;
                    _replicas[steamId] = replica;
                }

                PlayerStatePayload state = pair.Value;
                replica.TargetPosition = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                replica.TargetRotation = new Quaternion(state.RotationX, state.RotationY, state.RotationZ, state.RotationW);
                replica.AnimationState = state.AnimationState;
                if (replica.SkinId != state.SkinId)
                {
                    replica.SkinId = state.SkinId;
                    replica.AppliedSkinId = 255;
                    replica.NextSkinRetry = 0f;
                }
                Apply(replica, deltaTime);
                visible++;
            }
            Status = visible + " remote player(s) visible.";
        }

        public void Remove(ulong steamId)
        {
            DestroyReplica(steamId);
        }

        public void Clear()
        {
            List<ulong> ids = new List<ulong>(_replicas.Keys);
            for (int i = 0; i < ids.Count; i++)
                DestroyReplica(ids[i]);
            Status = "Remote player replicas cleared.";
        }

        private Replica CreateReplica(Transform sourceRoot, PlayerStatePayload state)
        {
            Replica replica = new Replica();
            GameObject holder = new GameObject("MSC_COOP_REMOTE_" + state.PlayerSteamId);
            holder.SetActive(false);
            replica.Root = holder;

            try
            {
                if (sourceRoot != null && sourceRoot.gameObject != null)
                {
                    Renderer[] sourceRenderers = sourceRoot.GetComponentsInChildren<Renderer>(true);
                    int meshCount = 0;
                    for (int i = 0; i < sourceRenderers.Length; i++)
                        if (sourceRenderers[i] is MeshRenderer || sourceRenderers[i] is SkinnedMeshRenderer)
                            meshCount++;

                    if (meshCount > 0)
                    {
                        GameObject clone = UnityEngine.Object.Instantiate(sourceRoot.gameObject) as GameObject;
                        if (clone != null)
                        {
                            clone.SetActive(false);
                            clone.name = "RemoteCharacterVisual_" + state.PlayerSteamId;
                            clone.transform.SetParent(holder.transform, false);
                            clone.transform.localPosition = Vector3.zero;
                            clone.transform.localRotation = Quaternion.identity;
                            clone.transform.localScale = sourceRoot.localScale;

                            MonoBehaviour[] scripts = clone.GetComponentsInChildren<MonoBehaviour>(true);
                            for (int i = 0; i < scripts.Length; i++)
                                if (scripts[i] != null) scripts[i].enabled = false;

                            Camera[] cameras = clone.GetComponentsInChildren<Camera>(true);
                            for (int i = 0; i < cameras.Length; i++)
                                if (cameras[i] != null) cameras[i].enabled = false;
                            AudioListener[] listeners = clone.GetComponentsInChildren<AudioListener>(true);
                            for (int i = 0; i < listeners.Length; i++)
                                if (listeners[i] != null) listeners[i].enabled = false;
                            AudioSource[] audio = clone.GetComponentsInChildren<AudioSource>(true);
                            for (int i = 0; i < audio.Length; i++)
                                if (audio[i] != null) audio[i].enabled = false;
                            Collider[] colliders = clone.GetComponentsInChildren<Collider>(true);
                            for (int i = 0; i < colliders.Length; i++)
                                if (colliders[i] != null) colliders[i].enabled = false;
                            CharacterController[] controllers = clone.GetComponentsInChildren<CharacterController>(true);
                            for (int i = 0; i < controllers.Length; i++)
                                if (controllers[i] != null) controllers[i].enabled = false;
                            Rigidbody[] bodies = clone.GetComponentsInChildren<Rigidbody>(true);
                            for (int i = 0; i < bodies.Length; i++)
                            {
                                if (bodies[i] == null) continue;
                                bodies[i].isKinematic = true;
                                bodies[i].useGravity = false;
                                bodies[i].detectCollisions = false;
                            }

                            Renderer[] renderers = clone.GetComponentsInChildren<Renderer>(true);
                            int visibleMeshes = 0;
                            for (int i = 0; i < renderers.Length; i++)
                            {
                                if (renderers[i] == null) continue;
                                if (renderers[i] is MeshRenderer || renderers[i] is SkinnedMeshRenderer)
                                {
                                    renderers[i].enabled = true;
                                    visibleMeshes++;
                                }
                            }
                            replica.Animators = clone.GetComponentsInChildren<Animator>(true);
                            replica.LegacyAnimations = clone.GetComponentsInChildren<Animation>(true);
                            for (int i = 0; i < replica.Animators.Length; i++)
                            {
                                if (replica.Animators[i] == null) continue;
                                replica.Animators[i].applyRootMotion = false;
                                replica.Animators[i].cullingMode = AnimatorCullingMode.AlwaysAnimate;
                            }
                            clone.SetActive(true);
                            replica.RealModel = visibleMeshes > 0;
                        }
                    }
                }

                if (!replica.RealModel)
                {
                    GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    capsule.name = "RemotePlayerFallback";
                    capsule.transform.SetParent(holder.transform, false);
                    capsule.transform.localScale = new Vector3(0.45f, 0.9f, 0.45f);
                    Collider collider = capsule.GetComponent<Collider>();
                    if (collider != null) collider.enabled = false;
                    Renderer renderer = capsule.GetComponent<Renderer>();
                    if (renderer != null) renderer.material.color = new Color(0.1f, 0.8f, 1f, 1f);
                    Status = "Using a debug capsule for Steam user " + state.PlayerSteamId;
                }

                SetLayer(holder.transform, 0);
                replica.Root.transform.position = new Vector3(state.PositionX, state.PositionY, state.PositionZ);
                replica.Root.transform.rotation = Quaternion.Euler(0f,
                    new Quaternion(state.RotationX, state.RotationY, state.RotationZ, state.RotationW).eulerAngles.y, 0f);
                replica.Root.SetActive(true);
                return replica;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Remote avatar " + state.PlayerSteamId + " failed: " + ex.Message);
                if (holder != null) UnityEngine.Object.Destroy(holder);
                return null;
            }
        }

        private static void Apply(Replica replica, float deltaTime)
        {
            if (replica == null || replica.Root == null) return;
            replica.Root.transform.position = Vector3.Lerp(replica.Root.transform.position,
                replica.TargetPosition, Mathf.Clamp01(deltaTime * 14f));
            Quaternion yaw = Quaternion.Euler(0f, replica.TargetRotation.eulerAngles.y, 0f);
            replica.Root.transform.rotation = Quaternion.Slerp(replica.Root.transform.rotation,
                yaw, Mathf.Clamp01(deltaTime * 12f));

            if (replica.RealModel && (replica.AppliedSkinId != replica.SkinId ||
                Time.realtimeSinceStartup >= replica.NextSkinRetry))
            {
                int changed = PlayerAppearance.Apply(replica.Root, replica.SkinId);
                if (changed > 0)
                {
                    replica.AppliedSkinId = replica.SkinId;
                    replica.NextSkinRetry = Single.MaxValue;
                }
                else
                {
                    replica.AppliedSkinId = 255;
                    replica.NextSkinRetry = Time.realtimeSinceStartup + 1f;
                }
            }

            float speed = replica.AnimationState == (byte)PlayerAnimationState.Running ? 2f :
                (replica.AnimationState == (byte)PlayerAnimationState.Walking ? 1f : 0f);
            string desired = speed >= 2f ? "run" : (speed > 0f ? "walk" : "idle");
            bool animatorDriven = false;
            for (int i = 0; i < replica.Animators.Length; i++)
            {
                Animator animator = replica.Animators[i];
                if (animator == null || !animator.enabled) continue;
                AnimatorControllerParameter[] parameters = animator.parameters;
                for (int p = 0; p < parameters.Length; p++)
                {
                    AnimatorControllerParameter parameter = parameters[p];
                    string n = parameter.name.ToLowerInvariant();
                    if (parameter.type == AnimatorControllerParameterType.Float &&
                        (n == "speed" || n == "movespeed" || n == "movement" || n == "velocity"))
                    {
                        animator.SetFloat(parameter.name, speed);
                        animatorDriven = true;
                    }
                    else if (parameter.type == AnimatorControllerParameterType.Bool &&
                        (n == "iswalking" || n == "walking" || n == "walk" ||
                         n == "isrunning" || n == "running" || n == "run" ||
                         n == "ismoving" || n == "moving" || n == "isidle" || n == "idle"))
                    {
                        bool on = (n == "iswalking" || n == "walking" || n == "walk")
                            ? replica.AnimationState == (byte)PlayerAnimationState.Walking
                            : ((n == "isrunning" || n == "running" || n == "run")
                                ? replica.AnimationState == (byte)PlayerAnimationState.Running
                                : ((n == "ismoving" || n == "moving")
                                    ? replica.AnimationState != (byte)PlayerAnimationState.Idle
                                    : replica.AnimationState == (byte)PlayerAnimationState.Idle));
                        animator.SetBool(parameter.name, on);
                        animatorDriven = true;
                    }
                    else if (parameter.type == AnimatorControllerParameterType.Int &&
                        (n == "movementstate" || n == "animstate"))
                    {
                        animator.SetInteger(parameter.name, replica.AnimationState);
                        animatorDriven = true;
                    }
                }
                if (!animatorDriven && animator.runtimeAnimatorController != null)
                {
                    int hash = Animator.StringToHash("Base Layer." + desired);
                    if (animator.HasState(0, hash))
                    {
                        animator.CrossFade(hash, 0.12f);
                        animatorDriven = true;
                    }
                }
            }

            if (!animatorDriven)
            {
                for (int i = 0; i < replica.LegacyAnimations.Length; i++)
                {
                    Animation animation = replica.LegacyAnimations[i];
                    if (animation == null) continue;
                    string match = null;
                    foreach (AnimationState state in animation)
                    {
                        if (state != null && state.name.IndexOf(desired, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            match = state.name;
                            break;
                        }
                    }
                    if (!String.IsNullOrEmpty(match) && !animation.IsPlaying(match))
                        animation.CrossFade(match, 0.12f);
                }
            }
        }

        private static void SetLayer(Transform root, int layer)
        {
            if (root == null) return;
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetLayer(root.GetChild(i), layer);
        }

        private void DestroyReplica(ulong steamId)
        {
            Replica replica;
            if (!_replicas.TryGetValue(steamId, out replica)) return;
            if (replica.Root != null) UnityEngine.Object.Destroy(replica.Root);
            _replicas.Remove(steamId);
        }
    }
}