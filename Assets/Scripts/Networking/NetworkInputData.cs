using Fusion;
using UnityEngine;

namespace ColorFun.Networking
{
    /// <summary>
    /// Estructura compacta de entrada de red para Photon Fusion 2.
    /// </summary>
    public struct NetworkInputData : INetworkInput
    {
        public const int ButtonJump = 0;
        public const int ButtonTackle = 1;
        public const int ButtonUsePowerUp = 2;
        public const int ButtonVerticalUp = 3;
        public const int ButtonVerticalDown = 4;
        public const int ButtonDash = 5;
        public const int ButtonProjectile = 6;

        public Vector2 Movement;
        public NetworkButtons Buttons;

        public bool IsJumpHeld => Buttons.IsSet(ButtonJump);
        public bool IsTackleHeld => Buttons.IsSet(ButtonTackle);
        public bool IsUsePowerUpHeld => Buttons.IsSet(ButtonUsePowerUp);
        public bool IsVerticalUpHeld => Buttons.IsSet(ButtonVerticalUp);
        public bool IsVerticalDownHeld => Buttons.IsSet(ButtonVerticalDown);
        public bool IsDashHeld => Buttons.IsSet(ButtonDash);
        public bool IsProjectileHeld => Buttons.IsSet(ButtonProjectile);
    }
}
