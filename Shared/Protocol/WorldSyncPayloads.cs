using System;

namespace MscCoop.Protocol
{
    public enum PlayerAnimationState : byte
    {
        Idle = 0,
        Walking = 1,
        Running = 2
    }
    public enum NetworkEntityKind : byte
    {
        WorldObject = 1,
        MovableObject = 2,
        Vehicle = 3,
        VehiclePart = 4,
        Npc = 5,
        Player = 6
    }

    [Flags]
    public enum NetworkEntityFlags : byte
    {
        None = 0,
        Active = 1,
        Destroyed = 2,
        HasVelocity = 4,
        Kinematic = 8,
        InVehicle = 16,
        Interacting = 32
    }

    public enum EntityDespawnReason : byte
    {
        Destroyed = 1,
        Consumed = 2,
        SceneUnload = 3,
        Replaced = 4
    }

    public enum InteractionResultCode : byte
    {
        Accepted = 0,
        Rejected = 1,
        RevisionConflict = 2,
        NotAuthority = 3,
        EntityNotFound = 4,
        InvalidAction = 5
    }

    /// <summary>
    /// Authoritative, revisioned network state for one shared Unity entity.
    /// EntityId is assigned by the host; it is never a Unity instance ID.
    /// </summary>
    public sealed class EntityStatePayload
    {
        public const int EncodedLength = 74;

        public ulong EntityId;
        public uint Revision;
        public ulong AuthoritySteamId;
        public byte EntityKind;
        public byte Flags;

        public float PositionX;
        public float PositionY;
        public float PositionZ;

        public float RotationX;
        public float RotationY;
        public float RotationZ;
        public float RotationW;

        public float ScaleX = 1f;
        public float ScaleY = 1f;
        public float ScaleZ = 1f;
        public float VelocityX;
        public float VelocityY;
        public float VelocityZ;
    }

    /// <summary>
    /// Reliable host-issued spawn event for a dynamic prefab instance.
    /// PrefabKey is a semantic name resolved locally by the game; EntityId is session-scoped.
    /// </summary>
    public sealed class EntitySpawnPayload
    {
        public string PrefabKey;
        public EntityStatePayload InitialState;
    }

    /// <summary>
    /// Reliable host-issued despawn event. Revision is the final committed entity revision.
    /// </summary>
    public sealed class EntityDespawnPayload
    {
        public const int EncodedLength = 21;
        public ulong EntityId;
        public uint Revision;
        public ulong AuthoritySteamId;
        public byte Reason;
    }

    /// <summary>
    /// Request to perform an interaction against a shared entity.
    /// Requests are proposals; only the host commits and broadcasts state.
    /// </summary>
    public sealed class InteractionCommandPayload
    {
        public const int HeaderLength = 24;
        public const int MaximumDataLength = 96;

        public ulong CommandId;
        public ulong EntityId;
        public uint ExpectedRevision;
        public ushort ActionCode;
        public byte[] Data;
    }

    /// <summary>
    /// Host response to an interaction request.
    /// Accepted results carry the committed revision and optional canonical data.
    /// </summary>
    public sealed class InteractionResultPayload
    {
        public const int HeaderLength = 15;
        public const int MaximumDataLength = 96;

        public ulong CommandId;
        public byte ResultCode;
        public uint ResultingRevision;
        public byte[] Data;
    }
    /// <summary>
    /// A reliable PlayMaker transition tied to a host-assigned shared entity ID.
    /// EventId is unique per sender/session and used for deduplication.
    /// </summary>
    [Flags]
    public enum VehicleStateFlags : byte
    {
        None = 0,
        EngineRunning = 1,
        HandbrakeActive = 2,
        HasSteeringWheel = 4,
        BrakeLightsOn = 8
    }

    public sealed class VehicleWheelPayload
    {
        public float PivotLocalPositionX;
        public float PivotLocalPositionY;
        public float PivotLocalPositionZ;
        public float PivotLocalRotationX;
        public float PivotLocalRotationY;
        public float PivotLocalRotationZ;
        public float PivotLocalRotationW;
        public float ModelLocalPositionX;
        public float ModelLocalPositionY;
        public float ModelLocalPositionZ;
        public float ModelLocalRotationX;
        public float ModelLocalRotationY;
        public float ModelLocalRotationZ;
        public float ModelLocalRotationW;
        public float AngularVelocity;
        public float Steering;
        public float SuspensionCompression;
    }

