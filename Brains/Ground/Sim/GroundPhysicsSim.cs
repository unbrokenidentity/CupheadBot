using UnityEngine;

namespace CupheadBot
{
    internal static class GroundPhysicsSim
    {
        public const float MoveSpeed = 490f;
        public const float MaxSpeedY = 1620f;
        public const float TimeToMaxY = 7.3f;
        public const float JumpHoldMin = 0.01f;
        public const float JumpHoldMax = 0.16f;
        public const float JumpPower = -0.755f;
        public const float ChaliceFirstJumpPower = -0.63f;
        public const float ChaliceSecondJumpPower = -0.55f;
        public const float ParryBouncePower = -1f;
        public const float DashSpeed = 1100f;
        public const float DashTime = 0.3f;

        public static void StartDashIfRequested(GroundManeuver man, ref SimState s)
        {
            if (man == GroundManeuver.DashLeft && !s.Dashing && !s.DashStarting)
            {
                s.DashStarting = true;
                s.CanAirDash = false;
                s.DashDir = -1;
                s.DashTimer = 0f;
            }
            else if (man == GroundManeuver.DashRight && !s.Dashing && !s.DashStarting)
            {
                s.DashStarting = true;
                s.CanAirDash = false;
                s.DashDir = 1;
                s.DashTimer = 0f;
            }
        }

