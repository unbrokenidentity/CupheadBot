using System;
using UnityEngine;

namespace CupheadBot
{
    internal static class PlaneSimulator
    {
        public const float NormalSpeed = 520f;
        public const float ShrunkSpeed = 720f;
        public const float DiagonalScale = 0.75f;
        public const float EasingRate = 15f;
        public const float ShrinkCooldownDuration = 0.23300001f;
        public const float ParryCooldownDuration = 0.3f;
        public const float SafetyPad = 3.5f;

        public const int TerminalPolicyCount = 4;
        public const int PolicyHold = 0;
        public const int PolicyUpLeft = 1;
        public const int PolicyUpRight = 2;
        public const int PolicyDownLeft = 3;

        public static void PrepareFrame(WorldState state, float dt)
        {
            PlaneFrameCache.PrepareFrame(state, dt);
        }

        public static PlaneSimState CreateInitialState(WorldState state, bool wasShrinkPressed)
        {
            return new PlaneSimState
            {
                Pos = state.PlayerPos,
                TargetPos = state.PlaneTargetPos,
                ShrinkState = state.PlaneShrinkState,
                ShrinkCooldown = state.PlaneShrinkCooldown,
                DashHeld = wasShrinkPressed,
                SmokeInvulnTicks = (state.HasSmokeDash && state.PlaneShrinking) ? 3 : 0,
                PostUnshrinkTicks = (state.PlaneShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown) ? 10 : 0,
                ParryState = state.PlaneParryState,
                ParryCooldown = state.PlaneParryCooldown,
                ParriedRootId = 0,
                FirstParryTick = 999,
                TouchedParry = false,
                TouchedParrySwitch = false,
                MinParrySwitchDist = 9999f,
                FirstHitTick = 999,
                FirstHitHazardId = 0,
                FirstHitHazardName = null,
                FirstHitSimPos = Vector2.zero,
                FirstHitHazPos = Vector2.zero,
                HitCount = 0,
                FirstHardHitTick = 999,
                HardHitCount = 0,
                FirstSoftHitTick = 999,
                SoftHitCount = 0,
                MinHazardDist = 9999f,
                MinPostUnshrinkDist = 9999f
            };
        }

        public static void SimulateStep(
            WorldState state,
            ref PlaneSimState s,
            int manIdx,
            int startTick,
            int numTicks,
            float dt,
            Vector2[] pathOut,
            bool[] shrunkOut = null)
        {
            PlaneManeuver man = PlaneManeuvers.All[manIdx];
            float minX = state.ArenaLeft + 70f;
            float maxX = state.ArenaRight - 30f;
            float minY = state.ArenaGround + 35f;
            float maxY = state.ArenaCeiling - 65f;

            bool hasAnySwitchTarget = PlaneFrameCache.HasActiveSwitch || BossHints.Current.HasPendingParrySwitch;

            for (int localT = 0; localT < numTicks; localT++)
            {
                int t = startTick + localT;
                float nextT = (t + 1) * dt;
                bool isStonedNow = (t < 3) && state.PlaneIsStoned;

                // Mirror PlanePlayerParryController cooldown update
                if (s.ParryState == PlanePlayerParryController.ParryState.Cooldown)
                {
                    s.ParryCooldown -= dt;
                    if (s.ParryCooldown <= 0f)
                    {
                        s.ParryState = PlanePlayerParryController.ParryState.Ready;
                        s.ParryCooldown = 0f;
                    }
                }

                // Mirror PlanePlayerAnimationController.HandleShrunk cooldown & transitions
                if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown)
                {
                    if (s.ShrinkCooldown <= 0f)
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Ready;
                    s.ShrinkCooldown -= dt;
                }

                bool parryingNow = (t < 2 && state.PlaneParrying) || s.ParryState == PlanePlayerParryController.ParryState.Parrying;
                bool weaponBusyNow = (t < 2) && state.PlaneWeaponBusy;
                bool blockedShrink = parryingNow || weaponBusyNow || isStonedNow;
                bool wantShrink = man.Shrink;

                if (!blockedShrink && s.ShrinkState != PlanePlayerAnimationController.ShrinkStates.Cooldown)
                {
                    if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Ready && wantShrink && !s.DashHeld)
                    {
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Shrunk;
                        s.PostUnshrinkTicks = 0;
                        if (state.HasSmokeDash)
                            s.SmokeInvulnTicks = 5;
                    }
                    else if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk && !wantShrink)
                    {
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Cooldown;
                        s.ShrinkCooldown = ShrinkCooldownDuration;
                        s.SmokeInvulnTicks = 0;
                        s.PostUnshrinkTicks = 14;
                    }
                }

