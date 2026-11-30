using System;
using System.IO;
using MscCoop.Protocol;

internal static class ProtocolSmokeTests
{
    private static int _passed;

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception("FAILED: " + name);
        _passed++;
        Console.WriteLine("PASS: " + name);
    }

    private static void ExpectException(Action action, string name)
    {
        bool thrown = false;
        try { action(); }
        catch (InvalidDataException) { thrown = true; }
        catch (EndOfStreamException) { thrown = true; }
        Assert(thrown, name);
    }

    public static int Main()
    {
        HandshakePayload original = new HandshakePayload();
        original.ProtocolVersion = FrameCodec.CurrentProtocolVersion;
        original.Role = 1;
        original.GameBuild = 20171487;
        original.ModVersion = "0.2.5-dev";
        original.PlayerName = "Player One";

        byte[] handshakeBytes = ProtocolMessages.EncodeHandshake(original);
        HandshakePayload decoded = ProtocolMessages.DecodeHandshake(handshakeBytes);
        Assert(decoded.ProtocolVersion == original.ProtocolVersion, "handshake protocol version");
        Assert(decoded.GameBuild == original.GameBuild, "handshake game build");
        Assert(decoded.PlayerName == original.PlayerName, "handshake player name");
        Assert(decoded.ModVersion == original.ModVersion, "handshake mod version");

        ProtocolFrame sent = new ProtocolFrame();
        sent.ProtocolVersion = FrameCodec.CurrentProtocolVersion;
        sent.MessageType = (byte)MessageType.Handshake;
        sent.Flags = 0;
        sent.Sequence = 42;
        sent.Payload = handshakeBytes;

        MemoryStream transport = new MemoryStream();
        FrameCodec.WriteFrame(transport, sent);
        transport.Position = 0;

        ProtocolFrame received;
        Assert(FrameCodec.TryReadFrame(transport, out received), "frame is readable");
        Assert(received.Sequence == 42, "frame sequence");
        Assert(received.MessageType == (byte)MessageType.Handshake, "frame message type");
        Assert(received.Payload.Length == handshakeBytes.Length, "frame payload length");
        Assert((byte)MessageType.EntitySpawn == 16, "entity spawn message ID remains stable");
        Assert((byte)MessageType.EntityDespawn == 17, "entity despawn message ID remains stable");
        Assert((byte)MessageType.EntityState == 18, "entity state message ID remains stable");

        Assert((byte)MessageType.EntityFsmEvent == 19, "entity FSM event message ID remains stable");
        EntityFsmEventPayload fsmEvent = new EntityFsmEventPayload();
        fsmEvent.EntityId = 1001;
        fsmEvent.EventId = 77;
        fsmEvent.ComponentIndex = 2;
        fsmEvent.FsmName = "Use";
        fsmEvent.EventName = "PICKUP";
        fsmEvent.EventData = new byte[] { 9, 8, 7 };
        byte[] fsmEventBytes = ProtocolMessages.EncodeEntityFsmEvent(fsmEvent);
        EntityFsmEventPayload fsmEventDecoded = ProtocolMessages.DecodeEntityFsmEvent(fsmEventBytes);
        Assert(fsmEventDecoded.EntityId == fsmEvent.EntityId &&
            fsmEventDecoded.EventId == fsmEvent.EventId &&
            fsmEventDecoded.ComponentIndex == fsmEvent.ComponentIndex,
            "entity FSM event identity and component round trip");
        Assert(fsmEventDecoded.FsmName == fsmEvent.FsmName &&
            fsmEventDecoded.EventName == fsmEvent.EventName &&
            fsmEventDecoded.EventData.Length == 3 && fsmEventDecoded.EventData[2] == 7,
            "entity FSM event names round trip");
        Assert(fsmEventBytes.Length == EntityFsmEventPayload.HeaderLength +
            System.Text.Encoding.UTF8.GetByteCount(fsmEvent.FsmName) +
            System.Text.Encoding.UTF8.GetByteCount(fsmEvent.EventName) + fsmEvent.EventData.Length,
            "entity FSM event length is bounded and exact");

        ExpectException(delegate
        {
            EntityFsmEventPayload invalid = new EntityFsmEventPayload();
            invalid.EventId = 1;
            invalid.FsmName = "Use";
            invalid.EventName = "PICKUP";
            ProtocolMessages.EncodeEntityFsmEvent(invalid);
        }, "zero entity FSM event target rejected");

        ExpectException(delegate
        {
            EntityFsmEventPayload invalid = new EntityFsmEventPayload();
            invalid.EntityId = 1;
            invalid.EventId = 1;
            invalid.FsmName = String.Empty;
            invalid.EventName = "PICKUP";
            ProtocolMessages.EncodeEntityFsmEvent(invalid);
        }, "empty FSM name rejected");

        ExpectException(delegate
        {
            EntityFsmEventPayload invalid = new EntityFsmEventPayload();
            invalid.EntityId = 1;
            invalid.EventId = 1;
            invalid.FsmName = "Use";
            invalid.EventName = new String('E', 65);
            ProtocolMessages.EncodeEntityFsmEvent(invalid);
        }, "oversized FSM event name rejected");

        ExpectException(delegate
        {
            ProtocolMessages.DecodeEntityFsmEvent(new byte[EntityFsmEventPayload.HeaderLength]);
        }, "truncated entity FSM event rejected");

        byte[] invalidFsmUtf8 = new byte[] {
            1,0,0,0,0,0,0,0, 1,0,0,0,0,0,0,0, 0,
            1,0, 0xFF,
            1,0, (byte)'X'
        };
        ExpectException(delegate
        {
            ProtocolMessages.DecodeEntityFsmEvent(invalidFsmUtf8);
        }, "invalid UTF-8 in FSM event rejected");
        Assert((byte)MessageType.VehicleState == 20, "vehicle state message ID remains stable");
        VehicleStatePayload vehicle = new VehicleStatePayload();
        vehicle.VehicleId = 0x53415453554D4101UL;
        vehicle.Sequence = 1;
        vehicle.Flags = (byte)(VehicleStateFlags.EngineRunning | VehicleStateFlags.HasSteeringWheel);
        vehicle.Gear = 2;
        vehicle.PositionX = 10f;
        vehicle.PositionY = 2f;
        vehicle.PositionZ = -4f;
        vehicle.RotationW = 1f;
        vehicle.VelocityX = 5f;
        vehicle.Rpm = 3200f;
        vehicle.Throttle = 0.5f;
        vehicle.Brake = 0.1f;
        vehicle.Steering = 12f;
        vehicle.Clutch = 0.4f;
        vehicle.Handbrake = 0f;
        vehicle.SteeringWheelRotationW = 1f;
        vehicle.Wheels = new VehicleWheelPayload[4];
        for (int i = 0; i < vehicle.Wheels.Length; i++)
        {
            VehicleWheelPayload wheel = new VehicleWheelPayload();
            wheel.PivotLocalPositionX = (i < 2) ? -0.8f : 0.8f;
            wheel.PivotLocalPositionY = -0.3f;
            wheel.PivotLocalPositionZ = (i % 2 == 0) ? 1.1f : -1.1f;
            wheel.PivotLocalRotationW = 1f;
            wheel.ModelLocalRotationW = 1f;
            wheel.AngularVelocity = 12f + i;
            wheel.Steering = i < 2 ? 12f : 0f;
            vehicle.Wheels[i] = wheel;
        }
        byte[] vehicleBytes = ProtocolMessages.EncodeVehicleState(vehicle);
        VehicleStatePayload vehicleDecoded = ProtocolMessages.DecodeVehicleState(vehicleBytes);
        Assert(vehicleDecoded.VehicleId == vehicle.VehicleId &&
            vehicleDecoded.Sequence == vehicle.Sequence &&
            vehicleDecoded.Gear == vehicle.Gear &&
            vehicleDecoded.Wheels.Length == 4,
            "vehicle state body, drivetrain and wheel snapshot round trip");
        Assert(vehicleDecoded.PositionX == vehicle.PositionX &&
            vehicleDecoded.VelocityX == vehicle.VelocityX &&
            vehicleDecoded.Rpm == vehicle.Rpm &&
            vehicleDecoded.Steering == vehicle.Steering,
            "vehicle state transform and controls round trip");
        Assert(vehicleDecoded.Wheels[0].PivotLocalPositionX == vehicle.Wheels[0].PivotLocalPositionX &&
            vehicleDecoded.Wheels[3].AngularVelocity == vehicle.Wheels[3].AngularVelocity,
            "vehicle wheel visual state round trip");
        Assert(vehicleDecoded.Wheels[0].PivotLocalPositionX == vehicle.Wheels[0].PivotLocalPositionX &&
            vehicleDecoded.Wheels[0].ModelLocalRotationW == vehicle.Wheels[0].ModelLocalRotationW,
            "vehicle wheel pivot and rendered model transforms round trip");        Assert(vehicleBytes.Length == VehicleStatePayload.FixedLength +
            4 * VehicleStatePayload.WheelLength,
            "vehicle state packet has bounded wheel layout");

        ExpectException(delegate
        {
            VehicleStatePayload invalid = new VehicleStatePayload();
            invalid.VehicleId = 1;
            invalid.Sequence = 1;
            invalid.RotationW = 1f;
            invalid.SteeringWheelRotationW = 1f;
            invalid.Gear = 0;
            invalid.Wheels = new VehicleWheelPayload[7];
            ProtocolMessages.EncodeVehicleState(invalid);
        }, "vehicle state wheel count over six rejected");

        ExpectException(delegate
        {
            VehicleStatePayload invalid = new VehicleStatePayload();
            invalid.VehicleId = 1;
            invalid.Sequence = 1;
            invalid.Flags = 0;
            invalid.Gear = 0;
            invalid.RotationW = 1f;
            invalid.SteeringWheelRotationW = 1f;
            invalid.Wheels = new VehicleWheelPayload[0];
            invalid.Rpm = float.NaN;
            ProtocolMessages.EncodeVehicleState(invalid);
        }, "non-finite vehicle RPM rejected");

        ExpectException(delegate
        {
            ProtocolMessages.DecodeVehicleState(new byte[VehicleStatePayload.FixedLength - 1]);
        }, "truncated vehicle state rejected");

        byte[] invalidVehicleCount = ProtocolMessages.EncodeVehicleState(vehicle);
        invalidVehicleCount[14] = 7;
        ExpectException(delegate
        {
            ProtocolMessages.DecodeVehicleState(invalidVehicleCount);
        }, "vehicle state rejects impossible wheel count");
        Assert((byte)MessageType.VehicleInput == 21, "vehicle input message ID remains stable");
        VehicleInputPayload input = new VehicleInputPayload();
        input.VehicleId = vehicle.VehicleId;
        input.Sequence = 9;
        input.Flags = (byte)(VehicleInputFlags.DriverActive | VehicleInputFlags.StartEnginePressed);
        input.Gear = 2;
        input.Throttle = 0.7f;
        input.Brake = 0.1f;
        input.Steering = -23f;
        input.Clutch = 0.3f;
        input.Handbrake = 0f;
        VehicleInputPayload inputDecoded = ProtocolMessages.DecodeVehicleInput(ProtocolMessages.EncodeVehicleInput(input));
        Assert(inputDecoded.VehicleId == input.VehicleId && inputDecoded.Sequence == input.Sequence &&
            inputDecoded.Flags == input.Flags && inputDecoded.Steering == input.Steering,
            "vehicle guest control input round trip");
        Assert((byte)MessageType.VehicleFsmEvent == 22, "vehicle FSM event message ID remains stable");
        VehicleFsmEventPayload vehicleEvent = new VehicleFsmEventPayload();
        vehicleEvent.VehicleId = vehicle.VehicleId;
        vehicleEvent.Sequence = 10;
        vehicleEvent.FsmIndex = 1;
        vehicleEvent.FsmPath = "Engine/Starter";
        vehicleEvent.EventName = "START";
        vehicleEvent.StateName = "Starting";
        vehicleEvent.EventData = new byte[] { 1, 2, 3, 4 };
        VehicleFsmEventPayload vehicleEventDecoded = ProtocolMessages.DecodeVehicleFsmEvent(
            ProtocolMessages.EncodeVehicleFsmEvent(vehicleEvent));
        Assert(vehicleEventDecoded.FsmPath == vehicleEvent.FsmPath &&
            vehicleEventDecoded.EventName == vehicleEvent.EventName &&
            vehicleEventDecoded.StateName == vehicleEvent.StateName &&
            vehicleEventDecoded.EventData.Length == 4 &&
            vehicleEventDecoded.EventData[3] == 4,
            "vehicle PlayMaker event and extra variable data round trip");        Assert((byte)MessageType.VehiclePartState == 23, "vehicle part state message ID remains stable");
        VehiclePartStatePayload destroyedPart = new VehiclePartStatePayload();
        destroyedPart.VehicleId = vehicle.VehicleId;
        destroyedPart.Sequence = 2;
        destroyedPart.PartId = 0xAABBCCDD;
        destroyedPart.ParentPartId = UInt32.MaxValue;
        destroyedPart.Flags = VehiclePartStatePayload.Destroyed;
        destroyedPart.PartPath = "Body/Exhaust[1]";
        VehiclePartStatePayload destroyedDecoded = ProtocolMessages.DecodeVehiclePartState(
            ProtocolMessages.EncodeVehiclePartState(destroyedPart));
        Assert(destroyedDecoded.PartId == destroyedPart.PartId &&
            destroyedDecoded.Sequence == destroyedPart.Sequence &&
            destroyedDecoded.PartPath == destroyedPart.PartPath &&
            (destroyedDecoded.Flags & VehiclePartStatePayload.Destroyed) != 0,
            "Satsuma destroyed part tombstone round trip");

        ExpectException(delegate
        {
            VehiclePartStatePayload invalid = new VehiclePartStatePayload();
            invalid.VehicleId = vehicle.VehicleId;
            invalid.Sequence = 3;
            invalid.PartId = 0xAABBCCDE;
            invalid.ParentPartId = UInt32.MaxValue;
            invalid.Flags = VehiclePartStatePayload.Destroyed | VehiclePartStatePayload.Active;
            invalid.PartPath = "Body/Exhaust[1]";
            ProtocolMessages.EncodeVehiclePartState(invalid);
        }, "destroyed Satsuma part cannot be active");
        VehiclePartStatePayload partState = new VehiclePartStatePayload();
        partState.VehicleId = vehicle.VehicleId;
        partState.Sequence = 1;
        partState.PartId = 0xAABBCCDD;
        partState.ParentPartId = UInt32.MaxValue;
        partState.Flags = VehiclePartStatePayload.Active | VehiclePartStatePayload.WorldPose;
        partState.PartPath = "Body/Bonnet[2]";
        partState.PositionX = 2.5f;
        partState.PositionY = 1.2f;
        partState.PositionZ = -0.8f;
        partState.RotationW = 1f;
        partState.ScaleX = 1f;
        partState.ScaleY = 1f;
        partState.ScaleZ = 1f;
        byte[] partBytes = ProtocolMessages.EncodeVehiclePartState(partState);
        VehiclePartStatePayload partDecoded = ProtocolMessages.DecodeVehiclePartState(partBytes);
        Assert(partBytes.Length == VehiclePartStatePayload.HeaderLength + System.Text.Encoding.UTF8.GetByteCount(partState.PartPath) &&
            partDecoded.PartId == partState.PartId &&
            partDecoded.ParentPartId == UInt32.MaxValue &&
            partDecoded.Flags == partState.Flags && partDecoded.PartPath == partState.PartPath &&
            partDecoded.PositionX == partState.PositionX,
            "Satsuma part detached/world transform and activation round trip");
        ExpectException(delegate
        {
            VehiclePartStatePayload invalid = new VehiclePartStatePayload();
            invalid.VehicleId = 1;
            invalid.Sequence = 1;
            invalid.PartId = 1;
            invalid.ParentPartId = 1;
            invalid.RotationW = 1f;
            invalid.ScaleX = invalid.ScaleY = invalid.ScaleZ = 1f;
            ProtocolMessages.EncodeVehiclePartState(invalid);
        }, "Satsuma part cannot parent itself");        Assert((byte)MessageType.SceneFsmEvent == 24, "static scene FSM message ID remains stable");
        SceneFsmEventPayload sceneFsm = new SceneFsmEventPayload();
        sceneFsm.Sequence = 1;
        sceneFsm.ComponentIndex = 2;
        sceneFsm.ObjectPath = "House/Door[2]/DoorLeft[0]";
        sceneFsm.EventName = "OPEN";
        sceneFsm.StateName = "Open";
        sceneFsm.EventData = new byte[] { 1, 0, 0, 0, 42 };
        byte[] sceneFsmBytes = ProtocolMessages.EncodeSceneFsmEvent(sceneFsm);
        SceneFsmEventPayload sceneFsmDecoded = ProtocolMessages.DecodeSceneFsmEvent(sceneFsmBytes);
        Assert(sceneFsmDecoded.Sequence == sceneFsm.Sequence &&
            sceneFsmDecoded.ComponentIndex == sceneFsm.ComponentIndex &&
            sceneFsmDecoded.ObjectPath == sceneFsm.ObjectPath &&
            sceneFsmDecoded.EventName == sceneFsm.EventName &&
            sceneFsmDecoded.StateName == sceneFsm.StateName &&
            sceneFsmDecoded.EventData.Length == 5 &&
            sceneFsmDecoded.EventData[4] == 42,
            "static door FSM event and variable snapshot round trip");

        SceneFsmEventPayload sceneState = new SceneFsmEventPayload();
        sceneState.Sequence = 2;
        sceneState.ObjectPath = "House/Door[2]/DoorLeft[0]";
        sceneState.EventName = String.Empty;
        sceneState.StateName = "Open";
        sceneState.EventData = new byte[] { 7 };
        SceneFsmEventPayload sceneStateDecoded = ProtocolMessages.DecodeSceneFsmEvent(
            ProtocolMessages.EncodeSceneFsmEvent(sceneState));
        Assert(sceneStateDecoded.EventName == String.Empty && sceneStateDecoded.StateName == "Open",
            "static FSM initial state snapshot without transition event");

        ExpectException(delegate
        {
            SceneFsmEventPayload invalid = new SceneFsmEventPayload();
            invalid.Sequence = 1;
            invalid.ObjectPath = "../outside";
            invalid.StateName = "Open";
            ProtocolMessages.EncodeSceneFsmEvent(invalid);
        }, "scene FSM path traversal rejected");

        ExpectException(delegate
        {
            SceneFsmEventPayload invalid = new SceneFsmEventPayload();
            invalid.Sequence = 1;
            invalid.ObjectPath = "House/Door";
            invalid.StateName = String.Empty;
            ProtocolMessages.EncodeSceneFsmEvent(invalid);
        }, "empty static FSM state rejected");
        long clock = 638000000000000000L;
        Assert(ProtocolMessages.DecodeHeartbeat(ProtocolMessages.EncodeHeartbeat(clock)) == clock,
            "heartbeat round trip");

        PlayerStatePayload player = new PlayerStatePayload();
        player.PlayerSteamId = 76561198381279521UL;
        player.PositionX = 12.5f;
        player.PositionY = 3.25f;
        player.PositionZ = -8.75f;
        player.RotationX = 0f;
        player.RotationY = 0.7071067f;
        player.RotationZ = 0f;
        player.RotationW = 0.7071067f;
        player.VelocityX = 1.5f;
        player.VelocityY = 0f;
        player.VelocityZ = -2.25f;
        player.Flags = (byte)(PlayerStateFlags.HasPlayerRootPose | PlayerStateFlags.Walking);
        player.AnimationState = 2;
        player.SkinId = 3;

        Assert((byte)PlayerStateFlags.HasPlayerRootPose != (byte)PlayerStateFlags.HasCameraPose, "player root and camera pose flags are distinct");
        byte[] playerBytes = ProtocolMessages.EncodePlayerState(player);
        PlayerStatePayload playerDecoded = ProtocolMessages.DecodePlayerState(playerBytes);
        Assert(playerBytes.Length == PlayerStatePayload.EncodedLength, "player state fixed payload length");
        Assert(playerDecoded.PlayerSteamId == player.PlayerSteamId && playerDecoded.PositionX == player.PositionX && playerDecoded.PositionY == player.PositionY &&
            playerDecoded.PositionZ == player.PositionZ, "player state position round trip");
        Assert(playerDecoded.RotationY == player.RotationY && playerDecoded.RotationW == player.RotationW,
            "player state rotation round trip");
        Assert(playerDecoded.VelocityX == player.VelocityX && playerDecoded.VelocityZ == player.VelocityZ,
            "player state velocity round trip");
        Assert(playerDecoded.Flags == player.Flags && playerDecoded.AnimationState == player.AnimationState &&
            playerDecoded.SkinId == player.SkinId,
            "player state flags round trip");

        ExpectException(delegate
        {
            PlayerStatePayload invalid = new PlayerStatePayload();
            invalid.RotationW = 1f;
            ProtocolMessages.EncodePlayerState(invalid);
        }, "zero player Steam ID rejected");
        ExpectException(delegate
        {
            ProtocolMessages.DecodePlayerState(new byte[PlayerStatePayload.EncodedLength - 1]);
        }, "truncated player state rejected");

        ExpectException(delegate
        {
            PlayerStatePayload invalid = new PlayerStatePayload();
            invalid.PlayerSteamId = 1;
            invalid.PositionX = Single.NaN;
            invalid.RotationW = 1f;
            ProtocolMessages.EncodePlayerState(invalid);
        }, "non-finite player position rejected");

        ExpectException(delegate
        {
            PlayerStatePayload invalid = new PlayerStatePayload();
            invalid.PlayerSteamId = 1;
            invalid.RotationX = 0f;
            invalid.RotationY = 0f;
            invalid.RotationZ = 0f;
            invalid.RotationW = 0f;
            ProtocolMessages.EncodePlayerState(invalid);
        }, "zero-length player quaternion rejected");

        ExpectException(delegate
        {
            PlayerStatePayload invalid = new PlayerStatePayload();
            invalid.PlayerSteamId = 1;
            invalid.PositionX = 100001f;
            invalid.RotationW = 1f;
            ProtocolMessages.EncodePlayerState(invalid);
        }, "out-of-range player position rejected");

        EntityStatePayload entity = new EntityStatePayload();
        entity.EntityId = 1001;
        entity.Revision = 7;
        entity.AuthoritySteamId = 76561198381279521UL;
        entity.EntityKind = (byte)NetworkEntityKind.MovableObject;
        entity.Flags = (byte)(NetworkEntityFlags.Active | NetworkEntityFlags.HasVelocity);
        entity.PositionX = -14.25f;
        entity.PositionY = 2.0f;
        entity.PositionZ = 55.5f;
        entity.RotationX = 0f;
        entity.RotationY = 0f;
        entity.RotationZ = 0f;
        entity.RotationW = 1f;
        entity.ScaleX = 1.25f;
        entity.ScaleY = 0.75f;
        entity.ScaleZ = 2.0f;
        entity.VelocityX = 0.25f;
        entity.VelocityY = 0f;
        entity.VelocityZ = -1.5f;

        byte[] entityBytes = ProtocolMessages.EncodeEntityState(entity);
        EntityStatePayload entityDecoded = ProtocolMessages.DecodeEntityState(entityBytes);
        Assert(entityBytes.Length == EntityStatePayload.EncodedLength, "entity state fixed payload length");
        Assert(entityDecoded.EntityId == entity.EntityId && entityDecoded.Revision == entity.Revision,
            "entity identity and revision round trip");
        Assert(entityDecoded.AuthoritySteamId == entity.AuthoritySteamId &&
            entityDecoded.EntityKind == entity.EntityKind && entityDecoded.Flags == entity.Flags,
            "entity authority and kind round trip");
        Assert(entityDecoded.PositionX == entity.PositionX && entityDecoded.RotationW == entity.RotationW &&
            entityDecoded.VelocityZ == entity.VelocityZ &&
            entityDecoded.ScaleX == entity.ScaleX && entityDecoded.ScaleY == entity.ScaleY && entityDecoded.ScaleZ == entity.ScaleZ,
            "entity transform and scale round trip");

        ExpectException(delegate
        {
            EntityStatePayload invalid = new EntityStatePayload();
            invalid.EntityId = 0;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = 76561198381279521UL;
            invalid.EntityKind = (byte)NetworkEntityKind.Vehicle;
            invalid.RotationW = 1f;
            ProtocolMessages.EncodeEntityState(invalid);
        }, "zero entity ID rejected");

        ExpectException(delegate
        {
            EntityStatePayload invalid = new EntityStatePayload();
            invalid.EntityId = 1;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = 0;
            invalid.EntityKind = (byte)NetworkEntityKind.Vehicle;
            invalid.RotationW = 1f;
            ProtocolMessages.EncodeEntityState(invalid);
        }, "entity without authority rejected");

        ExpectException(delegate
        {
            EntityStatePayload invalid = new EntityStatePayload();
            invalid.EntityId = 1;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = 76561198381279521UL;
            invalid.EntityKind = 99;
            invalid.RotationW = 1f;
            ProtocolMessages.EncodeEntityState(invalid);
        }, "unknown entity kind rejected");

        ExpectException(delegate
        {
            EntityStatePayload invalid = new EntityStatePayload();
            invalid.EntityId = 1;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = 76561198381279521UL;
            invalid.EntityKind = (byte)NetworkEntityKind.MovableObject;
            invalid.RotationW = 1f;
            invalid.ScaleX = 0f;
            ProtocolMessages.EncodeEntityState(invalid);
        }, "zero entity scale rejected");

        ExpectException(delegate
        {
            EntityStatePayload invalid = new EntityStatePayload();
            invalid.EntityId = 1;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = 76561198381279521UL;
            invalid.EntityKind = (byte)NetworkEntityKind.MovableObject;
            invalid.RotationW = 1f;
            invalid.ScaleY = Single.NaN;
            ProtocolMessages.EncodeEntityState(invalid);
        }, "non-finite entity scale rejected");
        ExpectException(delegate
        {
            ProtocolMessages.DecodeEntityState(new byte[EntityStatePayload.EncodedLength - 1]);
        }, "truncated entity state rejected");

        EntitySpawnPayload spawn = new EntitySpawnPayload();
        spawn.PrefabKey = "BeerBottle";
        spawn.InitialState = entity;
        byte[] spawnBytes = ProtocolMessages.EncodeEntitySpawn(spawn);
        EntitySpawnPayload spawnDecoded = ProtocolMessages.DecodeEntitySpawn(spawnBytes);
        Assert(spawnDecoded.PrefabKey == spawn.PrefabKey &&
            spawnDecoded.InitialState.EntityId == entity.EntityId,
            "entity spawn prefab identity and initial state round trip");
        Assert(spawnBytes.Length == 2 + System.Text.Encoding.UTF8.GetByteCount(spawn.PrefabKey) +
            EntityStatePayload.EncodedLength, "entity spawn bounded payload length");

        ExpectException(delegate
        {
            EntitySpawnPayload invalid = new EntitySpawnPayload();
            invalid.PrefabKey = String.Empty;
            invalid.InitialState = entity;
            ProtocolMessages.EncodeEntitySpawn(invalid);
        }, "empty entity spawn prefab key rejected");

        ExpectException(delegate
        {
            EntitySpawnPayload invalid = new EntitySpawnPayload();
            invalid.PrefabKey = new String('A', 65);
            invalid.InitialState = entity;
            ProtocolMessages.EncodeEntitySpawn(invalid);
        }, "oversized entity spawn prefab key rejected");

        ExpectException(delegate
        {
            ProtocolMessages.DecodeEntitySpawn(new byte[] { 1, 0, 65 });
        }, "truncated entity spawn rejected");

        EntityDespawnPayload despawn = new EntityDespawnPayload();
        despawn.EntityId = entity.EntityId;
        despawn.Revision = entity.Revision + 1;
        despawn.AuthoritySteamId = entity.AuthoritySteamId;
        despawn.Reason = (byte)EntityDespawnReason.Destroyed;
        byte[] despawnBytes = ProtocolMessages.EncodeEntityDespawn(despawn);
        EntityDespawnPayload despawnDecoded = ProtocolMessages.DecodeEntityDespawn(despawnBytes);
        Assert(despawnBytes.Length == EntityDespawnPayload.EncodedLength &&
            despawnDecoded.EntityId == despawn.EntityId &&
            despawnDecoded.Revision == despawn.Revision,
            "entity despawn identity and final revision round trip");
        Assert(despawnDecoded.AuthoritySteamId == despawn.AuthoritySteamId &&
            despawnDecoded.Reason == despawn.Reason,
            "entity despawn authority and reason round trip");

        ExpectException(delegate
        {
            EntityDespawnPayload invalid = new EntityDespawnPayload();
            invalid.EntityId = 0;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = entity.AuthoritySteamId;
            invalid.Reason = (byte)EntityDespawnReason.Destroyed;
            ProtocolMessages.EncodeEntityDespawn(invalid);
        }, "zero entity despawn ID rejected");

        ExpectException(delegate
        {
            EntityDespawnPayload invalid = new EntityDespawnPayload();
            invalid.EntityId = entity.EntityId;
            invalid.Revision = 1;
            invalid.AuthoritySteamId = entity.AuthoritySteamId;
            invalid.Reason = 99;
            ProtocolMessages.EncodeEntityDespawn(invalid);
        }, "unknown entity despawn reason rejected");

        ExpectException(delegate
        {
            ProtocolMessages.DecodeEntityDespawn(new byte[EntityDespawnPayload.EncodedLength - 1]);
        }, "truncated entity despawn rejected");

        InteractionCommandPayload command = new InteractionCommandPayload();
        command.CommandId = 9001;
        command.EntityId = 1001;
        command.ExpectedRevision = 7;
        command.ActionCode = 3;
        command.Data = new byte[] { 0x10, 0x20, 0x30, 0x40 };

        byte[] commandBytes = ProtocolMessages.EncodeInteractionCommand(command);
        InteractionCommandPayload commandDecoded = ProtocolMessages.DecodeInteractionCommand(commandBytes);
        Assert(commandBytes.Length == InteractionCommandPayload.HeaderLength + command.Data.Length,
            "interaction command bounded length");
        Assert(commandDecoded.CommandId == command.CommandId && commandDecoded.EntityId == command.EntityId,
            "interaction command identity round trip");
        Assert(commandDecoded.ExpectedRevision == command.ExpectedRevision &&
            commandDecoded.ActionCode == command.ActionCode, "interaction expected revision and action round trip");
        Assert(commandDecoded.Data.Length == command.Data.Length && commandDecoded.Data[2] == 0x30,
            "interaction command data round trip");

        ExpectException(delegate
        {
            InteractionCommandPayload invalid = new InteractionCommandPayload();
            invalid.CommandId = 1;
            invalid.EntityId = 2;
            invalid.ActionCode = 1;
            invalid.Data = new byte[InteractionCommandPayload.MaximumDataLength + 1];
            ProtocolMessages.EncodeInteractionCommand(invalid);
        }, "oversized interaction command rejected");

        ExpectException(delegate
        {
            ProtocolMessages.DecodeInteractionCommand(new byte[InteractionCommandPayload.HeaderLength + 1]);
        }, "interaction command with inconsistent data length rejected");

        InteractionResultPayload result = new InteractionResultPayload();
        result.CommandId = 9001;
        result.ResultCode = (byte)InteractionResultCode.Accepted;
        result.ResultingRevision = 8;
        result.Data = new byte[] { 0xAA, 0x55 };

        byte[] resultBytes = ProtocolMessages.EncodeInteractionResult(result);
        InteractionResultPayload resultDecoded = ProtocolMessages.DecodeInteractionResult(resultBytes);
        Assert(resultDecoded.CommandId == result.CommandId && resultDecoded.ResultCode == result.ResultCode,
            "interaction result status round trip");
        Assert(resultDecoded.ResultingRevision == result.ResultingRevision &&
            resultDecoded.Data.Length == 2 && resultDecoded.Data[0] == 0xAA,
            "interaction result committed revision and data round trip");

        ExpectException(delegate
        {
            InteractionResultPayload invalid = new InteractionResultPayload();
            invalid.CommandId = 3;
            invalid.ResultCode = (byte)InteractionResultCode.Accepted;
            invalid.ResultingRevision = 0;
            ProtocolMessages.EncodeInteractionResult(invalid);
        }, "accepted interaction without committed revision rejected");

        ExpectException(delegate
        {
            InteractionResultPayload invalid = new InteractionResultPayload();
            invalid.CommandId = 3;
            invalid.ResultCode = 99;
            ProtocolMessages.EncodeInteractionResult(invalid);
        }, "unknown interaction result rejected");

        NetworkEntityIdAllocator allocator = new NetworkEntityIdAllocator(0xA1B2C3D4);
        ulong allocatedOne = allocator.Allocate();
        ulong allocatedTwo = allocator.Allocate();
        NetworkEntityIdAllocator otherSessionAllocator = new NetworkEntityIdAllocator(0x10203040);
        ulong otherSessionId = otherSessionAllocator.Allocate();
        Assert(allocatedOne != allocatedTwo && allocatedTwo == allocatedOne + 1,
            "host entity IDs are unique and monotonic within a session");
        Assert((uint)(allocatedOne >> 32) == 0xA1B2C3D4 && allocatedOne != otherSessionId,
            "host entity IDs carry distinct session identity");

        EntityStateStore entityStore = new EntityStateStore();
        Assert(entityStore.TryApply(entity, entity.AuthoritySteamId) == EntityApplyResult.Applied,
            "entity state store accepts first authoritative state");
        Assert(entityStore.TryApply(entity, entity.AuthoritySteamId) == EntityApplyResult.DuplicateOrStale,
            "entity state store rejects duplicate revision");

        EntityStatePayload newerEntity = new EntityStatePayload();
        newerEntity.EntityId = entity.EntityId;
        newerEntity.Revision = entity.Revision + 1;
        newerEntity.AuthoritySteamId = entity.AuthoritySteamId;
        newerEntity.EntityKind = entity.EntityKind;
        newerEntity.Flags = entity.Flags;
        newerEntity.PositionX = 99f;
        newerEntity.RotationW = 1f;
        newerEntity.ScaleX = 1.5f;
        newerEntity.ScaleY = 0.5f;
        newerEntity.ScaleZ = 3f;
        Assert(entityStore.TryApply(newerEntity, entity.AuthoritySteamId) == EntityApplyResult.Applied,
            "entity state store accepts newer authoritative revision");

        EntityStatePayload storedEntity;
        Assert(entityStore.TryGet(entity.EntityId, out storedEntity) && storedEntity.PositionX == 99f &&
            storedEntity.Revision == newerEntity.Revision,
            "entity state store returns latest canonical state");
        Assert(entityStore.TryGet(entity.EntityId, out storedEntity) &&
            storedEntity.ScaleX == newerEntity.ScaleX && storedEntity.ScaleY == newerEntity.ScaleY &&
            storedEntity.ScaleZ == newerEntity.ScaleZ, "entity state store preserves scale in canonical snapshots");

        EntityStatePayload forgedEntity = new EntityStatePayload();
        forgedEntity.EntityId = entity.EntityId;
        forgedEntity.Revision = newerEntity.Revision + 1;
        forgedEntity.AuthoritySteamId = 76561190000000000UL;
        forgedEntity.EntityKind = (byte)NetworkEntityKind.MovableObject;
        forgedEntity.RotationW = 1f;
        Assert(entityStore.TryApply(forgedEntity, entity.AuthoritySteamId) == EntityApplyResult.WrongAuthority,
            "entity state store rejects state from non-authority peer");
        Assert(entityStore.TryGet(entity.EntityId, out storedEntity) && storedEntity.Revision == newerEntity.Revision,
            "rejected authority update leaves canonical state unchanged");
        EntityStatePayload transferredEntity = new EntityStatePayload();
        transferredEntity.EntityId = entity.EntityId;
        transferredEntity.Revision = newerEntity.Revision + 1;
        transferredEntity.AuthoritySteamId = 76561190000000000UL;
        transferredEntity.EntityKind = entity.EntityKind;
        transferredEntity.RotationW = 1f;
        transferredEntity.ScaleX = transferredEntity.ScaleY = transferredEntity.ScaleZ = 1f;
        Assert(entityStore.TryApply(transferredEntity, transferredEntity.AuthoritySteamId) == EntityApplyResult.Applied,
            "host-authorized entity ownership transfer is accepted by replica state store");

        EntityStatePayload invalidStoredState = new EntityStatePayload();
        invalidStoredState.EntityId = 2002;
        invalidStoredState.Revision = 1;
        invalidStoredState.AuthoritySteamId = entity.AuthoritySteamId;
        invalidStoredState.EntityKind = (byte)NetworkEntityKind.MovableObject;
        invalidStoredState.PositionX = Single.NaN;
        invalidStoredState.RotationW = 1f;
        Assert(entityStore.TryApply(invalidStoredState, entity.AuthoritySteamId) == EntityApplyResult.InvalidState,
            "entity state store validates payload before applying");
        Assert(entityStore.Remove(entity.EntityId) && entityStore.Count == 0,
            "entity state store removes despawned entity");
        entityStore.TryApply(newerEntity, entity.AuthoritySteamId);
        entityStore.Clear();
        Assert(entityStore.Count == 0, "entity state store clears on session teardown");
        InteractionCommandDeduplicator commandLedger = new InteractionCommandDeduplicator(3);
        Assert(commandLedger.TryRegister(76561198381279521UL, 1), "command ledger accepts first command");
        Assert(!commandLedger.TryRegister(76561198381279521UL, 1), "command ledger rejects duplicate command");
        Assert(commandLedger.TryRegister(76561190000000000UL, 1),
            "command ledger tracks separate peers independently");
        Assert(commandLedger.TryRegister(76561198381279521UL, 3),
            "command ledger advances the high-water mark");
        Assert(commandLedger.TryRegister(76561198381279521UL, 2),
            "command ledger accepts a new command arriving inside the reorder window");
        Assert(!commandLedger.TryRegister(76561198381279521UL, 2),
            "command ledger rejects a repeated out-of-order command");
        Assert(commandLedger.TryRegister(76561198381279521UL, 6),
            "command ledger advances beyond its sliding window");
        Assert(!commandLedger.TryRegister(76561198381279521UL, 3),
            "command ledger rejects commands older than its window");
        Assert(!commandLedger.TryRegister(0, 7) && !commandLedger.TryRegister(76561198381279521UL, 0),
            "command ledger rejects zero peer or command IDs");
        commandLedger.RemovePeer(76561198381279521UL);
        Assert(commandLedger.TryRegister(76561198381279521UL, 1),
            "command ledger resets one peer on session removal");
        commandLedger.Clear();
        Assert(commandLedger.TryRegister(76561190000000000UL, 1),
            "command ledger clears all peer windows");
        ulong leaseHost = 76561198381279521UL;
        ulong leasePeer = 76561190000000000UL;
        ulong leaseOtherPeer = 76561190000000001UL;
        EntityAuthorityLeaseStore leaseStore = new EntityAuthorityLeaseStore();
        Assert(!leaseStore.Register(0, 1, leaseHost) &&
            !leaseStore.Register(3001, 0, leaseHost) &&
            !leaseStore.Register(3001, 1, 0),
            "ownership lease rejects zero identity, revision or authority");
        Assert(leaseStore.Register(3001, 1, leaseHost) &&
            !leaseStore.Register(3001, 1, leaseHost),
            "ownership lease registers each host-owned entity once");

        EntityAuthoritySnapshot leaseSnapshot;
        Assert(leaseStore.TryTransfer(3001, leasePeer, 1, leaseHost,
            OwnershipTransferAction.Acquire, out leaseSnapshot) == OwnershipTransferResult.Granted,
            "ownership lease grants peer authority");
        Assert(leaseStore.TryGet(3001, out leaseSnapshot) && leaseSnapshot.Revision == 2,
            "ownership grant snapshot is readable");
        Assert(leaseStore.TryTransfer(3001, leaseOtherPeer, 0, leaseHost,
            OwnershipTransferAction.Acquire, out leaseSnapshot) == OwnershipTransferResult.NotAuthority,
            "zero revision wildcard cannot bypass current-authority ownership checks");
        Assert(leaseSnapshot.AuthoritySteamId == leasePeer && leaseSnapshot.Revision == 2,
            "ownership grant changes authority and increments revision");

        EntityStatePayload hostForgedState = new EntityStatePayload();
        hostForgedState.EntityId = 3001;
        hostForgedState.Revision = 3;
        hostForgedState.AuthoritySteamId = leaseHost;
        hostForgedState.EntityKind = (byte)NetworkEntityKind.MovableObject;
        hostForgedState.RotationW = 1f;
        Assert(leaseStore.TryApplyAuthoritativeState(hostForgedState) == EntityApplyResult.WrongAuthority,
            "previous host owner cannot publish while peer holds the lease");

        EntityStatePayload peerState = new EntityStatePayload();
        peerState.EntityId = 3001;
        peerState.Revision = 3;
        peerState.AuthoritySteamId = leasePeer;
        peerState.EntityKind = (byte)NetworkEntityKind.MovableObject;
        peerState.PositionX = 12f;
        peerState.RotationW = 1f;
        Assert(leaseStore.TryApplyAuthoritativeState(peerState) == EntityApplyResult.Applied,
            "current lease holder can publish newer object state");
        Assert(leaseStore.TryApplyAuthoritativeState(peerState) == EntityApplyResult.DuplicateOrStale,
            "ownership store rejects duplicate state revisions");

        Assert(leaseStore.TryTransfer(3001, leaseOtherPeer, 3, leaseHost,
            OwnershipTransferAction.Release, out leaseSnapshot) == OwnershipTransferResult.NotAuthority,
            "different peer cannot release another player's ownership");
        Assert(leaseStore.TryTransfer(3001, leasePeer, 2, leaseHost,
            OwnershipTransferAction.Release, out leaseSnapshot) == OwnershipTransferResult.RevisionConflict &&
            leaseSnapshot.Revision == 3,
            "stale release request returns current revision for retry");

        Assert(leaseStore.TryTransfer(3001, leasePeer, 3, leaseHost,
            OwnershipTransferAction.Release, out leaseSnapshot) == OwnershipTransferResult.Granted,
            "lease holder can release object back to host");
        Assert(leaseSnapshot.AuthoritySteamId == leaseHost && leaseSnapshot.Revision == 4,
            "release restores host authority and increments revision");
        peerState.Revision = 5;
        Assert(leaseStore.TryApplyAuthoritativeState(peerState) == EntityApplyResult.WrongAuthority,
            "released peer cannot continue sending object state");
        hostForgedState.Revision = 5;
        Assert(leaseStore.TryApplyAuthoritativeState(hostForgedState) == EntityApplyResult.Applied,
            "host can publish after reclaiming object");

        Assert(leaseStore.TryTransfer(3001, leasePeer, 5, leaseHost,
            OwnershipTransferAction.Acquire, out leaseSnapshot) == OwnershipTransferResult.Granted,
            "ownership can be acquired again after release");
        System.Collections.Generic.List<EntityAuthoritySnapshot> reclaimed =
            leaseStore.ReclaimPeer(leasePeer, leaseHost);
        Assert(reclaimed.Count == 1 && reclaimed[0].AuthoritySteamId == leaseHost &&
            reclaimed[0].Revision == 7,
            "disconnect reclamation returns peer-held entities to host");
        Assert(leaseStore.TryGet(3001, out leaseSnapshot) && leaseSnapshot.AuthoritySteamId == leaseHost,
            "reclaimed entity snapshot is canonical");
        Assert(leaseStore.TryTransfer(9999, leasePeer, 1, leaseHost,
            OwnershipTransferAction.Acquire, out leaseSnapshot) == OwnershipTransferResult.EntityNotFound,
            "ownership lease rejects unknown entities");
        Assert(leaseStore.Remove(3001) && leaseStore.Count == 0,
            "ownership lease removes despawned entities");
        leaseStore.Clear();
        Assert(leaseStore.Count == 0, "ownership lease clears on session teardown");
        transport.Position = transport.Length;
        Assert(!FrameCodec.TryReadFrame(transport, out received), "clean end of stream");

        byte[] invalidMagic = transport.ToArray();
        invalidMagic[0] = 0;
        ExpectException(delegate
        {
            FrameCodec.TryReadFrame(new MemoryStream(invalidMagic), out received);
        }, "invalid signature rejected");

        ExpectException(delegate
        {
            ProtocolMessages.DecodeHeartbeat(new byte[] { 1, 2, 3 });
        }, "truncated heartbeat rejected");

        ExpectException(delegate
        {
            ProtocolMessages.EncodeHandshake(new HandshakePayload {
                ProtocolVersion = FrameCodec.CurrentProtocolVersion,
                ModVersion = "x",
                PlayerName = new String('A', 80)
            });
        }, "oversized player name rejected");

        Console.WriteLine("Completed: " + _passed + " protocol checks passed.");
        return 0;
    }
}
