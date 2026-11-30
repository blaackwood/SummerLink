using System;
using System.IO;
using System.Text;

namespace MscCoop.Protocol
{
    public enum MessageType : byte
    {
        Handshake = 1,
        HandshakeAccepted = 2,
        Heartbeat = 3,
        PlayerState = 10,
        ObjectState = 11,
        OwnershipRequest = 12,
        OwnershipGranted = 13,
        InteractionCommand = 14,
        InteractionResult = 15,
        EntitySpawn = 16,
        EntityDespawn = 17,
        EntityState = 18,
        EntityFsmEvent = 19,
        VehicleState = 20,
        VehicleInput = 21,
        VehicleFsmEvent = 22,
        VehiclePartState = 23,
        SceneFsmEvent = 24,
        WorldSnapshot = 30,
        Chat = 40,
        Disconnect = 255
    }

    public sealed class HandshakePayload
    {
        public ushort ProtocolVersion;
        public byte Role;
        public int GameBuild;
        public string ModVersion;
        public string PlayerName;
    }

    public static class ProtocolMessages
    {
        private const int MaxModVersionBytes = 32;
        private const int MaxPlayerNameBytes = 64;
        private const int MaxInteractionDataBytes = 96;
        private const int MaxPrefabKeyBytes = 64;
        private const int MaxFsmNameBytes = 64;
        private const int MaxFsmEventNameBytes = 64;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private const float MaxWorldCoordinate = 100000.0f;
        private const float MaxVelocity = 5000.0f;
        private const float MinQuaternionLengthSquared = 0.25f;
        private const float MaxQuaternionLengthSquared = 2.25f;

        public static byte[] EncodeHandshake(HandshakePayload value)
        {
            if (value == null) throw new ArgumentNullException("value");

            MemoryStream stream = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.ProtocolVersion);
            writer.Write(value.Role);
            writer.Write(value.GameBuild);
            WriteBoundedString(writer, value.ModVersion, MaxModVersionBytes);
            WriteBoundedString(writer, value.PlayerName, MaxPlayerNameBytes);
            writer.Flush();
            return stream.ToArray();
        }

        public static HandshakePayload DecodeHandshake(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            HandshakePayload value = new HandshakePayload();
            value.ProtocolVersion = reader.ReadUInt16();
            value.Role = reader.ReadByte();
            value.GameBuild = reader.ReadInt32();
            value.ModVersion = ReadBoundedString(reader, MaxModVersionBytes);
            value.PlayerName = ReadBoundedString(reader, MaxPlayerNameBytes);

            if (stream.Position != stream.Length)
                throw new InvalidDataException("Unexpected bytes at the end of the handshake.");
            return value;
        }

        public static byte[] EncodeHeartbeat(long clientClockTicks)
        {
            MemoryStream stream = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(clientClockTicks);
            writer.Flush();
            return stream.ToArray();
        }

        public static long DecodeHeartbeat(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length != 8) throw new InvalidDataException("Invalid heartbeat payload.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            return reader.ReadInt64();
        }

        public static byte[] EncodePlayerState(PlayerStatePayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidatePlayerState(value);

            MemoryStream stream = new MemoryStream(PlayerStatePayload.EncodedLength);
            BinaryWriter writer = new BinaryWriter(stream);

            writer.Write(value.PlayerSteamId);
            writer.Write(value.PositionX);
            writer.Write(value.PositionY);
            writer.Write(value.PositionZ);

            writer.Write(value.RotationX);
            writer.Write(value.RotationY);
            writer.Write(value.RotationZ);
            writer.Write(value.RotationW);

            writer.Write(value.VelocityX);
            writer.Write(value.VelocityY);
            writer.Write(value.VelocityZ);

            writer.Write(value.Flags);
            writer.Write(value.AnimationState);
            writer.Write(value.SkinId);
            writer.Flush();

            byte[] bytes = stream.ToArray();
            if (bytes.Length != PlayerStatePayload.EncodedLength)
                throw new InvalidDataException("Player state encoder produced an invalid payload length.");
            return bytes;
        }

        public static PlayerStatePayload DecodePlayerState(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length != PlayerStatePayload.EncodedLength)
                throw new InvalidDataException("Invalid player state payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            PlayerStatePayload value = new PlayerStatePayload();

            value.PlayerSteamId = reader.ReadUInt64();
            value.PositionX = reader.ReadSingle();
            value.PositionY = reader.ReadSingle();
            value.PositionZ = reader.ReadSingle();

            value.RotationX = reader.ReadSingle();
            value.RotationY = reader.ReadSingle();
            value.RotationZ = reader.ReadSingle();
            value.RotationW = reader.ReadSingle();

            value.VelocityX = reader.ReadSingle();
            value.VelocityY = reader.ReadSingle();
            value.VelocityZ = reader.ReadSingle();

            value.Flags = reader.ReadByte();
            value.AnimationState = reader.ReadByte();
            value.SkinId = reader.ReadByte();

            if (stream.Position != stream.Length)
                throw new InvalidDataException("Unexpected bytes at the end of player state.");

            ValidatePlayerState(value);
            return value;
        }

        public static byte[] EncodeEntityState(EntityStatePayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateEntityState(value);

            MemoryStream stream = new MemoryStream(EntityStatePayload.EncodedLength);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.EntityId);
            writer.Write(value.Revision);
            writer.Write(value.AuthoritySteamId);
            writer.Write(value.EntityKind);
            writer.Write(value.Flags);
            writer.Write(value.PositionX);
            writer.Write(value.PositionY);
            writer.Write(value.PositionZ);
            writer.Write(value.RotationX);
            writer.Write(value.RotationY);
            writer.Write(value.RotationZ);
            writer.Write(value.RotationW);
            writer.Write(value.ScaleX);
            writer.Write(value.ScaleY);
            writer.Write(value.ScaleZ);
            writer.Write(value.VelocityX);
            writer.Write(value.VelocityY);
            writer.Write(value.VelocityZ);
            writer.Flush();

