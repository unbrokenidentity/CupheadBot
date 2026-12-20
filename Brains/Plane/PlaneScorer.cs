using UnityEngine;

namespace CupheadBot
{
    internal static class PlaneScorer
    {
        internal struct ScoringContext
        {
            public bool SeekObjective;
            public Vector2 ObjectivePos;
            public bool HasTarget;
            public Vector2 BestTargetPos;
            public bool IsBombWeapon;
            public float IdealX;
            public float IdealY;
            public float MinSafeX;
            public float MaxSafeX;
        }

        public static ScoringContext CreateContext(WorldState state)
        {
            float minSafeX = state.ArenaLeft + 70f;
            float maxSafeX = state.ArenaRight - 30f;
            if (BossHints.Current.HasSafeBounds)
            {
                minSafeX = Mathf.Max(minSafeX, BossHints.Current.SafeLeft);
                maxSafeX = Mathf.Min(maxSafeX, BossHints.Current.SafeRight);
                if (minSafeX > maxSafeX)
                {
                    float mid = (minSafeX + maxSafeX) * 0.5f;
                    minSafeX = mid;
                    maxSafeX = mid;
                }
            }

            float idealX = BossHints.Current.HasPreferredX
                ? BossHints.Current.PreferredX
                : state.ArenaLeft + (state.ArenaRight - state.ArenaLeft) * 0.27f;
            idealX = Mathf.Clamp(idealX, minSafeX, maxSafeX);

            bool hasTarget = state.Targets.Count > 0;
            Vector2 bestTarget = hasTarget ? FindBestTarget(state) : Vector2.zero;
            bool isBomb = state.PlaneWeapon == Weapon.plane_weapon_bomb ||
                          state.PlaneWeapon == Weapon.plane_chalice_weapon_bomb;

            float minY = state.ArenaGround + 65f;
            float maxY = state.ArenaCeiling - 95f;
            float midY = (minY + maxY) * 0.5f;

            bool seekObjective = false;
            Vector2 objectivePos = Vector2.zero;
            float idealY = midY;

            if (BossHints.Current.HasPendingParrySwitch && BossHints.Current.HasJumpTarget)
            {
                seekObjective = true;
                objectivePos = BossHints.Current.JumpTargetPos;
                idealX = Mathf.Clamp(objectivePos.x, minSafeX, maxSafeX);
                idealY = Mathf.Clamp(objectivePos.y, minY, maxY);
            }
            else if (BossHints.Current.HasJumpTarget)
            {
                seekObjective = true;
                objectivePos = BossHints.Current.JumpTargetPos;
                idealX = Mathf.Clamp(objectivePos.x, minSafeX, maxSafeX);
                idealY = Mathf.Clamp(objectivePos.y, minY, maxY);
            }
            else if (BossHints.Current.HasPreferredY)
            {
                idealY = Mathf.Clamp(BossHints.Current.PreferredY, minY, maxY);
            }
            else if (hasTarget)
            {
                if (isBomb)
                {
                    float desiredBombY = Mathf.Clamp(bestTarget.y + 135f, minY, maxY);
                    idealY = desiredBombY;
                    if (!BossHints.Current.HasPreferredX)
                        idealX = Mathf.Clamp(bestTarget.x - 165f, minSafeX, maxSafeX);
                }
                else
                {
                    // Soft vertical combat band instead of diving straight to the boss center
                    float clampedTargetY = Mathf.Clamp(bestTarget.y, minY + 25f, maxY - 25f);
                    idealY = Mathf.Lerp(midY, clampedTargetY, 0.45f);
                }
            }

            // Nudge default idealY out of AvoidPlaneY bands so the plane never parks inside a laser lane
            if (!seekObjective && !BossHints.Current.HasPreferredY && BossHints.Current.IsYInAvoidPlane(idealY + 20f))
            {
                float upY = Mathf.Clamp(idealY + 140f, minY, maxY);
                float dnY = Mathf.Clamp(idealY - 140f, minY, maxY);
                bool upBad = BossHints.Current.IsYInAvoidPlane(upY + 20f);
                bool dnBad = BossHints.Current.IsYInAvoidPlane(dnY + 20f);
                if (!upBad && dnBad) idealY = upY;
                else if (!dnBad && upBad) idealY = dnY;
                else if (!upBad && !dnBad) idealY = (Mathf.Abs(upY - state.PlayerPos.y) <= Mathf.Abs(dnY - state.PlayerPos.y)) ? upY : dnY;
            }

            return new ScoringContext
            {
                SeekObjective = seekObjective,
                ObjectivePos = objectivePos,
                HasTarget = hasTarget,
                BestTargetPos = bestTarget,
                IsBombWeapon = isBomb,
                IdealX = idealX,
                IdealY = idealY,
                MinSafeX = minSafeX,
                MaxSafeX = maxSafeX
            };
        }

        public static Vector2 FindBestTarget(WorldState state)
        {
            Vector2 p = state.PlayerBounds.center;
            Vector2 best = state.Targets[0].Bounds.center;
            float bestDist = float.MaxValue;

            for (int i = 0; i < state.Targets.Count; i++)
            {
                Vector2 tc = state.Targets[i].Bounds.center;
                float d = (tc - p).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = tc;
                }
            }
            return best;
        }

