using System;
using UnityEngine;

namespace CupheadBot
{
    internal static class GroundCollisionSim
    {
        private const float SafetyPad = 6f;

        public static void EvaluateTick(
            WorldState state,
            ref SimState s,
            bool wantDuck,
            bool isDashInvulnThisTick,
            float gravMult,
            int t,
            float nextT,
            bool checkSwitchDist,
            bool hasAnySwitchTarget)
        {
            GetPlayerHurtbox(state, in s, wantDuck, gravMult, t, out float pCenterX, out float pCenterY, out float pHalfX, out float pHalfY);

            if (hasAnySwitchTarget && (checkSwitchDist || s.Pos.y > state.PitY))
                UpdateParrySwitchDist(ref s, pCenterX, pCenterY, nextT);

            bool dashInvuln = isDashInvulnThisTick && (state.HasSmokeDash || s.IsChaliceDuckDash);
            // Non-Chalice parries require leaving JumpState.Ready and releasing Jump for at least one air tick
            bool canParryThisTick = state.IsChalice
                ? (isDashInvulnThisTick && !s.IsChaliceDuckDash)
                : (!s.Grounded && !s.Dashing &&
                   s.JumpState != LevelPlayerMotor.JumpManager.State.Ready &&
                   s.ReleaseTicksInAir >= 2);
            if (SimFrameCache.ParryCount > 0 && canParryThisTick)
                HandleParryInteractions(state, ref s, pCenterX, pCenterY, pHalfX, pHalfY, t, nextT, isDashInvulnThisTick, dashInvuln);

            bool postHitGrace = state.IsPostHitInvuln && t < 2;
            EvaluateHazards(ref s, pCenterX, pCenterY, pHalfX, pHalfY, t, dashInvuln, postHitGrace);
        }

        public static float BakedHazardDistance(in BakedHazard bh, float pCenterX, float pCenterY, float pHalfX, float pHalfY)
        {
            float dxAbs = Mathf.Abs(pCenterX - bh.CenterX);
            float gapX = dxAbs - (pHalfX + bh.BoundHalfX);
            float dyAbs = Mathf.Abs(pCenterY - bh.CenterY);
            float gapY = dyAbs - (pHalfY + bh.BoundHalfY);
            return ComputeBakedDistance(in bh, pCenterX, pCenterY, pHalfX, pHalfY, dxAbs, dyAbs, gapX, gapY);
        }

        private static void GetPlayerHurtbox(
            WorldState state, in SimState s, bool wantDuck, float gravMult, int t,
            out float pCenterX, out float pCenterY, out float pHalfX, out float pHalfY)
        {
            bool dashEndingMismatch = !s.Dashing &&
                                      state.GroundColliderState == LevelPlayerColliderManager.State.Dashing;
            if (t == 0 && !dashEndingMismatch && state.PlayerBounds.size.x > 1f)
            {
                Vector2 shift = s.Pos - state.PlayerPos;
                pCenterX = state.PlayerBounds.center.x + shift.x;
                pCenterY = state.PlayerBounds.center.y + shift.y;
                pHalfX = state.PlayerBounds.extents.x + SafetyPad;
                pHalfY = state.PlayerBounds.extents.y + SafetyPad;
                return;
            }

            float boxOffsetY;
            pHalfX = (50f + SafetyPad * 2f) * 0.5f;

            // LevelPlayerColliderManager.FixedUpdate can run before LevelPlayerMotor.FixedUpdate,
            // so don't rely on instant Stand->Duck or Stand->Air shrinking on tick 0
            bool effectiveDuck = wantDuck && (t > 0 || state.Ducking);
            bool tick0StandingCarryover = (t == 0 && state.Grounded && !state.Ducking && !state.Dashing && !s.Grounded);

            if (s.Dashing)
            {
                boxOffsetY = 27f * gravMult;
                pHalfY = (35f + SafetyPad * 2f) * 0.5f;
            }
            else if (tick0StandingCarryover)
            {
                boxOffsetY = 62f * gravMult;
                pHalfY = (105f + SafetyPad * 2f) * 0.5f;
            }
            else if (!s.Grounded)
            {
                if (state.IsChalice && !s.DoubleJumped)
                {
                    boxOffsetY = 78f * gravMult;
                    pHalfY = (75f + SafetyPad * 2f) * 0.5f;
                }
                else
                {
                    boxOffsetY = 50f * gravMult;
                    pHalfY = (50f + SafetyPad * 2f) * 0.5f;
                }
            }
            else if (effectiveDuck)
            {
                boxOffsetY = 27f * gravMult;
                pHalfY = (35f + SafetyPad * 2f) * 0.5f;
            }
            else
            {
                boxOffsetY = 62f * gravMult;
                pHalfY = (105f + SafetyPad * 2f) * 0.5f;
            }

            pCenterX = s.Pos.x;
            pCenterY = s.Pos.y + boxOffsetY;
        }

