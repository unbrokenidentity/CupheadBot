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
                else if (!upBad && !dnBad)
                {
                    float upPen = CountHazardsNearLane(state, upY + 20f) * 250f + Mathf.Abs(upY - state.PlayerPos.y);
                    float dnPen = CountHazardsNearLane(state, dnY + 20f) * 250f + Mathf.Abs(dnY - state.PlayerPos.y);
                    idealY = (upPen <= dnPen) ? upY : dnY;
                }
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

        public static ScoreRank ScoreIntermediate(WorldState state, in PlaneSimState s, in ScoringContext ctx)
        {
            bool anyHard = s.HardHitCount > 0 || s.FirstHitTick < 18;
            bool anySoft = s.SoftHitCount > 0;
            bool anyHit = anyHard || anySoft;

            int survival = ComputeSurvivalRank(anyHard, anySoft, false, 0);
            float utility = ScoreSurvivalUtility(
                anyHard,
                anySoft,
                anyHit ? s.FirstHitTick : 999,
                s.HitCount,
                s.MinHazardDist,
                s.MinPostUnshrinkDist,
                s.FirstRealHitTick,
                s.FirstHitDist);

            TacticalResult tactical = EvaluateTacticalConstraints(state, s.Pos, in ctx, isIntermediate: true);
            utility += tactical.Utility;

            utility += EvaluateCombatPositioning(state, s.Pos, in ctx);

            if (s.TouchedParrySwitch && !anyHit)
                utility += 8000f;

            if (ctx.SeekObjective)
            {
                float d = (s.MinParrySwitchDist < 9000f) ? s.MinParrySwitchDist : Vector2.Distance(s.Pos, ctx.ObjectivePos);
                utility -= d * 1.8f;
            }

            if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk && s.MinHazardDist > 70f)
            {
                float margin = Mathf.Clamp(s.MinHazardDist - 70f, 0f, 200f);
                utility -= state.PlaneShrunk ? margin * 0.1f : 120f + margin * 0.5f;
            }
            else if (!state.PlaneShrunk && s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk)
            {
                utility -= 95f;
            }

            if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown && s.MinHazardDist < 70f)
                utility -= (70f - s.MinHazardDist) * 4f;

            return new ScoreRank(survival, tactical.ConstraintRank, utility);
        }

        public static ScoreRank ScorePreliminary(
            WorldState state,
            int rootIdx,
            in PlaneSimResult res,
            in ScoringContext ctx)
        {
            return ScoreCore(state, rootIdx, in res, in ctx, false, out _);
        }

        public static ScoreRank ScorePreliminary(
            WorldState state,
            int rootIdx,
            in PlaneSimResult res,
            in ScoringContext ctx,
            out ScoreBreakdown breakdown)
        {
            return ScoreCore(state, rootIdx, in res, in ctx, false, out breakdown);
        }

        public static ScoreRank Score(
            WorldState state,
            int rootIdx,
            in PlaneSimResult res,
            in ScoringContext ctx)
        {
            return ScoreCore(state, rootIdx, in res, in ctx, true, out _);
        }

        public static ScoreRank Score(
            WorldState state,
            int rootIdx,
            in PlaneSimResult res,
            in ScoringContext ctx,
            out ScoreBreakdown breakdown)
        {
            return ScoreCore(state, rootIdx, in res, in ctx, true, out breakdown);
        }

        private static ScoreRank ScoreCore(
            WorldState state,
            int rootIdx,
            in PlaneSimResult res,
            in ScoringContext ctx,
            bool includeTerminal,
            out ScoreBreakdown breakdown)
        {
            bool anyHard = res.AnyHardHit;
            bool anySoft = res.AnySoftHit;
            bool anyHit = res.AnyHit;
            bool terminalChecked = includeTerminal && res.TerminalChecked;

            // Tier 1: survival (lexicographic)
            int survival = ComputeSurvivalRank(anyHard, anySoft, terminalChecked, res.EscapeWays);
            float survivalUtil = ScoreSurvivalUtility(
                anyHard,
                anySoft,
                anyHit ? res.FirstHitTick : 999,
                res.HitCount,
                res.MinHazardDist,
                res.MinPostUnshrinkDist,
                res.FirstRealHitTick,
                res.FirstHitDist);

            // Tier 2: hard tactical constraints (lexicographic)
            TacticalResult tactical = EvaluateTacticalConstraints(state, res.EndPos, in ctx, isIntermediate: false);
            float tacticalUtil = tactical.Utility;

            float terminalUtil = 0f;
            if (terminalChecked && res.EscapeWays > 0)
                terminalUtil = res.BestTerminalScore * 0.25f;

            // Tier 3: combat positioning, objectives, parries & hints
            float combatUtil = EvaluateCombatPositioning(state, res.EndPos, in ctx);
            float objectiveUtil = 0f;

            if (res.TouchedParrySwitch && !res.AnyHit)
                objectiveUtil += 8000f;

            if (res.TouchedParry && !res.AnyHit && (BossHints.Current.PreferParries || res.MinHazardDist > 22f))
                objectiveUtil += 650f;

            if (ctx.SeekObjective)
            {
                float d = (res.MinParrySwitchDist < 9000f) ? res.MinParrySwitchDist : Vector2.Distance(res.EndPos, ctx.ObjectivePos);
                objectiveUtil -= d * 2.2f;
            }

            // Tier 4: context-aware shrink discipline / resource costs
            float resourceCost = 0f;
            bool rootShrink = PlaneManeuvers.All[rootIdx].Shrink;
            if (rootShrink)
            {
                bool alreadyShrunk = state.PlaneShrunk;
                if (res.MinHazardDist > 70f)
                {
                    float margin = Mathf.Clamp(res.MinHazardDist - 70f, 0f, 200f);
                if (alreadyShrunk)
                    resourceCost += (state.HasSmokeDash && res.MinHazardDist > 120f) ? (60f + margin * 0.25f) : (margin * 0.1f);
                else
                    resourceCost += 140f + margin * 0.5f;
                }
                else if (!alreadyShrunk)
                {
                    resourceCost += 110f;
                }
            }
            if (res.EndInCooldown && res.MinHazardDist < 70f)
                resourceCost += (70f - res.MinHazardDist) * 8f;

            float utility = survivalUtil + tacticalUtil + terminalUtil + combatUtil +
                            objectiveUtil - resourceCost;

            breakdown = new ScoreBreakdown
            {
                SurvivalUtil = survivalUtil,
                TacticalUtil = tacticalUtil,
                TerminalUtil = terminalUtil,
                CombatUtil = combatUtil,
                ObjectiveUtil = objectiveUtil,
                ResourceCost = resourceCost,
                WarmStartBonus = 0f
            };

            int finalConstraintRank = anyHard ? 2 : tactical.ConstraintRank;
            return new ScoreRank(survival, finalConstraintRank, utility);
        }

        private static int ComputeSurvivalRank(
            bool anyHard,
            bool anySoft,
            bool terminalChecked,
            int escapeWays)
        {
            // Higher is better:
            // 4 = clean, at least two escape routes (or terminal not evaluated yet)
            // 3 = clean, exactly one escape route
            // 2 = clean but trapped (0 escape routes)
            // 1 = soft hit
            // 0 = hard hit
            if (anyHard) return 0;
            if (anySoft) return 1;
            if (terminalChecked)
            {
                if (escapeWays <= 0) return 2;
                if (escapeWays == 1) return 3;
            }
            return 4;
        }

        private static float ScoreSurvivalUtility(
            bool anyHard,
            bool anySoft,
            int firstHitTick,
            int hitCount,
            float minHazardDist,
            float minPostUnshrinkDist,
            int firstRealHitTick,
            float firstHitDist)
        {
            float utility = 0f;

            if (anyHard)
            {
                int effectiveRealTick = (firstRealHitTick >= 999)
                    ? (PlaneManeuvers.BeamHorizon + 1)
                    : firstRealHitTick;
                utility += effectiveRealTick * 2000f
                         + firstHitTick * 250f
                         + Mathf.Clamp(firstHitDist, -60f, 40f) * 40f
                         - hitCount * 10f;
            }
            else if (anySoft)
                utility += firstHitTick * 600f;

            if (minPostUnshrinkDist < 24f)
            {
                utility -= (24f - minPostUnshrinkDist) * 550f;
                if (minPostUnshrinkDist < 14f)
                    utility -= 1200f;
            }

            if (!anyHard && !anySoft && minHazardDist < 22f)
            {
                utility -= (22f - minHazardDist) * 50f;
                if (minHazardDist < 8f)
                    utility -= 1200f;
            }

            return utility;
        }

        private struct TacticalResult
        {
            public int ConstraintRank;
            public float Utility;
        }

        public static float EvaluateCombatPositioning(WorldState state, Vector2 pos, in ScoringContext ctx)
        {
            float xWeight = BossHints.Current.HasPreferredX ? 0.85f : 0.40f;
            float yWeight = BossHints.Current.HasPreferredY ? 0.90f : (ctx.IsBombWeapon ? 0.45f : 0.22f);

            float score = -Mathf.Abs(pos.x - ctx.IdealX) * xWeight;
            score -= Mathf.Abs(pos.y - ctx.IdealY) * yWeight;

            if (ctx.HasTarget)
            {
                Vector2 pCenter = new Vector2(pos.x - 10f, pos.y + 20f);
                Vector2 target = ctx.BestTargetPos;
                float dx = target.x - pCenter.x;
                float dy = target.y - pCenter.y;

                if (ctx.IsBombWeapon)
                {
                    // Bombs arc downward, so prefer being above/left-below the target with a clear drop
                    if (dy > 80f && dx > -160f && dx < 280f)
                        score += 45f;
                }
                else
                {
                    float absDy = Mathf.Abs(dy);
                    if (absDy < 85f) score += 55f;
                    else if (absDy > 230f) score -= (absDy - 230f) * 0.15f;
                    if (dx > -40f && dx < 560f) score += 35f;
                }
            }

            return score;
        }

        private static TacticalResult EvaluateTacticalConstraints(WorldState state, Vector2 pos, in ScoringContext ctx, bool isIntermediate)
        {
            int constraintRank = 2;
            float score = 0f;

            if (BossHints.Current.HasSafeBounds)
            {
                if (pos.x < BossHints.Current.SafeLeft)
                {
                    constraintRank--;
                    score -= 12000f + (BossHints.Current.SafeLeft - pos.x) * 20f;
                }
                else if (pos.x > BossHints.Current.SafeRight)
                {
                    constraintRank--;
                    score -= 12000f + (pos.x - BossHints.Current.SafeRight) * 20f;
                }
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
            bool inAvoidColumn = false;
            bool idealXSafe = !BossHints.Current.IsXInAvoidColumn(ctx.IdealX);
            for (int i = 0; i < colCount; i++)
            {
                if (!BossHints.Current.GetAvoidColumn(i, out float ax, out float ahw)) continue;
                float dx = Mathf.Abs(pos.x - ax);
                if (dx < ahw)
                {
                    inAvoidColumn = true;
                    score -= (isIntermediate && idealXSafe) ? 3500f : (3500f + (ahw - dx) * 12f);
                }
            }
            if (inAvoidColumn)
            {
                constraintRank--;
                if (isIntermediate && idealXSafe)
                    score -= Mathf.Abs(pos.x - ctx.IdealX) * 6f;
            }

            int avoidYCount = BossHints.Current.AvoidPlaneYCount;
            bool inAvoidY = false;
            bool idealYSafe = !BossHints.Current.IsYInAvoidPlane(ctx.IdealY + 20f);
            for (int i = 0; i < avoidYCount; i++)
            {
                if (!BossHints.Current.GetAvoidPlaneY(i, out float ay, out float ahh)) continue;
                float dy = Mathf.Abs((pos.y + 20f) - ay);
                if (dy < ahh)
                {
                    inAvoidY = true;
                    score -= (isIntermediate && idealYSafe) ? 3500f : (3500f + (ahh - dy) * 14f);
                }
            }
            if (inAvoidY)
            {
                constraintRank--;
                if (isIntermediate && idealYSafe)
                    score -= Mathf.Abs(pos.y - ctx.IdealY) * 8f;
            }

            return new TacticalResult
            {
                ConstraintRank = constraintRank,
                Utility = score
            };
        }

        private static int CountHazardsNearLane(WorldState state, float laneCenterY)
        {
            int count = 0;
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                Bounds b = state.Hazards[i].Bounds;
                if (Mathf.Abs(b.center.y - laneCenterY) <= b.extents.y + 75f)
                    count++;
            }
            return count;
        }
    }
}
