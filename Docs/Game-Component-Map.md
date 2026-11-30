# My Summer Car â€” static component map

Inspection date: 2026-11-28
Assembly: mysummercar_Data/Managed/Assembly-CSharp.dll
Game build: 20171487

These are static assembly findings. A field or method existing in the assembly does not prove it is populated or safe to call in every gameplay scene. Runtime validation is still required.

## Local player

### MA_PlayerControl
- trans : UnityEngine.Transform.
- IL in Awake calls Component.get_transform on this and stores the result in trans.
- Update reads trans.position and trans.rotation, and updates movement/rotation.
- This makes the component Transform the strongest current candidate for the local player root.
- MSC Coop 0.2.1/0.2.2 prefers active MA_PlayerControl component transforms, filtered relative to the active camera.

### MA_PlayerSpawnerControl
- Player : UnityEngine.GameObject.
- Update reads this reference and calls SetActive(true).
- Used as the second choice when no active MA_PlayerControl is discovered.

### MainCamera
- target : UnityEngine.Transform.
- Camera pose is the final fallback; camera transform is not automatically the body root.

## Dynamic objects and prefabs

### UniqueObjectManager
Fields:
- sceneObjects : UnityEngine.GameObject[]
- prefabs : UnityEngine.GameObject[]
- createdObjects : List<UnityEngine.GameObject>
- mgr : UniqueObjectManager

Methods:
- InstantiatePrefab(string, Vector3, Quaternion) : GameObject
- InstantiatePrefab(string) : GameObject
- FindPrefabWithName(string) : GameObject
- DestroyObject(GameObject) : void

Static IL inspection shows that the three-argument InstantiatePrefab resolves a prefab by name, instantiates it at the requested transform and registers the created GameObject in createdObjects. DestroyObject is the game-provided destruction path for a GameObject and works with the created-object list.

The prefab name is a semantic prefab key, not a unique instance ID. Two bottles can share the same prefab name; each instance therefore needs its own host-assigned NetworkEntityId. createdObjects is a runtime list. Its index must never be used as a cross-computer ID. Static scene objects need their own stable scene/path key.

MSC Coop 0.2.2 adds EntitySpawn and EntityDespawn codecs and connects them to the runtime bridge:
- Spawn = bounded prefab key + initial canonical EntityState.
- Despawn = entity ID + final revision + authority + reason.
The 0.2.2-dev bridge is wired to these runtime methods, but has not been validated in an active gameplay scene or across two computers.

## Vehicles

### CarController
Confirmed candidate fields:
- myTransform : Transform
- body : Rigidbody
- drivetrain : Drivetrain
- cardynamics : CarDynamics
- axles : Axles
- allWheels : Wheel[]
- brake, throttle, steering
- steerInput, brakeInput, throttleInput, clutchInput, handbrakeInput
- startEngineInput, velo, veloKmh, reverse

### CarDynamics
Confirmed candidate references:
- myTransform, body, carController, drivetrain, axles
- axisCarController, mouseCarcontroller, mobileCarController
- brakeLights, dashBoard, steeringWheel
- center-of-mass and force/inertia-related fields

Do not just replicate the car Transform. Vehicle sync needs one canonical physics authority, driver input commands, engine/transmission state, wheel state and correction/interpolation. This is not implemented yet.

## Integration plan

1. Validate the local player root in gameplay and capture rig/animation state.
2. Build a local map of static scene entities using semantic path/prefab keys, never list indexes or Unity instance IDs.
3. Connect reliable EntitySpawn/EntityDespawn events to UniqueObjectManager, authenticated to the host.
4. Connect EntityState snapshots/deltas to registered local GameObjects.
5. Connect actual PlayMaker/C# interactions for a single low-risk object, then tools, doors, items and parts.
6. Build host-authoritative vehicle controls and state for the Satsuma.
7. Add snapshots, late join, reconnect and safe persistence.

## Safety invariants

- Never use GetInstanceID() or array/list index as a network identity.
- Resolve a semantic prefab key locally; use EntityId to distinguish each instance.
- A client may not destroy or spawn an authoritative shared entity just by sending arbitrary state.
- All create/destroy events are authenticated and ordered/revisioned by the host.
- Never modify saves until a validated snapshot, backup and rollback path exist.

## Current runtime bridge boundary

- Host publishes dynamic objects from createdObjects; guest matches by prefab key and proximity or instantiates a local copy.
- Guest replica rigidbodies are kinematic while the host owns physics and sends transforms.
- Guest-side manipulation, ownership transfer and object-specific actions are not implemented; interaction codecs exist but are not connected to gameplay.
- Hierarchies containing player controllers or CarController/CarDynamics are excluded from this generic bridge.