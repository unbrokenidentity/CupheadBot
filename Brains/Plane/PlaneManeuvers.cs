using UnityEngine;

namespace CupheadBot
{
    internal struct PlaneManeuver
    {
        public float AxisX;
        public float AxisY;
        public bool Shrink;
        public string Label;

        public PlaneManeuver(float x, float y, bool shrink, string label)
        {
            AxisX = x;
            AxisY = y;
            Shrink = shrink;
            Label = label;
        }
    }

    internal struct PlaneSimState
    {
        public Vector2 Pos;
        public Vector2 TargetPos;
        public PlanePlayerAnimationController.ShrinkStates ShrinkState;
        public float ShrinkCooldown;
        public bool DashHeld;
        public int SmokeInvulnTicks;
        public int PostUnshrinkTicks;

        public PlanePlayerParryController.ParryState ParryState;
        public float ParryCooldown;
        public int ParriedRootId;
        public int FirstParryTick;
        public bool TouchedParry;
        public bool TouchedParrySwitch;
        public float MinParrySwitchDist;

        public int FirstHitTick;
        public int FirstHitHazardId;
        public string FirstHitHazardName;
        public Vector2 FirstHitSimPos;
        public Vector2 FirstHitHazPos;
        public int FirstRealHitTick;
        public float FirstHitDist;
        public int HitCount;
        public int FirstHardHitTick;
        public int HardHitCount;
        public int FirstSoftHitTick;
        public int SoftHitCount;
        public float MinHazardDist;
        public float MinPostUnshrinkDist;
    }

    internal struct PlaneSimResult
    {
        public bool Valid;
        public bool AnyHit;
        public bool TouchedParry;
        public bool TouchedParrySwitch;
        public bool ParriedOnTick0;
        public bool EndShrunk;
        public bool EndInCooldown;
        public int FirstHitTick;
        public int FirstHitHazardId;
        public string FirstHitHazardName;
        public Vector2 FirstHitSimPos;
        public Vector2 FirstHitHazPos;
        public int FirstRealHitTick;
        public float FirstHitDist;
        public int HitCount;
        public int FirstHardHitTick;
        public int HardHitCount;
        public int FirstSoftHitTick;
        public int SoftHitCount;
        public float MinHazardDist;
        public float MinPostUnshrinkDist;
        public float MinParrySwitchDist;
        public Vector2 EndPos;

        public int EscapeWays;
        public float BestTerminalScore;
        public int BestEscapePolicy;
        public bool TerminalChecked;

        public bool AnyHardHit
        {
            get { return HardHitCount > 0 || FirstHitTick < 18; }
        }

        public bool AnySoftHit
        {
            get { return SoftHitCount > 0; }
        }
    }

    internal static class PlaneManeuvers
    {
        public const int BeamHorizon = 40;
        public const int TerminalRolloutTicks = 16;
        public const int TotalHorizon = BeamHorizon + TerminalRolloutTicks;
        public const int NumSteps = 5;
        public static readonly int[] StepStarts = { 0, 2, 6, 13, 24 };
        public static readonly int[] StepLengths = { 2, 4, 7, 11, 16 };

        public static readonly PlaneManeuver[] All =
        {
            new PlaneManeuver( 0f,  0f, false, "Hold"),
            new PlaneManeuver( 0f,  1f, false, "Up"),
            new PlaneManeuver( 0f, -1f, false, "Down"),
            new PlaneManeuver(-1f,  0f, false, "Left"),
            new PlaneManeuver( 1f,  0f, false, "Right"),
            new PlaneManeuver(-1f,  1f, false, "UpLeft"),
            new PlaneManeuver( 1f,  1f, false, "UpRight"),
            new PlaneManeuver(-1f, -1f, false, "DownLeft"),
            new PlaneManeuver( 1f, -1f, false, "DownRight"),
            new PlaneManeuver( 0f,  0f, true, "ShrinkHold"),
            new PlaneManeuver( 0f,  1f, true, "ShrinkUp"),
            new PlaneManeuver( 0f, -1f, true, "ShrinkDown"),
            new PlaneManeuver(-1f,  0f, true, "ShrinkLeft"),
            new PlaneManeuver( 1f,  0f, true, "ShrinkRight"),
            new PlaneManeuver(-1f,  1f, true, "ShrinkUpLeft"),
            new PlaneManeuver( 1f,  1f, true, "ShrinkUpRight"),
            new PlaneManeuver(-1f, -1f, true, "ShrinkDownLeft"),
            new PlaneManeuver( 1f, -1f, true, "ShrinkDownRight")
        };

        public static bool IsStepFeasible(int manIdx, in PlaneSimState s, int stepLen, float dt)
        {
            return IsStepFeasible(manIdx, in s, stepLen, dt, out _);
        }

        public static bool IsStepFeasible(int manIdx, in PlaneSimState s, int stepLen, float dt, out string pruneReason)
        {
            pruneReason = null;
            if (!All[manIdx].Shrink) return true;

            // Prune redundant shrink branches when cooldown lasts through the entire step
            if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown &&
                s.ShrinkCooldown > (stepLen + 1) * dt)
            {
                pruneReason = "ShrinkCooldown";
                return false;
            }

            return true;
        }
    }
}
