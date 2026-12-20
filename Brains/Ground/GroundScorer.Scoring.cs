using UnityEngine;

namespace CupheadBot
{
    internal static partial class GroundScorer
    {
        public static float ScoreIntermediate(
            WorldState state,
            in SimState s,
            in ScoringContext ctx,
            float bestSafePlatX)
        {
            // Tier 1: Survival
            float score = (s.FirstHitTick < 999)
                ? (-100000f + s.FirstHitTick * 1000f - s.HitCount * 150f)
                : 100000f;

            if (s.SmokeDashedThroughWide)
                score -= 90000f;

            if (state.HasSmokeDash && s.MinPostDashHazardDist < 20f)
                score -= (20f - s.MinPostDashHazardDist) * 500f;

            if (state.FloorIsDangerous && _cachedPlatCount > 0 && !ctx.SeekSwitchOverDanger && s.LeftAllPlatformsOverDanger)
                score -= 4500f;

            score += Mathf.Clamp(s.MinHazardDist, 0f, 90f) * 2.5f;
            if (s.FirstHitTick >= 999 && s.MinHazardDist < 24f)
                score -= (24f - s.MinHazardDist) * 25f;

            // Tier 2: Hard tactical constraints & wall avoidance
            float minWallDist = Mathf.Min(s.Pos.x - state.ArenaLeft, state.ArenaRight - s.Pos.x);
            bool climbingPlats = BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0 &&
                                 (state.FloorIsDangerous || s.Pos.y > state.ArenaGround + 95f);
            float baseWallThresh = (BossHints.Current.WallMarginOverride > 0f) ? (BossHints.Current.WallMarginOverride - 10f) : 230f;
            float wallThresh = (ctx.SeekSwitchOverDanger || climbingPlats) ? 50f : baseWallThresh;
            float wallScale = (BossHints.Current.WallPenaltyScale > 0f) ? BossHints.Current.WallPenaltyScale : 1.0f;

            if (minWallDist < wallThresh)
                score -= (wallThresh - minWallDist) * (10.0f * wallScale);
            if (!ctx.SeekSwitchOverDanger && !climbingPlats && minWallDist < 140f)
                score -= (140f - minWallDist) * 24.0f;

            if (BossHints.Current.IsXInAvoidColumn(s.Pos.x))
                score -= 1500f;

            // Tier 3: Objectives & movement goal
            if (s.TouchedParrySwitch && s.FirstHitTick >= 999)
                score += 12000f;

            if ((state.IsChessBoss || BossHints.Current.PreferParries) && s.TouchedParry && s.FirstHitTick >= 999 &&
                minWallDist > BossHints.Current.MinParryWallDist)
            {
                score += state.IsChessBoss ? 2400f : 650f;
            }

            if (BossHints.Current.HasJumpTarget && s.FirstHitTick >= 999)
            {
                float distToTarget = Vector2.Distance(s.Pos + new Vector2(0f, 50f), BossHints.Current.JumpTargetPos);
                score -= distToTarget * 2.0f;
            }

            if (BossHints.Current.PreferDuck && s.Grounded && s.WantDuck)
                score += 400f;

            if (BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0)
            {
                score += (s.Pos.y - state.ArenaGround) * 5.0f;
                if (s.Grounded && s.PlatIdx >= 0)
                {
                    if (IsPlatformDyingCached(s.PlatIdx))
                        score -= 1400f;
                    else
                        score += (s.Pos.y > state.PlayerPos.y + 15f) ? 1200f : 150f;
                }
                score -= Mathf.Abs(s.Pos.x - bestSafePlatX) * 0.8f;
            }
            else if (ctx.SeekSwitchOverDanger)
            {
                float d = (s.MinParrySwitchDist < 9000f) ? s.MinParrySwitchDist : Mathf.Abs(s.Pos.x - ctx.ParrySwitchPos.x);
                score -= d * 2.5f;
            }
            else if (state.FloorIsDangerous && _cachedPlatCount > 0)
            {
                if (s.Grounded && s.PlatIdx >= 0)
                    score += IsPlatformDyingCached(s.PlatIdx) ? -1200f : 500f;
                score -= Mathf.Abs(s.Pos.x - bestSafePlatX) * 0.6f;
            }
            else
            {
                if (BossHints.Current.PreferLowPlatforms)
                {
                    if (s.Grounded && s.PlatIdx < 0) score += 350f;
                    else if (s.Grounded && s.PlatIdx >= 0) score -= 250f;
                }
                score -= Mathf.Abs(s.Pos.x - ctx.IdealInterX) * 0.25f;
            }

            // Tier 4: Resource preservation
            if (s.CanAirDash) score += 120f;
            if (state.IsChalice && !s.DoubleJumped) score += 80f;

            return score;
        }

