using System;
using HarmonyLib;
using Rewired;

namespace CupheadBot
{
    public static class BotInput
    {
        public static bool Enabled = false;
        public static float AxisX = 0f;
        public static float AxisY = 0f;

        private static readonly bool[] _desiredButtons = new bool[32];
        private static readonly bool[] _currentButtons = new bool[32];
        private static readonly bool[] _prevButtons = new bool[32];

        public static void SetButton(CupheadButton button, bool pressed)
        {
            int idx = (int)button;
            if (idx >= 0 && idx < _desiredButtons.Length)
                _desiredButtons[idx] = pressed;
        }

        public static bool GetCurrentButton(CupheadButton button)
        {
            int idx = (int)button;
            return idx >= 0 && idx < _currentButtons.Length && _currentButtons[idx];
        }

        public static bool GetSimulatedButtonDown(CupheadButton button)
        {
            int idx = (int)button;
            return idx >= 0 && idx < _currentButtons.Length && _currentButtons[idx] && !_prevButtons[idx];
        }

        public static void ClearAll()
        {
            AxisX = 0f;
            AxisY = 0f;
            Array.Clear(_desiredButtons, 0, _desiredButtons.Length);
        }

        public static void ResetState()
        {
            Enabled = false;
            ClearAll();
            Array.Clear(_currentButtons, 0, _currentButtons.Length);
            Array.Clear(_prevButtons, 0, _prevButtons.Length);
        }

        public static void StepFixedUpdate()
        {
            for (int i = 0; i < _currentButtons.Length; i++)
            {
                _prevButtons[i] = _currentButtons[i];
                _currentButtons[i] = _desiredButtons[i];
            }
        }

        public static bool IsControlling()
        {
            return Enabled
                && Level.Current != null
                && Level.Current.Started
                && !Level.Current.Ending
                && !CupheadTime.IsPaused();
        }

        private static bool IsPlayerOne(Player instance)
        {
            return instance != null && instance == PlayerManager.GetPlayerInput(PlayerId.PlayerOne);
        }

        [HarmonyPatch(typeof(Player), "GetButton", new Type[] { typeof(int) })]
        private static class Patch_GetButton
        {
            private static bool Prefix(Player __instance, int actionId, ref bool __result)
            {
                if (!IsControlling() || !IsPlayerOne(__instance)) return true;
                if (actionId >= 0 && actionId < _currentButtons.Length)
                {
                    __result = _currentButtons[actionId];
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(Player), "GetButtonDown", new Type[] { typeof(int) })]
        private static class Patch_GetButtonDown
        {
            private static bool Prefix(Player __instance, int actionId, ref bool __result)
            {
                if (!IsControlling() || !IsPlayerOne(__instance)) return true;
                if (actionId >= 0 && actionId < _currentButtons.Length)
                {
                    __result = _currentButtons[actionId] && !_prevButtons[actionId];
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(Player), "GetButtonUp", new Type[] { typeof(int) })]
        private static class Patch_GetButtonUp
        {
            private static bool Prefix(Player __instance, int actionId, ref bool __result)
            {
                if (!IsControlling() || !IsPlayerOne(__instance)) return true;
                if (actionId >= 0 && actionId < _currentButtons.Length)
                {
                    __result = !_currentButtons[actionId] && _prevButtons[actionId];
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(Player), "GetButtonTimePressed", new Type[] { typeof(int) })]
        private static class Patch_GetButtonTimePressed
        {
            private static bool Prefix(Player __instance, int actionId, ref float __result)
            {
                if (!IsControlling() || !IsPlayerOne(__instance)) return true;
                if (actionId >= 0 && actionId < _currentButtons.Length)
                {
                    __result = _currentButtons[actionId] ? 0.1f : 0f;
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(Player), "GetAnyButtonDown", new Type[0])]
        private static class Patch_GetAnyButtonDown
        {
            private static bool Prefix(Player __instance, ref bool __result)
            {
                if (!IsControlling() || !IsPlayerOne(__instance)) return true;
                for (int i = 0; i < _currentButtons.Length; i++)
                {
                    if (_currentButtons[i] && !_prevButtons[i])
                    {
                        __result = true;
                        return false;
                    }
                }
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), "GetAxis", new Type[] { typeof(int) })]
        private static class Patch_GetAxis
        {
            private static bool Prefix(Player __instance, int actionId, ref float __result)
            {
                if (!IsControlling() || !IsPlayerOne(__instance)) return true;
                if (actionId == (int)CupheadButton.MoveHorizontal)
                {
                    __result = AxisX;
                    return false;
                }
                if (actionId == (int)CupheadButton.MoveVertical)
                {
                    __result = AxisY;
                    return false;
                }
                return true;
            }
        }
    }
}