        private static void UpdateParrySwitchDist(ref SimState s, float pCenterX, float pCenterY, float nextT)
        {
            if (SimFrameCache.HasActiveSwitch)
            {
                for (int k = 0; k < SimFrameCache.ParryCount; k++)
                {
                    if (!SimFrameCache.Parries[k].IsSwitch) continue;
                    float sx = SimFrameCache.Parries[k].CenterX + SimFrameCache.Parries[k].VelX * nextT;
                    float sy = SimFrameCache.Parries[k].CenterY + SimFrameCache.Parries[k].VelY * nextT;
                    float dx = pCenterX - sx;
                    float dy = pCenterY - sy;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d < s.MinParrySwitchDist) s.MinParrySwitchDist = d;
                }
            }
            else if (BossHints.Current.HasPendingParrySwitch)
            {
                float dx = pCenterX - BossHints.Current.PendingParrySwitchPos.x;
                float dy = pCenterY - BossHints.Current.PendingParrySwitchPos.y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < s.MinParrySwitchDist) s.MinParrySwitchDist = d;
            }
        }

        private static void HandleParryInteractions(
            WorldState state, ref SimState s, float pCenterX, float pCenterY, float pHalfX, float pHalfY,
            int t, float nextT, bool isDashInvulnThisTick, bool dashInvuln)
        {
            for (int k = 0; k < SimFrameCache.ParryCount; k++)
            {
                BakedParry parry = SimFrameCache.Parries[k];
                float parryX = parry.CenterX + parry.VelX * nextT;
                float parryY = parry.CenterY + parry.VelY * nextT;
                float pdx = Mathf.Abs(pCenterX - parryX);
                float pdy = Mathf.Abs(pCenterY - parryY);

                if (parry.IsSwitch)
                {
                    if (pdx < parry.ExtX + 38f && pdy < parry.ExtY + 38f)
                    {
                        if (!BossHints.Current.DeferParrySwitches)
                        {
                            s.TouchedParry = true;
                            if (!s.TouchedParrySwitch)
                            {
                                s.TouchedParrySwitch = true;
                                if (t < s.FirstParryTick) s.FirstParryTick = t;
                                ApplyParryBounce(state, ref s, parry.RootInstanceId);
                            }
                        }
                        break;
                    }
                }
                else if (BossHints.Current.ChessParryFromAboveOnly)
                {
                    bool aboveHead = pCenterY >= parryY + parry.ExtY + 18f;
                    if (aboveHead && pdx < parry.ExtX + 24f && pdy < parry.ExtY + 56f)
                    {
                        bool canSimChessParry =
                            ((!s.Dashing && s.JumpState == LevelPlayerMotor.JumpManager.State.Used) ||
                             (isDashInvulnThisTick && state.IsChalice)) &&
                            s.ParriedRootId != parry.RootInstanceId;

                        if (canSimChessParry)
                        {
                            s.TouchedParry = true;
                            if (t < s.FirstParryTick) s.FirstParryTick = t;
                            ApplyParryBounce(state, ref s, parry.RootInstanceId);
                        }
                        break;
                    }
                }
                else if (parry.IsCircle
                    ? (CollisionMath.DistanceBoxCircle(new Vector2(pCenterX, pCenterY), new Vector2(46f, 46f), new Vector2(parryX, parryY), parry.ExtX) <= 0f)
                    : (pdx < parry.ExtX + 46f && pdy < parry.ExtY + 46f))
                {
                    // Without active dash invulnerability, a pink projectile that already
                    // overlaps or is right against the real hurtbox will hit before the
                    // parry registers; do not simulate it as a successful parry.
                    if (!dashInvuln)
                    {
                        Vector2 pCenter = new Vector2(pCenterX, pCenterY);
                        Vector2 pRealHalf = new Vector2(pHalfX - SafetyPad, pHalfY - SafetyPad);
                        Vector2 parryCenter = new Vector2(parryX, parryY);
                        float hurtboxDist = parry.IsCircle
                            ? CollisionMath.DistanceBoxCircle(pCenter, pRealHalf, parryCenter, parry.ExtX)
                            : CollisionMath.DistanceBoxBox(pCenter, pRealHalf, parryCenter, new Vector2(parry.ExtX, parry.ExtY));
                        if (hurtboxDist <= 6f)
                            continue;
                    }

                    s.TouchedParry = true;
                    if (s.ParriedRootId != parry.RootInstanceId)
                    {
                        if (t < s.FirstParryTick) s.FirstParryTick = t;
                        ApplyParryBounce(state, ref s, parry.RootInstanceId);
                    }
                    break;
                }
            }
        }

        private static void ApplyParryBounce(WorldState state, ref SimState s, int parriedRootId)
        {
            s.ParriedRootId = parriedRootId;
            s.VelYNorm = GroundPhysicsSim.ParryBouncePower;
            s.CanAirDash = true;
            if (state.IsChalice) s.DoubleJumped = false;
            s.Grounded = false;
            s.PlatIdx = -1;
            s.Dashing = false;
            s.DashStarting = false;
            s.DashTimer = 0f;
            s.JumpState = LevelPlayerMotor.JumpManager.State.Used;
            s.JumpBtnHeld = true;
            s.ReleaseTicksInAir = 0;
        }

        private static void EvaluateHazards(
            ref SimState s, float pCenterX, float pCenterY, float pHalfX, float pHalfY, int t, bool smokeInvuln, bool postHitGrace)
        {
            int count = SimFrameCache.HazardCount;
            int baseIdx = t * count;

            for (int h = 0; h < count; h++)
            {
                BakedHazard bh = SimFrameCache.Hazards[baseIdx + h];
                if (t < bh.ActiveFromTick || t >= bh.ActiveUntilTick)
                    continue;
                if (s.ParriedRootId != 0 && bh.RootInstanceId == s.ParriedRootId)
                    continue;

                float dxAbs = Mathf.Abs(pCenterX - bh.CenterX);
                float gapX = dxAbs - (pHalfX + bh.BoundHalfX);
                float dyAbs = Mathf.Abs(pCenterY - bh.CenterY);
                float gapY = dyAbs - (pHalfY + bh.BoundHalfY);

                if (gapX > 160f || gapY > 160f)
                {
                    if (!smokeInvuln)
                    {
                        float farDist = gapX > gapY ? gapX : gapY;
                        if (farDist < s.MinHazardDist) s.MinHazardDist = farDist;
                        if (s.PostDashTicksRemaining > 0 && farDist < s.MinPostDashHazardDist)
                            s.MinPostDashHazardDist = farDist;
                    }
                    continue;
                }

                float dist = ComputeBakedDistance(in bh, pCenterX, pCenterY, pHalfX, pHalfY, dxAbs, dyAbs, gapX, gapY);

                if (!smokeInvuln && dist < s.MinHazardDist) s.MinHazardDist = dist;
                if (!smokeInvuln && s.PostDashTicksRemaining > 0 && dist < s.MinPostDashHazardDist)
                    s.MinPostDashHazardDist = dist;

                if (dist <= 0f)
                {
                    float pRealHalfX = pHalfX - SafetyPad;
                    float pRealHalfY = pHalfY - SafetyPad;
                    float realGapX = dxAbs - (pRealHalfX + bh.BoundHalfX);
                    float realGapY = dyAbs - (pRealHalfY + bh.BoundHalfY);
                    float realDist = ComputeBakedDistance(in bh, pCenterX, pCenterY, pRealHalfX, pRealHalfY, dxAbs, dyAbs, realGapX, realGapY);

                    if (realDist <= 0f && t < s.FirstRealHitTick)
                        s.FirstRealHitTick = t;

                    if (smokeInvuln)
                    {
                        if (bh.SmokeWide) s.SmokeDashedThroughWide = true;
                    }
                    else if (!postHitGrace)
                    {
                        bool isHard = bh.IsHardHazard ||
                                      t < GroundManeuvers.HardHitTickThreshold ||
                                      s.PostDashTicksRemaining > 0;
                        if (t < s.FirstHitTick)
                        {
                            s.FirstHitTick = t;
                            s.FirstHitHazardId = bh.RootInstanceId;
                            s.FirstHitHazardName = bh.Name;
                            s.FirstHitSimPos = new Vector2(pCenterX, pCenterY);
                            s.FirstHitHazPos = new Vector2(bh.CenterX, bh.CenterY);
                            s.FirstHitDist = realDist;
                        }
                        else if (t == s.FirstHitTick && realDist < s.FirstHitDist)
                        {
                            s.FirstHitDist = realDist;
                        }
                        s.HitCount++;
                        if (isHard)
                        {
                            if (t < s.FirstHardHitTick) s.FirstHardHitTick = t;
                            s.HardHitCount++;
                        }
                        else
                        {
                            if (t < s.FirstSoftHitTick) s.FirstSoftHitTick = t;
                            s.SoftHitCount++;
                        }
                    }
                }
            }
        }

        private static float ComputeBakedDistance(
            in BakedHazard bh, float pCenterX, float pCenterY, float pHalfX, float pHalfY,
            float dxAbs, float dyAbs, float gapX, float gapY)
        {
            if (bh.Shape == 0)
            {
                if (gapX <= 0f && gapY <= 0f) return gapX > gapY ? gapX : gapY;
                if (gapX > 0f && gapY > 0f) return (float)Math.Sqrt(gapX * gapX + gapY * gapY);
                return gapX > gapY ? gapX : gapY;
            }
            if (bh.Shape == 1)
            {
                float cdx = Mathf.Max(dxAbs - (pHalfX + bh.Uncertainty), 0f);
                float cdy = Mathf.Max(dyAbs - (pHalfY + bh.Uncertainty), 0f);
                return (float)Math.Sqrt(cdx * cdx + cdy * cdy) - bh.HalfX;
            }
            if (gapX > 0f && gapY > 0f) return (float)Math.Sqrt(gapX * gapX + gapY * gapY);
            if (gapX > 0f) return gapX;
            if (gapY > 0f) return gapY;

            float cHalfX = pHalfX + bh.Uncertainty;
            float cHalfY = pHalfY + bh.Uncertainty;
            float diffX = bh.CenterX - pCenterX;
            float diffY = bh.CenterY - pCenterY;
            float absCos = Mathf.Abs(bh.Cos);
            float absSin = Mathf.Abs(bh.Sin);

            float gapAx = Mathf.Abs(diffX * bh.Cos + diffY * bh.Sin) - (absCos * cHalfX + absSin * cHalfY + bh.HalfX);
            if (gapAx > 0f) return gapAx;

            float gapAy = Mathf.Abs(-diffX * bh.Sin + diffY * bh.Cos) - (absSin * cHalfX + absCos * cHalfY + bh.HalfY);
            if (gapAy > 0f) return gapAy;

            return Mathf.Max(Mathf.Max(gapX, gapY), Mathf.Max(gapAx, gapAy));
        }
    }
}