    [Flags]
    public enum VehicleInputFlags : byte
    {
        None = 0,
        DriverActive = 1,
        StartEnginePressed = 2
    }

    public sealed class VehicleInputPayload
    {
        public const int FixedLength = 36;
        public ulong VehicleId;
        public uint Sequence;
        public byte Flags;
        public sbyte Gear;
        public float Throttle;
        public float Brake;
        public float Steering;
        public float Clutch;
        public float Handbrake;
    }

    public sealed class VehicleFsmEventPayload
    {
        public const int HeaderLength = 22;
        public const int MaximumPathBytes = 128;
        public const int MaximumEventBytes = 64;
        public const int MaximumStateBytes = 64;
        public const int MaximumEventDataBytes = 512;
        public ulong VehicleId;
        public uint Sequence;
        public ushort FsmIndex;
        public string FsmPath;
        public string EventName;
        public string StateName;
        public byte[] EventData;
    }

    /// <summary>
    /// Host-authoritative Satsuma snapshot. Body physics, wheel visuals and driveline
    /// state are sent together so the client never integrates a second copy of the car.
    /// </summary>
    public sealed class VehicleStatePayload
    {
        public const int HeaderLength = 16;
        public const int FixedLength = 120;
        public const int WheelLength = 68;
        public const int MaximumWheels = 6;

        public ulong VehicleId;
        public uint Sequence;
        public byte Flags;
        public sbyte Gear;

        public float PositionX;
        public float PositionY;
        public float PositionZ;
        public float RotationX;
        public float RotationY;
        public float RotationZ;
        public float RotationW;
        public float ScaleX = 1f;
        public float ScaleY = 1f;
        public float ScaleZ = 1f;
        public float VelocityX;
        public float VelocityY;
        public float VelocityZ;
        public float AngularVelocityX;
        public float AngularVelocityY;
        public float AngularVelocityZ;

        public float Rpm;
        public float Throttle;
        public float Brake;
        public float Steering;
        public float Clutch;
        public float Handbrake;

        public float SteeringWheelPositionX;
        public float SteeringWheelPositionY;
        public float SteeringWheelPositionZ;
        public float SteeringWheelRotationX;
        public float SteeringWheelRotationY;
        public float SteeringWheelRotationZ;
        public float SteeringWheelRotationW;

        public VehicleWheelPayload[] Wheels;
    }
    public sealed class VehiclePartStatePayload
    {
        public const int HeaderLength = 63;
        public const int MaximumPathBytes = 192;
        public const byte Active = 1;
        public const byte WorldPose = 2;
        public const byte Destroyed = 4;
        public ulong VehicleId;
        public uint Sequence;
        public uint PartId;
        public uint ParentPartId;
        public byte Flags;
        public string PartPath;
        public float PositionX;
        public float PositionY;
        public float PositionZ;
        public float RotationX;
        public float RotationY;
        public float RotationZ;
        public float RotationW;
        public float ScaleX;
        public float ScaleY;
        public float ScaleZ;
    }
    public sealed class SceneFsmEventPayload
    {
        public const int HeaderLength = 14;
        public const int MaximumPathBytes = 192;
        public const int MaximumEventBytes = 64;
        public const int MaximumStateBytes = 64;
        public const int MaximumEventDataBytes = 512;
        public uint Sequence;
        public ushort ComponentIndex;
        public string ObjectPath;
        public string EventName;
        public string StateName;
        public byte[] EventData;
    }
    public sealed class EntityFsmEventPayload
    {
        public const int HeaderLength = 23;
        public const int MaximumNameBytes = 64;
        public const int MaximumEventDataBytes = 512;

        public ulong EntityId;
        public ulong EventId;
        public byte ComponentIndex;
        public string FsmName;
        public string EventName;
        public byte[] EventData;
    }
}