        public static float ScoreIntermediate(WorldState state, in PlaneSimState s, in ScoringContext ctx)
        {
            float score = (s.FirstHitTick < 999)
                ? (-100000f + s.FirstHitTick * 1000f - s.HitCount * 150f)
                : 100000f;

            score += Mathf.Clamp(s.MinHazardDist, 0f, 100f) * 2.2f;
            if (s.FirstHitTick >= 999 && s.MinHazardDist < 22f)
                score -= (22f - s.MinHazardDist) * 30f;

            if (s.MinPostUnshrinkDist < 25f)
                score -= (25f - s.MinPostUnshrinkDist) * 200f;

            score += ScoreTacticalConstraints(state, s.Pos, in ctx);

            if (s.TouchedParrySwitch && s.FirstHitTick >= 999)
                score += 8000f;

            if (ctx.SeekObjective)
            {
                float d = (s.MinParrySwitchDist < 9000f) ? s.MinParrySwitchDist : Vector2.Distance(s.Pos, ctx.ObjectivePos);
                score -= d * 1.8f;
            }
            else
            {
                score -= Mathf.Abs(s.Pos.x - ctx.IdealX) * 0.35f;
                score -= Mathf.Abs(s.Pos.y - ctx.IdealY) * 0.25f;
            }

            return score;
        }

        public static float Score(
            WorldState state,
            int rootIdx,
            in PlaneSimResult res,
            in ScoringContext ctx)
        {
            // Tier 1: Survival
            float score = res.AnyHit
                ? (-100000f + res.FirstHitTick * 1000f - res.HitCount * 150f)
                : 100000f;

            score += Mathf.Clamp(res.MinHazardDist, 0f, 110f) * 2.4f;
            if (!res.AnyHit && res.MinHazardDist < 24f)
                score -= (24f - res.MinHazardDist) * 35f;

            if (res.MinPostUnshrinkDist < 32f)
                score -= (32f - res.MinPostUnshrinkDist) * 220f;

            // Tier 2: Hard tactical constraints & wall avoidance
            score += ScoreTacticalConstraints(state, res.EndPos, in ctx);

            // Tier 3: Objectives, parries & combat positioning
            if (res.TouchedParrySwitch && !res.AnyHit)
                score += 8000f;

            if (res.TouchedParry && !res.AnyHit && res.MinHazardDist > 22f)
                score += 650f;

            if (ctx.SeekObjective)
            {
                float d = (res.MinParrySwitchDist < 9000f) ? res.MinParrySwitchDist : Vector2.Distance(res.EndPos, ctx.ObjectivePos);
                score -= d * 2.2f;
            }
            else
            {
                float xWeight = BossHints.Current.HasPreferredX ? 0.85f : 0.40f;
                float yWeight = BossHints.Current.HasPreferredY ? 0.90f : (ctx.IsBombWeapon ? 0.45f : 0.22f);
                score -= Mathf.Abs(res.EndPos.x - ctx.IdealX) * xWeight;
                score -= Mathf.Abs(res.EndPos.y - ctx.IdealY) * yWeight;
            }

            // Tier 4: Shrink discipline (avoid shrinking when safe, avoid exiting shrink into danger)
            bool rootShrink = PlaneManeuvers.All[rootIdx].Shrink;
            if (rootShrink)
            {
                if (res.MinHazardDist > 70f) score -= 180f;
                else if (!state.PlaneShrunk) score -= 30f;
            }
            if (res.EndInCooldown && res.MinHazardDist < 42f)
                score -= (42f - res.MinHazardDist) * 18f;

            return score;
        }

        private static float ScoreTacticalConstraints(WorldState state, Vector2 pos, in ScoringContext ctx)
        {
            float score = 0f;

            if (BossHints.Current.HasSafeBounds)
            {
                if (pos.x < BossHints.Current.SafeLeft)
                    score -= 3500f + (BossHints.Current.SafeLeft - pos.x) * 8f;
                else if (pos.x > BossHints.Current.SafeRight)
                    score -= 3500f + (pos.x - BossHints.Current.SafeRight) * 8f;
            }

            // Penalize pinning against edges where dodging options disappear
            float leftDist = pos.x - (state.ArenaLeft + 70f);
            if (leftDist < 85f) score -= (85f - leftDist) * 8.0f;

            float rightDist = ctx.MaxSafeX - pos.x;
            if (rightDist < 60f) score -= (60f - rightDist) * 6.5f;

            float ceilDist = (state.ArenaCeiling - 65f) - pos.y;
            if (ceilDist < 55f) score -= (55f - ceilDist) * 7.5f;

            float groundDist = pos.y - (state.ArenaGround + 35f);
            if (groundDist < 55f) score -= (55f - groundDist) * 7.5f;

            int colCount = BossHints.Current.AvoidColumnCount;
            for (int i = 0; i < colCount; i++)
            {
                if (!BossHints.Current.GetAvoidColumn(i, out float ax, out float ahw)) continue;
                float dx = Mathf.Abs(pos.x - ax);
                if (dx < ahw)
                    score -= 1200f + (ahw - dx) * 10f;
            }

            int avoidYCount = BossHints.Current.AvoidPlaneYCount;
            for (int i = 0; i < avoidYCount; i++)
            {
                if (!BossHints.Current.GetAvoidPlaneY(i, out float ay, out float ahh)) continue;
                float dy = Mathf.Abs((pos.y + 20f) - ay);
                if (dy < ahh)
                    score -= 1400f + (ahh - dy) * 12f;
            }

            return score;
        }
    }
}