using UnityEngine;

namespace CupheadBot
{
    internal static partial class GroundScorer
    {
        private static bool IsOutsideSafeSpan(float x, float projectedX, float safeLeft, float safeRight)
        {
            return x < safeLeft || x > safeRight || projectedX < safeLeft || projectedX > safeRight;
        }

        public static float FindBestPlatformX(WorldState state, float arenaCenterX)
        {
            if (state.Platforms.Count == 0) return arenaCenterX;

            bool hasSafeBounds = BossHints.Current.HasSafeBounds;
            float safeLeft = BossHints.Current.SafeLeft;
            float safeRight = BossHints.Current.SafeRight;

            float clusterCenterX = 0f;
            float lowestPlatY = float.MaxValue;
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var p = state.Platforms[i];
                float px = p.Bounds.center.x + p.Velocity.x * 0.45f;
                clusterCenterX += px;
                if (p.Bounds.max.y < lowestPlatY)
                    lowestPlatY = p.Bounds.max.y;
            }
            clusterCenterX /= state.Platforms.Count;

            if (BossHints.Current.PreferHighPlatforms)
            {
                // Pick the best reachable step-up platform above the player
                float bestClimbScore = float.NegativeInfinity;
                float bestClimbX = clusterCenterX;
                bool foundReachable = false;
                float maxStepDy = state.IsChalice ? 370f : 325f;

                for (int i = 0; i < state.Platforms.Count; i++)
                {
                    if (BossHints.IsPlatformDying(state, i)) continue;
                    var p = state.Platforms[i];
                    float px = p.Bounds.center.x;
                    float pxProj = px + p.Velocity.x * 0.45f;
                    float pxProjEnd = px + p.Velocity.x * 0.75f;
                    if (hasSafeBounds && IsOutsideSafeSpan(px, pxProjEnd, safeLeft, safeRight)) continue;
                    if (pxProjEnd < state.ArenaLeft + 90f || pxProjEnd > state.ArenaRight - 90f) continue;
                    float py = p.Bounds.max.y + Mathf.Clamp(p.Velocity.y * 0.25f, -40f, 40f);
                    float dy = py - state.PlayerPos.y;
                    if (dy < 20f || dy > maxStepDy) continue;

                    foundReachable = true;
                    float s = dy * 2.0f - Mathf.Abs(px - state.PlayerPos.x) * 0.9f;
                    if (BossHints.Current.IsXInAvoidColumn(pxProj, 40f)) s -= 800f;
                    if (s > bestClimbScore)
                    {
                        bestClimbScore = s;
                        bestClimbX = px;
                    }
                }
                if (foundReachable) return bestClimbX;

                // Otherwise pick the lowest reachable non-dying platform above the player so we walk toward it
                bool foundAbove = false;
                float bestAboveScore = float.NegativeInfinity;
                float bestAboveX = clusterCenterX;
                for (int i = 0; i < state.Platforms.Count; i++)
                {
                    if (BossHints.IsPlatformDying(state, i)) continue;
                    var p = state.Platforms[i];
                    float px = p.Bounds.center.x;
                    float pxProj = px + p.Velocity.x * 0.45f;
                    float pxProjEnd = px + p.Velocity.x * 0.75f;
                    if (hasSafeBounds && IsOutsideSafeSpan(px, pxProjEnd, safeLeft, safeRight)) continue;
                    if (pxProjEnd < state.ArenaLeft + 90f || pxProjEnd > state.ArenaRight - 90f) continue;
                    if (p.Bounds.max.y <= state.PlayerPos.y + 20f) continue;

                    float s = -p.Bounds.max.y * 0.01f;
                    if (BossHints.Current.IsXInAvoidColumn(pxProj, 40f)) s -= 800f;
                    if (s > bestAboveScore)
                    {
                        bestAboveScore = s;
                        bestAboveX = px;
                        foundAbove = true;
                    }
                }
                if (foundAbove) return bestAboveX;
            }

            bool hasAerialHazards = BossHints.Current.PreferLowPlatforms ||
                                    (!BossHints.Current.PreferHighPlatforms && !state.FloorIsDangerous &&
                                     HasAerialHazards(state, lowestPlatY));
            float bestScore = float.NegativeInfinity;
            float bestX = clusterCenterX;

            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var p = state.Platforms[i];
                float px = p.Bounds.center.x;
                float pxProj = px + p.Velocity.x * 0.45f;
                float py = p.Bounds.max.y;

                float s = -Mathf.Abs(px - clusterCenterX) * 0.65f - Mathf.Abs(px - state.PlayerPos.x) * 0.25f;

                if (BossHints.IsPlatformDying(state, i)) s -= 4000f;
                if (p.Velocity.y < -40f) s -= 900f;
                if (hasSafeBounds && IsOutsideSafeSpan(px, px + p.Velocity.x * 0.75f, safeLeft, safeRight)) s -= 5000f;

                float wallDist = Mathf.Min(pxProj - state.ArenaLeft, state.ArenaRight - pxProj);
                if (wallDist < 260f) s -= (260f - wallDist) * 6.0f;

                float pxAfter06 = px + p.Velocity.x * 0.6f;
                if (pxAfter06 < state.ArenaLeft + 90f || pxAfter06 > state.ArenaRight - 90f)
                    s -= 3000f;

                if (hasAerialHazards)
                    s -= (py - lowestPlatY) * 1.1f;

                if (BossHints.Current.HasPreferredX)
                    s -= Mathf.Abs(pxProj - BossHints.Current.PreferredX) * 0.85f;

                if (BossHints.Current.IsXInAvoidColumn(pxProj, 40f))
                    s -= 800f;

                if (BossHints.Current.IsYInAvoidPlane(py + 50f))
                    s -= 2500f;

                for (int h = 0; h < state.Hazards.Count; h++)
                {
                    var haz = state.Hazards[h];
                    Vector2 hc = (Vector2)haz.Bounds.center + haz.Velocity * 0.2f;
                    if (Mathf.Abs(hc.x - pxProj) < p.Bounds.extents.x + haz.Bounds.extents.x + 20f &&
                        Mathf.Abs(hc.y - (py + 40f)) < haz.Bounds.extents.y + 60f)
                    {
                        s -= 300f;
                    }
                }

                if (s > bestScore)
                {
                    bestScore = s;
                    bestX = px;
                }
            }
            return bestX;
        }
    }
}
