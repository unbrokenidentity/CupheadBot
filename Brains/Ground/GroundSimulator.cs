using UnityEngine;

namespace CupheadBot
{
    internal static class GroundSimulator
    {
        public const int TerminalPolicyCount = 3;
        public const int PolicyHold = 0;
        public const int PolicyEscapeLeft = 1;
        public const int PolicyEscapeRight = 2;

        public static void PrepareFrame(WorldState state, float dt)
        {
            SimFrameCache.PrepareFrame(state, dt);
        }

        public static SimState CreateInitialState(WorldState state, int startPlatIdx)
        {
            bool wasJumpHeld = GroundBrain.LastJumpOut;
            int exLock = (!state.MotorAllowInput && state.WeaponExFiring) ? 8 : 0;
            float exVx = (exLock > 0 && Mathf.Abs(state.GroundMoveVelX) > 10f) ? state.GroundMoveVelX : 0f;
            return new SimState
            {
                ExLockTicks = exLock,
                ExKnockbackVx = exVx,
                HitState = state.GroundHitState,
                HitTimer = state.GroundHitTimer,
                HitDir = state.GroundHitDir,
                MinPlatEdgeDist = 9999f,
                Pos = state.PlayerPos,
                VelYNorm = state.VelYNorm,
                Grounded = state.Grounded,
                PlatIdx = startPlatIdx,
                Dashing = state.Dashing,
                DashStarting = false,
                CanAirDash = state.DashState == LevelPlayerMotor.DashManager.State.Ready,
                DashDir = state.DashDir,
                DashTimer = state.DashTimer,
                JumpState = state.JumpState,
                JumpHoldTimer = state.JumpHoldTimer,
                FloatTimer = state.FloatTimer,
                DoubleJumped = state.ChaliceDoubleJumped,
                WantDuck = state.Ducking,
                IsChaliceDuckDash = state.IsChaliceDuckDash,
                ChaliceParryCooldown = state.ChaliceParryCooldown,
                ChaliceParryCooldownTimer = state.ChaliceParryCooldownTimer,
                FirstParryTick = 999,
                JumpBtnHeld = wasJumpHeld,
                ReleaseTicksInAir = (!state.Grounded && !wasJumpHeld) ? 1 : 0,
                LeftAllPlatformsOverDanger = false,
                PostDashTicksRemaining = 0,
                ParriedRootId = 0,
                FirstHitTick = 999,
                FirstHitHazardId = 0,
                FirstHitHazardName = null,
                FirstHitSimPos = Vector2.zero,
                FirstHitHazPos = Vector2.zero,
                FirstRealHitTick = 999,
                FirstHitDist = 0f,
                HitCount = 0,
                FirstHardHitTick = 999,
                HardHitCount = 0,
                FirstSoftHitTick = 999,
                SoftHitCount = 0,
                MinHazardDist = 9999f,
                MinPostDashHazardDist = 9999f,
                MinParrySwitchDist = 9999f,
                MaxY = state.PlayerPos.y,
                TouchedParry = false,
                TouchedParrySwitch = false,
                SmokeDashedThroughWide = false,
                Step0WallDist = 999f
            };
        }

