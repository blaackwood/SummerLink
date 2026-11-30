using System;
using System.IO;

namespace MscCoop.Protocol
{
    /// <summary>
    /// Encodes and decodes a bounded, versioned frame.
    /// All integer fields are little-endian (BinaryWriter/BinaryReader format).
    /// Header layout: 4-byte magic, ushort version, byte type, byte flags,
    /// uint sequence, int32 payload length, payload bytes.
    /// </summary>
    public static class FrameCodec
    {
        public const ushort CurrentProtocolVersion = 6;
        public const int HeaderLength = 16;
        public const int MaxPayloadLength = 1024 * 1024;

        private static readonly byte[] Magic = new byte[] { 0x4D, 0x53, 0x43, 0x50 }; // "MSCP"

        public static void WriteFrame(Stream stream, ProtocolFrame frame)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            if (frame == null) throw new ArgumentNullException("frame");
            if (!stream.CanWrite) throw new ArgumentException("Stream is not writable.", "stream");

            byte[] payload = frame.Payload ?? new byte[0];
            if (payload.Length > MaxPayloadLength)
                throw new InvalidDataException("Payload exceeds the protocol limit.");

            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(Magic);
            writer.Write(frame.ProtocolVersion);
            writer.Write(frame.MessageType);
            writer.Write(frame.Flags);
            writer.Write(frame.Sequence);
            writer.Write(payload.Length);
            writer.Write(payload);
            writer.Flush();
        }

        /// <summary>
        /// Returns false only when the stream is cleanly at EOF before a new frame.
        /// A truncated frame or invalid header raises InvalidDataException/EndOfStreamException.
        /// </summary>
        public static bool TryReadFrame(Stream stream, out ProtocolFrame frame)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            if (!stream.CanRead) throw new ArgumentException("Stream is not readable.", "stream");

            frame = null;
            int first = stream.ReadByte();
            if (first < 0) return false;

            byte[] magic = new byte[4];
            magic[0] = (byte)first;
            ReadExactly(stream, magic, 1, 3);
            for (int i = 0; i < Magic.Length; i++)
            {
                if (magic[i] != Magic[i])
                    throw new InvalidDataException("Invalid protocol frame signature.");
            }

            BinaryReader reader = new BinaryReader(stream);
            ushort version = reader.ReadUInt16();
            byte messageType = reader.ReadByte();
            byte flags = reader.ReadByte();
            uint sequence = reader.ReadUInt32();
            int payloadLength = reader.ReadInt32();

            if (version != CurrentProtocolVersion)
                throw new InvalidDataException("Unsupported protocol version: " + version + ".");
            if (payloadLength < 0 || payloadLength > MaxPayloadLength)
                throw new InvalidDataException("Invalid payload length.");

            byte[] payload = new byte[payloadLength];
            ReadExactly(stream, payload, 0, payloadLength);

            frame = new ProtocolFrame();
            frame.ProtocolVersion = version;
            frame.MessageType = messageType;
            frame.Flags = flags;
            frame.Sequence = sequence;
            frame.Payload = payload;
            return true;
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0)
                    throw new EndOfStreamException("The protocol frame ended unexpectedly.");
                total += read;
            }
        }
    }
}
