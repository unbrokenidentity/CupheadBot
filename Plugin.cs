using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace CupheadBot
{
    [BepInPlugin("com.cuphead.bot", "CupheadBot", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        private static Plugin _instance;
        private readonly WorldState _state = new WorldState();
        private float _lastStepFixedTime = -1f;

        private void Awake()
        {
            _instance = this;
            Harmony.CreateAndPatchAll(typeof(BotInput).Assembly, "com.cuphead.bot");
            Logger.LogInfo("CupheadBot v0.1.0 by @unbrokenidentity successfuly loaded.");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                BotInput.Enabled = !BotInput.Enabled;
                if (!BotInput.Enabled) BotInput.ClearAll();
                Logger.LogInfo("Bot: " + (BotInput.Enabled ? "ON" : "OFF"));
            }

            if (Input.GetKeyDown(KeyCode.F2))
                DebugOverlay.Enabled = !DebugOverlay.Enabled;

            if (Input.GetKeyDown(KeyCode.F3))
            {
                string path = FlightRecorder.DumpToFile("Manual F3");
                Logger.LogInfo("BlackBox saved to: " + path);
            }
        }

        private void FixedUpdate()
        {
            StepBotOnce();
        }

        internal static void StepBotOnce()
        {
            if (_instance == null) return;
            if (Mathf.Abs(Time.fixedTime - _instance._lastStepFixedTime) < 0.0001f) return;
            _instance._lastStepFixedTime = Time.fixedTime;

            WorldScanner.Scan(_instance._state);

            if (!BotInput.IsControlling())
            {
                BotInput.StepFixedUpdate();
                FlightRecorder.Record(_instance._state, false, false, false, false);
                return;
            }

            if (_instance._state.Mode == PlayerMode.Plane)
            {
                PlaneBrain.Decide(_instance._state);
                BotInput.StepFixedUpdate();
                FlightRecorder.Record(_instance._state, PlaneBrain.LastParryOut, PlaneBrain.LastShrinkOut, false, PlaneBrain.LastSuperOut);
            }
            else
            {
                GroundBrain.Decide(_instance._state);
                BotInput.StepFixedUpdate();
                FlightRecorder.Record(_instance._state, GroundBrain.LastJumpOut, GroundBrain.LastDashOut, GroundBrain.LastLockOut, GroundBrain.LastSuperOut);
            }
        }

        private void OnGUI()
        {
            DebugOverlay.Draw(_state);
        }

        [HarmonyPatch(typeof(LevelPlayerMotor), "FixedUpdate")]
        private static class Patch_LevelMotorFixedUpdate
        {
            private static void Prefix(LevelPlayerMotor __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce();
            }
        }

        [HarmonyPatch(typeof(LevelPlayerWeaponManager), "FixedUpdate")]
        private static class Patch_LevelWeaponFixedUpdate
        {
            private static void Prefix(LevelPlayerWeaponManager __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce();
            }
        }

        [HarmonyPatch(typeof(PlanePlayerMotor), "FixedUpdate")]
        private static class Patch_PlaneMotorFixedUpdate
        {
            private static void Prefix(PlanePlayerMotor __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce();
            }
        }

        [HarmonyPatch(typeof(PlanePlayerWeaponManager), "FixedUpdate")]
        private static class Patch_PlaneWeaponFixedUpdate
        {
            private static void Prefix(PlanePlayerWeaponManager __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce();
            }
        }
    }
}