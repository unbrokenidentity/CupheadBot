using UnityEngine;

namespace CupheadBot
{
    internal static partial class GroundScorer
    {
        public static ScoreRank ScoreIntermediate(
            WorldState state,
            in SimState s,
            in ScoringContext ctx,
            float bestSafePlatX)
        {
            bool anyHard = s.HardHitCount > 0 || s.FirstHitTick < GroundManeuvers.HardHitTickThreshold;
            bool anySoft = s.SoftHitCount > 0;

            int survival = ComputeSurvivalRank(anyHard, anySoft, s.SmokeDashedThroughWide, false, 0);
            float utility = ScoreSurvivalUtility(
                anyHard,
                anySoft,
                s.FirstHitTick,
                s.HitCount,
                s.MinHazardDist,
                state.HasSmokeDash,
                s.MinPostDashHazardDist,
                s.FirstRealHitTick,
                s.FirstHitDist);
            if (anyHard && (s.FirstHitHazardId == -1 || s.FirstHitHazardId == -2))
                utility -= 55000f;

            TacticalResult tactical = EvaluateTacticalConstraints(
                state,
                s.Pos,
                false,
                s.CanAirDash,
                state.IsChalice && s.DoubleJumped,
                s.Step0WallDist,
                in ctx,
                false);
            utility += tactical.Utility;
            if (s.AvoidPlaneYTicks > 0)
                utility -= s.AvoidPlaneYTicks * 45f;

            utility += EvaluateCombatPositioningLight(state, s.Pos, in ctx);
            utility += ScoreObjectivesIntermediate(state, in s, in ctx, bestSafePlatX);

            if (!s.CanAirDash) utility -= 150f;
            if (state.IsChalice && s.DoubleJumped) utility -= 25f;

            return new ScoreRank(survival, tactical.ConstraintRank, utility);
        }

        public static ScoreRank ScorePreliminary(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx)
        {
            return ScoreCore(state, rootMan, usedDash, in res, in ctx, bestSafePlatX, lowestPlatY, startPlatIdx, false, out _);
        }

        public static ScoreRank ScorePreliminary(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            out ScoreBreakdown breakdown)
        {
            return ScoreCore(state, rootMan, usedDash, in res, in ctx, bestSafePlatX, lowestPlatY, startPlatIdx, false, out breakdown);
        }

        public static ScoreRank Score(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx)
        {
            return ScoreCore(state, rootMan, usedDash, in res, in ctx, bestSafePlatX, lowestPlatY, startPlatIdx, true, out _);
        }

        public static ScoreRank Score(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            out ScoreBreakdown breakdown)
        {
            return ScoreCore(state, rootMan, usedDash, in res, in ctx, bestSafePlatX, lowestPlatY, startPlatIdx, true, out breakdown);
        }

