using UnityEngine;

namespace CupheadBot
{
    internal static class GroundSimulator
    {
        public static void PrepareFrame(WorldState state, float dt)
        {
            SimFrameCache.PrepareFrame(state, dt);
        }

        public static SimState CreateInitialState(WorldState state, int startPlatIdx)
        {
            bool wasJumpHeld = GroundBrain.LastJumpOut;
            return new SimState
            {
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
                JumpBtnHeld = wasJumpHeld,
                ReleaseTicksInAir = (!state.Grounded && !wasJumpHeld) ? 1 : 0,
                LeftAllPlatformsOverDanger = false,
                PostDashTicksRemaining = 0,
                ParriedRootId = 0,
                FirstHitTick = 999,
                HitCount = 0,
                MinHazardDist = 9999f,
                MinPostDashHazardDist = 9999f,
                MinParrySwitchDist = 9999f,
                MaxY = state.PlayerPos.y,
                TouchedParry = false,
                TouchedParrySwitch = false,
                SmokeDashedThroughWide = false
            };
        }

        public static void SimulateStep(
            WorldState state,
            ref SimState s,
            GroundManeuver man,
            int startTick,
            int numTicks,
            float dt,
            Vector2[] pathOut)
        {
            float firstJumpPower = state.IsChalice ? GroundPhysicsSim.ChaliceFirstJumpPower : GroundPhysicsSim.JumpPower;
            float gravMult = state.GravityReversed ? -1f : 1f;
            float deltaVy = (GroundPhysicsSim.MaxSpeedY / (GroundPhysicsSim.TimeToMaxY * 60f)) * dt;
            float minClampX = state.ArenaLeft + 26f;
            float maxClampX = state.ArenaRight - 26f;

            GroundPhysicsSim.StartDashIfRequested(man, ref s);

            bool dropThrough = man == GroundManeuver.DropPlatform;
            bool checkSwitchDist = state.PitY <= -90000f || s.Pos.y > state.PitY;
            bool hasAnySwitchTarget = SimFrameCache.HasActiveSwitch || BossHints.Current.HasPendingParrySwitch;

            for (int localT = 0; localT < numTicks; localT++)
            {
                int t = startTick + localT;
                float futureT = t * dt;

                GroundPhysicsSim.StepPlatformCarry(state, ref s, futureT, dt);

                float axisX = 0f;
                bool wantDuck = false;
                bool pressJump = false;
                bool holdJump = false;
                GroundManeuvers.GetStepTickInputs(man, localT, ref axisX, ref wantDuck, ref pressJump, ref holdJump);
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
                    float platYT = Mathf.Min(nextT, 0.22f);
                    bool overAnyPlat = false;
                    for (int p = 0; p < SimFrameCache.PlatCount; p++)
                    {
                        BakedPlatform plat = SimFrameCache.Plats[p];
                        float dx = plat.VelX * nextT;
                        float dy = plat.VelY * platYT;
                        if (s.Pos.x >= plat.MinX + dx - 24.5f && s.Pos.x <= plat.MaxX + dx + 24.5f &&
                            s.Pos.y >= plat.TopY + dy - 40f)
                        {
                            overAnyPlat = true;
                            break;
                        }
                    }
                    if (!overAnyPlat)
                        s.LeftAllPlatformsOverDanger = true;
                }

                if (s.Pos.y > s.MaxY) s.MaxY = s.Pos.y;
                if (pathOut != null) pathOut[t] = s.Pos;

                GroundCollisionSim.EvaluateTick(
                    state, ref s, wantDuck, isDashInvulnThisTick, gravMult,
                    t, nextT, checkSwitchDist, hasAnySwitchTarget);

                if (s.PostDashTicksRemaining > 0)
                    s.PostDashTicksRemaining--;
            }
        }

        public static SimResult FinalizeResult(WorldState state, in SimState s, int totalTicks, float dt)
        {
            bool fallingOverDanger = GroundPhysicsSim.IsFallingOverDanger(state, s.Grounded, s.VelYNorm, s.Pos, totalTicks * dt);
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
                EndPlatIdx = s.PlatIdx,
                FirstHitTick = s.FirstHitTick,
                HitCount = s.HitCount,
                MinHazardDist = s.MinHazardDist,
                MinPostDashHazardDist = s.MinPostDashHazardDist,
                MinParrySwitchDist = s.MinParrySwitchDist,
                MaxY = s.MaxY,
                EndPos = s.Pos
            };
        }
    }
}