        public static void SimulateStep(
            WorldState state,
            ref SimState s,
            GroundManeuver man,
            int startTick,
            int numTicks,
            float dt,
            Vector2[] pathOut,
            bool[] groundedOut = null,
            bool[] dashOut = null,
            float[] velYOut = null,
            bool brakeOnPlatLand = false)
        {
            float firstJumpPower = state.IsChalice ? GroundPhysicsSim.ChaliceFirstJumpPower : GroundPhysicsSim.JumpPower;
            float gravMult = state.GravityReversed ? -1f : 1f;
            float deltaVy = (GroundPhysicsSim.MaxSpeedY / (GroundPhysicsSim.TimeToMaxY * 60f)) * dt;
            float leftBound = (state.LevelLeft != 0f || state.LevelRight != 0f) ? state.LevelLeft : state.ArenaLeft;
            float rightBound = (state.LevelLeft != 0f || state.LevelRight != 0f) ? state.LevelRight : state.ArenaRight;
            float minClampX = Mathf.Min(leftBound + 25f, state.PlayerPos.x);
            float maxClampX = Mathf.Max(rightBound - 25f, state.PlayerPos.x);

            GroundPhysicsSim.StartDashIfRequested(state, man, ref s);

            bool dropThrough = man == GroundManeuver.DropPlatform;
            bool checkSwitchDist = state.PitY <= -90000f || s.Pos.y > state.PitY;
            bool hasAnySwitchTarget = SimFrameCache.HasActiveSwitch || BossHints.Current.HasPendingParrySwitch;
            bool landedBrake = false;

            for (int localT = 0; localT < numTicks; localT++)
            {
                int t = startTick + localT;
                bool wasGrounded = s.Grounded;

                GroundPhysicsSim.StepPlatformCarry(state, ref s, t, dt);

                float axisX = 0f;
                bool wantDuck = false;
                bool pressJump = false;
                bool holdJump = false;
                GroundManeuvers.GetStepTickInputs(man, localT, ref axisX, ref wantDuck, ref pressJump, ref holdJump);
                if (landedBrake) axisX = 0f;
                s.WantDuck = wantDuck;

                // Track whether Jump is actively held or released in air so parry timing matches real input
                bool canPressGroundJump = pressJump && s.JumpState == LevelPlayerMotor.JumpManager.State.Ready;
                bool canPressDoubleJump = pressJump && state.IsChalice && !s.DoubleJumped && !s.Grounded &&
                                          s.JumpState == LevelPlayerMotor.JumpManager.State.Used;
                bool canHoldJump = holdJump && s.JumpState == LevelPlayerMotor.JumpManager.State.Hold;
                bool jumpPressedThisTick = canPressGroundJump || canPressDoubleJump || canHoldJump;

                GroundPhysicsSim.StepMotionAndGravity(
                    state, ref s, axisX, wantDuck, pressJump, holdJump, dropThrough,
                    deltaVy, firstJumpPower, gravMult, dt, minClampX, maxClampX,
                    out bool isDashInvulnThisTick, out float vy, out float prevPosY);

                float nextT = (t + 1) * dt;
                GroundPhysicsSim.ResolveFloorAndPlatforms(state, ref s, prevPosY, vy, nextT, dropThrough && localT < 10, t);
                if (brakeOnPlatLand && !wasGrounded && s.Grounded && s.PlatIdx >= 0)
                    landedBrake = true;

                if (jumpPressedThisTick)
                {
                    s.JumpBtnHeld = true;
                    s.ReleaseTicksInAir = 0;
                }
                else
                {
                    s.JumpBtnHeld = false;
                    if (!s.Grounded)
                        s.ReleaseTicksInAir++;
                    else
                        s.ReleaseTicksInAir = 0;
                }

                if (state.FloorIsDangerous && SimFrameCache.PlatCount > 0 &&
                    !s.Grounded && !s.Dashing && !s.CanAirDash && s.VelYNorm > -0.15f)
                {
                    int frameTick = Mathf.Clamp(t, 0, GroundManeuvers.TotalHorizon - 1);
                    int baseIdx = frameTick * SimFrameCache.PlatCount;
                    bool overAnyPlat = false;
                    for (int p = 0; p < SimFrameCache.PlatCount; p++)
                    {
                        BakedPlatformFrame plat = SimFrameCache.PlatFrames[baseIdx + p];
                        if (!plat.Active) continue;
                        if (s.Pos.x >= plat.MinX - 24.5f && s.Pos.x <= plat.MaxX + 24.5f &&
                            s.Pos.y >= plat.TopY - 40f)
                        {
                            overAnyPlat = true;
                            break;
                        }
                    }
                    if (!overAnyPlat)
                        s.LeftAllPlatformsOverDanger = true;
                }

                if (s.Pos.y > s.MaxY) s.MaxY = s.Pos.y;
                if (BossHints.Current.HasAvoidPlaneY)
                {
                    float checkY = s.Pos.y + ((s.Grounded && s.WantDuck) ? 27f : 50f);
                    if (BossHints.Current.IsYInAvoidPlane(checkY))
                        s.AvoidPlaneYTicks++;
                }
                if (pathOut != null) pathOut[t] = s.Pos;
                if (groundedOut != null) groundedOut[t] = s.Grounded;
                if (dashOut != null) dashOut[t] = s.Dashing;
                if (velYOut != null) velYOut[t] = s.VelYNorm;

                GroundCollisionSim.EvaluateTick(
                    state, ref s, wantDuck, isDashInvulnThisTick, gravMult,
                    t, nextT, checkSwitchDist, hasAnySwitchTarget);

                if (t == GroundManeuvers.StepLengths[0] - 1)
                    s.Step0WallDist = Mathf.Min(s.Pos.x - state.ArenaLeft, state.ArenaRight - s.Pos.x);

                if (s.PostDashTicksRemaining > 0)
                    s.PostDashTicksRemaining--;
            }
        }

