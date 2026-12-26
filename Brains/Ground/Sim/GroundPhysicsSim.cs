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
        // 0.295f matches Cuphead's 17 movement ticks (~311.7 px) without IEEE-754 float overshoot to 18 ticks
        public const float DashTime = 0.295f;

        public static void StartDashIfRequested(WorldState state, GroundManeuver man, ref SimState s)
        {
            bool isDuckDash = man == GroundManeuver.DuckDashLeft || man == GroundManeuver.DuckDashRight;
            bool isRegularDash = man == GroundManeuver.DashLeft || man == GroundManeuver.DashRight;
            if ((!isDuckDash && !isRegularDash) || s.Dashing || s.DashStarting)
                return;

            s.DashStarting = true;
            s.CanAirDash = false;
            s.DashDir = (man == GroundManeuver.DashLeft || man == GroundManeuver.DuckDashLeft) ? -1 : 1;
            s.DashTimer = 0f;
            s.IsChaliceDuckDash = isDuckDash;

            if (s.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
            {
                s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                s.JumpHoldTimer = 0f;
            }

            if (!isDuckDash && state.IsChalice && !s.Grounded)
            {
                s.ChaliceParryCooldown = true;
                s.ChaliceParryCooldownTimer = 0f;
            }
        }

        public static void StepPlatformCarry(WorldState state, ref SimState s, int tick, float dt)
        {
            if (s.Dashing || s.DashStarting)
            {
                if (s.Grounded)
                {
                    bool hasSupport = false;
                    if (s.PlatIdx >= 0 && s.PlatIdx < SimFrameCache.PlatCount)
                    {
                        int frameTick = Mathf.Clamp(tick, 0, GroundManeuvers.TotalHorizon - 1);
                        BakedPlatformFrame p = SimFrameCache.PlatFrames[frameTick * SimFrameCache.PlatCount + s.PlatIdx];
                        if (p.Active && s.Pos.x >= p.MinX - 24.5f && s.Pos.x <= p.MaxX + 24.5f &&
                            Mathf.Abs(s.Pos.y - p.TopY) <= 30f)
                        {
                            hasSupport = true;
                        }
                    }
                    else if (state.HasSolidFloor && s.PlatIdx < 0)
                    {
                        hasSupport = true;
                    }

                    if (!hasSupport)
                    {
                        s.Grounded = false;
                        s.PlatIdx = -1;
                        if (s.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
                            s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                    }
                }
                return;
            }

            if (s.Grounded && s.PlatIdx >= 0 && s.PlatIdx < SimFrameCache.PlatCount)
            {
                int frameTick = Mathf.Clamp(tick, 0, GroundManeuvers.TotalHorizon - 1);
                BakedPlatformFrame p = SimFrameCache.PlatFrames[frameTick * SimFrameCache.PlatCount + s.PlatIdx];
                if (!p.Active)
                {
                    s.Grounded = false;
                    s.PlatIdx = -1;
                    if (s.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
                        s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                    return;
                }

                s.Pos.x += p.VelX * dt;
                s.Pos.y += p.VelY * dt;
                if (s.Pos.x < p.MinX - 24.5f || s.Pos.x > p.MaxX + 24.5f)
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

            if (TryStepForcedMotion(state, ref s, axisX, deltaVy, gravMult, dt, minClampX, maxClampX,
                    out isDashInvulnThisTick, out vy, out prevPosY))
                return;

            if (!s.Grounded && !s.Dashing && !s.DashStarting && s.ChaliceParryCooldown)
            {
                s.ChaliceParryCooldownTimer += dt;
                if (s.ChaliceParryCooldownTimer >= PlaneSimulator.ParryCooldownDuration)
                {
                    s.ChaliceParryCooldown = false;
                    s.CanAirDash = true;
                }
            }

            if (s.DashStarting)
            {
                s.DashStarting = false;
                s.Dashing = true;
                isDashInvulnThisTick = true;
            }
            else if (s.Dashing)
            {
                s.DashTimer += dt;
                if (s.DashTimer >= DashTime)
                {
                    s.Dashing = false;
                    s.IsChaliceDuckDash = false;
                    s.DashTimer = 0f;
                    s.PostDashTicksRemaining = state.HasSmokeDash ? 16 : 8;
                    vx = 0f;
                    s.VelYNorm = s.Grounded ? 0f : Mathf.Clamp(deltaVy, -10f, 1f);
                    if (s.Grounded)
                    {
                        s.CanAirDash = true;
                        s.ChaliceParryCooldown = false;
                        s.ChaliceParryCooldownTimer = 0f;
                    }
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
                if (pressJump && !s.JumpBtnHeld && s.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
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
                    s.ChaliceParryCooldown = false;
                    s.ChaliceParryCooldownTimer = 0f;
                    s.VelYNorm = ChaliceSecondJumpPower;
                    s.JumpHoldTimer = dt;
                }

                // LevelPlayerMotor runs the Hold block on the same tick Jump starts and applies jumpPower once more on release
                if (s.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                {
                    if ((s.JumpHoldTimer >= JumpHoldMin && !holdJump) || s.JumpHoldTimer >= JumpHoldMax)
                    {
                        s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
                        s.JumpHoldTimer = 0f;
                    }
                    else
                    {
                        s.JumpHoldTimer += dt;
                    }
                    s.VelYNorm = (state.IsChalice && s.DoubleJumped) ? ChaliceSecondJumpPower : firstJumpPower;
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
                int frameTick = Mathf.Clamp(tick, 0, GroundManeuvers.TotalHorizon - 1);
                int baseIdx = frameTick * SimFrameCache.PlatCount;
                // Scale landing sweep with single-tick fall distance so fast falls don't tunnel through platforms
                float fallStep = Mathf.Max(0f, prevPosY - s.Pos.y);
                float catchDepth = Mathf.Max(19.5f, fallStep + 12f);

                for (int p = 0; p < SimFrameCache.PlatCount; p++)
                {
                    BakedPlatformFrame plat = SimFrameCache.PlatFrames[baseIdx + p];
                    if (!plat.Active) continue;
                    float top = plat.TopY;
                    if (s.Pos.x >= plat.MinX - 14f && s.Pos.x <= plat.MaxX + 14f &&
                        prevPosY >= top - 2f && s.Pos.y >= top - catchDepth && s.Pos.y <= top)
                    {
                        float edgeDist = Mathf.Min(s.Pos.x - plat.MinX, plat.MaxX - s.Pos.x);
                        if (edgeDist < s.MinPlatEdgeDist) s.MinPlatEdgeDist = edgeDist;
                        s.Pos.y = top;
                        LandReset(ref s, p);
                        return;
                    }
                }
            }

            if (state.PitY > -90000f && s.Pos.y <= state.PitY)
            {
                if (tick < s.FirstHitTick)
                {
                    s.FirstHitTick = tick;
                    s.FirstHitHazardName = "Pit";
                    s.FirstHitHazardId = -1;
                    s.FirstHitSimPos = s.Pos;
                    s.FirstHitHazPos = s.Pos;
                }
                if (tick < s.FirstRealHitTick) s.FirstRealHitTick = tick;
                if (tick < s.FirstHardHitTick) s.FirstHardHitTick = tick;
                s.HitCount += 5;
                s.HardHitCount += 5;
                return;
            }

            if (BossHints.Current.FloorTouchIsHazard && s.Pos.y <= state.ArenaGround)
            {
                if (tick < s.FirstHitTick)
                {
                    s.FirstHitTick = tick;
                    s.FirstHitHazardName = "HazardFloor";
                    s.FirstHitHazardId = -2;
                    s.FirstHitSimPos = s.Pos;
                    s.FirstHitHazPos = s.Pos;
                }
                if (tick < s.FirstRealHitTick) s.FirstRealHitTick = tick;
                if (tick < s.FirstHardHitTick) s.FirstHardHitTick = tick;
                s.HitCount += 5;
                s.HardHitCount += 5;
                return;
            }

            bool canLandOnSolidFloor = state.HasSolidFloor &&
                (!state.FloorIsDangerous ||
                 (!BossHints.Current.FloorTouchIsHazard && state.Platforms.Count > 0 && (state.PitY <= -90000f || state.ArenaGround > state.PitY + 20f)));

            if (!s.Grounded && canLandOnSolidFloor && vy <= 0f)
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
            s.ChaliceParryCooldown = false;
            s.ChaliceParryCooldownTimer = 0f;
            s.IsChaliceDuckDash = false;
            s.DoubleJumped = false;
            s.FloatTimer = 0f;
            s.VelYNorm = 0f;
            s.JumpState = LevelPlayerMotor.JumpManager.State.Ready;
        }

        private static bool TryStepForcedMotion(
            WorldState state,
            ref SimState s,
            float axisX,
            float deltaVy,
            float gravMult,
            float dt,
            float minClampX,
            float maxClampX,
            out bool isDashInvulnThisTick,
            out float vy,
            out float prevPosY)
        {
            isDashInvulnThisTick = false;
            vy = 0f;
            prevPosY = s.Pos.y;

            if (s.ExLockTicks > 0)
            {
                s.ExLockTicks--;
                s.Pos.x = Mathf.Clamp(s.Pos.x + s.ExKnockbackVx * dt, minClampX, maxClampX);
                return true;
            }

            if (s.HitState == LevelPlayerMotor.HitManager.State.Hit)
            {
                s.HitTimer += dt;
                if (s.HitTimer > 0.3f)
                {
                    s.HitState = LevelPlayerMotor.HitManager.State.Inactive;
                    s.HitTimer = 0f;
                    return false;
                }

                if (!s.Grounded)
                    s.VelYNorm = Mathf.Clamp(s.VelYNorm + deltaVy, -10f, 1f);

                float hitVx = Mathf.Lerp(300f, 0f, Mathf.Clamp01(s.HitTimer / 0.3f)) * s.HitDir;
                vy = -MaxSpeedY * s.VelYNorm * gravMult;
                s.Pos.x = Mathf.Clamp(s.Pos.x + hitVx * dt, minClampX, maxClampX);
                s.Pos.y += vy * dt;
                return true;
            }

            if (s.HitState == LevelPlayerMotor.HitManager.State.KnockedUp)
            {
                s.HitTimer += dt;
                if (s.HitTimer > 0.2f)
                {
                    s.HitState = LevelPlayerMotor.HitManager.State.Inactive;
                    s.HitTimer = 0f;
                    return false;
                }

                if (!s.Grounded)
                    s.VelYNorm = Mathf.Clamp(s.VelYNorm + deltaVy, -10f, 1f);

                float vx = axisX * MoveSpeed;
                vy = -MaxSpeedY * s.VelYNorm * gravMult;
                s.Pos.x = Mathf.Clamp(s.Pos.x + vx * dt, minClampX, maxClampX);
                s.Pos.y += vy * dt;
                return true;
            }

            return false;
        }

        public static bool IsFallingOverDanger(WorldState state, bool grounded, float velYNorm, Vector2 pos, int tick, bool dashing = false)
        {
            if (grounded || !state.FloorIsDangerous || (!dashing && velYNorm <= 0f) || state.GravityReversed)
                return false;

            int frameTick = Mathf.Clamp(tick, 0, GroundManeuvers.TotalHorizon - 1);
            int baseIdx = frameTick * SimFrameCache.PlatCount;
            for (int p = 0; p < SimFrameCache.PlatCount; p++)
            {
                BakedPlatformFrame plat = SimFrameCache.PlatFrames[baseIdx + p];
                if (!plat.Active) continue;
                if (pos.x >= plat.MinX - 24.5f && pos.x <= plat.MaxX + 24.5f && plat.TopY <= pos.y + 15f)
                    return false;
            }
            return true;
        }
    }
}