        private static ScoreRank ScoreCore(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            bool includeTerminal,
            out ScoreBreakdown breakdown)
        {
            bool anyHard = res.AnyHardHit;
            bool anySoft = res.AnySoftHit;
            bool anyHit = res.AnyHit;
            bool terminalChecked = includeTerminal && res.TerminalChecked;
            bool belowAllPlats = state.FloorIsDangerous && _cachedPlatCount > 0 &&
                                 res.EndPos.y < lowestPlatY - 20f;
            bool canRecoverFall = (!belowAllPlats && res.EndCanAirDash) ||
                                  (state.IsChalice && !res.EndDoubleJumped) ||
                                  (terminalChecked && res.EscapeWays > 0);
            bool fatalFall = res.EndFallingOverDanger && !canRecoverFall;

            // Tier 1: survival (lexicographic)
            int survival = ComputeSurvivalRank(anyHard, anySoft, res.SmokeDashedThroughWide, terminalChecked, res.EscapeWays, fatalFall);
            float survivalUtil = ScoreSurvivalUtility(
                anyHard,
                anySoft,
                anyHit ? res.FirstHitTick : 999,
                res.HitCount,
                res.MinHazardDist,
                state.HasSmokeDash,
                res.MinPostDashHazardDist,
                res.FirstRealHitTick,
                res.FirstHitDist);
            if (anyHard && (res.FirstHitHazardId == -1 || res.FirstHitHazardId == -2))
                survivalUtil -= 55000f;

            // Tier 2: hard tactical constraints (lexicographic)
            TacticalResult tactical = EvaluateTacticalConstraints(
                state,
                res.EndPos,
                res.EndFallingOverDanger,
                res.EndCanAirDash,
                state.IsChalice && res.EndDoubleJumped,
                res.Step0WallDist,
                in ctx,
                true);
            float tacticalUtil = tactical.Utility;
            if (res.AvoidPlaneYTicks > 0)
                tacticalUtil -= res.AvoidPlaneYTicks * 55f;

            float terminalUtil = 0f;
            if (terminalChecked && res.EscapeWays > 0)
                terminalUtil = res.BestTerminalScore * 0.25f;

            // Tier 3: combat positioning, objectives & hints
            float combatUtil = EvaluateCombatPositioning(state, res.EndPos, in ctx);
            float objectiveUtil = ScoreObjectivesFinal(
                state,
                rootMan,
                usedDash,
                in res,
                in ctx,
                bestSafePlatX,
                lowestPlatY,
                startPlatIdx);

            // Tier 4: context-aware resource costs
            float resourceCost = 0f;
            if (GroundManeuvers.IsJump(rootMan) &&
                state.JumpState != LevelPlayerMotor.JumpManager.State.Hold &&
                !res.TouchedParrySwitch)
            {
                resourceCost += 55f;
            }

            bool isChaliceDuckDash = state.IsChalice &&
                                     (rootMan == GroundManeuver.DuckDashLeft || rootMan == GroundManeuver.DuckDashRight);
            bool dashCharged = usedDash && !isChaliceDuckDash && !res.TouchedParrySwitch;
            if (dashCharged)
            {
                // A dash that is already recovered by the end of the horizon is cheap;
                // do not stack dash + missing air-dash into one huge penalty.
                resourceCost += res.EndCanAirDash ? 60f : 160f;
            }
            else if (!res.EndCanAirDash)
            {
                resourceCost += 220f;
            }

            if (state.IsChalice && res.EndDoubleJumped)
                resourceCost += 130f;

            float resourceApplied = Mathf.Min(resourceCost, 300f);
            if (state.FloorIsDangerous && !state.Grounded &&
                GroundManeuvers.IsDash(rootMan) && !res.TouchedParrySwitch)
                resourceApplied += 380f;

            if (state.FloorIsDangerous && state.Grounded &&
                GroundManeuvers.IsDash(rootMan) && !res.TouchedParrySwitch &&
                res.EndPlatIdx != startPlatIdx)
            {
                resourceApplied += 240f;
            }

            float standBonus = 0f;
            if (state.Grounded && !state.FloorIsDangerous && res.EndGrounded &&
                (rootMan == GroundManeuver.Stand || rootMan == GroundManeuver.Duck))
            {
                standBonus = 15f;
            }

            float utility = survivalUtil + tacticalUtil + terminalUtil + combatUtil +
                            objectiveUtil + standBonus - resourceApplied;

            breakdown = new ScoreBreakdown
            {
                SurvivalUtil = survivalUtil,
                TacticalUtil = tacticalUtil,
                TerminalUtil = terminalUtil,
                CombatUtil = combatUtil,
                ObjectiveUtil = objectiveUtil + standBonus,
                ResourceCost = resourceApplied,
                WarmStartBonus = 0f
            };

            int finalConstraintRank = anyHard ? 2 : tactical.ConstraintRank;
            return new ScoreRank(survival, finalConstraintRank, utility);
        }

