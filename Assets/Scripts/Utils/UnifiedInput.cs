using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ColorFun.Utils
{
    /// <summary>
    /// Puente unificado de entrada compatible simultáneamente con el nuevo Input System (com.unity.inputsystem)
    /// y el Input Manager clásico (UnityEngine.Input), evitando InvalidOperationException.
    /// </summary>
    public static class UnifiedInput
    {
        public static Vector2 GetMovementVector()
        {
            float h = 0f;
            float v = 0f;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                return new Vector2(h, v).normalized;
            }
#endif

            try
            {
                h = Input.GetAxisRaw("Horizontal");
                v = Input.GetAxisRaw("Vertical");
                return new Vector2(h, v).normalized;
            }
            catch
            {
                return Vector2.zero;
            }
        }

        public static bool GetKeyDown(KeyCode legacyKey, string newKeyName = "")
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (legacyKey == KeyCode.Mouse0) return mouse.leftButton.wasPressedThisFrame;
                if (legacyKey == KeyCode.Mouse1) return mouse.rightButton.wasPressedThisFrame;
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                switch (legacyKey)
                {
                    case KeyCode.Space: return kb.spaceKey.wasPressedThisFrame;
                    case KeyCode.F: return kb.fKey.wasPressedThisFrame;
                    case KeyCode.E: return kb.eKey.wasPressedThisFrame;
                    case KeyCode.LeftShift: return kb.leftShiftKey.wasPressedThisFrame;
                    case KeyCode.C: return kb.cKey.wasPressedThisFrame;
                    case KeyCode.Tab: return kb.tabKey.wasPressedThisFrame;
                    case KeyCode.Alpha1: return kb.digit1Key.wasPressedThisFrame;
                    case KeyCode.Alpha2: return kb.digit2Key.wasPressedThisFrame;
                    case KeyCode.Alpha3: return kb.digit3Key.wasPressedThisFrame;
                    case KeyCode.Alpha4: return kb.digit4Key.wasPressedThisFrame;
                    case KeyCode.Alpha5: return kb.digit5Key.wasPressedThisFrame;
                    case KeyCode.Alpha6: return kb.digit6Key.wasPressedThisFrame;
                    case KeyCode.Alpha7: return kb.digit7Key.wasPressedThisFrame;
                    case KeyCode.Alpha8: return kb.digit8Key.wasPressedThisFrame;
                    case KeyCode.H: return kb.hKey.wasPressedThisFrame;
                    case KeyCode.T: return kb.tKey.wasPressedThisFrame;
                    case KeyCode.M: return kb.mKey.wasPressedThisFrame;
                    case KeyCode.R: return kb.rKey.wasPressedThisFrame;
                    case KeyCode.K: return kb.kKey.wasPressedThisFrame;
                }
            }
#endif

            try
            {
                return Input.GetKeyDown(legacyKey);
            }
            catch
            {
                return false;
            }
        }

        public static bool GetKey(KeyCode legacyKey)
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (legacyKey == KeyCode.Mouse0) return mouse.leftButton.isPressed;
                if (legacyKey == KeyCode.Mouse1) return mouse.rightButton.isPressed;
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                switch (legacyKey)
                {
                    case KeyCode.Space: return kb.spaceKey.isPressed;
                    case KeyCode.F: return kb.fKey.isPressed;
                    case KeyCode.E: return kb.eKey.isPressed;
                    case KeyCode.LeftShift: return kb.leftShiftKey.isPressed;
                    case KeyCode.C: return kb.cKey.isPressed;
                }
            }
#endif

            try
            {
                return Input.GetKey(legacyKey);
            }
            catch
            {
                return false;
            }
        }
    }
}