        public static float Score(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            bool anyGroundSafe,
            float bestGroundMinDist)
        {
            float score = ScoreSurvival(state, in res, in ctx);

            float minWallDist = Mathf.Min(res.EndPos.x - state.ArenaLeft, state.ArenaRight - res.EndPos.x);
            score += ScoreTacticalConstraints(state, usedDash, in res, in ctx, minWallDist);

            bool seekingPreferredX = BossHints.Current.HasPreferredX &&
                                     Mathf.Abs(state.PlayerPos.x - BossHints.Current.PreferredX) > 60f;
            score += ScoreGoalPositioning(state, rootMan, in res, in ctx, bestSafePlatX, lowestPlatY, startPlatIdx, anyGroundSafe, minWallDist, seekingPreferredX);

            score += ScoreActionDiscipline(state, rootMan, usedDash, in res, in ctx, bestSafePlatX, lowestPlatY, anyGroundSafe, bestGroundMinDist, minWallDist, seekingPreferredX);

            return score;
        }

        private static float ScoreSurvival(WorldState state, in SimResult res, in ScoringContext ctx)
        {
            float score = res.AnyHit
                ? (-100000f + res.FirstHitTick * 1000f - res.HitCount * 150f)
                : 100000f;

            if (res.EndFallingOverDanger)
            {
                bool launchingTowardSwitch = ctx.SeekSwitchOverDanger && ctx.OnDyingOrLastPlat && !res.AnyHit &&
                    Mathf.Abs(state.PlayerPos.x - ctx.ParrySwitchPos.x) > 150f &&
                    Mathf.Abs(res.EndPos.x - ctx.ParrySwitchPos.x) + 120f < Mathf.Abs(state.PlayerPos.x - ctx.ParrySwitchPos.x);

                if (res.AnyHit)
                    score -= 6000f;
                else
                    score -= launchingTowardSwitch ? 1500f : 60000f;
            }

            if (state.FloorIsDangerous && _cachedPlatCount > 0 && !ctx.SeekSwitchOverDanger &&
                res.LeftAllPlatformsOverDanger && !res.TouchedParrySwitch)
            {
                score -= 5500f;
            }

            if (res.SmokeDashedThroughWide)
                score -= 55000f;

            if (state.HasSmokeDash && res.MinPostDashHazardDist < 22f)
                score -= (22f - res.MinPostDashHazardDist) * 550f;

            score += Mathf.Clamp(res.MinHazardDist, 0f, 90f) * 3.0f;
            if (!res.AnyHit && res.MinHazardDist < 28f)
                score -= (28f - res.MinHazardDist) * 35f;

            return score;
        }