        // Multi-policy terminal survival rollout past BeamHorizon:
        // 0 = hold/brake, 1 = escape left, 2 = escape right.
        public static void EvaluateTerminalPolicies(
            WorldState state,
            in SimState beamEndState,
            float dt,
            out int escapeWays,
            out float bestTerminalScore,
            out int bestPolicy)
        {
            escapeWays = 0;
            bestTerminalScore = float.NegativeInfinity;
            bestPolicy = PolicyHold;

            for (int pol = 0; pol < TerminalPolicyCount; pol++)
            {
                SimState s = beamEndState;
                s.FirstHitTick = 999;
                s.FirstRealHitTick = 999;
                s.FirstHitDist = 0f;
                s.HitCount = 0;
                s.FirstHardHitTick = 999;
                s.HardHitCount = 0;
                s.FirstSoftHitTick = 999;
                s.SoftHitCount = 0;
                s.MinHazardDist = 9999f;
                s.MinPostDashHazardDist = 9999f;

                SimulateTerminal(state, ref s, pol, GroundManeuvers.BeamHorizon, GroundManeuvers.TerminalRolloutTicks, dt, null);

                int lastTick = GroundManeuvers.TotalHorizon - 1;
                bool endFalling = GroundPhysicsSim.IsFallingOverDanger(
                    state, s.Grounded, s.VelYNorm, s.Pos, lastTick, s.Dashing || s.DashStarting);
                bool canRecover;
                if (state.FloorIsDangerous && SimFrameCache.PlatCount > 0)
                {
                    bool canDashToPlat = s.CanAirDash && HasCatchablePlatform(state, s.Pos, lastTick);
                    canRecover = canDashToPlat || (state.IsChalice && !s.DoubleJumped);
                }
                else
                {
                    canRecover = s.CanAirDash || (state.IsChalice && !s.DoubleJumped);
                }
                bool alive = s.FirstHitTick >= 999 && !(endFalling && !canRecover);
                if (alive) escapeWays++;

                float score;
                if (s.FirstHitTick < 999)
                {
                    score = -50000f + (s.FirstHitTick - GroundManeuvers.BeamHorizon) * 1000f - s.HitCount * 150f;
                }
                else
                {
                    score = 1500f;
                    if (endFalling)
                        score -= canRecover ? 2500f : 40000f;
                    score += Mathf.Clamp(s.MinHazardDist, 0f, 70f) * 5f;
                    if (s.MinHazardDist < 22f)
                        score -= (22f - s.MinHazardDist) * 60f;
                    if (s.Grounded && (s.PlatIdx >= 0 || !state.FloorIsDangerous))
                        score += 300f;
                }

                if (score > bestTerminalScore)
                {
                    bestTerminalScore = score;
                    bestPolicy = pol;
                }
            }

            if (bestTerminalScore == float.NegativeInfinity)
                bestTerminalScore = -50000f;
        }

