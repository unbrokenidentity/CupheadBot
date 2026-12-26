using UnityEngine;

namespace CupheadBot
{
    public static class PlaneBrain
    {
        public const int MaxAltPaths = 4;

        public static readonly Vector2[] PredictedPath = new Vector2[PlaneManeuvers.TotalHorizon];
        public static readonly bool[] PredictedShrunk = new bool[PlaneManeuvers.TotalHorizon];
        public static readonly Vector2[][] AltPaths = new Vector2[MaxAltPaths][];
        public static readonly bool[] AltPathHits = new bool[MaxAltPaths];
        public static int AltPathCount = 0;

        public static string LastAction = "None";
        public static string LastPlanSequence = "";
        public static float LastScore = 0f;
        public static readonly CandidateInfo[] LastCandidates = new CandidateInfo[5];
        public static int LastCandidateCount = 0;
        public static readonly RootBranchInfo[] LastRootStatuses = new RootBranchInfo[18];
        public static int LastRootStatusCount = 0;
        public static bool LastParryOut, LastShrinkOut, LastSuperOut;
        public static bool LastShootOut, LastSwitchOut;
        public static float LastRawAxisX, LastRawAxisY;

        private static int _lastIdx = 0;
        private static PlaneSimResult _lastBestResult;
        private static bool _wasParryPressed = false;
        private static bool _wasShrinkPressed = false;
        private static bool _wasStoneMashPressed = false;

        static PlaneBrain()
        {
            for (int i = 0; i < MaxAltPaths; i++)
                AltPaths[i] = new Vector2[PlaneManeuvers.TotalHorizon];
        }

        public static void ResetState()
        {
            _lastIdx = 0;
            _lastBestResult = default(PlaneSimResult);
            _wasParryPressed = false;
            _wasShrinkPressed = false;
            _wasStoneMashPressed = false;
            LastAction = "None";
            LastPlanSequence = "";
            LastScore = 0f;
            LastCandidateCount = 0;
            LastRootStatusCount = 0;
            AltPathCount = 0;
            LastParryOut = LastShrinkOut = LastSuperOut = LastShootOut = LastSwitchOut = false;
            LastRawAxisX = LastRawAxisY = 0f;
            PlanePlanner.ResetState();
            PlaneCombat.ResetState();
        }

        public static void Decide(WorldState state)
        {
            Decide(state, CupheadTime.FixedDelta);
        }

        public static void Decide(WorldState state, float dt)
        {
            dt = Mathf.Max(dt, 0.008f);

            int winnerIdx = PlanePlanner.Plan(
                state,
                dt,
                _lastIdx,
                _wasShrinkPressed,
                out PlaneSimResult bestResult,
                out float bestScore,
                PredictedPath);

            _lastIdx = winnerIdx;
            PlaneManeuver chosen = PlaneManeuvers.All[winnerIdx];
            LastAction = chosen.Label;
            LastScore = bestScore;
            _lastBestResult = bestResult;

            ApplyControls(state, chosen, in bestResult);
        }

        public static void StepCached(WorldState state, int tickOffset)
        {
            int cachedIdx = PlanePlanner.GetCachedIdxForOffset(tickOffset);
            if (cachedIdx < 0 || cachedIdx >= PlaneManeuvers.All.Length)
                cachedIdx = 0;

            PlaneManeuver chosen = PlaneManeuvers.All[cachedIdx];
            _lastIdx = cachedIdx;
            LastAction = chosen.Label + "*";

            ApplyControls(state, chosen, in _lastBestResult);
        }

        private static void ApplyControls(WorldState state, PlaneManeuver chosen, in PlaneSimResult bestResult)
        {
            bool bestSafe = !bestResult.AnyHit;
            float bestMinDist = bestResult.MinHazardDist;
            bool panicSuper = bestResult.AnyHit && bestResult.FirstHitTick <= 10 &&
                              !state.IsPostHitInvuln &&
                              state.SuperMeter >= 50f && state.EquippedCharm != Charm.charm_EX &&
                              state.IsChalice;

            bool parry = false;
            bool canParryNow = !chosen.Shrink && !state.PlaneShrunk &&
                               !state.PlaneWeaponBusy && !state.PlaneIsStoned &&
                               state.PlaneParryState == PlanePlayerParryController.ParryState.Ready;

            if (canParryNow && state.Parryables.Count > 0 && bestResult.ParriedOnTick0)
            {
                Vector2 pCenter = state.PlayerBounds.center;
                float parryRange = state.IsChalice ? 102f : 86f;
                float parryPad = state.IsChalice ? 56f : 44f;

                for (int i = 0; i < state.Parryables.Count; i++)
                {
                    var pEnt = state.Parryables[i];
                    if (pEnt.IsParrySwitch && BossHints.Current.DeferParrySwitches)
                        continue;

                    if (pEnt.IsParrySwitch && BossHints.Current.HasPendingParrySwitch &&
                        Vector2.Distance(pEnt.Bounds.center, BossHints.Current.PendingParrySwitchPos) > 65f)
                    {
                        continue;
                    }

                    float dx = Mathf.Abs(pCenter.x - pEnt.Bounds.center.x);
                    float dy = Mathf.Abs(pCenter.y - pEnt.Bounds.center.y);
                    bool inRange = (dx <= pEnt.Bounds.extents.x + parryPad && dy <= pEnt.Bounds.extents.y + parryPad) ||
                                   Vector2.Distance(pCenter, pEnt.Bounds.center) < parryRange;

                    if (inRange)
                    {
                        parry = !_wasParryPressed;
                        break;
                    }
                }
            }
            _wasParryPressed = parry;

            PlaneCombat.DecideCombat(
                state,
                chosen.Shrink,
                parry,
                bestSafe,
                bestMinDist,
                panicSuper,
                out bool shoot,
                out bool fireSuper,
                out bool switchWeapon);

            // Release Dash while in cooldown or busy so GetButtonDown fires on the exact tick ShrinkState becomes Ready
            bool shrinkOut = chosen.Shrink &&
                             state.PlaneShrinkState != PlanePlayerAnimationController.ShrinkStates.Cooldown &&
                             !state.PlaneParrying && !state.PlaneWeaponBusy && !state.PlaneIsStoned && !parry;
            _wasShrinkPressed = shrinkOut;

            // Mash Lock (unused in plane mode) to trigger PlayerStatsManager.UpdateStone GetAnyButtonDown
            bool mashStone = state.PlaneIsStoned && !_wasStoneMashPressed;
            _wasStoneMashPressed = mashStone;

            LastParryOut = parry;
            LastShrinkOut = shrinkOut;
            LastSuperOut = fireSuper;
            LastShootOut = shoot;
            LastSwitchOut = switchWeapon;
            LastRawAxisX = chosen.AxisX;
            LastRawAxisY = chosen.AxisY;

            float axisX = state.ControlsReversed ? -chosen.AxisX : chosen.AxisX;
            float axisY = state.ControlsReversed ? -chosen.AxisY : chosen.AxisY;

            BotInput.AxisX = axisX;
            BotInput.AxisY = axisY;
            BotInput.SetButton(CupheadButton.Dash, shrinkOut);
            BotInput.SetButton(CupheadButton.Shoot, shoot);
            BotInput.SetButton(CupheadButton.Jump, parry);
            BotInput.SetButton(CupheadButton.Super, fireSuper);
            BotInput.SetButton(CupheadButton.SwitchWeapon, switchWeapon);
            BotInput.SetButton(CupheadButton.Lock, mashStone);
        }

    }
}