            byte[] bytes = stream.ToArray();
            if (bytes.Length != EntityStatePayload.EncodedLength)
                throw new InvalidDataException("Entity state encoder produced an invalid payload length.");
            return bytes;
        }

        public static EntityStatePayload DecodeEntityState(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length != EntityStatePayload.EncodedLength)
                throw new InvalidDataException("Invalid entity state payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            EntityStatePayload value = new EntityStatePayload();
            value.EntityId = reader.ReadUInt64();
            value.Revision = reader.ReadUInt32();
            value.AuthoritySteamId = reader.ReadUInt64();
            value.EntityKind = reader.ReadByte();
            value.Flags = reader.ReadByte();
            value.PositionX = reader.ReadSingle();
            value.PositionY = reader.ReadSingle();
            value.PositionZ = reader.ReadSingle();
            value.RotationX = reader.ReadSingle();
            value.RotationY = reader.ReadSingle();
            value.RotationZ = reader.ReadSingle();
            value.RotationW = reader.ReadSingle();
            value.ScaleX = reader.ReadSingle();
            value.ScaleY = reader.ReadSingle();
            value.ScaleZ = reader.ReadSingle();
            value.VelocityX = reader.ReadSingle();
            value.VelocityY = reader.ReadSingle();
            value.VelocityZ = reader.ReadSingle();

            if (stream.Position != stream.Length)
                throw new InvalidDataException("Unexpected bytes at the end of entity state.");
            ValidateEntityState(value);
            return value;
        }

        public static byte[] EncodeEntitySpawn(EntitySpawnPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            if (value.InitialState == null)
                throw new InvalidDataException("Entity spawn requires an initial state.");

            string prefabKey = value.PrefabKey ?? String.Empty;
            byte[] keyBytes;
            try
            {
                keyBytes = StrictUtf8.GetBytes(prefabKey);
            }
            catch (EncoderFallbackException ex)
            {
                throw new InvalidDataException("Entity prefab key is not valid UTF-8 text.", ex);
            }

            ValidatePrefabKey(prefabKey, keyBytes.Length);
            byte[] stateBytes = EncodeEntityState(value.InitialState);

            MemoryStream stream = new MemoryStream(2 + keyBytes.Length + stateBytes.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write((ushort)keyBytes.Length);
            writer.Write(keyBytes);
            writer.Write(stateBytes);
            writer.Flush();
            return stream.ToArray();
        }

        public static EntitySpawnPayload DecodeEntitySpawn(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < 2 + 1 + EntityStatePayload.EncodedLength ||
                bytes.Length > 2 + MaxPrefabKeyBytes + EntityStatePayload.EncodedLength)
                throw new InvalidDataException("Invalid entity spawn payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            ushort keyLength = reader.ReadUInt16();
            if (keyLength == 0 || keyLength > MaxPrefabKeyBytes ||
                stream.Length - stream.Position != keyLength + EntityStatePayload.EncodedLength)
                throw new InvalidDataException("Invalid entity spawn prefab key length.");

            byte[] keyBytes = reader.ReadBytes(keyLength);
            if (keyBytes.Length != keyLength)
                throw new EndOfStreamException("Entity spawn prefab key is truncated.");

            string prefabKey;
            try
            {
                prefabKey = StrictUtf8.GetString(keyBytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("Entity spawn prefab key has invalid UTF-8.", ex);
            }
            ValidatePrefabKey(prefabKey, keyLength);

            byte[] stateBytes = reader.ReadBytes(EntityStatePayload.EncodedLength);
            if (stateBytes.Length != EntityStatePayload.EncodedLength)
                throw new EndOfStreamException("Entity spawn initial state is truncated.");

            EntitySpawnPayload value = new EntitySpawnPayload();
            value.PrefabKey = prefabKey;
            value.InitialState = DecodeEntityState(stateBytes);
            return value;
        }

        public static byte[] EncodeEntityDespawn(EntityDespawnPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateEntityDespawn(value);

            MemoryStream stream = new MemoryStream(EntityDespawnPayload.EncodedLength);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.EntityId);
            writer.Write(value.Revision);
            writer.Write(value.AuthoritySteamId);
            writer.Write(value.Reason);
            writer.Flush();
            return stream.ToArray();
        }

        public static EntityDespawnPayload DecodeEntityDespawn(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length != EntityDespawnPayload.EncodedLength)
                throw new InvalidDataException("Invalid entity despawn payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            EntityDespawnPayload value = new EntityDespawnPayload();
            value.EntityId = reader.ReadUInt64();
            value.Revision = reader.ReadUInt32();
            value.AuthoritySteamId = reader.ReadUInt64();
            value.Reason = reader.ReadByte();
            ValidateEntityDespawn(value);
            return value;
        }

        private static void ValidatePrefabKey(string prefabKey, int byteLength)
        {
            if (String.IsNullOrEmpty(prefabKey) || byteLength < 1 || byteLength > MaxPrefabKeyBytes)
                throw new InvalidDataException("Entity prefab key is empty or exceeds its byte limit.");

            for (int i = 0; i < prefabKey.Length; i++)
            {
                if (Char.IsControl(prefabKey[i]))
                    throw new InvalidDataException("Entity prefab key contains control characters.");
            }
        }

        private static void ValidateEntityDespawn(EntityDespawnPayload value)
        {
            if (value.EntityId == 0)
                throw new InvalidDataException("Despawn entity ID must be non-zero.");
            if (value.Revision == 0)
                throw new InvalidDataException("Despawn final revision must be non-zero.");
            if (value.AuthoritySteamId == 0)
                throw new InvalidDataException("Despawn authority Steam ID must be non-zero.");
            if (!Enum.IsDefined(typeof(EntityDespawnReason), value.Reason))
                throw new InvalidDataException("Unknown entity despawn reason.");
        }

        public static byte[] EncodeInteractionCommand(InteractionCommandPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            byte[] data = value.Data ?? new byte[0];
            ValidateInteractionHeader(value.CommandId, value.EntityId, value.ActionCode, data.Length);

            MemoryStream stream = new MemoryStream(InteractionCommandPayload.HeaderLength + data.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.CommandId);
            writer.Write(value.EntityId);
            writer.Write(value.ExpectedRevision);
            writer.Write(value.ActionCode);
            writer.Write((ushort)data.Length);
            writer.Write(data);
            writer.Flush();
            return stream.ToArray();
        }

        public static InteractionCommandPayload DecodeInteractionCommand(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < InteractionCommandPayload.HeaderLength ||
                bytes.Length > InteractionCommandPayload.HeaderLength + MaxInteractionDataBytes)
                throw new InvalidDataException("Invalid interaction command payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            InteractionCommandPayload value = new InteractionCommandPayload();
            value.CommandId = reader.ReadUInt64();
            value.EntityId = reader.ReadUInt64();
            value.ExpectedRevision = reader.ReadUInt32();
            value.ActionCode = reader.ReadUInt16();
            ushort length = reader.ReadUInt16();

            if (length > MaxInteractionDataBytes || length != stream.Length - stream.Position)
                throw new InvalidDataException("Invalid interaction command data length.");
            value.Data = reader.ReadBytes(length);
            if (value.Data.Length != length)
                throw new EndOfStreamException("Interaction command data is truncated.");

            ValidateInteractionHeader(value.CommandId, value.EntityId, value.ActionCode, value.Data.Length);
            return value;
        }

        public static byte[] EncodeInteractionResult(InteractionResultPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            byte[] data = value.Data ?? new byte[0];
            if (value.CommandId == 0)
                throw new InvalidDataException("Interaction result command ID must be non-zero.");
            if (!Enum.IsDefined(typeof(InteractionResultCode), value.ResultCode))
                throw new InvalidDataException("Unknown interaction result code.");
            if (data.Length > MaxInteractionDataBytes)
                throw new InvalidDataException("Interaction result data exceeds its limit.");
            if (value.ResultCode == (byte)InteractionResultCode.Accepted && value.ResultingRevision == 0)
                throw new InvalidDataException("Accepted interaction results must include a committed revision.");

            MemoryStream stream = new MemoryStream(InteractionResultPayload.HeaderLength + data.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.CommandId);
            writer.Write(value.ResultCode);
            writer.Write(value.ResultingRevision);
            writer.Write((ushort)data.Length);
            writer.Write(data);
            writer.Flush();
            return stream.ToArray();
        }

        public static InteractionResultPayload DecodeInteractionResult(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < InteractionResultPayload.HeaderLength ||
                bytes.Length > InteractionResultPayload.HeaderLength + MaxInteractionDataBytes)
                throw new InvalidDataException("Invalid interaction result payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            InteractionResultPayload value = new InteractionResultPayload();
            value.CommandId = reader.ReadUInt64();
            value.ResultCode = reader.ReadByte();
            value.ResultingRevision = reader.ReadUInt32();
            ushort length = reader.ReadUInt16();

            if (length > MaxInteractionDataBytes || length != stream.Length - stream.Position)
                throw new InvalidDataException("Invalid interaction result data length.");
            value.Data = reader.ReadBytes(length);
            if (value.Data.Length != length)
                throw new EndOfStreamException("Interaction result data is truncated.");
            if (value.CommandId == 0)
                throw new InvalidDataException("Interaction result command ID must be non-zero.");
            if (!Enum.IsDefined(typeof(InteractionResultCode), value.ResultCode))
                throw new InvalidDataException("Unknown interaction result code.");
            if (value.ResultCode == (byte)InteractionResultCode.Accepted && value.ResultingRevision == 0)
                throw new InvalidDataException("Accepted interaction results must include a committed revision.");
            return value;
        }

        public static byte[] EncodeEntityFsmEvent(EntityFsmEventPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            if (value.EntityId == 0) throw new InvalidDataException("FSM event entity ID must be non-zero.");
            if (value.EventId == 0) throw new InvalidDataException("FSM event ID must be non-zero.");
            byte[] fsmNameBytes = StrictUtf8.GetBytes(value.FsmName ?? String.Empty);
            byte[] eventNameBytes = StrictUtf8.GetBytes(value.EventName ?? String.Empty);
            byte[] data = value.EventData ?? new byte[0];
            ValidateFsmText(value.FsmName, fsmNameBytes.Length, MaxFsmNameBytes, "FSM name");
            ValidateFsmText(value.EventName, eventNameBytes.Length, MaxFsmEventNameBytes, "FSM event name");
            if (data.Length > EntityFsmEventPayload.MaximumEventDataBytes)
                throw new InvalidDataException("FSM event data exceeds its byte limit.");

            MemoryStream stream = new MemoryStream(EntityFsmEventPayload.HeaderLength +
                fsmNameBytes.Length + eventNameBytes.Length + data.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.EntityId);
            writer.Write(value.EventId);
            writer.Write(value.ComponentIndex);
            writer.Write((ushort)fsmNameBytes.Length);
            writer.Write((ushort)eventNameBytes.Length);
            writer.Write((ushort)data.Length);
            writer.Write(fsmNameBytes);
            writer.Write(eventNameBytes);
            writer.Write(data);
            writer.Flush();
            return stream.ToArray();
        }

        public static EntityFsmEventPayload DecodeEntityFsmEvent(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < EntityFsmEventPayload.HeaderLength + 2 ||
                bytes.Length > EntityFsmEventPayload.HeaderLength + MaxFsmNameBytes +
                    MaxFsmEventNameBytes + EntityFsmEventPayload.MaximumEventDataBytes)
                throw new InvalidDataException("Invalid FSM event payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            EntityFsmEventPayload value = new EntityFsmEventPayload();
            value.EntityId = reader.ReadUInt64();
            value.EventId = reader.ReadUInt64();
            value.ComponentIndex = reader.ReadByte();
            ushort fsmLength = reader.ReadUInt16();
            ushort eventLength = reader.ReadUInt16();
            ushort dataLength = reader.ReadUInt16();
            if (fsmLength == 0 || fsmLength > MaxFsmNameBytes ||
                eventLength == 0 || eventLength > MaxFsmEventNameBytes ||
                dataLength > EntityFsmEventPayload.MaximumEventDataBytes ||
                fsmLength + eventLength + dataLength != stream.Length - stream.Position)
                throw new InvalidDataException("FSM event field lengths are invalid.");

            byte[] fsmBytes = reader.ReadBytes(fsmLength);
            byte[] eventBytes = reader.ReadBytes(eventLength);
            value.EventData = reader.ReadBytes(dataLength);
            if (fsmBytes.Length != fsmLength || eventBytes.Length != eventLength ||
                value.EventData.Length != dataLength)
                throw new EndOfStreamException("FSM event payload is truncated.");
            try
            {
                value.FsmName = StrictUtf8.GetString(fsmBytes);
                value.EventName = StrictUtf8.GetString(eventBytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("FSM event payload contains invalid UTF-8.", ex);
            }
            if (value.EntityId == 0) throw new InvalidDataException("FSM event entity ID must be non-zero.");
            if (value.EventId == 0) throw new InvalidDataException("FSM event ID must be non-zero.");
            ValidateFsmText(value.FsmName, fsmLength, MaxFsmNameBytes, "FSM name");
            ValidateFsmText(value.EventName, eventLength, MaxFsmEventNameBytes, "FSM event name");
            return value;
        }
        private static void ValidateFsmText(string value, int byteLength, int maximum, string fieldName)
        {
            if (String.IsNullOrEmpty(value) || byteLength < 1 || byteLength > maximum)
                throw new InvalidDataException(fieldName + " is empty or exceeds its byte limit.");
            for (int i = 0; i < value.Length; i++)
            {
                if (Char.IsControl(value[i]))
                    throw new InvalidDataException(fieldName + " contains control characters.");
            }
        }
        public static byte[] EncodeVehicleState(VehicleStatePayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateVehicleState(value);

            int wheelCount = value.Wheels == null ? 0 : value.Wheels.Length;
            MemoryStream stream = new MemoryStream(
                VehicleStatePayload.FixedLength + wheelCount * VehicleStatePayload.WheelLength);
            BinaryWriter writer = new BinaryWriter(stream);

            writer.Write(value.VehicleId);
            writer.Write(value.Sequence);
            writer.Write(value.Flags);
            writer.Write(value.Gear);
            writer.Write((byte)wheelCount);
            writer.Write((byte)0);

            writer.Write(value.PositionX);
            writer.Write(value.PositionY);
            writer.Write(value.PositionZ);
            writer.Write(value.RotationX);
            writer.Write(value.RotationY);
            writer.Write(value.RotationZ);
            writer.Write(value.RotationW);
            writer.Write(value.VelocityX);
            writer.Write(value.VelocityY);
            writer.Write(value.VelocityZ);
            writer.Write(value.AngularVelocityX);
            writer.Write(value.AngularVelocityY);
            writer.Write(value.AngularVelocityZ);

            writer.Write(value.Rpm);
            writer.Write(value.Throttle);
            writer.Write(value.Brake);
            writer.Write(value.Steering);
            writer.Write(value.Clutch);
            writer.Write(value.Handbrake);

            writer.Write(value.SteeringWheelPositionX);
            writer.Write(value.SteeringWheelPositionY);
            writer.Write(value.SteeringWheelPositionZ);
            writer.Write(value.SteeringWheelRotationX);
            writer.Write(value.SteeringWheelRotationY);
            writer.Write(value.SteeringWheelRotationZ);
            writer.Write(value.SteeringWheelRotationW);

            for (int i = 0; i < wheelCount; i++)
            {
                VehicleWheelPayload wheel = value.Wheels[i];
                writer.Write(wheel.PivotLocalPositionX);
                writer.Write(wheel.PivotLocalPositionY);
                writer.Write(wheel.PivotLocalPositionZ);
                writer.Write(wheel.PivotLocalRotationX);
                writer.Write(wheel.PivotLocalRotationY);
                writer.Write(wheel.PivotLocalRotationZ);
                writer.Write(wheel.PivotLocalRotationW);
                writer.Write(wheel.ModelLocalPositionX);
                writer.Write(wheel.ModelLocalPositionY);
                writer.Write(wheel.ModelLocalPositionZ);
                writer.Write(wheel.ModelLocalRotationX);
                writer.Write(wheel.ModelLocalRotationY);
                writer.Write(wheel.ModelLocalRotationZ);
                writer.Write(wheel.ModelLocalRotationW);
                writer.Write(wheel.AngularVelocity);
                writer.Write(wheel.Steering);
                writer.Write(wheel.SuspensionCompression);
            }

            writer.Flush();
            return stream.ToArray();
        }

        public static VehicleStatePayload DecodeVehicleState(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < VehicleStatePayload.FixedLength ||
                bytes.Length > VehicleStatePayload.FixedLength +
                    VehicleStatePayload.MaximumWheels * VehicleStatePayload.WheelLength)
                throw new InvalidDataException("Invalid vehicle state payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            VehicleStatePayload value = new VehicleStatePayload();

            value.VehicleId = reader.ReadUInt64();
            value.Sequence = reader.ReadUInt32();
            value.Flags = reader.ReadByte();
            value.Gear = reader.ReadSByte();
            byte wheelCount = reader.ReadByte();
            byte reserved = reader.ReadByte();
            if (reserved != 0) throw new InvalidDataException("Vehicle state reserved byte is not zero.");
            if (wheelCount > VehicleStatePayload.MaximumWheels)
                throw new InvalidDataException("Vehicle state wheel count exceeds its limit.");

            int expectedLength = VehicleStatePayload.FixedLength +
                wheelCount * VehicleStatePayload.WheelLength;
            if (bytes.Length != expectedLength)
                throw new InvalidDataException("Vehicle state wheel count does not match payload length.");

            value.PositionX = reader.ReadSingle();
            value.PositionY = reader.ReadSingle();
            value.PositionZ = reader.ReadSingle();
            value.RotationX = reader.ReadSingle();
            value.RotationY = reader.ReadSingle();
            value.RotationZ = reader.ReadSingle();
            value.RotationW = reader.ReadSingle();
            value.VelocityX = reader.ReadSingle();
            value.VelocityY = reader.ReadSingle();
            value.VelocityZ = reader.ReadSingle();
            value.AngularVelocityX = reader.ReadSingle();
            value.AngularVelocityY = reader.ReadSingle();
            value.AngularVelocityZ = reader.ReadSingle();

            value.Rpm = reader.ReadSingle();
            value.Throttle = reader.ReadSingle();
            value.Brake = reader.ReadSingle();
            value.Steering = reader.ReadSingle();
            value.Clutch = reader.ReadSingle();
            value.Handbrake = reader.ReadSingle();

            value.SteeringWheelPositionX = reader.ReadSingle();
            value.SteeringWheelPositionY = reader.ReadSingle();
            value.SteeringWheelPositionZ = reader.ReadSingle();
            value.SteeringWheelRotationX = reader.ReadSingle();
            value.SteeringWheelRotationY = reader.ReadSingle();
            value.SteeringWheelRotationZ = reader.ReadSingle();
            value.SteeringWheelRotationW = reader.ReadSingle();

            value.Wheels = new VehicleWheelPayload[wheelCount];
            for (int i = 0; i < wheelCount; i++)
            {
                VehicleWheelPayload wheel = new VehicleWheelPayload();
                wheel.PivotLocalPositionX = reader.ReadSingle();
                wheel.PivotLocalPositionY = reader.ReadSingle();
                wheel.PivotLocalPositionZ = reader.ReadSingle();
                wheel.PivotLocalRotationX = reader.ReadSingle();
                wheel.PivotLocalRotationY = reader.ReadSingle();
                wheel.PivotLocalRotationZ = reader.ReadSingle();
                wheel.PivotLocalRotationW = reader.ReadSingle();
                wheel.ModelLocalPositionX = reader.ReadSingle();
                wheel.ModelLocalPositionY = reader.ReadSingle();
                wheel.ModelLocalPositionZ = reader.ReadSingle();
                wheel.ModelLocalRotationX = reader.ReadSingle();
                wheel.ModelLocalRotationY = reader.ReadSingle();
                wheel.ModelLocalRotationZ = reader.ReadSingle();
                wheel.ModelLocalRotationW = reader.ReadSingle();
                wheel.AngularVelocity = reader.ReadSingle();
                wheel.Steering = reader.ReadSingle();
                wheel.SuspensionCompression = reader.ReadSingle();
                value.Wheels[i] = wheel;
            }

            if (stream.Position != stream.Length)
                throw new InvalidDataException("Unexpected bytes at the end of vehicle state.");
            ValidateVehicleState(value);
            return value;
        }

        public static byte[] EncodeSceneFsmEvent(SceneFsmEventPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateSceneFsmEvent(value);
            byte[] path = StrictUtf8.GetBytes(value.ObjectPath);
            byte[] eventName = StrictUtf8.GetBytes(value.EventName ?? String.Empty);
            byte[] stateName = StrictUtf8.GetBytes(value.StateName);
            byte[] data = value.EventData ?? new byte[0];

            MemoryStream stream = new MemoryStream(SceneFsmEventPayload.HeaderLength +
                path.Length + eventName.Length + stateName.Length + data.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.Sequence);
            writer.Write(value.ComponentIndex);
            writer.Write((ushort)path.Length);
            writer.Write((ushort)eventName.Length);
            writer.Write((ushort)stateName.Length);
            writer.Write((ushort)data.Length);
            writer.Write(path);
            writer.Write(eventName);
            writer.Write(stateName);
            writer.Write(data);
            writer.Flush();
            return stream.ToArray();
        }

        public static SceneFsmEventPayload DecodeSceneFsmEvent(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < SceneFsmEventPayload.HeaderLength ||
                bytes.Length > SceneFsmEventPayload.HeaderLength +
                    SceneFsmEventPayload.MaximumPathBytes +
                    SceneFsmEventPayload.MaximumEventBytes +
                    SceneFsmEventPayload.MaximumStateBytes +
                    SceneFsmEventPayload.MaximumEventDataBytes)
                throw new InvalidDataException("Invalid scene FSM event payload length.");

            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            SceneFsmEventPayload value = new SceneFsmEventPayload();
            value.Sequence = reader.ReadUInt32();
            value.ComponentIndex = reader.ReadUInt16();
            ushort pathLength = reader.ReadUInt16();
            ushort eventLength = reader.ReadUInt16();
            ushort stateLength = reader.ReadUInt16();
            ushort dataLength = reader.ReadUInt16();

            int total = pathLength + eventLength + stateLength + dataLength;
            if (pathLength == 0 || pathLength > SceneFsmEventPayload.MaximumPathBytes ||
                eventLength > SceneFsmEventPayload.MaximumEventBytes ||
                stateLength == 0 || stateLength > SceneFsmEventPayload.MaximumStateBytes ||
                dataLength > SceneFsmEventPayload.MaximumEventDataBytes ||
                total != stream.Length - stream.Position)
                throw new InvalidDataException("Scene FSM event field lengths are invalid.");

            byte[] path = reader.ReadBytes(pathLength);
            byte[] eventName = reader.ReadBytes(eventLength);
            byte[] stateName = reader.ReadBytes(stateLength);
            value.EventData = reader.ReadBytes(dataLength);
            if (path.Length != pathLength || eventName.Length != eventLength ||
                stateName.Length != stateLength || value.EventData.Length != dataLength)
                throw new EndOfStreamException("Scene FSM event payload is truncated.");

            try
            {
                value.ObjectPath = StrictUtf8.GetString(path);
                value.EventName = StrictUtf8.GetString(eventName);
                value.StateName = StrictUtf8.GetString(stateName);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("Scene FSM event contains invalid UTF-8.", ex);
            }
            ValidateSceneFsmEvent(value);
            return value;
        }

        private static void ValidateSceneFsmEvent(SceneFsmEventPayload value)
        {
            if (value.Sequence == 0)
                throw new InvalidDataException("Scene FSM event sequence must be non-zero.");
            string path = value.ObjectPath ?? String.Empty;
            string eventName = value.EventName ?? String.Empty;
            string stateName = value.StateName ?? String.Empty;
            byte[] pathBytes = StrictUtf8.GetBytes(path);
            byte[] eventBytes = StrictUtf8.GetBytes(eventName);
            byte[] stateBytes = StrictUtf8.GetBytes(stateName);
            byte[] data = value.EventData ?? new byte[0];

            if (pathBytes.Length == 0 || pathBytes.Length > SceneFsmEventPayload.MaximumPathBytes ||
                path.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                path.IndexOf('\\') >= 0 || path.StartsWith("/", StringComparison.Ordinal))
                throw new InvalidDataException("Scene FSM object path is invalid.");
            if (eventBytes.Length > SceneFsmEventPayload.MaximumEventBytes)
                throw new InvalidDataException("Scene FSM event name exceeds its byte limit.");
            if (stateBytes.Length == 0 || stateBytes.Length > SceneFsmEventPayload.MaximumStateBytes)
                throw new InvalidDataException("Scene FSM state name is invalid.");
            if (data.Length > SceneFsmEventPayload.MaximumEventDataBytes)
                throw new InvalidDataException("Scene FSM variable data exceeds its byte limit.");
        }
        public static byte[] EncodeVehiclePartState(VehiclePartStatePayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateVehiclePartState(value);
            byte[] path = StrictUtf8.GetBytes(value.PartPath);
            MemoryStream stream = new MemoryStream(VehiclePartStatePayload.HeaderLength + path.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.VehicleId);
            writer.Write(value.Sequence);
            writer.Write(value.PartId);
            writer.Write(value.ParentPartId);
            writer.Write(value.Flags);
            writer.Write((ushort)path.Length);
            writer.Write(value.PositionX);
            writer.Write(value.PositionY);
            writer.Write(value.PositionZ);
            writer.Write(value.RotationX);
            writer.Write(value.RotationY);
            writer.Write(value.RotationZ);
            writer.Write(value.RotationW);
            writer.Write(value.ScaleX);
            writer.Write(value.ScaleY);
            writer.Write(value.ScaleZ);
            writer.Write(path);
            writer.Flush();
            return stream.ToArray();
        }

        public static VehiclePartStatePayload DecodeVehiclePartState(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < VehiclePartStatePayload.HeaderLength ||
                bytes.Length > VehiclePartStatePayload.HeaderLength + VehiclePartStatePayload.MaximumPathBytes)
                throw new InvalidDataException("Invalid vehicle part state payload length.");
            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            VehiclePartStatePayload value = new VehiclePartStatePayload();
            value.VehicleId = reader.ReadUInt64();
            value.Sequence = reader.ReadUInt32();
            value.PartId = reader.ReadUInt32();
            value.ParentPartId = reader.ReadUInt32();
            value.Flags = reader.ReadByte();
            ushort pathLength = reader.ReadUInt16();
            value.PositionX = reader.ReadSingle();
            value.PositionY = reader.ReadSingle();
            value.PositionZ = reader.ReadSingle();
            value.RotationX = reader.ReadSingle();
            value.RotationY = reader.ReadSingle();
            value.RotationZ = reader.ReadSingle();
            value.RotationW = reader.ReadSingle();
            value.ScaleX = reader.ReadSingle();
            value.ScaleY = reader.ReadSingle();
            value.ScaleZ = reader.ReadSingle();
            if (pathLength == 0 || pathLength > VehiclePartStatePayload.MaximumPathBytes ||
                pathLength != stream.Length - stream.Position)
                throw new InvalidDataException("Vehicle part path length is invalid.");
            byte[] path = reader.ReadBytes(pathLength);
            if (path.Length != pathLength) throw new EndOfStreamException("Vehicle part path is truncated.");
            try { value.PartPath = StrictUtf8.GetString(path); }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Vehicle part path has invalid UTF-8.", ex); }
            ValidateVehiclePartState(value);
            return value;
        }

        private static void ValidateVehiclePartState(VehiclePartStatePayload value)
        {
            if (value.VehicleId == 0 || value.Sequence == 0 || value.PartId == 0 ||
                value.PartId == UInt32.MaxValue || value.ParentPartId == value.PartId)
                throw new InvalidDataException("Vehicle part identity is invalid.");
            if ((value.Flags & ~(VehiclePartStatePayload.Active | VehiclePartStatePayload.WorldPose | VehiclePartStatePayload.Destroyed)) != 0)
                throw new InvalidDataException("Vehicle part flags are invalid.");
            byte[] path;
            try { path = StrictUtf8.GetBytes(value.PartPath ?? String.Empty); }
            catch (EncoderFallbackException ex) { throw new InvalidDataException("Vehicle part path has invalid text.", ex); }
            if (path.Length == 0 || path.Length > VehiclePartStatePayload.MaximumPathBytes ||
                value.PartPath.IndexOf("..", StringComparison.Ordinal) >= 0)
                throw new InvalidDataException("Vehicle part path is invalid.");
            if ((value.Flags & VehiclePartStatePayload.Destroyed) != 0)
            {
                if ((value.Flags & VehiclePartStatePayload.Active) != 0)
                    throw new InvalidDataException("Destroyed vehicle part cannot be active.");
            }
            else
            {
                ValidateVehiclePosition(value.PositionX, value.PositionY, value.PositionZ, "vehicle part position");
                ValidateVehicleQuaternion(value.RotationX, value.RotationY, value.RotationZ,
                    value.RotationW, "vehicle part rotation");
                ValidateVehiclePosition(value.ScaleX, value.ScaleY, value.ScaleZ, "vehicle part scale");
                if (value.ScaleX < 0.0001f || value.ScaleY < 0.0001f || value.ScaleZ < 0.0001f ||
                    value.ScaleX > 1000f || value.ScaleY > 1000f || value.ScaleZ > 1000f)
                    throw new InvalidDataException("Vehicle part scale is invalid.");
            }
        }
        public static byte[] EncodeVehicleInput(VehicleInputPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateVehicleInput(value);
            MemoryStream stream = new MemoryStream(VehicleInputPayload.FixedLength);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.VehicleId);
            writer.Write(value.Sequence);
            writer.Write(value.Flags);
            writer.Write(value.Gear);
            writer.Write((ushort)0);
            writer.Write(value.Throttle);
            writer.Write(value.Brake);
            writer.Write(value.Steering);
            writer.Write(value.Clutch);
            writer.Write(value.Handbrake);
            writer.Flush();
            return stream.ToArray();
        }

        public static VehicleInputPayload DecodeVehicleInput(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length != VehicleInputPayload.FixedLength)
                throw new InvalidDataException("Invalid vehicle input payload length.");
            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            VehicleInputPayload value = new VehicleInputPayload();
            value.VehicleId = reader.ReadUInt64();
            value.Sequence = reader.ReadUInt32();
            value.Flags = reader.ReadByte();
            value.Gear = reader.ReadSByte();
            if (reader.ReadUInt16() != 0)
                throw new InvalidDataException("Vehicle input reserved field is not zero.");
            value.Throttle = reader.ReadSingle();
            value.Brake = reader.ReadSingle();
            value.Steering = reader.ReadSingle();
            value.Clutch = reader.ReadSingle();
            value.Handbrake = reader.ReadSingle();
            ValidateVehicleInput(value);
            return value;
        }

        private static void ValidateVehicleInput(VehicleInputPayload value)
        {
            if (value.VehicleId == 0 || value.Sequence == 0)
                throw new InvalidDataException("Vehicle input identity is invalid.");
            if ((value.Flags & ~((byte)VehicleInputFlags.DriverActive | (byte)VehicleInputFlags.StartEnginePressed)) != 0)
                throw new InvalidDataException("Vehicle input flags are invalid.");
            if (value.Gear < -1 || value.Gear > 6)
                throw new InvalidDataException("Vehicle input gear is invalid.");
            if (!IsFinite(value.Throttle) || value.Throttle < -1.5f || value.Throttle > 1.5f ||
                !IsFinite(value.Brake) || value.Brake < 0f || value.Brake > 1.5f ||
                !IsFinite(value.Steering) || value.Steering < -360f || value.Steering > 360f ||
                !IsFinite(value.Clutch) || value.Clutch < 0f || value.Clutch > 1.5f ||
                !IsFinite(value.Handbrake) || value.Handbrake < 0f || value.Handbrake > 1.5f)
                throw new InvalidDataException("Vehicle input values are out of range.");
        }

        public static byte[] EncodeVehicleFsmEvent(VehicleFsmEventPayload value)
        {
            if (value == null) throw new ArgumentNullException("value");
            ValidateVehicleFsmEvent(value);
            byte[] path = Encoding.UTF8.GetBytes(value.FsmPath);
            byte[] evt = Encoding.UTF8.GetBytes(value.EventName);
            byte[] state = Encoding.UTF8.GetBytes(value.StateName ?? String.Empty);
            byte[] data = value.EventData ?? new byte[0];
            MemoryStream stream = new MemoryStream(VehicleFsmEventPayload.HeaderLength +
                path.Length + evt.Length + state.Length + data.Length);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(value.VehicleId);
            writer.Write(value.Sequence);
            writer.Write(value.FsmIndex);
            writer.Write((ushort)path.Length);
            writer.Write((ushort)evt.Length);
            writer.Write((ushort)state.Length);
            writer.Write((ushort)data.Length);
            writer.Write(path);
            writer.Write(evt);
            writer.Write(state);
            writer.Write(data);
            writer.Flush();
            return stream.ToArray();
        }

        public static VehicleFsmEventPayload DecodeVehicleFsmEvent(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < VehicleFsmEventPayload.HeaderLength)
                throw new InvalidDataException("Truncated vehicle FSM event.");
            MemoryStream stream = new MemoryStream(bytes, false);
            BinaryReader reader = new BinaryReader(stream);
            VehicleFsmEventPayload value = new VehicleFsmEventPayload();
            value.VehicleId = reader.ReadUInt64();
            value.Sequence = reader.ReadUInt32();
            value.FsmIndex = reader.ReadUInt16();
            ushort pathLength = reader.ReadUInt16();
            ushort eventLength = reader.ReadUInt16();
            ushort stateLength = reader.ReadUInt16();
            ushort dataLength = reader.ReadUInt16();
            int total = pathLength + eventLength + stateLength + dataLength;
            if (pathLength == 0 || pathLength > VehicleFsmEventPayload.MaximumPathBytes ||
                eventLength == 0 || eventLength > VehicleFsmEventPayload.MaximumEventBytes ||
                stateLength > VehicleFsmEventPayload.MaximumStateBytes ||
                dataLength > VehicleFsmEventPayload.MaximumEventDataBytes ||
                total != stream.Length - stream.Position)
                throw new InvalidDataException("Vehicle FSM event lengths are invalid.");
            value.FsmPath = StrictUtf8.GetString(reader.ReadBytes(pathLength));
            value.EventName = StrictUtf8.GetString(reader.ReadBytes(eventLength));
            value.StateName = StrictUtf8.GetString(reader.ReadBytes(stateLength));
            value.EventData = reader.ReadBytes(dataLength);
            ValidateVehicleFsmEvent(value);
            return value;
        }

        private static void ValidateVehicleFsmEvent(VehicleFsmEventPayload value)
        {
            if (value.VehicleId == 0 || value.Sequence == 0)
                throw new InvalidDataException("Vehicle FSM event identity is invalid.");
            ValidateFsmText(value.FsmPath, Encoding.UTF8.GetByteCount(value.FsmPath ?? String.Empty),
                VehicleFsmEventPayload.MaximumPathBytes, "Vehicle FSM path");
            ValidateFsmText(value.EventName, Encoding.UTF8.GetByteCount(value.EventName ?? String.Empty),
                VehicleFsmEventPayload.MaximumEventBytes, "Vehicle FSM event");
            string state = value.StateName ?? String.Empty;
            if (Encoding.UTF8.GetByteCount(state) > VehicleFsmEventPayload.MaximumStateBytes)
                throw new InvalidDataException("Vehicle FSM state exceeds its limit.");
            byte[] data = value.EventData ?? new byte[0];
            if (data.Length > VehicleFsmEventPayload.MaximumEventDataBytes)
                throw new InvalidDataException("Vehicle FSM event data exceeds its limit.");
        }
        private static void ValidateVehicleState(VehicleStatePayload value)
        {
            if (value.VehicleId == 0)
                throw new InvalidDataException("Vehicle ID must be non-zero.");
            if (value.Sequence == 0)
                throw new InvalidDataException("Vehicle sequence must be non-zero.");
            if ((value.Flags & ~(byte)(VehicleStateFlags.EngineRunning |
                VehicleStateFlags.HandbrakeActive | VehicleStateFlags.HasSteeringWheel |
                VehicleStateFlags.BrakeLightsOn)) != 0)
                throw new InvalidDataException("Vehicle state contains unknown flags.");
            if (value.Gear < -1 || value.Gear > 6)
                throw new InvalidDataException("Vehicle gear is out of range.");

            ValidateVehiclePosition(value.PositionX, value.PositionY, value.PositionZ, "vehicle position");
            ValidateVehicleQuaternion(value.RotationX, value.RotationY, value.RotationZ, value.RotationW, "vehicle rotation");
            ValidateVehicleVelocity(value.VelocityX, value.VelocityY, value.VelocityZ, "vehicle velocity");
            ValidateVehicleVelocity(value.AngularVelocityX, value.AngularVelocityY, value.AngularVelocityZ, "vehicle angular velocity");

            if (!IsFinite(value.Rpm) || value.Rpm < 0f || value.Rpm > 20000f ||
                !IsFinite(value.Throttle) || value.Throttle < -1.5f || value.Throttle > 1.5f ||
                !IsFinite(value.Brake) || value.Brake < 0f || value.Brake > 1.5f ||
                !IsFinite(value.Steering) || value.Steering < -360f || value.Steering > 360f ||
                !IsFinite(value.Clutch) || value.Clutch < 0f || value.Clutch > 1.5f ||
                !IsFinite(value.Handbrake) || value.Handbrake < 0f || value.Handbrake > 1.5f)
                throw new InvalidDataException("Vehicle input or drivetrain values are out of range.");

            ValidateVehiclePosition(value.SteeringWheelPositionX,
                value.SteeringWheelPositionY, value.SteeringWheelPositionZ, "steering wheel position");
            ValidateVehicleQuaternion(value.SteeringWheelRotationX,
                value.SteeringWheelRotationY, value.SteeringWheelRotationZ,
                value.SteeringWheelRotationW, "steering wheel rotation");

            int count = value.Wheels == null ? 0 : value.Wheels.Length;
            if (count > VehicleStatePayload.MaximumWheels)
                throw new InvalidDataException("Vehicle wheel count exceeds its limit.");
            for (int i = 0; i < count; i++)
            {
                VehicleWheelPayload wheel = value.Wheels[i];
                if (wheel == null)
                    throw new InvalidDataException("Vehicle state contains a null wheel.");
                ValidateVehiclePosition(wheel.PivotLocalPositionX, wheel.PivotLocalPositionY,
                    wheel.PivotLocalPositionZ, "wheel pivot position");
                ValidateVehicleQuaternion(wheel.PivotLocalRotationX, wheel.PivotLocalRotationY,
                    wheel.PivotLocalRotationZ, wheel.PivotLocalRotationW, "wheel pivot rotation");
                ValidateVehiclePosition(wheel.ModelLocalPositionX, wheel.ModelLocalPositionY,
                    wheel.ModelLocalPositionZ, "wheel model position");
                ValidateVehicleQuaternion(wheel.ModelLocalRotationX, wheel.ModelLocalRotationY,
                    wheel.ModelLocalRotationZ, wheel.ModelLocalRotationW, "wheel model rotation");
                if (!IsFinite(wheel.AngularVelocity) || Math.Abs(wheel.AngularVelocity) > 2000f ||
                    !IsFinite(wheel.Steering) || Math.Abs(wheel.Steering) > 360f ||
                    !IsFinite(wheel.SuspensionCompression) ||
                    wheel.SuspensionCompression < -10f || wheel.SuspensionCompression > 10f)
                    throw new InvalidDataException("Vehicle wheel state is out of range.");
            }
        }

        private static void ValidateVehiclePosition(float x, float y, float z, string fieldName)
        {
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z) ||
                Math.Abs(x) > MaxWorldCoordinate ||
                Math.Abs(y) > MaxWorldCoordinate ||
                Math.Abs(z) > MaxWorldCoordinate)
                throw new InvalidDataException(fieldName + " is invalid.");
        }

        private static void ValidateVehicleVelocity(float x, float y, float z, string fieldName)
        {
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z) ||
                Math.Abs(x) > MaxVelocity ||
                Math.Abs(y) > MaxVelocity ||
                Math.Abs(z) > MaxVelocity)
                throw new InvalidDataException(fieldName + " is invalid.");
        }

        private static void ValidateVehicleQuaternion(
            float x, float y, float z, float w, string fieldName)
        {
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z) || !IsFinite(w))
                throw new InvalidDataException(fieldName + " is invalid.");
            float lengthSquared = x * x + y * y + z * z + w * w;
            if (lengthSquared < MinQuaternionLengthSquared || lengthSquared > MaxQuaternionLengthSquared)
                throw new InvalidDataException(fieldName + " has an invalid length.");
        }
        private static void ValidateEntityState(EntityStatePayload value)
        {
            if (value.EntityId == 0)
                throw new InvalidDataException("Network entity ID must be non-zero.");
            if (value.Revision == 0)
                throw new InvalidDataException("Network entity revision must be non-zero.");
            if (value.AuthoritySteamId == 0)
                throw new InvalidDataException("Entity authority Steam ID must be non-zero.");
            if (!Enum.IsDefined(typeof(NetworkEntityKind), value.EntityKind))
                throw new InvalidDataException("Unknown network entity kind.");
            if ((value.Flags & 0xC0) != 0)
                throw new InvalidDataException("Entity state contains reserved flags.");

            ValidateBoundedFinite(value.PositionX, MaxWorldCoordinate, "entity position X");
            ValidateBoundedFinite(value.PositionY, MaxWorldCoordinate, "entity position Y");
            ValidateBoundedFinite(value.PositionZ, MaxWorldCoordinate, "entity position Z");
            ValidateBoundedFinite(value.VelocityX, MaxVelocity, "entity velocity X");
            ValidateBoundedFinite(value.VelocityY, MaxVelocity, "entity velocity Y");
            ValidateBoundedFinite(value.VelocityZ, MaxVelocity, "entity velocity Z");

            ValidateQuaternionComponent(value.RotationX, "entity rotation X");
            ValidateQuaternionComponent(value.RotationY, "entity rotation Y");
            ValidateQuaternionComponent(value.RotationZ, "entity rotation Z");
            ValidateQuaternionComponent(value.RotationW, "entity rotation W");
            ValidateBoundedFinite(value.ScaleX, 1000f, "entity scale X");
            ValidateBoundedFinite(value.ScaleY, 1000f, "entity scale Y");
            ValidateBoundedFinite(value.ScaleZ, 1000f, "entity scale Z");
            if (value.ScaleX < 0.0001f || value.ScaleY < 0.0001f || value.ScaleZ < 0.0001f)
                throw new InvalidDataException("Entity scale must be positive.");

            float lengthSquared =
                value.RotationX * value.RotationX +
                value.RotationY * value.RotationY +
                value.RotationZ * value.RotationZ +
                value.RotationW * value.RotationW;

            if (lengthSquared < MinQuaternionLengthSquared ||
                lengthSquared > MaxQuaternionLengthSquared)
                throw new InvalidDataException("Entity rotation quaternion has an invalid length.");
        }

        private static void ValidateInteractionHeader(ulong commandId, ulong entityId, ushort actionCode, int dataLength)
        {
            if (commandId == 0) throw new InvalidDataException("Interaction command ID must be non-zero.");
            if (entityId == 0) throw new InvalidDataException("Interaction target entity ID must be non-zero.");
            if (actionCode == 0) throw new InvalidDataException("Interaction action code must be non-zero.");
            if (dataLength < 0 || dataLength > MaxInteractionDataBytes)
                throw new InvalidDataException("Interaction command data exceeds its limit.");
        }
        private static void ValidatePlayerState(PlayerStatePayload value)
        {
            if (value.PlayerSteamId == 0) throw new InvalidDataException("Player Steam ID must be non-zero.");

            if (value.SkinId > 4) throw new InvalidDataException("Unknown player skin ID.");

            ValidateBoundedFinite(value.PositionX, MaxWorldCoordinate, "position X");
            ValidateBoundedFinite(value.PositionY, MaxWorldCoordinate, "position Y");
            ValidateBoundedFinite(value.PositionZ, MaxWorldCoordinate, "position Z");

            ValidateBoundedFinite(value.VelocityX, MaxVelocity, "velocity X");
            ValidateBoundedFinite(value.VelocityY, MaxVelocity, "velocity Y");
            ValidateBoundedFinite(value.VelocityZ, MaxVelocity, "velocity Z");

            ValidateQuaternionComponent(value.RotationX, "rotation X");
            ValidateQuaternionComponent(value.RotationY, "rotation Y");
            ValidateQuaternionComponent(value.RotationZ, "rotation Z");
            ValidateQuaternionComponent(value.RotationW, "rotation W");

            float lengthSquared =
                value.RotationX * value.RotationX +
                value.RotationY * value.RotationY +
                value.RotationZ * value.RotationZ +
                value.RotationW * value.RotationW;

            if (lengthSquared < MinQuaternionLengthSquared ||
                lengthSquared > MaxQuaternionLengthSquared)
            {
                throw new InvalidDataException("Player rotation quaternion has an invalid length.");
            }
        }

        private static void ValidateQuaternionComponent(float value, string fieldName)
        {
            if (!IsFinite(value) || value < -1.1f || value > 1.1f)
                throw new InvalidDataException("Player " + fieldName + " is outside the accepted range.");
        }

        private static void ValidateBoundedFinite(float value, float maximum, string fieldName)
        {
            if (!IsFinite(value) || value < -maximum || value > maximum)
                throw new InvalidDataException("Player " + fieldName + " is outside the accepted range.");
        }

        private static bool IsFinite(float value)
        {
            return !Single.IsNaN(value) && !Single.IsInfinity(value);
        }

        private static void WriteBoundedString(BinaryWriter writer, string value, int maxBytes)
        {
            string safeValue = value ?? String.Empty;
            byte[] bytes = Encoding.UTF8.GetBytes(safeValue);
            if (bytes.Length > maxBytes)
                throw new InvalidDataException("A handshake string exceeds its byte limit.");

            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }

        private static string ReadBoundedString(BinaryReader reader, int maxBytes)
        {
            ushort length = reader.ReadUInt16();
            if (length > maxBytes)
                throw new InvalidDataException("A handshake string exceeds its byte limit.");

            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length)
                throw new EndOfStreamException("The handshake string is truncated.");
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
