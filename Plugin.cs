using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[assembly: InternalsVisibleTo("CupheadBot.Tests")]

namespace CupheadBot
{
    [BepInPlugin("com.cuphead.bot", "CupheadBot", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        private static Plugin _instance;
        private readonly WorldState _state = new WorldState();
        private float _lastStepFixedTime = -1f;
        private int _lastPlanFrameCount = -1;
        private int _substepsThisFrame = 0;

        public static float LastScanMs = 0f;
        public static float LastPlanMs = 0f;
        public static float LastTotalMs = 0f;

        internal static int SubstepsThisFrame => _instance != null ? _instance._substepsThisFrame : 0;

        private static float ElapsedMs(long startTicks, long endTicks)
        {
            return (float)((endTicks - startTicks) * 1000.0 / Stopwatch.Frequency);
        }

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

            if (Input.GetKeyDown(KeyCode.F5))
                GauntletRunner.Toggle();

            if (Input.GetKeyDown(KeyCode.F6))
                GauntletRunner.SkipCurrent();

            GauntletRunner.Update();
        }

        private void FixedUpdate()
        {
            StepBotOnce("Plugin");
        }

        internal static void StepBotOnce(string source)
        {
            if (_instance == null) return;
            if (Mathf.Abs(Time.fixedTime - _instance._lastStepFixedTime) < 0.0001f) return;
            _instance._lastStepFixedTime = Time.fixedTime;

            long startTs = Stopwatch.GetTimestamp();
            bool canReuseFramePlan = BotInput.IsControlling() &&
                                     Time.frameCount == _instance._lastPlanFrameCount;

            if (canReuseFramePlan)
            {
                _instance._substepsThisFrame++;
                PlayerScanner.ScanArenaAndPlayer(_instance._state, out _);
                long reuseScanEndTs = Stopwatch.GetTimestamp();
                long reusePlanStartTs = reuseScanEndTs;

                if (_instance._state.Mode == PlayerMode.Plane)
                {
                    PlaneBrain.StepCached(_instance._state, _instance._substepsThisFrame);
                    BotInput.StepFixedUpdate();
                    FlightRecorder.Record(_instance._state,
                        PlaneBrain.LastRawAxisX, PlaneBrain.LastRawAxisY,
                        PlaneBrain.LastShootOut, PlaneBrain.LastParryOut, PlaneBrain.LastShrinkOut,
                        false, PlaneBrain.LastSuperOut, PlaneBrain.LastSwitchOut, source + "Sub");
                }
                else
                {
                    GroundBrain.StepCached(_instance._state, _instance._substepsThisFrame);
                    BotInput.StepFixedUpdate();
                    FlightRecorder.Record(_instance._state,
                        GroundBrain.LastRawAxisX, GroundBrain.LastRawAxisY,
                        GroundBrain.LastShootOut, GroundBrain.LastJumpOut, GroundBrain.LastDashOut,
                        GroundBrain.LastLockOut, GroundBrain.LastSuperOut, GroundBrain.LastSwitchOut, source + "Sub");
                }
                GauntletRunner.OnFixedUpdate(_instance._state);
                LastScanMs = ElapsedMs(startTs, reuseScanEndTs);
                LastPlanMs = ElapsedMs(reusePlanStartTs, Stopwatch.GetTimestamp());
                LastTotalMs = ElapsedMs(startTs, Stopwatch.GetTimestamp());
                return;
            }

            _instance._substepsThisFrame = 0;
            WorldScanner.Scan(_instance._state);
            long scanEndTs = Stopwatch.GetTimestamp();
            float scanMs = ElapsedMs(startTs, scanEndTs);

            if (!BotInput.IsControlling())
            {
                BotInput.ClearAll();
                BotInput.StepFixedUpdate();
                FlightRecorder.Record(_instance._state, 0f, 0f, false, false, false, false, false, false, source);
                GauntletRunner.OnFixedUpdate(_instance._state);
                LastScanMs = scanMs;
                LastPlanMs = 0f;
                LastTotalMs = ElapsedMs(startTs, Stopwatch.GetTimestamp());
                return;
            }

            _instance._lastPlanFrameCount = Time.frameCount;
            long planStartTs = Stopwatch.GetTimestamp();
            if (_instance._state.Mode == PlayerMode.Plane)
            {
                PlaneBrain.Decide(_instance._state);
                long planEndTs = Stopwatch.GetTimestamp();
                BotInput.StepFixedUpdate();
                FlightRecorder.Record(_instance._state,
                    PlaneBrain.LastRawAxisX, PlaneBrain.LastRawAxisY,
                    PlaneBrain.LastShootOut, PlaneBrain.LastParryOut, PlaneBrain.LastShrinkOut,
                    false, PlaneBrain.LastSuperOut, PlaneBrain.LastSwitchOut, source);
                GauntletRunner.OnFixedUpdate(_instance._state);
                LastScanMs = scanMs;
                LastPlanMs = ElapsedMs(planStartTs, planEndTs);
                LastTotalMs = ElapsedMs(startTs, Stopwatch.GetTimestamp());
            }
            else
            {
                GroundBrain.Decide(_instance._state);
                long planEndTs = Stopwatch.GetTimestamp();
                BotInput.StepFixedUpdate();
                FlightRecorder.Record(_instance._state,
                    GroundBrain.LastRawAxisX, GroundBrain.LastRawAxisY,
                    GroundBrain.LastShootOut, GroundBrain.LastJumpOut, GroundBrain.LastDashOut,
                    GroundBrain.LastLockOut, GroundBrain.LastSuperOut, GroundBrain.LastSwitchOut, source);
                GauntletRunner.OnFixedUpdate(_instance._state);
                LastScanMs = scanMs;
                LastPlanMs = ElapsedMs(planStartTs, planEndTs);
                LastTotalMs = ElapsedMs(startTs, Stopwatch.GetTimestamp());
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
                    StepBotOnce("LevelMotor");
            }
        }

        [HarmonyPatch(typeof(LevelPlayerColliderManager), "FixedUpdate")]
        private static class Patch_LevelColliderFixedUpdate
        {
            private static void Prefix(LevelPlayerColliderManager __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("LevelCollider");
            }
        }

        [HarmonyPatch(typeof(LevelPlayerWeaponManager), "FixedUpdate")]
        private static class Patch_LevelWeaponFixedUpdate
        {
            private static void Prefix(LevelPlayerWeaponManager __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("LevelWeapon");
            }
        }

        [HarmonyPatch(typeof(PlanePlayerMotor), "FixedUpdate")]
        private static class Patch_PlaneMotorFixedUpdate
        {
            private static void Prefix(PlanePlayerMotor __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("PlaneMotor");
            }
        }

        [HarmonyPatch(typeof(PlanePlayerWeaponManager), "FixedUpdate")]
        private static class Patch_PlaneWeaponFixedUpdate
        {
            private static void Prefix(PlanePlayerWeaponManager __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("PlaneWeapon");
            }
        }

        [HarmonyPatch(typeof(PlanePlayerParryController), "FixedUpdate")]
        private static class Patch_PlaneParryFixedUpdate
        {
            private static void Prefix(PlanePlayerParryController __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("PlaneParry");
            }
        }

        [HarmonyPatch(typeof(PlayerStatsManager), "FixedUpdate")]
        private static class Patch_PlayerStatsFixedUpdate
        {
            private static void Prefix(PlayerStatsManager __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("PlayerStats");
            }
        }

        [HarmonyPatch]
        private static class Patch_PlaneAnimFixedUpdate
        {
            private static MethodBase _target;

            private static bool Prepare()
            {
                _target = typeof(PlanePlayerAnimationController).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return _target != null;
            }

            private static MethodBase TargetMethod()
            {
                return _target;
            }

            private static void Prefix(PlanePlayerAnimationController __instance)
            {
                var p1 = PlayerManager.GetPlayer(PlayerId.PlayerOne);
                if (p1 != null && __instance.gameObject == p1.gameObject)
                    StepBotOnce("PlaneAnim");
            }
        }
    }
}