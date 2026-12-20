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
        public int HitCount;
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
        public int HitCount;
        public float MinHazardDist;
        public float MinPostUnshrinkDist;
        public float MinParrySwitchDist;
        public Vector2 EndPos;
    }

    internal static class PlaneManeuvers
    {
        public const int Horizon = 40;
        public const int NumSteps = 4;
        public static readonly int[] StepStarts = { 0, 5, 13, 25 };
        public static readonly int[] StepLengths = { 5, 8, 12, 15 };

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
            if (!All[manIdx].Shrink) return true;

            // Prune redundant shrink branches when cooldown lasts through the entire step
            if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown &&
                s.ShrinkCooldown > (stepLen + 1) * dt)
            {
                return false;
            }

            return true;
        }
    }
}