        public static void SimulateTerminal(
            WorldState state,
            ref SimState s,
            int policy,
            int startTick,
            int numTicks,
            float dt,
            Vector2[] pathOut,
            bool[] groundedOut = null,
            bool[] dashOut = null,
            float[] velYOut = null)
        {
            float firstJumpPower = state.IsChalice ? GroundPhysicsSim.ChaliceFirstJumpPower : GroundPhysicsSim.JumpPower;
            float gravMult = state.GravityReversed ? -1f : 1f;
            float deltaVy = (GroundPhysicsSim.MaxSpeedY / (GroundPhysicsSim.TimeToMaxY * 60f)) * dt;
            float leftBound = (state.LevelLeft != 0f || state.LevelRight != 0f) ? state.LevelLeft : state.ArenaLeft;
            float rightBound = (state.LevelLeft != 0f || state.LevelRight != 0f) ? state.LevelRight : state.ArenaRight;
            float minClampX = Mathf.Min(leftBound + 25f, state.PlayerPos.x);
            float maxClampX = Mathf.Max(rightBound - 25f, state.PlayerPos.x);

            float axisX = policy == PolicyEscapeLeft ? -1f : (policy == PolicyEscapeRight ? 1f : 0f);
            bool checkSwitchDist = state.PitY <= -90000f || s.Pos.y > state.PitY;
            bool hasAnySwitchTarget = SimFrameCache.HasActiveSwitch || BossHints.Current.HasPendingParrySwitch;

            for (int localT = 0; localT < numTicks; localT++)
            {
                int t = startTick + localT;

                GroundPhysicsSim.StepPlatformCarry(state, ref s, t, dt);

                bool pressJump = false;
                bool holdJump = false;
                bool wantDuck = false;
                float moveX = axisX;

                if (s.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                    holdJump = s.JumpHoldTimer < GroundPhysicsSim.JumpHoldMax - 0.001f;

                bool fallingHazard = state.FloorIsDangerous && !s.Grounded && s.VelYNorm > 0.05f &&
                                     GroundPhysicsSim.IsFallingOverDanger(state, s.Grounded, s.VelYNorm, s.Pos, t);

                if (fallingHazard)
                {
                    if (state.IsChalice && !s.DoubleJumped && !s.JumpBtnHeld &&
                        s.JumpState == LevelPlayerMotor.JumpManager.State.Used)
                    {
                        pressJump = true;
                        holdJump = true;
                    }
                    else if (s.CanAirDash && !s.Dashing && !s.DashStarting)
                    {
                        int dashDir;
                        if (policy == PolicyEscapeLeft) dashDir = -1;
                        else if (policy == PolicyEscapeRight) dashDir = 1;
                        else dashDir = FindNearestPlatformDirection(state, s.Pos.x, t);
                        GroundManeuver dashMan = dashDir < 0 ? GroundManeuver.DashLeft : GroundManeuver.DashRight;
                        GroundPhysicsSim.StartDashIfRequested(state, dashMan, ref s);
                    }
                }
                else if (policy != PolicyHold && s.Grounded &&
                         s.JumpState == LevelPlayerMotor.JumpManager.State.Ready &&
                         (localT & 1) == 0 &&
                         NeedsEscapeJump(state, in s, axisX, t, dt))
                {
                    pressJump = true;
                    holdJump = true;
                }

                bool canPressGroundJump = pressJump && s.JumpState == LevelPlayerMotor.JumpManager.State.Ready;
                bool canPressDoubleJump = pressJump && state.IsChalice && !s.DoubleJumped && !s.Grounded &&
                                          s.JumpState == LevelPlayerMotor.JumpManager.State.Used;
                bool canHoldJump = holdJump && s.JumpState == LevelPlayerMotor.JumpManager.State.Hold;
                bool jumpPressedThisTick = canPressGroundJump || canPressDoubleJump || canHoldJump;

                s.WantDuck = wantDuck;

                GroundPhysicsSim.StepMotionAndGravity(
                    state, ref s, moveX, wantDuck, pressJump, holdJump, false,
                    deltaVy, firstJumpPower, gravMult, dt, minClampX, maxClampX,
                    out bool isDashInvulnThisTick, out float vy, out float prevPosY);

                float nextT = (t + 1) * dt;
                GroundPhysicsSim.ResolveFloorAndPlatforms(state, ref s, prevPosY, vy, nextT, false, t);

                if (jumpPressedThisTick)
                {
                    s.JumpBtnHeld = true;
                    s.ReleaseTicksInAir = 0;
                }
                else
                {
                    s.JumpBtnHeld = false;
                    if (!s.Grounded)
                        s.ReleaseTicksInAir++;
                    else
                        s.ReleaseTicksInAir = 0;
                }

                if (pathOut != null) pathOut[t] = s.Pos;
                if (groundedOut != null) groundedOut[t] = s.Grounded;
                if (dashOut != null) dashOut[t] = s.Dashing;
                if (velYOut != null) velYOut[t] = s.VelYNorm;

                GroundCollisionSim.EvaluateTick(
                    state, ref s, wantDuck, isDashInvulnThisTick, gravMult,
                    t, nextT, checkSwitchDist, hasAnySwitchTarget);

                if (s.PostDashTicksRemaining > 0)
                    s.PostDashTicksRemaining--;
            }
        }

        private static bool NeedsEscapeJump(WorldState state, in SimState s, float dir, int tick, float dt)
        {
            const int lookaheadTicks = 3;

            if (!state.HasSolidFloor || state.FloorIsDangerous)
            {
                for (int k = 2; k <= lookaheadTicks; k++)
                {
                    float x = s.Pos.x + dir * GroundPhysicsSim.MoveSpeed * dt * k;
                    int ft = Mathf.Clamp(tick + k, 0, GroundManeuvers.TotalHorizon - 1);
                    if (!HasPlatformSupportAt(state, x, s.Pos.y, ft))
                        return true;
                }
            }

            int count = SimFrameCache.HazardCount;
            float pCenterY = s.Pos.y + 55f;
            for (int k = 2; k <= lookaheadTicks; k++)
            {
                float x = s.Pos.x + dir * GroundPhysicsSim.MoveSpeed * dt * k;
                int ft = Mathf.Clamp(tick + k, 0, GroundManeuvers.TotalHorizon - 1);
                int baseIdx = ft * count;
                for (int h = 0; h < count; h++)
                {
                    BakedHazard bh = SimFrameCache.Hazards[baseIdx + h];
                    if (ft < bh.ActiveFromTick || ft >= bh.ActiveUntilTick) continue;
                    if (s.ParriedRootId != 0 && bh.RootInstanceId == s.ParriedRootId) continue;
                    if (Mathf.Abs(x - bh.CenterX) <= 34f + bh.BoundHalfX &&
                        Mathf.Abs(pCenterY - bh.CenterY) <= 48f + bh.BoundHalfY)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HasCatchablePlatform(WorldState state, Vector2 pos, int tick)
        {
            if (SimFrameCache.PlatCount == 0) return false;
            int baseIdx = Mathf.Clamp(tick, 0, GroundManeuvers.TotalHorizon - 1) * SimFrameCache.PlatCount;
            for (int p = 0; p < SimFrameCache.PlatCount; p++)
            {
                BakedPlatformFrame plat = SimFrameCache.PlatFrames[baseIdx + p];
                if (!plat.Active) continue;
                if (plat.TopY <= pos.y + 20f &&
                    pos.x >= plat.MinX - 340f && pos.x <= plat.MaxX + 340f)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasPlatformSupportAt(WorldState state, float x, float y, int frameTick)
        {
            if (SimFrameCache.PlatCount == 0) return false;
            int baseIdx = Mathf.Clamp(frameTick, 0, GroundManeuvers.TotalHorizon - 1) * SimFrameCache.PlatCount;
            for (int p = 0; p < SimFrameCache.PlatCount; p++)
            {
                BakedPlatformFrame plat = SimFrameCache.PlatFrames[baseIdx + p];
                if (!plat.Active) continue;
                if (x >= plat.MinX - 24.5f && x <= plat.MaxX + 24.5f && plat.TopY <= y + 45f)
                    return true;
            }
            return false;
        }

        private static int FindNearestPlatformDirection(WorldState state, float posX, int tick)
        {
            float fallbackX = (state.ArenaLeft + state.ArenaRight) * 0.5f;
            if (SimFrameCache.PlatCount == 0)
                return posX <= fallbackX ? 1 : -1;

            int frameTick = Mathf.Clamp(tick, 0, GroundManeuvers.TotalHorizon - 1);
            int baseIdx = frameTick * SimFrameCache.PlatCount;
            float bestX = fallbackX;
            float bestDist = float.MaxValue;
            bool found = false;
            for (int p = 0; p < SimFrameCache.PlatCount; p++)
            {
                BakedPlatformFrame plat = SimFrameCache.PlatFrames[baseIdx + p];
                if (!plat.Active) continue;
                float cx = (plat.MinX + plat.MaxX) * 0.5f;
                float d = Mathf.Abs(cx - posX);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestX = cx;
                    found = true;
                }
            }
            if (!found) bestX = fallbackX;
            if (Mathf.Abs(bestX - posX) < 1f)
                return posX <= fallbackX ? 1 : -1;
            return bestX > posX ? 1 : -1;
        }

        public static SimResult FinalizeResult(WorldState state, in SimState s, int beamTicks, float dt)
        {
            bool fallingOverDanger = GroundPhysicsSim.IsFallingOverDanger(
                state, s.Grounded, s.VelYNorm, s.Pos, beamTicks - 1, s.Dashing || s.DashStarting);
            if (s.TouchedParrySwitch && s.FirstHitTick == 999)
                fallingOverDanger = false;

            return new SimResult
            {
                Valid = true,
                AnyHit = s.FirstHitTick < 999,
                TouchedParry = s.TouchedParry,
                TouchedParrySwitch = s.TouchedParrySwitch,
                SmokeDashedThroughWide = s.SmokeDashedThroughWide,
                EndGrounded = s.Grounded,
                EndOnPlatform = s.Grounded && s.PlatIdx >= 0,
                EndFallingOverDanger = fallingOverDanger,
                LeftAllPlatformsOverDanger = s.LeftAllPlatformsOverDanger,
                EndCanAirDash = s.CanAirDash,
                EndDoubleJumped = s.DoubleJumped,
                BeamEndVelYNorm = s.VelYNorm,
                EndPlatIdx = s.PlatIdx,
                FirstHitTick = s.FirstHitTick,
                FirstHitHazardId = s.FirstHitHazardId,
                FirstHitHazardName = s.FirstHitHazardName,
                FirstHitSimPos = s.FirstHitSimPos,
                FirstHitHazPos = s.FirstHitHazPos,
                FirstRealHitTick = s.FirstRealHitTick,
                FirstHitDist = s.FirstHitDist,
                HitCount = s.HitCount,
                FirstHardHitTick = s.FirstHardHitTick,
                HardHitCount = s.HardHitCount,
                FirstSoftHitTick = s.FirstSoftHitTick,
                SoftHitCount = s.SoftHitCount,
                MinHazardDist = s.MinHazardDist,
                MinPostDashHazardDist = s.MinPostDashHazardDist,
                MinParrySwitchDist = s.MinParrySwitchDist,
                MaxY = s.MaxY,
                MinPlatEdgeDist = s.MinPlatEdgeDist,
                EndPos = s.Pos,
                FirstParryTick = s.FirstParryTick,
                PlannedParryOnTick0 = s.FirstParryTick <= 1,
                Step0WallDist = s.Step0WallDist,
                AvoidPlaneYTicks = s.AvoidPlaneYTicks,
                TerminalChecked = false
            };
        }
    }
}
