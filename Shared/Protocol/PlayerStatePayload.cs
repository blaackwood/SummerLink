using System;

namespace MscCoop.Protocol
{
    [Flags]
    public enum PlayerStateFlags : byte
    {
        None = 0,
        HasPlayerRootPose = 1,
        HasCameraPose = 128,
        InVehicle = 2,
        Seated = 4,
        Crouched = 8,
        Grounded = 16,
        Running = 32,
        Walking = 64,
    }

    /// <summary>
    /// Transport-only player pose sample.
    /// The pose flag distinguishes the player root from the camera fallback.
    /// </summary>
    public sealed class PlayerStatePayload
    {
        public const int EncodedLength = 51;

        public ulong PlayerSteamId;
        public float PositionX;
        public float PositionY;
        public float PositionZ;

        public float RotationX;
        public float RotationY;
        public float RotationZ;
        public float RotationW;

        public float VelocityX;
        public float VelocityY;
        public float VelocityZ;

        public byte Flags;
        public byte AnimationState;
        public byte SkinId;
    }
}
