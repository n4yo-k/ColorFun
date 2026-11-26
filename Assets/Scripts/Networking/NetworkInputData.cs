using Fusion;
using UnityEngine;

namespace ColorFun.Networking
{
    /// <summary>
    /// Estructura de entrada sincronizada para predicción de cliente y simulación en Host Mode.
    /// Embalada en bits y flotantes compactos para mínimo uso de ancho de banda.
    /// </summary>
    public struct NetworkInputData : INetworkInput
    {
        public const byte BUTTON_JUMP = 1 << 0;
        public const byte BUTTON_DOUBLE_JUMP = 1 << 1;
        public const byte BUTTON_TACKLE = 1 << 2;
        public const byte BUTTON_USE_POWERUP = 1 << 3;
        public const byte BUTTON_INTERACT = 1 << 4;
        public const byte BUTTON_GHOST_ACTION = 1 << 5;

        public Vector2 Movement;
        public NetworkButtons Buttons;
        public float Yaw;
        public float Pitch;

        public bool IsJumpPressed => Buttons.IsSet(0);
        public bool IsDoubleJumpPressed => Buttons.IsSet(1);
        public bool IsTacklePressed => Buttons.IsSet(2);
        public bool IsUsePowerUpPressed => Buttons.IsSet(3);
        public bool IsInteractPressed => Buttons.IsSet(4);
        public bool IsGhostActionPressed => Buttons.IsSet(5);
    }
}