        private static int ComputeSurvivalRank(
            bool anyHard,
            bool anySoft,
            bool smokeDashedThroughWide,
            bool terminalChecked,
            int escapeWays,
            bool fatalFall = false)
        {
            // Higher is better:
            // 5 = clean, at least two escape routes (or terminal not evaluated yet)
            // 4 = clean, exactly one escape route
            // 3 = clean but trapped (0 escape routes) or forced smoke-dash through wide hazard
            // 2 = soft hit
            // 1 = unrecoverable fall over danger at the end of the horizon
            // 0 = hard hit
            // Keeping hard hit strictly below fatal fall ensures a branch that survives
            // cleanly until the horizon is never traded for an earlier guaranteed hit.
            if (anyHard) return 0;
            if (fatalFall) return 1;
            if (anySoft) return 2;
            if (smokeDashedThroughWide) return 3;
            if (terminalChecked)
            {
                if (escapeWays <= 0) return 3;
                if (escapeWays == 1) return 4;
            }
            return 5;
        }

        private static float ScoreSurvivalUtility(
            bool anyHard,
            bool anySoft,
            int firstHitTick,
            int hitCount,
            float minHazardDist,
            bool hasSmokeDash,
            float minPostDashHazardDist,
            int firstRealHitTick,
            float firstHitDist)
        {
            float utility = 0f;

            if (anyHard)
            {
                int effectiveRealTick = (firstRealHitTick >= 999)
                    ? (GroundManeuvers.BeamHorizon + 1)
                    : firstRealHitTick;
                utility += effectiveRealTick * 2000f
                         + firstHitTick * 250f
                         + Mathf.Clamp(firstHitDist, -60f, 40f) * 40f
                         - hitCount * 10f;
            }
            else if (anySoft)
                utility += firstHitTick * 600f;

            if (!anyHard && hasSmokeDash && minPostDashHazardDist < 24f)
            {
                utility -= (24f - minPostDashHazardDist) * 550f;
                if (minPostDashHazardDist < 14f)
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

        private static TacticalResult EvaluateTacticalConstraints(
            WorldState state,
            Vector2 pos,
            bool endFallingOverDanger,
            bool endCanAirDash,
            bool endDoubleJumped,
            float step0WallDist,
            in ScoringContext ctx,
            bool enforceHardBounds)
        {
            int constraintRank = 2;
            bool outOfSafeBounds = BossHints.Current.HasSafeBounds &&
                                   (pos.x < BossHints.Current.SafeLeft || pos.x > BossHints.Current.SafeRight);
            bool inAvoidColumn = BossHints.Current.IsXInAvoidColumn(pos.x);
            if (enforceHardBounds)
            {
                if (outOfSafeBounds) constraintRank--;
                if (inAvoidColumn) constraintRank--;
            }

            float score = 0f;

            if (endFallingOverDanger)
            {
                bool belowAllPlats = state.FloorIsDangerous && _cachedPlatCount > 0 &&
                                     pos.y < ctx.LowestPlatY - 20f;
                bool canRecover = (!belowAllPlats && endCanAirDash) || (state.IsChalice && !endDoubleJumped);
                if (!canRecover && enforceHardBounds)
                    constraintRank = 0;
            }

            float minWallDist = Mathf.Min(pos.x - state.ArenaLeft, state.ArenaRight - pos.x);
            bool climbingPlats = BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0 &&
                                 (state.FloorIsDangerous || pos.y > state.ArenaGround + 95f);
            float baseWallThresh = (BossHints.Current.WallMarginOverride > 0f)
                ? BossHints.Current.WallMarginOverride
                : ((state.FloorIsDangerous && _cachedPlatCount > 0) ? 115f : 240f);
            float wallThresh = (ctx.SeekSwitchOverDanger || climbingPlats) ? 50f : baseWallThresh;
            float wallScale = (BossHints.Current.WallPenaltyScale > 0f) ? BossHints.Current.WallPenaltyScale : 1.0f;

            if (minWallDist < wallThresh)
                score -= (wallThresh - minWallDist) * (12.0f * wallScale);
            if (!ctx.SeekSwitchOverDanger && !climbingPlats &&
                !(state.FloorIsDangerous && _cachedPlatCount > 0) && minWallDist < 150f)
            {
                score -= (150f - minWallDist) * 18.0f;
            }

            if (!ctx.SeekSwitchOverDanger && !climbingPlats && step0WallDist < 120f)
                score -= (120f - step0WallDist) * (6.0f * wallScale);

            if (outOfSafeBounds)
            {
                float pen = enforceHardBounds ? 12000f : 400f;
                if (pos.x < BossHints.Current.SafeLeft)
                    score -= pen + (BossHints.Current.SafeLeft - pos.x) * 20f;
                else
                    score -= pen + (pos.x - BossHints.Current.SafeRight) * 20f;
            }

            if (inAvoidColumn)
                score -= enforceHardBounds ? 3500f : 500f;

            bool inAvoidPlaneY = BossHints.Current.IsYInAvoidPlane(pos.y + 50f);
            if (inAvoidPlaneY)
            {
                if (enforceHardBounds)
                    constraintRank--;
                score -= enforceHardBounds ? 2500f : 600f;
            }

            return new TacticalResult
            {
                ConstraintRank = constraintRank,
                Utility = score
            };
        }

        private static float EvaluateCombatHintScore(WorldState state, Vector2 pos, out bool hasHint)
        {
            hasHint = false;
            float hintScore = 0f;

            if (BossHints.Current.HasPreferredX)
            {
                hasHint = true;
                hintScore -= Mathf.Abs(pos.x - BossHints.Current.PreferredX) * 1.10f;
            }
            if (BossHints.Current.HasJumpTarget)
            {
                hasHint = true;
                float dx = Mathf.Abs(pos.x - BossHints.Current.JumpTargetPos.x);
                float dy = Mathf.Abs(pos.y + 50f - BossHints.Current.JumpTargetPos.y);
                hintScore -= dx * 1.5f + dy * 1.2f;
            }
            if (BossHints.Current.PreferHighPlatforms)
            {
                hasHint = true;
                float height = Mathf.Max(0f, pos.y - state.ArenaGround);
                hintScore += Mathf.Clamp(height * 0.9f, 0f, 360f);
            }
            if (BossHints.Current.PreferLowPlatforms)
            {
                hasHint = true;
                float height = Mathf.Max(0f, pos.y - state.ArenaGround);
                if (height < 25f) hintScore += 220f;
                else hintScore -= height * 0.8f;
            }

            return hintScore;
        }

        private static float EvaluateCombatPositioningLight(WorldState state, Vector2 pos, in ScoringContext ctx)
        {
            float hintScore = EvaluateCombatHintScore(state, pos, out bool hasHint);

            float weaponScore;
            if (!ctx.HasNearestTarget)
            {
                weaponScore = -Mathf.Abs(pos.x - ctx.IdealCenterX) * 0.35f;
            }
            else if (ctx.IsHomingWeapon)
            {
                weaponScore = -Mathf.Abs(pos.x - ctx.IdealCenterX) * 0.70f;
            }
            else
            {
                float dx = ctx.NearestTargetPos.x - pos.x;
                float dy = ctx.NearestTargetPos.y - (pos.y + 55f);
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                weaponScore = ctx.IsSpreadWeapon
                    ? EvaluateRangeScore(distance, 120f, 260f)
                    : EvaluateRangeScore(distance, 260f, 520f);
            }

            return hasHint ? hintScore + weaponScore * 0.35f : weaponScore;
        }

        public static float EvaluateCombatPositioning(WorldState state, Vector2 pos, in ScoringContext ctx)
        {
            Vector2 target = ctx.NearestTargetPos;
            bool hasTarget = ctx.HasNearestTarget;
            Vector2 playerCenter = pos + new Vector2(0f, 55f);
            float distance = hasTarget ? Vector2.Distance(playerCenter, target) : 9999f;

            float hintScore = EvaluateCombatHintScore(state, pos, out bool hasHint);

            float weaponScore;
            if (!hasTarget)
            {
                weaponScore = -Mathf.Abs(pos.x - ctx.IdealCenterX) * 0.35f;
            }
            else if (ctx.IsSpreadWeapon)
            {
                weaponScore = EvaluateRangeScore(distance, 120f, 260f);
            }
            else if (ctx.IsHomingWeapon)
            {
                // Distance is irrelevant for homing weapons; stay centered in the safe area.
                weaponScore = -Mathf.Abs(pos.x - ctx.IdealCenterX) * 0.70f;
            }
            else
            {
                // Peashot / charge / boomerang / bouncer / upshot and defaults
                weaponScore = EvaluateRangeScore(distance, 260f, 520f);
                float dx = Mathf.Abs(target.x - playerCenter.x);
                float dy = Mathf.Abs(target.y - playerCenter.y);
                float angleDeg = Mathf.Atan2(dy, Mathf.Max(1f, dx)) * Mathf.Rad2Deg;
                if (angleDeg <= 25f) weaponScore += 140f;
                else if (angleDeg <= 50f) weaponScore += 60f;
                else if (angleDeg <= 75f) weaponScore += 20f;
                else weaponScore -= 40f;
            }

            return hasHint ? hintScore + weaponScore * 0.35f : weaponScore;
        }

        private static float EvaluateRangeScore(float distance, float minRange, float maxRange)
        {
            float score = 260f;
            if (distance < minRange)
                score -= (minRange - distance) * 1.5f;
            else if (distance > maxRange)
                score -= (distance - maxRange) * 0.9f;
            return Mathf.Clamp(score, -700f, 260f);
        }

        private static float ScoreObjectivesIntermediate(
            WorldState state,
            in SimState s,
            in ScoringContext ctx,
            float bestSafePlatX)
        {
            float score = 0f;
            bool noHit = s.FirstHitTick >= 999;

            if (noHit && s.TouchedParrySwitch)
                score += 12000f;

            float minWallDist = Mathf.Min(s.Pos.x - state.ArenaLeft, state.ArenaRight - s.Pos.x);
            if ((state.IsChessBoss || BossHints.Current.PreferParries) && noHit && s.TouchedParry &&
                minWallDist > BossHints.Current.MinParryWallDist)
            {
                score += state.IsChessBoss ? 1400f : 450f;
            }

            if (BossHints.Current.PreferDuck && s.Grounded && s.WantDuck)
                score += 120f;

            if (ctx.SeekSwitchOverDanger)
            {
                float d = (s.MinParrySwitchDist < 9000f) ? s.MinParrySwitchDist : Mathf.Abs(s.Pos.x - ctx.ParrySwitchPos.x);
                score -= d * 2.2f;
            }
            else if (state.FloorIsDangerous && _cachedPlatCount > 0)
            {
                if (s.Grounded && s.PlatIdx >= 0)
                    score += IsPlatformDyingCached(s.PlatIdx) ? -1400f : 500f;
                score -= Mathf.Abs(s.Pos.x - bestSafePlatX) * 0.8f;
            }
            else if (!BossHints.Current.PreferHighPlatforms && !BossHints.Current.PreferLowPlatforms)
            {
                score -= Mathf.Abs(s.Pos.x - ctx.IdealInterX) * 0.15f;
            }

            return score;
        }

        private static float ScoreObjectivesFinal(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx)
        {
            float score = 0f;

            if (res.TouchedParrySwitch && !res.AnyHit)
                score += 12000f + (GroundManeuvers.BeamHorizon - Mathf.Min(res.FirstParryTick, GroundManeuvers.BeamHorizon)) * 6f;

            float minWallDist = Mathf.Min(res.EndPos.x - state.ArenaLeft, state.ArenaRight - res.EndPos.x);
            if ((state.IsChessBoss || BossHints.Current.PreferParries) && res.TouchedParry && !res.AnyHit &&
                res.MinHazardDist > 12f && minWallDist > BossHints.Current.MinParryWallDist)
            {
                score += state.IsChessBoss ? 1400f : 450f;
            }

            if (BossHints.Current.PreferDuck && !res.AnyHit && rootMan == GroundManeuver.Duck)
                score += 600f;

            if (ctx.SeekSwitchOverDanger)
            {
                float pullWeight = (_cachedPlatCount == 0 || ctx.OnDyingOrLastPlat) ? 4.0f : 1.1f;
                float switchDist = (res.MinParrySwitchDist < 9000f)
                    ? res.MinParrySwitchDist
                    : Mathf.Abs(res.EndPos.x - ctx.ParrySwitchPos.x);
                score -= switchDist * pullWeight;
            }
            else if (state.FloorIsDangerous && _cachedPlatCount > 0)
            {
                if (res.EndOnPlatform)
                {
                    score += 800f;
                    if (BossHints.Current.PreferLowPlatforms)
                        score -= Mathf.Max(0f, res.EndPos.y - lowestPlatY) * 1.4f;
                    if (res.MinPlatEdgeDist < 22f)
                        score -= (22f - res.MinPlatEdgeDist) * 35f;
                    if (IsPlatformDyingCached(res.EndPlatIdx))
                        score -= 2500f;
                    if (_cachedPlatCount > 0 && state.PlayerPos.y < lowestPlatY - 15f)
                        score += 900f;

                    if (res.EndPlatIdx >= 0 && res.EndPlatIdx < SimFrameCache.PlatCount)
                    {
                        int frameTick = Mathf.Clamp(GroundManeuvers.BeamHorizon - 1, 0, GroundManeuvers.TotalHorizon - 1);
                        BakedPlatformFrame plat = SimFrameCache.PlatFrames[frameTick * SimFrameCache.PlatCount + res.EndPlatIdx];
                        if (plat.Active)
                        {
                            float edgeDist = Mathf.Min(res.EndPos.x - plat.MinX, plat.MaxX - res.EndPos.x);
                            if (edgeDist < 36f)
                                score -= (36f - edgeDist) * 18f;
                            if (plat.VelY < -80f)
                                score -= 500f;
                        }
                    }
                }
                else if (!res.TouchedParrySwitch)
                {
                    score -= 1400f;
                }

                float targetPlatX = BossHints.Current.HasPreferredX ? BossHints.Current.PreferredX : bestSafePlatX;
                if (startPlatIdx >= 0 && startPlatIdx < _cachedPlatCount && startPlatIdx < state.Platforms.Count &&
                    GroundManeuvers.IsGround(rootMan))
                {
                    var curPlat = state.Platforms[startPlatIdx];
                    bool curPlatLeavingArena =
                        (curPlat.Velocity.x < -40f && curPlat.Bounds.min.x < state.ArenaLeft + 80f) ||
                        (curPlat.Velocity.x > 40f && curPlat.Bounds.max.x > state.ArenaRight - 80f);
                    if (res.EndPlatIdx == startPlatIdx &&
                        !IsPlatformDyingCached(startPlatIdx) &&
                        !curPlatLeavingArena)
                    {
                        targetPlatX = Mathf.Clamp(targetPlatX, curPlat.Bounds.min.x + 38f, curPlat.Bounds.max.x - 38f);
                    }
                }
                score -= Mathf.Abs(res.EndPos.x - targetPlatX) * 0.80f;

                if (GroundManeuvers.IsDash(rootMan) && !res.EndOnPlatform && !ctx.SeekSwitchOverDanger)
                    score -= 6000f;
            }
            else if (BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0)
            {
                if (res.EndOnPlatform)
                    score += IsPlatformDyingCached(res.EndPlatIdx) ? -2500f : 900f;
                score -= Mathf.Abs(res.EndPos.x - bestSafePlatX) * 0.65f;
            }
            else if (BossHints.Current.PreferLowPlatforms)
            {
                if (res.EndGrounded && !res.EndOnPlatform) score += 500f;
                else if (res.EndOnPlatform) score -= 300f;
            }
            else
            {
                score -= Mathf.Abs(res.EndPos.x - ctx.IdealGroundX) * 0.20f;
            }

            if (!BossHints.Current.PreferHighPlatforms && ctx.HasAerial &&
                res.MaxY > state.ArenaGround + 240f && !res.TouchedParrySwitch &&
                !BossHints.Current.HasJumpTarget)
            {
                score -= (res.MaxY - (state.ArenaGround + 240f)) * 0.4f;
            }

            return score;
        }
    }
}