                bool isShrunkNow = s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk;
                s.DashHeld = wantShrink && isShrunkNow;

                bool smokeInvuln = s.SmokeInvulnTicks > 0;
                if (s.SmokeInvulnTicks > 0) s.SmokeInvulnTicks--;

                if (!isStonedNow)
                {
                    float speed = isShrunkNow ? ShrunkSpeed : NormalSpeed;
                    if (man.AxisX != 0f && man.AxisY != 0f)
                        speed *= DiagonalScale;

                    s.TargetPos.x = Mathf.Clamp(s.TargetPos.x + (man.AxisX * speed + state.PlaneExternalForce.x) * dt, minX, maxX);
                    s.TargetPos.y = Mathf.Clamp(s.TargetPos.y + (man.AxisY * speed + state.PlaneExternalForce.y) * dt, minY, maxY);
                    s.Pos = Vector2.Lerp(s.Pos, s.TargetPos, EasingRate * dt);
                }

                if (pathOut != null) pathOut[t] = s.Pos;
                if (shrunkOut != null) shrunkOut[t] = s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk;

                float pCenterX = s.Pos.x - 10f;
                float pCenterY = s.Pos.y + 20f;

                if (hasAnySwitchTarget)
                    UpdateParrySwitchDist(ref s, pCenterX, pCenterY, nextT);

                // Parry simulation (cannot parry while shrunk, weapon busy, or stoned)
                if (!isShrunkNow && !isStonedNow && !weaponBusyNow &&
                    s.ParryState == PlanePlayerParryController.ParryState.Ready &&
                    PlaneFrameCache.ParryCount > 0)
                {
                    TrySimulateParry(state, ref s, pCenterX, pCenterY, t, nextT);
                }

                if (!smokeInvuln)
                {
                    bool postHitGrace = state.IsPostHitInvuln && t < 2;
                    float pHalf = (isShrunkNow ? 22.5f : 37.5f) + SafetyPad;
                    EvaluateHazards(ref s, pCenterX, pCenterY, pHalf, t, postHitGrace);
                }