        private static float ScoreTacticalConstraints(
            WorldState state, bool usedDash, in SimResult res, in ScoringContext ctx, float minWallDist)
        {
            float score = 0f;

            bool climbingPlats = BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0 &&
                                 (state.FloorIsDangerous || res.EndPos.y > state.ArenaGround + 95f);
            float baseWallThresh = (BossHints.Current.WallMarginOverride > 0f) ? BossHints.Current.WallMarginOverride : 240f;
            float wallThresh = (ctx.SeekSwitchOverDanger || climbingPlats) ? 50f : baseWallThresh;
            float wallScale = (BossHints.Current.WallPenaltyScale > 0f) ? BossHints.Current.WallPenaltyScale : 1.0f;

            if (minWallDist < wallThresh)
                score -= (wallThresh - minWallDist) * (12.0f * wallScale);
            if (!ctx.SeekSwitchOverDanger && !climbingPlats && minWallDist < 150f)
                score -= (150f - minWallDist) * 30.0f;

            if (usedDash && !ctx.SeekSwitchOverDanger && !res.TouchedParrySwitch && minWallDist < 90f)
                score -= 1200f;

            if (BossHints.Current.HasSafeBounds &&
                (res.EndPos.x < BossHints.Current.SafeLeft || res.EndPos.x > BossHints.Current.SafeRight))
            {
                score -= 3000f;
            }

            if (BossHints.Current.IsXInAvoidColumn(res.EndPos.x))
                score -= 3500f;

            return score;
        }

        private static float ScoreGoalPositioning(
            WorldState state,
            GroundManeuver rootMan,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            bool anyGroundSafe,
            float minWallDist,
            bool seekingPreferredX)
        {
            float score = 0f;

            if (res.TouchedParrySwitch && !res.AnyHit && (state.FloorIsDangerous || res.MinHazardDist > 35f))
                score += 12000f;

            if ((state.IsChessBoss || BossHints.Current.PreferParries) && res.TouchedParry && !res.AnyHit &&
                res.MinHazardDist > 12f && minWallDist > BossHints.Current.MinParryWallDist)
            {
                score += state.IsChessBoss ? 1400f : 450f;
            }

            if (BossHints.Current.HasJumpTarget && !res.AnyHit && !res.EndFallingOverDanger)
            {
                float dyTarget = Mathf.Abs(res.MaxY + 50f - BossHints.Current.JumpTargetPos.y);
                float dxTarget = Mathf.Abs(res.EndPos.x - BossHints.Current.JumpTargetPos.x);
                score -= dxTarget * 1.5f + dyTarget * 1.2f;
            }

            if (BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0)
            {
                score += (res.MaxY - state.ArenaGround) * 2.5f;
                score += (res.EndPos.y - state.ArenaGround) * 5.0f;
                if (res.EndOnPlatform)
                {
                    if (IsPlatformDyingCached(res.EndPlatIdx))
                        score -= 2500f;
                    else
                        score += (res.EndPos.y > state.PlayerPos.y + 20f) ? 4500f : 2200f;
                }
                if (GroundManeuvers.IsJump(rootMan) && !res.AnyHit && !res.EndFallingOverDanger &&
                    ((res.EndOnPlatform && !IsPlatformDyingCached(res.EndPlatIdx) && res.EndPos.y > state.PlayerPos.y + 20f) ||
                     state.PlayerPos.y < lowestPlatY - 15f))
                {
                    score += 180f;
                }
                score -= Mathf.Abs(res.EndPos.x - bestSafePlatX) * 1.2f;
            }
            else if (state.FloorIsDangerous && (_cachedPlatCount > 0 || ctx.SeekSwitchOverDanger))
            {
                if (res.EndOnPlatform)
                {
                    score += 800f;
                    if (_cachedPlatCount > 0 && state.PlayerPos.y < lowestPlatY - 15f)
                        score += 1400f;

                    if (IsPlatformDyingCached(res.EndPlatIdx))
                        score -= 2500f;

                    if (ctx.HasAerial)
                        score -= (res.EndPos.y - lowestPlatY) * 0.6f;

                    if (res.EndPlatIdx >= 0 && res.EndPlatIdx < _cachedPlatCount)
                    {
                        var plat = state.Platforms[res.EndPlatIdx];
                        if (plat.Velocity.y < -80f)
                            score -= 700f;

                        float minX = plat.Bounds.min.x + plat.Velocity.x * ctx.EndT;
                        float maxX = plat.Bounds.max.x + plat.Velocity.x * ctx.EndT;
                        float edgeDist = Mathf.Min(res.EndPos.x - minX, maxX - res.EndPos.x);
                        if (edgeDist < 36f)
                            score -= (36f - edgeDist) * 26f;
                    }
                }
                else if (_cachedPlatCount > 0 && res.EndPos.y < lowestPlatY - 15f && !res.TouchedParrySwitch && !ctx.SeekSwitchOverDanger)
                {
                    score -= 1800f;
                }

                if (ctx.SeekSwitchOverDanger)
                {
                    float pullWeight = (_cachedPlatCount == 0 || ctx.OnDyingOrLastPlat) ? 4.0f : 1.1f;
                    float switchDist = (res.MinParrySwitchDist < 9000f)
                        ? res.MinParrySwitchDist
                        : Mathf.Abs(res.EndPos.x - ctx.ParrySwitchPos.x);
                    score -= switchDist * pullWeight;
                }
                else
                {
                    float targetPlatX = BossHints.Current.HasPreferredX ? BossHints.Current.PreferredX : bestSafePlatX;
                    if (anyGroundSafe && startPlatIdx >= 0 && startPlatIdx < _cachedPlatCount && GroundManeuvers.IsGround(rootMan))
                    {
                        var curPlat = state.Platforms[startPlatIdx];
                        targetPlatX = Mathf.Clamp(targetPlatX, curPlat.Bounds.min.x + 38f, curPlat.Bounds.max.x - 38f);
                    }
                    score -= Mathf.Abs(res.EndPos.x - targetPlatX) * 1.1f;
                }

                if (GroundManeuvers.IsDash(rootMan) && !res.EndOnPlatform && !ctx.SeekSwitchOverDanger)
                {
                    if (_cachedPlatCount == 1) score -= 45000f;
                    else if (!res.TouchedParrySwitch) score -= 15000f;
                }
            }
            else
            {
                if (BossHints.Current.PreferLowPlatforms)
                {
                    if (res.EndGrounded && !res.EndOnPlatform)
                        score += 700f;
                    else if (res.EndOnPlatform)
                        score -= 450f;
                }
                else if (!seekingPreferredX && _cachedPlatCount >= 2 && res.EndOnPlatform &&
                         res.EndPos.y > state.ArenaGround + 35f)
                {
                    score += 220f;
                    if (IsPlatformDyingCached(res.EndPlatIdx))
                        score -= 2500f;
                }

                float idealWeight = seekingPreferredX ? 0.95f : 0.35f;
                score -= Mathf.Abs(res.EndPos.x - ctx.IdealGroundX) * idealWeight;
            }

            if (BossHints.Current.PreferDuck && !res.AnyHit && rootMan == GroundManeuver.Duck)
                score += 600f;

            if (!BossHints.Current.PreferHighPlatforms && ctx.HasAerial && res.MaxY > state.ArenaGround + 240f &&
                !res.TouchedParrySwitch && !BossHints.Current.HasJumpTarget)
            {
                score -= (res.MaxY - (state.ArenaGround + 240f)) * 0.6f;
            }

            return score;
        }