        public static void StepPlatformCarry(WorldState state, ref SimState s, float futureT, float dt)
        {
            if (s.Grounded && s.PlatIdx >= 0 && s.PlatIdx < SimFrameCache.PlatCount)
            {
                BakedPlatform p = SimFrameCache.Plats[s.PlatIdx];
                int tApprox = Mathf.RoundToInt(futureT / dt);
                float pVelY = (tApprox >= 14) ? 0f : p.VelY;
                s.Pos.x += p.VelX * dt;
                s.Pos.y += pVelY * dt;
                float dx = p.VelX * futureT;
                if (s.Pos.x < p.MinX + dx - 24.5f || s.Pos.x > p.MaxX + dx + 24.5f)
                {
                    s.Grounded = false;
                    s.PlatIdx = -1;
                    if (s.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
                        s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                }
            }
            else if (s.Grounded && !state.HasSolidFloor && s.PlatIdx < 0)
            {
                s.Grounded = false;
            }
        }

        public static void StepMotionAndGravity(
            WorldState state,
            ref SimState s,
            float axisX,
            bool wantDuck,
            bool pressJump,
            bool holdJump,
            bool dropThrough,
            float deltaVy,
            float firstJumpPower,
            float gravMult,
            float dt,
            float minClampX,
            float maxClampX,
            out bool isDashInvulnThisTick,
            out float vy,
            out float prevPosY)
        {
            float vx = 0f;
            isDashInvulnThisTick = false;

            if (s.DashStarting)
            {
                s.DashStarting = false;
                s.Dashing = true;
                isDashInvulnThisTick = true;
                if (!s.Grounded)
                    s.VelYNorm = Mathf.Clamp(s.VelYNorm + deltaVy, -10f, 1f);
            }
            else if (s.Dashing)
            {
                s.DashTimer += dt;
                if (s.DashTimer >= DashTime)
                {
                    s.Dashing = false;
                    s.DashTimer = 0f;
                    s.PostDashTicksRemaining = state.HasSmokeDash ? 16 : 8;
                    vx = 0f;
                    s.VelYNorm = s.Grounded ? 0f : Mathf.Clamp(deltaVy, -10f, 1f);
                }
                else
                {
                    isDashInvulnThisTick = true;
                    vx = DashSpeed * s.DashDir;
                    s.VelYNorm = 0f;
                }
            }
            else
            {
                if (pressJump && s.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
                {
                    s.Grounded = false;
                    s.PlatIdx = -1;
                    if (dropThrough)
                    {
                        s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                    }
                    else
                    {
                        s.JumpState = LevelPlayerMotor.JumpManager.State.Hold;
                        s.VelYNorm = firstJumpPower;
                        s.JumpHoldTimer = dt;
                    }
                }
                else if (pressJump && state.IsChalice && !s.DoubleJumped && !s.Grounded &&
                         !s.JumpBtnHeld && s.JumpState == LevelPlayerMotor.JumpManager.State.Used)
                {
                    s.JumpState = LevelPlayerMotor.JumpManager.State.Hold;
                    s.DoubleJumped = true;
                    s.CanAirDash = true;
                    s.VelYNorm = ChaliceSecondJumpPower;
                    s.JumpHoldTimer = dt;
                }
                else if (s.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                {
                    if ((s.JumpHoldTimer >= JumpHoldMin && !holdJump) || s.JumpHoldTimer >= JumpHoldMax)
                    {
                        s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                        s.JumpHoldTimer = 0f;
                    }
                    else
                    {
                        s.VelYNorm = (state.IsChalice && s.DoubleJumped) ? ChaliceSecondJumpPower : firstJumpPower;
                        s.JumpHoldTimer += dt;
                    }
                }

                if (!s.Grounded)
                {
                    s.VelYNorm = Mathf.Clamp(s.VelYNorm + deltaVy, -10f, 1f);
                    if (state.HasFloatCharm && s.VelYNorm > 0f && holdJump && s.FloatTimer < 2f)
                    {
                        float tNorm = Mathf.Clamp01(s.FloatTimer - 1f);
                        float maxFall = 0.1f + 0.4f * (1f - Mathf.Cos(tNorm * 1.5707964f));
                        if (s.VelYNorm > maxFall) s.VelYNorm = maxFall;
                        s.FloatTimer += dt;
                    }
                }

                if (!wantDuck || !s.Grounded)
                    vx = axisX * MoveSpeed;
            }

            vy = -MaxSpeedY * s.VelYNorm * gravMult;
            prevPosY = s.Pos.y;
            s.Pos.x = Mathf.Clamp(s.Pos.x + vx * dt, minClampX, maxClampX);
            s.Pos.y += vy * dt;
        }

        public static void ResolveFloorAndPlatforms(
            WorldState state, ref SimState s, float prevPosY, float vy, float nextT, bool ignorePlatforms, int tick)
        {
            if (state.GravityReversed)
            {
                if (s.Pos.y >= state.ArenaCeiling)
                {
                    s.Pos.y = state.ArenaCeiling;
                    LandReset(ref s, -1);
                }
                return;
            }

            if (!s.Grounded && vy <= 0f && !ignorePlatforms)
            {
                float platYT = Mathf.Min(nextT, 0.22f);
                for (int p = 0; p < SimFrameCache.PlatCount; p++)
                {
                    BakedPlatform plat = SimFrameCache.Plats[p];
                    float dx = plat.VelX * nextT;
                    float dy = plat.VelY * platYT;
                    float top = plat.TopY + dy;

                    if (s.Pos.x >= plat.MinX + dx - 24.5f && s.Pos.x <= plat.MaxX + dx + 24.5f &&
                        prevPosY >= top - 12f && s.Pos.y >= top - 19.5f && s.Pos.y <= top)
                    {
                        s.Pos.y = top;
                        LandReset(ref s, p);
                        return;
                    }
                }
            }

            if (state.PitY > -90000f && s.Pos.y <= state.PitY)
            {
                if (tick < s.FirstHitTick) s.FirstHitTick = tick;
                s.HitCount += 5;
                return;
            }

            bool canLandOnSolidFloor = state.HasSolidFloor &&
                (!state.FloorIsDangerous ||
                 (!BossHints.Current.FloorTouchIsHazard && state.Platforms.Count > 0 && (state.PitY <= -90000f || state.ArenaGround > state.PitY + 20f)));

            if (canLandOnSolidFloor && vy <= 0f)
            {
                if (SimFrameCache.GroundCount > 0)
                {
                    for (int g = 0; g < SimFrameCache.GroundCount; g++)
                    {
                        BakedGround gb = SimFrameCache.Grounds[g];
                        float top = gb.TopY;
                        if (s.Pos.x >= gb.MinX - 10f && s.Pos.x <= gb.MaxX + 10f &&
                            prevPosY >= top - 14f && s.Pos.y <= top)
                        {
                            s.Pos.y = top;
                            LandReset(ref s, -1);
                            return;
                        }
                    }
                }
                else if (s.Pos.y <= state.ArenaGround)
                {
                    s.Pos.y = state.ArenaGround;
                    LandReset(ref s, -1);
                }
            }
        }

        private static void LandReset(ref SimState s, int platIdx)
        {
            s.Grounded = true;
            s.PlatIdx = platIdx;
            s.CanAirDash = true;
            s.DoubleJumped = false;
            s.FloatTimer = 0f;
            s.VelYNorm = 0f;
            s.JumpState = LevelPlayerMotor.JumpManager.State.Ready;
        }

        public static bool IsFallingOverDanger(WorldState state, bool grounded, float velYNorm, Vector2 pos, float endT)
        {
            if (grounded || !state.FloorIsDangerous || velYNorm <= 0f || state.GravityReversed)
                return false;

            float platYT = Mathf.Min(endT, 0.22f);
            for (int p = 0; p < SimFrameCache.PlatCount; p++)
            {
                BakedPlatform plat = SimFrameCache.Plats[p];
                float dx = plat.VelX * endT;
                float dy = plat.VelY * platYT;
                if (pos.x >= plat.MinX + dx - 24.5f && pos.x <= plat.MaxX + dx + 24.5f && plat.TopY + dy <= pos.y + 15f)
                    return false;
            }
            return true;
        }
    }
}