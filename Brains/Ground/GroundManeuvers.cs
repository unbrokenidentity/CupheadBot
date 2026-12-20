using UnityEngine;

namespace CupheadBot
{
    internal enum GroundManeuver
    {
        Stand,
        WalkLeft,
        WalkRight,
        Duck,
        JumpShort,
        JumpFull,
        JumpShortLeft,
        JumpShortRight,
        JumpFullLeft,
        JumpFullRight,
        DashLeft,
        DashRight,
        DropPlatform
    }

    internal struct SimState
    {
        public Vector2 Pos;
        public float VelYNorm;
        public bool Grounded;
        public int PlatIdx;
        public bool Dashing;
        public bool DashStarting;
        public bool CanAirDash;
        public int DashDir;
        public float DashTimer;
        public LevelPlayerMotor.JumpManager.State JumpState;
        public float JumpHoldTimer;
        public float FloatTimer;
        public bool DoubleJumped;
        public bool WantDuck;

        public bool JumpBtnHeld;
        public int ReleaseTicksInAir;
        public bool LeftAllPlatformsOverDanger;

        public int PostDashTicksRemaining;
        public int ParriedRootId;
        public int FirstHitTick;
        public int HitCount;
        public float MinHazardDist;
        public float MinPostDashHazardDist;
        public float MinParrySwitchDist;
        public float MaxY;
        public bool TouchedParry;
        public bool TouchedParrySwitch;
        public bool SmokeDashedThroughWide;
    }

    internal struct SimResult
    {
        public bool Valid;
        public bool AnyHit;
        public bool TouchedParry;
        public bool TouchedParrySwitch;
        public bool SmokeDashedThroughWide;
        public bool EndGrounded;
        public bool EndOnPlatform;
        public bool EndFallingOverDanger;
        public bool LeftAllPlatformsOverDanger;
        public bool EndCanAirDash;
        public bool EndDoubleJumped;
        public int EndPlatIdx;
        public int FirstHitTick;
        public int HitCount;
        public float MinHazardDist;
        public float MinPostDashHazardDist;
        public float MinParrySwitchDist;
        public float MaxY;
        public Vector2 EndPos;
    }

    internal static class GroundManeuvers
    {
        public const int Horizon = 48;
        public const int NumSteps = 4;
        public static readonly int[] StepStarts = { 0, 6, 16, 30 };
        public static readonly int[] StepLengths = { 6, 10, 14, 18 };

        public static bool IsStepFeasible(
            GroundManeuver m,
            WorldState world,
            in SimState s,
            bool isRootStep,
            bool onFallPlat,
            float lowestPlatY)
        {
            bool canCoyoteJump = s.JumpState == LevelPlayerMotor.JumpManager.State.Ready &&
                                 (s.Grounded || (isRootStep && world.TimeInAir <= 0.0834f));
            bool canChaliceDoubleJump = world.IsChalice && !s.DoubleJumped && !s.Grounded &&
                                        s.JumpState == LevelPlayerMotor.JumpManager.State.Used;
            bool canDash = s.CanAirDash && (!isRootStep || !world.Grounded || world.TimeSinceGroundDash > 0.1f);

            if (m == GroundManeuver.DashLeft || m == GroundManeuver.DashRight)
            {
                if (!canDash || s.Dashing || s.DashStarting) return false;
                if (!world.FloorIsDangerous)
                {
                    bool climbingEdgePlat = BossHints.Current.PreferHighPlatforms && world.Platforms.Count > 0 && s.Pos.y > world.ArenaGround + 160f;
                    float dashWallMargin = climbingEdgePlat ? 235f : 350f;
                    if (m == GroundManeuver.DashLeft && s.Pos.x < world.ArenaLeft + dashWallMargin) return false;
                    if (m == GroundManeuver.DashRight && s.Pos.x > world.ArenaRight - dashWallMargin) return false;
                }
                else if (s.Grounded && s.PlatIdx >= 0 && s.PlatIdx < world.Platforms.Count && !BossHints.Current.HasPendingParrySwitch)
                {
                    // Prevent ground-dashing off a platform over a dangerous floor when no adjacent platform can catch the landing
                    float dashDir = (m == GroundManeuver.DashLeft) ? -1f : 1f;
                    var curPlat = world.Platforms[s.PlatIdx];
                    float dashEndX = s.Pos.x + dashDir * 300f;
                    if ((dashEndX < curPlat.Bounds.min.x - 15f || dashEndX > curPlat.Bounds.max.x + 15f) &&
                        !HasPlatformNearX(world, dashEndX, 130f))
                    {
                        return false;
                    }
                }
                bool belowPlatformsOverDanger = world.FloorIsDangerous && world.Platforms.Count > 0 && s.Pos.y < lowestPlatY - 15f;
                if (belowPlatformsOverDanger && (s.Grounded || s.VelYNorm < -0.05f)) return false;
                if (world.FloorIsDangerous && s.VelYNorm < -0.85f) return false;
            }

            if (m == GroundManeuver.DropPlatform)
            {
                if (!s.Grounded || !onFallPlat) return false;
                if (world.FloorIsDangerous && !HasLowerPlatformAt(world, s.Pos)) return false;
            }

            if (m == GroundManeuver.Duck && !s.Grounded) return false;

            if (IsJump(m))
            {
                if (!canCoyoteJump && !canChaliceDoubleJump && s.JumpState != LevelPlayerMotor.JumpManager.State.Hold)
                    return false;
            }

            return true;
        }

