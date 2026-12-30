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
        DuckDashLeft,
        DuckDashRight,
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

        public bool IsChaliceDuckDash;
        public bool ChaliceParryCooldown;
        public float ChaliceParryCooldownTimer;
        public int ExLockTicks;
        public float ExKnockbackVx;
        public LevelPlayerMotor.HitManager.State HitState;
        public float HitTimer;
        public int HitDir;
        public float MinPlatEdgeDist;
        public int FirstParryTick;

        public bool JumpBtnHeld;
        public int ReleaseTicksInAir;
        public bool LeftAllPlatformsOverDanger;

        public int PostDashTicksRemaining;
        public int ParriedRootId;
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
        public float MinPostDashHazardDist;
        public float MinParrySwitchDist;
        public float MaxY;
        public bool TouchedParry;
        public bool TouchedParrySwitch;
        public bool SmokeDashedThroughWide;
        public float Step0WallDist;
        public int AvoidPlaneYTicks;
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
        public float BeamEndVelYNorm;
        public int EndPlatIdx;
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
        public float MinPostDashHazardDist;
        public float MinParrySwitchDist;
        public float MaxY;
        public float MinPlatEdgeDist;
        public Vector2 EndPos;

        public int EscapeWays;
        public float BestTerminalScore;
        public int BestEscapePolicy;
        public bool TerminalChecked;
        public int FirstParryTick;
        public bool PlannedParryOnTick0;
        public float Step0WallDist;
        public int AvoidPlaneYTicks;

        public bool AnyHardHit
        {
            get { return HardHitCount > 0 || FirstHitTick < GroundManeuvers.HardHitTickThreshold; }
        }

        public bool AnySoftHit
        {
            get { return SoftHitCount > 0; }
        }
    }

    internal static class GroundManeuvers
    {
        public const int BeamHorizon = 47;
        public const int TerminalRolloutTicks = 16;
        public const int TotalHorizon = BeamHorizon + TerminalRolloutTicks;
        // SmokeDash invulnerability ends at t=18; hits shortly after it are still guaranteed damage.
        // Keep the non-projectile "soft hit" grace only for far-future uncertain boss boxes.
        public const int HardHitTickThreshold = 26;
        public const int NumSteps = 5;
        public static readonly int[] StepStarts = { 0, 2, 7, 16, 29 };
        public static readonly int[] StepLengths = { 2, 5, 9, 13, 18 };

        public static bool IsBranchAllowed(GroundManeuver m, in SimState s, int stepLen, float dt)
        {
            if (s.DashStarting)
                return m == GroundManeuver.Stand;

            if (s.Dashing)
            {
                if (s.DashTimer + (stepLen - 1) * dt < GroundPhysicsSim.DashTime)
                    return m == GroundManeuver.Stand;

                return m == GroundManeuver.Stand ||
                       m == GroundManeuver.WalkLeft ||
                       m == GroundManeuver.WalkRight ||
                       m == GroundManeuver.Duck;
            }

            if (!s.Grounded && s.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
            {
                switch (m)
                {
                    case GroundManeuver.Stand:
                    case GroundManeuver.WalkLeft:
                    case GroundManeuver.WalkRight:
                    case GroundManeuver.JumpFull:
                    case GroundManeuver.JumpFullLeft:
                    case GroundManeuver.JumpFullRight:
                        return true;
                    case GroundManeuver.DashLeft:
                    case GroundManeuver.DashRight:
                        return s.CanAirDash;
                    default:
                        return false;
                }
            }

            return true;
        }

        public static bool IsStepFeasible(
            GroundManeuver m,
            WorldState world,
            in SimState s,
            bool isRootStep,
            bool onFallPlat,
            float lowestPlatY)
        {
            return IsStepFeasible(m, world, in s, isRootStep, onFallPlat, lowestPlatY, out _);
        }

        public static bool IsStepFeasible(
            GroundManeuver m,
            WorldState world,
            in SimState s,
            bool isRootStep,
            bool onFallPlat,
            float lowestPlatY,
            out string pruneReason)
        {
            pruneReason = null;

            bool canCoyoteJump = s.JumpState == LevelPlayerMotor.JumpManager.State.Ready &&
                                 (s.Grounded || (isRootStep && world.TimeInAir <= 0.0834f));
            bool canChaliceDoubleJump = world.IsChalice && !s.DoubleJumped && !s.Grounded &&
                                        s.JumpState == LevelPlayerMotor.JumpManager.State.Used;
            bool canDash = s.CanAirDash && (!isRootStep || !world.Grounded || world.TimeSinceGroundDash > 0.1f);

            if (m == GroundManeuver.DuckDashLeft || m == GroundManeuver.DuckDashRight)
            {
                if (!(world.IsChalice && s.Grounded && canDash && !s.Dashing && !s.DashStarting))
                {
                    pruneReason = "NoDuckDash";
                    return false;
                }
                if (isRootStep && GroundBrain.LastLockOut)
                {
                    pruneReason = "LockOut";
                    return false;
                }
            }

            if (m == GroundManeuver.DashLeft || m == GroundManeuver.DashRight)
            {
                if (world.IsChalice && s.Grounded &&
                    SimFrameCache.ParryCount == 0 && !BossHints.Current.HasPendingParrySwitch)
                {
                    pruneReason = "ChaliceGroundDash";
                    return false;
                }
                if (!canDash || s.Dashing || s.DashStarting)
                {
                    pruneReason = "DashDisabled";
                    return false;
                }
                if (!world.FloorIsDangerous)
                {
                    bool climbingEdgePlat = BossHints.Current.PreferHighPlatforms && world.Platforms.Count > 0 && s.Pos.y > world.ArenaGround + 160f;
                    float dashWallMargin = climbingEdgePlat ? 235f : 350f;
                    if ((m == GroundManeuver.DashLeft && s.Pos.x < world.ArenaLeft + dashWallMargin) ||
                        (m == GroundManeuver.DashRight && s.Pos.x > world.ArenaRight - dashWallMargin))
                    {
                        pruneReason = "WallMargin";
                        return false;
                    }
                }
                else if (s.Grounded && s.PlatIdx >= 0 && s.PlatIdx < world.Platforms.Count && !BossHints.Current.HasPendingParrySwitch)
                {
                    float dashDir = (m == GroundManeuver.DashLeft) ? -1f : 1f;
                    var curPlat = world.Platforms[s.PlatIdx];
                    float dashEndX = s.Pos.x + dashDir * 300f;
                    if ((dashEndX < curPlat.Bounds.min.x - 15f || dashEndX > curPlat.Bounds.max.x + 15f) &&
                        !HasPlatformNearX(world, dashEndX, s.Pos.y, 25f))
                    {
                        pruneReason = "NoPlatLanding";
                        return false;
                    }
                }
                else if (!s.Grounded && world.Platforms.Count > 0 && !BossHints.Current.HasPendingParrySwitch)
                {
                    if (!isRootStep && BossHints.Current.IsYInAvoidPlane(s.Pos.y + 50f))
                    {
                        pruneReason = "AvoidPlaneY";
                        return false;
                    }
                    float dashDir = (m == GroundManeuver.DashLeft) ? -1f : 1f;
                    float dashEndX = s.Pos.x + dashDir * 300f;
                    if (!HasPlatformNearX(world, dashEndX, s.Pos.y + 15f, 25f))
                    {
                        pruneReason = "NoAirPlatLanding";
                        return false;
                    }
                }
                if (world.FloorIsDangerous && !BossHints.Current.HasPendingParrySwitch)
                {
                    float dashDir = (m == GroundManeuver.DashLeft) ? -1f : 1f;
                    float dashEndX = s.Pos.x + dashDir * 300f;
                    if (dashEndX < world.ArenaLeft + 35f || dashEndX > world.ArenaRight - 35f)
                    {
                        pruneReason = "WallMargin";
                        return false;
                    }
                }
                if (BossHints.Current.HasSafeBounds && !BossHints.Current.HasPendingParrySwitch)
                {
                    float dashDir = (m == GroundManeuver.DashLeft) ? -1f : 1f;
                    float dashEndX = s.Pos.x + dashDir * 300f;
                    if ((m == GroundManeuver.DashLeft && dashEndX < BossHints.Current.SafeLeft - 25f) ||
                        (m == GroundManeuver.DashRight && dashEndX > BossHints.Current.SafeRight + 25f))
                    {
                        pruneReason = "SafeBounds";
                        return false;
                    }
                }
                bool belowPlatformsOverDanger = world.FloorIsDangerous && world.Platforms.Count > 0 && s.Pos.y < lowestPlatY - 15f;
                if (belowPlatformsOverDanger && (s.Grounded || s.VelYNorm < -0.05f))
                {
                    pruneReason = "BelowPlat";
                    return false;
                }
                if (world.FloorIsDangerous && s.VelYNorm < -0.85f)
                {
                    pruneReason = "FastFall";
                    return false;
                }
                if (world.FloorIsDangerous && !isRootStep && s.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                {
                    pruneReason = "HoldJump";
                    return false;
                }
            }

            if (m == GroundManeuver.DropPlatform)
            {
                if (!s.Grounded || !onFallPlat)
                {
                    pruneReason = "NotGrounded";
                    return false;
                }
                if (world.FloorIsDangerous && !HasLowerPlatformAt(world, s.Pos))
                {
                    pruneReason = "NoLowerPlat";
                    return false;
                }
            }

            if (m == GroundManeuver.Duck && !s.Grounded)
            {
                bool landingSoon = s.VelYNorm >= -0.05f &&
                                   (!world.FloorIsDangerous || HasPlatformNearX(world, s.Pos.x, s.Pos.y, 15f));
                if (!landingSoon)
                {
                    pruneReason = "NotGrounded";
                    return false;
                }
            }

            if (IsJump(m))
            {
                if (!canCoyoteJump && !canChaliceDoubleJump && s.JumpState != LevelPlayerMotor.JumpManager.State.Hold)
                {
                    pruneReason = "NoJump";
                    return false;
                }
            }

            return true;
        }

        private static bool HasPlatformNearX(WorldState world, float x, float playerY, float margin)
        {
            for (int i = 0; i < world.Platforms.Count; i++)
            {
                var p = world.Platforms[i];
                float shiftX = p.Velocity.x * 0.3f;
                float projTopY = p.Bounds.max.y + p.Velocity.y * 0.3f;
                if (projTopY > playerY + 18f)
                    continue;
                if (x >= p.Bounds.min.x + shiftX - margin && x <= p.Bounds.max.x + shiftX + margin)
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

        public static bool IsShortJump(GroundManeuver m)
        {
            return m == GroundManeuver.JumpShort ||
                   m == GroundManeuver.JumpShortLeft ||
                   m == GroundManeuver.JumpShortRight;
        }

        public static bool IsDash(GroundManeuver m)
        {
            return m == GroundManeuver.DashLeft || m == GroundManeuver.DashRight ||
                   m == GroundManeuver.DuckDashLeft || m == GroundManeuver.DuckDashRight;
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