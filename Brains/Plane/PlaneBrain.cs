using UnityEngine;

namespace CupheadBot
{
    public static class PlaneBrain
    {
        public const int MaxAltPaths = 4;

        public static readonly Vector2[] PredictedPath = new Vector2[PlaneManeuvers.Horizon];
        public static readonly Vector2[][] AltPaths = new Vector2[MaxAltPaths][];
        public static readonly bool[] AltPathHits = new bool[MaxAltPaths];
        public static int AltPathCount = 0;

        public static string LastAction = "None";
        public static float LastScore = 0f;
        public static readonly CandidateInfo[] LastCandidates = new CandidateInfo[5];
        public static int LastCandidateCount = 0;
        public static bool LastParryOut, LastShrinkOut, LastSuperOut;

        private static int _lastIdx = 0;
        private static bool _wasParryPressed = false;
        private static bool _wasShrinkPressed = false;

        static PlaneBrain()
        {
            for (int i = 0; i < MaxAltPaths; i++)
                AltPaths[i] = new Vector2[PlaneManeuvers.Horizon];
        }

        public static void Decide(WorldState state)
        {
            float dt = Mathf.Max(CupheadTime.FixedDelta, 0.008f);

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

            bool bestSafe = !bestResult.AnyHit;
            float bestMinDist = bestResult.MinHazardDist;

            bool parry = false;
            bool canParryNow = !chosen.Shrink && !state.PlaneShrunk &&
                               !state.PlaneWeaponBusy && !state.PlaneIsStoned &&
                               state.PlaneParryState == PlanePlayerParryController.ParryState.Ready;

            if (canParryNow && state.Parryables.Count > 0 && (bestSafe || bestResult.ParriedOnTick0))
            {
                Vector2 pCenter = state.PlayerBounds.center;
                float parryRange = state.IsChalice ? 102f : 86f;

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

                    if (Vector2.Distance(pCenter, pEnt.Bounds.center) < parryRange &&
                        IsPlaneParrySafe(state, pEnt.RootInstanceId))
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
                out bool shoot,
                out bool fireSuper,
                out bool switchWeapon);

            // Release Dash while in cooldown or busy so GetButtonDown fires on the exact tick ShrinkState becomes Ready
            bool shrinkOut = chosen.Shrink &&
                             state.PlaneShrinkState != PlanePlayerAnimationController.ShrinkStates.Cooldown &&
                             !state.PlaneParrying && !state.PlaneWeaponBusy && !state.PlaneIsStoned && !parry;
            _wasShrinkPressed = shrinkOut;

            LastParryOut = parry;
            LastShrinkOut = shrinkOut;
            LastSuperOut = fireSuper;

            float axisX = state.ControlsReversed ? -chosen.AxisX : chosen.AxisX;
            float axisY = state.ControlsReversed ? -chosen.AxisY : chosen.AxisY;

            BotInput.AxisX = axisX;
            BotInput.AxisY = axisY;
            BotInput.SetButton(CupheadButton.Dash, shrinkOut);
            BotInput.SetButton(CupheadButton.Shoot, shoot);
            BotInput.SetButton(CupheadButton.Jump, parry);
            BotInput.SetButton(CupheadButton.Super, fireSuper);
            BotInput.SetButton(CupheadButton.SwitchWeapon, switchWeapon);
            BotInput.SetButton(CupheadButton.Lock, false);
        }

        private static bool IsPlaneParrySafe(WorldState state, int ignoreRootId)
        {
            Vector2 pCenter = state.PlayerBounds.center;
            Vector2 boxHalf = new Vector2(40f, 40f);
            for (int h = 0; h < state.Hazards.Count; h++)
            {
                var haz = state.Hazards[h];
                if (haz.RootInstanceId == ignoreRootId) continue;
                Vector2 baseCenter = haz.IsObb ? haz.ObbCenter : (Vector2)haz.Bounds.center;
                if (CollisionMath.DistanceToEntity(pCenter, boxHalf, haz, baseCenter) < 30f)
                    return false;
            }
            return true;
        }
    }
}