                if (s.PostUnshrinkTicks > 0)
                    s.PostUnshrinkTicks--;
            }
        }

        // Multi-policy terminal survival rollout past BeamHorizon:
        // 0 = hold, 1 = up-left, 2 = up-right, 3 = down-left.
        public static void EvaluateTerminalPolicies(
            WorldState state,
            in PlaneSimState beamEndState,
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
                PlaneSimState s = beamEndState;
                s.FirstHitTick = 999;
                s.FirstHitHazardId = 0;
                s.FirstHitHazardName = null;
                s.FirstHitSimPos = Vector2.zero;
                s.FirstHitHazPos = Vector2.zero;
                s.HitCount = 0;
                s.FirstHardHitTick = 999;
                s.HardHitCount = 0;
                s.FirstSoftHitTick = 999;
                s.SoftHitCount = 0;
                s.MinHazardDist = 9999f;
                s.MinPostUnshrinkDist = 9999f;

                SimulateTerminal(state, ref s, pol, PlaneManeuvers.BeamHorizon, PlaneManeuvers.TerminalRolloutTicks, dt, null);

                bool alive = s.FirstHitTick >= 999;
                if (alive) escapeWays++;

                float score;
                if (s.FirstHitTick < 999)
                {
                    score = -50000f + (s.FirstHitTick - PlaneManeuvers.BeamHorizon) * 1000f - s.HitCount * 150f;
                }
                else
                {
                    score = 1500f;
                    score += Mathf.Clamp(s.MinHazardDist, 0f, 70f) * 5f;
                    if (s.MinHazardDist < 22f)
                        score -= (22f - s.MinHazardDist) * 60f;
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
            ref PlaneSimState s,
            int policy,
            int startTick,
            int numTicks,
            float dt,
            Vector2[] pathOut,
            bool[] shrunkOut = null)
        {
            float minX = state.ArenaLeft + 70f;
            float maxX = state.ArenaRight - 30f;
            float minY = state.ArenaGround + 35f;
            float maxY = state.ArenaCeiling - 65f;

            float axisX = 0f;
            float axisY = 0f;
            switch (policy)
            {
                case PolicyUpLeft: axisX = -1f; axisY = 1f; break;
                case PolicyUpRight: axisX = 1f; axisY = 1f; break;
                case PolicyDownLeft: axisX = -1f; axisY = -1f; break;
            }

            for (int localT = 0; localT < numTicks; localT++)
            {
                int t = startTick + localT;

                if (s.ParryState == PlanePlayerParryController.ParryState.Cooldown)
                {
                    s.ParryCooldown -= dt;
                    if (s.ParryCooldown <= 0f)
                    {
                        s.ParryState = PlanePlayerParryController.ParryState.Ready;
                        s.ParryCooldown = 0f;
                    }
                }

                if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown)
                {
                    if (s.ShrinkCooldown <= 0f)
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Ready;
                    s.ShrinkCooldown -= dt;
                }

                if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk)
                {
                    s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Cooldown;
                    s.ShrinkCooldown = ShrinkCooldownDuration;
                    s.SmokeInvulnTicks = 0;
                    s.PostUnshrinkTicks = 14;
                }
                s.DashHeld = false;

                bool smokeInvuln = s.SmokeInvulnTicks > 0;
                if (s.SmokeInvulnTicks > 0) s.SmokeInvulnTicks--;

                float speed = NormalSpeed;
                if (axisX != 0f && axisY != 0f)
                    speed *= DiagonalScale;

                s.TargetPos.x = Mathf.Clamp(s.TargetPos.x + (axisX * speed + state.PlaneExternalForce.x) * dt, minX, maxX);
                s.TargetPos.y = Mathf.Clamp(s.TargetPos.y + (axisY * speed + state.PlaneExternalForce.y) * dt, minY, maxY);
                s.Pos = Vector2.Lerp(s.Pos, s.TargetPos, EasingRate * dt);

                if (pathOut != null) pathOut[t] = s.Pos;
                if (shrunkOut != null) shrunkOut[t] = s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk;

                float pCenterX = s.Pos.x - 10f;
                float pCenterY = s.Pos.y + 20f;

                if (s.ShrinkState != PlanePlayerAnimationController.ShrinkStates.Shrunk &&
                    s.ParryState == PlanePlayerParryController.ParryState.Ready &&
                    PlaneFrameCache.ParryCount > 0)
                {
                    TrySimulateParry(state, ref s, pCenterX, pCenterY, t, (t + 1) * dt);
                }

                if (!smokeInvuln)
                {
                    float pHalf = 37.5f + SafetyPad;
                    EvaluateHazards(ref s, pCenterX, pCenterY, pHalf, t, false);
                }

                if (s.PostUnshrinkTicks > 0)
                    s.PostUnshrinkTicks--;
            }
        }

        private static void UpdateParrySwitchDist(ref PlaneSimState s, float pCenterX, float pCenterY, float nextT)
        {
            if (PlaneFrameCache.HasActiveSwitch)
            {
                for (int k = 0; k < PlaneFrameCache.ParryCount; k++)
                {
                    if (!PlaneFrameCache.Parries[k].IsSwitch) continue;
                    float sx = PlaneFrameCache.Parries[k].CenterX + PlaneFrameCache.Parries[k].VelX * nextT;
                    float sy = PlaneFrameCache.Parries[k].CenterY + PlaneFrameCache.Parries[k].VelY * nextT;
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

        private static void TrySimulateParry(
            WorldState state, ref PlaneSimState s, float pCenterX, float pCenterY, int t, float nextT)
        {
            float parryPad = state.IsChalice ? 56f : 44f;

            for (int k = 0; k < PlaneFrameCache.ParryCount; k++)
            {
                BakedPlaneParry parry = PlaneFrameCache.Parries[k];
                float px = parry.CenterX + parry.VelX * nextT;
                float py = parry.CenterY + parry.VelY * nextT;

                if (parry.IsSwitch && BossHints.Current.HasPendingParrySwitch)
                {
                    float sdx = px - BossHints.Current.PendingParrySwitchPos.x;
                    float sdy = py - BossHints.Current.PendingParrySwitchPos.y;
                    if (sdx * sdx + sdy * sdy > 65f * 65f)
                        continue;
                }

                float dx = Mathf.Abs(pCenterX - px);
                float dy = Mathf.Abs(pCenterY - py);
                if (dx <= parry.ExtX + parryPad && dy <= parry.ExtY + parryPad)
                {
                    if (parry.IsSwitch)
                    {
                        if (!BossHints.Current.DeferParrySwitches)
                        {
                            s.TouchedParry = true;
                            s.TouchedParrySwitch = true;
                            s.ParriedRootId = parry.RootInstanceId;
                            s.ParryState = PlanePlayerParryController.ParryState.Cooldown;
                            s.ParryCooldown = ParryCooldownDuration;
                            if (t < s.FirstParryTick) s.FirstParryTick = t;
                        }
                    }
                    else
                    {
                        s.TouchedParry = true;
                        if (BossHints.Current.PreferParries)
                            s.ParriedRootId = parry.RootInstanceId;
                        s.ParryState = PlanePlayerParryController.ParryState.Cooldown;
                        s.ParryCooldown = ParryCooldownDuration;
                        if (t < s.FirstParryTick) s.FirstParryTick = t;
                    }
                    break;
                }
            }
        }

        private static void EvaluateHazards(
            ref PlaneSimState s, float pCenterX, float pCenterY, float pHalf, int t, bool postHitGrace)
        {
            int count = PlaneFrameCache.HazardCount;
            int baseIdx = t * count;

            for (int h = 0; h < count; h++)
            {
                BakedPlaneHazard bh = PlaneFrameCache.Hazards[baseIdx + h];
                if (t < bh.ActiveFromTick || t >= bh.ActiveUntilTick)
                    continue;
                if (s.ParriedRootId != 0 && bh.RootInstanceId == s.ParriedRootId)
                    continue;

                float dxAbs = Mathf.Abs(pCenterX - bh.CenterX);
                float gapX = dxAbs - (pHalf + bh.BoundHalfX);
                float dyAbs = Mathf.Abs(pCenterY - bh.CenterY);
                float gapY = dyAbs - (pHalf + bh.BoundHalfY);

                bool ignoreDistForParry = BossHints.Current.PreferParries && bh.IsParryable &&
                                       s.ParryState == PlanePlayerParryController.ParryState.Ready;

                if (gapX > 160f || gapY > 160f)
                {
                    if (!ignoreDistForParry)
                    {
                        float farDist = gapX > gapY ? gapX : gapY;
                        if (farDist < s.MinHazardDist) s.MinHazardDist = farDist;
                        if (s.PostUnshrinkTicks > 0 && farDist < s.MinPostUnshrinkDist)
                            s.MinPostUnshrinkDist = farDist;
                    }
                    continue;
                }

                float dist = ComputeBakedDistance(in bh, pCenterX, pCenterY, pHalf, dxAbs, dyAbs, gapX, gapY);

                if (!ignoreDistForParry)
                {
                    if (dist < s.MinHazardDist) s.MinHazardDist = dist;
                    if (s.PostUnshrinkTicks > 0 && dist < s.MinPostUnshrinkDist)
                        s.MinPostUnshrinkDist = dist;
                }

                if (dist <= 0f && !postHitGrace)
                {
                    if (t < s.FirstHitTick)
                    {
                        s.FirstHitTick = t;
                        s.FirstHitHazardId = bh.RootInstanceId;
                        s.FirstHitHazardName = bh.Name;
                        s.FirstHitSimPos = new Vector2(pCenterX, pCenterY);
                        s.FirstHitHazPos = new Vector2(bh.CenterX, bh.CenterY);
                    }
                    s.HitCount++;
                    if (bh.IsHardHazard || t < 18)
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

        private static float ComputeBakedDistance(
            in BakedPlaneHazard bh, float pCenterX, float pCenterY, float pHalf,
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
                float cdx = Mathf.Max(dxAbs - (pHalf + bh.Uncertainty), 0f);
                float cdy = Mathf.Max(dyAbs - (pHalf + bh.Uncertainty), 0f);
                return (float)Math.Sqrt(cdx * cdx + cdy * cdy) - bh.HalfX;
            }
            if (gapX > 0f && gapY > 0f) return (float)Math.Sqrt(gapX * gapX + gapY * gapY);
            if (gapX > 0f) return gapX;
            if (gapY > 0f) return gapY;

            float cHalf = pHalf + bh.Uncertainty;
            float diffX = bh.CenterX - pCenterX;
            float diffY = bh.CenterY - pCenterY;
            float absCos = Mathf.Abs(bh.Cos);
            float absSin = Mathf.Abs(bh.Sin);

            float gapAx = Mathf.Abs(diffX * bh.Cos + diffY * bh.Sin) - ((absCos + absSin) * cHalf + bh.HalfX);
            if (gapAx > 0f) return gapAx;

            float gapAy = Mathf.Abs(-diffX * bh.Sin + diffY * bh.Cos) - ((absSin + absCos) * cHalf + bh.HalfY);
            if (gapAy > 0f) return gapAy;

            return Mathf.Max(Mathf.Max(gapX, gapY), Mathf.Max(gapAx, gapAy));
        }

        public static PlaneSimResult FinalizeResult(in PlaneSimState s)
        {
            return new PlaneSimResult
            {
                Valid = true,
                AnyHit = s.FirstHitTick < 999,
                TouchedParry = s.TouchedParry,
                TouchedParrySwitch = s.TouchedParrySwitch,
                ParriedOnTick0 = s.FirstParryTick <= 2,
                EndShrunk = s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk,
                EndInCooldown = s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown,
                FirstHitTick = s.FirstHitTick,
                FirstHitHazardId = s.FirstHitHazardId,
                FirstHitHazardName = s.FirstHitHazardName,
                FirstHitSimPos = s.FirstHitSimPos,
                FirstHitHazPos = s.FirstHitHazPos,
                HitCount = s.HitCount,
                FirstHardHitTick = s.FirstHardHitTick,
                HardHitCount = s.HardHitCount,
                FirstSoftHitTick = s.FirstSoftHitTick,
                SoftHitCount = s.SoftHitCount,
                MinHazardDist = s.MinHazardDist,
                MinPostUnshrinkDist = s.MinPostUnshrinkDist,
                MinParrySwitchDist = s.MinParrySwitchDist,
                EndPos = s.Pos,
                EscapeWays = 0,
                BestTerminalScore = 0f,
                BestEscapePolicy = PolicyHold,
                TerminalChecked = false
            };
        }
    }
}