        private static bool HasPlatformNearX(WorldState world, float x, float margin)
        {
            for (int i = 0; i < world.Platforms.Count; i++)
            {
                var p = world.Platforms[i];
                if (x >= p.Bounds.min.x - margin && x <= p.Bounds.max.x + margin)
                    return true;
            }
            return false;
        }

        private static bool HasLowerPlatformAt(WorldState world, Vector2 pos)
        {
            for (int i = 0; i < world.Platforms.Count; i++)
            {
                var p = world.Platforms[i];
                if (p.Bounds.max.y < pos.y - 25f && pos.x >= p.Bounds.min.x && pos.x <= p.Bounds.max.x)
                    return true;
            }
            return false;
        }

        public static bool IsGround(GroundManeuver m)
        {
            return m == GroundManeuver.Stand || m == GroundManeuver.WalkLeft || m == GroundManeuver.WalkRight || m == GroundManeuver.Duck;
        }

        public static bool IsJump(GroundManeuver m)
        {
            return m == GroundManeuver.JumpShort || m == GroundManeuver.JumpFull ||
                   m == GroundManeuver.JumpShortLeft || m == GroundManeuver.JumpShortRight ||
                   m == GroundManeuver.JumpFullLeft || m == GroundManeuver.JumpFullRight;
        }

        public static bool IsDash(GroundManeuver m)
        {
            return m == GroundManeuver.DashLeft || m == GroundManeuver.DashRight;
        }

        public static void GetStepTickInputs(GroundManeuver man, int localTick, ref float axisX, ref bool duck, ref bool pressJump, ref bool holdJump)
        {
            switch (man)
            {
                case GroundManeuver.WalkLeft: axisX = -1f; break;
                case GroundManeuver.WalkRight: axisX = 1f; break;
                case GroundManeuver.Duck: duck = true; break;
                case GroundManeuver.JumpShort: pressJump = (localTick == 0); holdJump = (localTick < 3); break;
                case GroundManeuver.JumpFull: pressJump = (localTick == 0); holdJump = (localTick < 11); break;
                case GroundManeuver.JumpShortLeft: axisX = -1f; pressJump = (localTick == 0); holdJump = (localTick < 3); break;
                case GroundManeuver.JumpShortRight: axisX = 1f; pressJump = (localTick == 0); holdJump = (localTick < 3); break;
                case GroundManeuver.JumpFullLeft: axisX = -1f; pressJump = (localTick == 0); holdJump = (localTick < 11); break;
                case GroundManeuver.JumpFullRight: axisX = 1f; pressJump = (localTick == 0); holdJump = (localTick < 11); break;
                case GroundManeuver.DropPlatform: duck = true; pressJump = (localTick == 0); break;
            }
        }
    }
}