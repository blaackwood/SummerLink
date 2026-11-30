using System;

namespace MscCoop.Protocol
{
    /// <summary>
    /// A transport-independent message envelope for the private two-player protocol.
    /// It deliberately uses a new magic value and protocol version, unrelated to MSCO.
    /// </summary>
    public sealed class ProtocolFrame
    {
        public ushort ProtocolVersion;
        public byte MessageType;
        public byte Flags;
        public uint Sequence;
        public byte[] Payload;
    }
}