        private static float ScoreActionDiscipline(
            WorldState state,
            GroundManeuver rootMan,
            bool usedDash,
            in SimResult res,
            in ScoringContext ctx,
            float bestSafePlatX,
            float lowestPlatY,
            bool anyGroundSafe,
            float bestGroundMinDist,
            float minWallDist,
            bool seekingPreferredX)
        {
            float score = 0f;

            if (res.EndCanAirDash) score += 160f;
            if (state.IsChalice && !res.EndDoubleJumped) score += 110f;
            if (res.EndGrounded) score += 90f;

            if (anyGroundSafe)
            {
                bool allowSwitchReach = ctx.SeekSwitchOverDanger && !res.AnyHit && !res.EndFallingOverDanger &&
                    (res.TouchedParrySwitch ||
                     (GroundManeuvers.IsJump(rootMan) &&
                      Mathf.Abs(res.EndPos.x - ctx.ParrySwitchPos.x) + 40f < Mathf.Abs(state.PlayerPos.x - ctx.ParrySwitchPos.x)));

                bool allowLowPlatMove = BossHints.Current.PreferLowPlatforms && !res.AnyHit && !res.EndFallingOverDanger &&
                    res.EndOnPlatform && _cachedPlatCount > 1 && res.EndPos.y < state.PlayerPos.y - 40f;

                bool allowClimbJump = BossHints.Current.PreferHighPlatforms && !res.AnyHit && !res.EndFallingOverDanger &&
                    ((res.EndOnPlatform && !IsPlatformDyingCached(res.EndPlatIdx) && res.EndPos.y > state.PlayerPos.y + 15f) ||
                     (Mathf.Abs(state.PlayerPos.x - bestSafePlatX) < 340f && res.MaxY > state.PlayerPos.y + 55f));

                bool allowChessParry = state.IsChessBoss && res.TouchedParry && !res.AnyHit && !res.EndFallingOverDanger &&
                    (!usedDash || state.IsChalice) && minWallDist > BossHints.Current.MinParryWallDist;

                bool allowTargetJump = BossHints.Current.HasJumpTarget && !res.AnyHit && !res.EndFallingOverDanger &&
                    GroundManeuvers.IsJump(rootMan) &&
                    Mathf.Abs(state.PlayerPos.x - BossHints.Current.JumpTargetPos.x) < 260f &&
                    res.MaxY + 75f >= BossHints.Current.JumpTargetPos.y;

                float preemptThresh = (BossHints.Current.PreemptJumpDist > 0f) ? BossHints.Current.PreemptJumpDist : 52f;
                bool allowPreemptiveJump = GroundManeuvers.IsJump(rootMan) && !res.AnyHit && !res.EndFallingOverDanger &&
                    bestGroundMinDist < preemptThresh && res.MinHazardDist > bestGroundMinDist + 20f;

                if (!allowSwitchReach && !allowLowPlatMove && !allowClimbJump && !allowChessParry && !allowTargetJump && !allowPreemptiveJump)
                {
                    if (GroundManeuvers.IsJump(rootMan)) score -= 2000f;
                    if (GroundManeuvers.IsDash(rootMan)) score -= 2500f;
                }
            }

            if (usedDash && !res.TouchedParrySwitch &&
                !(state.IsChessBoss && state.IsChalice && res.TouchedParry && !res.AnyHit &&
                  minWallDist > BossHints.Current.MinParryWallDist) &&
                !(ctx.SeekSwitchOverDanger && !res.AnyHit && Mathf.Abs(res.EndPos.x - ctx.ParrySwitchPos.x) + 120f < Mathf.Abs(state.PlayerPos.x - ctx.ParrySwitchPos.x)))
            {
                score -= 450f;
            }

            if (BossHints.Current.PreferHighPlatforms && state.JumpState == LevelPlayerMotor.JumpManager.State.Hold &&
                GroundManeuvers.IsDash(rootMan) && (!res.EndOnPlatform || IsPlatformDyingCached(res.EndPlatIdx)))
            {
                score -= 900f;
            }

            if (BossHints.Current.HasJumpTarget && !res.AnyHit && !res.EndFallingOverDanger &&
                GroundManeuvers.IsJump(rootMan) &&
                Mathf.Abs(state.PlayerPos.x - BossHints.Current.JumpTargetPos.x) < 260f &&
                res.MaxY + 75f >= BossHints.Current.JumpTargetPos.y)
            {
                score += 450f;
            }

            bool climbingNow = BossHints.Current.PreferHighPlatforms && _cachedPlatCount > 0 && state.PlayerPos.y < lowestPlatY - 15f;
            if ((!ctx.SeekSwitchOverDanger || Mathf.Abs(state.PlayerPos.x - ctx.ParrySwitchPos.x) <= 40f) &&
                !BossHints.Current.HasJumpTarget && !climbingNow && !seekingPreferredX && !BossHints.Current.PreferDuck)
            {
                if (rootMan == GroundManeuver.Stand) score += 25f;
                else if (rootMan == GroundManeuver.Duck) score += 10f;
            }

            if (!anyGroundSafe && !ctx.SeekSwitchOverDanger && res.TouchedParry && !res.AnyHit &&
                !res.EndFallingOverDanger && res.MinHazardDist > 40f)
            {
                score += 450f;
            }

            return score;
        }
    }
}