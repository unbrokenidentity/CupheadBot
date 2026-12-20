using UnityEngine;

namespace CupheadBot
{
    internal static partial class GroundScorer
    {
        public static float FindBestPlatformX(WorldState state, float arenaCenterX)
        {
            if (state.Platforms.Count == 0) return arenaCenterX;

            float clusterCenterX = 0f;
            float lowestPlatY = float.MaxValue;
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                clusterCenterX += state.Platforms[i].Bounds.center.x;
                if (state.Platforms[i].Bounds.max.y < lowestPlatY)
                    lowestPlatY = state.Platforms[i].Bounds.max.y;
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
                    var p = state.Platforms[i];
                    float px = p.Bounds.center.x;
                    float py = p.Bounds.max.y + Mathf.Clamp(p.Velocity.y * 0.25f, -40f, 40f);
                    float dy = py - state.PlayerPos.y;
                    if (dy < 20f || dy > maxStepDy) continue;

                    foundReachable = true;
                    float s = dy * 2.0f - Mathf.Abs(px - state.PlayerPos.x) * 0.9f;
                    if (BossHints.IsPlatformDying(state, i)) s -= 1500f;
                    if (s > bestClimbScore)
                    {
                        bestClimbScore = s;
                        bestClimbX = px;
                    }
                }
                if (foundReachable) return bestClimbX;

                // Otherwise pick the lowest platform above the player so we walk toward it
                float lowestAboveY = float.MaxValue;
                float lowestAboveX = clusterCenterX;
                for (int i = 0; i < state.Platforms.Count; i++)
                {
                    var p = state.Platforms[i];
                    if (p.Bounds.max.y > state.PlayerPos.y + 20f && p.Bounds.max.y < lowestAboveY)
                    {
                        lowestAboveY = p.Bounds.max.y;
                        lowestAboveX = p.Bounds.center.x;
                    }
                }
                if (lowestAboveY < float.MaxValue) return lowestAboveX;
            }

            bool hasAerialHazards = BossHints.Current.PreferLowPlatforms || HasAerialHazards(state, lowestPlatY);
            float bestScore = float.NegativeInfinity;
            float bestX = clusterCenterX;

            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var p = state.Platforms[i];
                float px = p.Bounds.center.x;
                float py = p.Bounds.max.y;

                float s = -Mathf.Abs(px - clusterCenterX) * 0.65f - Mathf.Abs(px - state.PlayerPos.x) * 0.25f;

                if (BossHints.IsPlatformDying(state, i)) s -= 1500f;
                if (p.Velocity.y < -40f) s -= 900f;

                float wallDist = Mathf.Min(px - state.ArenaLeft, state.ArenaRight - px);
                if (wallDist < 260f) s -= (260f - wallDist) * 6.0f;

                if (hasAerialHazards)
                    s -= (py - lowestPlatY) * 1.1f;

                if (BossHints.Current.HasPreferredX)
                    s -= Mathf.Abs(px - BossHints.Current.PreferredX) * 0.85f;

                if (BossHints.Current.IsXInAvoidColumn(px, 40f))
                    s -= 800f;

                for (int h = 0; h < state.Hazards.Count; h++)
                {
                    var haz = state.Hazards[h];
                    Vector2 hc = (Vector2)haz.Bounds.center + haz.Velocity * 0.2f;
                    if (Mathf.Abs(hc.x - px) < p.Bounds.extents.x + haz.Bounds.extents.x + 20f &&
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