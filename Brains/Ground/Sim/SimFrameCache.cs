using System;
using UnityEngine;

namespace CupheadBot
{
    internal struct BakedHazard
    {
        public string Name;
        public int RootInstanceId;
        public float CenterX;
        public float CenterY;
        public float HalfX;
        public float HalfY;
        public float BoundHalfX;
        public float BoundHalfY;
        public float Cos;
        public float Sin;
        public float Uncertainty;
        public byte Shape; // 0 = Box, 1 = Circle, 2 = OBB
        public bool SmokeWide;
        public bool IsPredictable;
        public bool IsHardHazard;
        public short ActiveFromTick;
        public short ActiveUntilTick;
    }

    internal struct BakedPlatformFrame
    {
        public float MinX;
        public float MaxX;
        public float TopY;
        public float VelX;
        public float VelY;
        public bool Active;
    }

    internal struct BakedGround
    {
        public float MinX;
        public float MaxX;
        public float TopY;
    }

    internal struct BakedParry
    {
        public int RootInstanceId;
        public float CenterX;
        public float CenterY;
        public float ExtX;
        public float ExtY;
        public float VelX;
        public float VelY;
        public bool IsSwitch;
        public bool IsCircle;
    }

    internal static class SimFrameCache
    {
        public static BakedHazard[] Hazards = new BakedHazard[GroundManeuvers.TotalHorizon * 64];
        public static int HazardCount = 0;
        public static int[] HazardSourceIndices = new int[64];

        private static bool[] _keepHazard = new bool[256];

        public static BakedPlatformFrame[] PlatFrames = new BakedPlatformFrame[GroundManeuvers.TotalHorizon * 16];
        public static int PlatCount = 0;

        public static BakedGround[] Grounds = new BakedGround[16];
        public static int GroundCount = 0;

        public static BakedParry[] Parries = new BakedParry[16];
        public static int ParryCount = 0;
        public static bool HasActiveSwitch = false;

        public static void PrepareFrame(WorldState state, float dt)
        {
            BakePlatforms(state, dt);
            BakeGrounds(state);
            BakeParries(state);
            BakeHazards(state, dt);
        }

        private static void BakePlatforms(WorldState state, float dt)
        {
            PlatCount = state.Platforms.Count;
            int totalTicks = GroundManeuvers.TotalHorizon;
            int needed = totalTicks * PlatCount;
            if (needed > PlatFrames.Length)
                Array.Resize(ref PlatFrames, needed);

            for (int p = 0; p < PlatCount; p++)
            {
                var plat = state.Platforms[p];
                Bounds b = plat.Bounds;
                float minX = b.min.x;
                float maxX = b.max.x;
                float topY = b.max.y;
                float vx = plat.Velocity.x;
                float vy = plat.Velocity.y;
                bool dyingNow = BossHints.IsPlatformDying(state, p);

                for (int t = 0; t < totalTicks; t++)
                {
                    float T = (t + 1) * dt;
                    bool active = !dyingNow;
                    if (plat.PlatformDyingAtTime > 0f && T >= plat.PlatformDyingAtTime)
                        active = false;
                    if (plat.PlatformMaxTime > 0f && T >= plat.PlatformMaxTime)
                        active = false;

                    PlatFrames[t * PlatCount + p] = new BakedPlatformFrame
                    {
                        MinX = minX + vx * T,
                        MaxX = maxX + vx * T,
                        TopY = topY + vy * T,
                        VelX = vx,
                        VelY = vy,
                        Active = active
                    };
                }
            }
        }

        private static void BakeGrounds(WorldState state)
        {
            GroundCount = state.Grounds.Count;
            if (GroundCount > Grounds.Length)
                Array.Resize(ref Grounds, GroundCount);

            for (int g = 0; g < GroundCount; g++)
            {
                Bounds gb = state.Grounds[g];
                Grounds[g] = new BakedGround
                {
                    MinX = gb.min.x,
                    MaxX = gb.max.x,
                    TopY = gb.max.y
                };
            }
        }

        private static void BakeParries(WorldState state)
        {
            ParryCount = state.Parryables.Count;
            if (ParryCount > Parries.Length)
                Array.Resize(ref Parries, ParryCount);

            HasActiveSwitch = false;
            for (int k = 0; k < ParryCount; k++)
            {
                var parry = state.Parryables[k];
                Bounds b = parry.Bounds;
                if (parry.IsParrySwitch) HasActiveSwitch = true;

                Parries[k] = new BakedParry
                {
                    RootInstanceId = parry.RootInstanceId,
                    CenterX = b.center.x,
                    CenterY = b.center.y,
                    ExtX = b.extents.x,
                    ExtY = b.extents.y,
                    VelX = parry.Velocity.x,
                    VelY = parry.Velocity.y,
                    IsSwitch = parry.IsParrySwitch,
                    IsCircle = parry.IsCircle
                };
            }
        }

        private static void BakeHazards(WorldState state, float dt)
        {
            int srcCount = state.Hazards.Count;
            if (srcCount > _keepHazard.Length)
                Array.Resize(ref _keepHazard, srcCount);
            if (srcCount > HazardSourceIndices.Length)
                Array.Resize(ref HazardSourceIndices, srcCount);

            int keptCount = 0;
            for (int h = 0; h < srcCount; h++)
            {
                bool keep = IsHazardRelevant(state, state.Hazards[h], dt, false);
                _keepHazard[h] = keep;
                if (keep) keptCount++;
            }

            HazardCount = keptCount;
            int totalTicks = GroundManeuvers.TotalHorizon;
            int needed = totalTicks * HazardCount;
            if (needed > Hazards.Length)
                Array.Resize(ref Hazards, needed);

            int outH = 0;
            for (int h = 0; h < srcCount; h++)
            {
                if (!_keepHazard[h]) continue;
                int col = outH++;
                HazardSourceIndices[col] = h;
                var haz = state.Hazards[h];
                Bounds hb = haz.Bounds;
                Vector3 hSize = hb.size;
                Vector3 hExt = hb.extents;
                Vector3 hMin = hb.min;
                Vector2 baseCenter = haz.HasSmoothRoot
                    ? haz.RootSmoothPos + haz.RootLocalOffset
                    : (haz.IsObb ? haz.ObbCenter : (Vector2)hb.center);

                float vx = haz.Velocity.x;
                float vy = haz.Velocity.y;
                float ax = haz.Acceleration.x;
                float ay = haz.Acceleration.y;

                bool isLargeBoss = !haz.IsExactProjectile && (hSize.x >= 140f || hSize.y >= 180f);
                bool isFastBossMove = isLargeBoss && (Mathf.Abs(vx) >= 200f || Mathf.Abs(vy) >= 200f);
                bool isChargingOrFast = Mathf.Abs(vx) > 150f || (!isLargeBoss && Mathf.Abs(ax) > 250f);
                bool smokeWide = hSize.x >= 255f ||
                                 (state.FloorIsDangerous && hMin.y <= state.ArenaGround + 90f && hSize.y >= 80f);
                bool isPredictable = haz.IsExactProjectile || haz.IsSynthetic || haz.IsOrbiting ||
                                     haz.BounceInArena || haz.IsSineProjectile;

                bool clampGround = haz.StopAtGroundY ||
                                   (!haz.IsOrbiting && !haz.BounceInArena && state.HasSolidFloor && !state.FloorIsDangerous &&
                                    (ay < -200f || (!haz.IsExactProjectile && vy < -250f)) &&
                                    baseCenter.y >= state.ArenaGround);
                bool freezeXOnGround = haz.StopAtGroundY || (!haz.IsExactProjectile && clampGround && Mathf.Abs(vx) < 120f);

                short activeFromTick = (short)Mathf.Clamp(Mathf.FloorToInt(haz.ActiveFromDelay / dt), 0, totalTicks);
                short activeUntilTick = haz.ActiveUntilTime > 0f
                    ? (short)Mathf.Clamp(Mathf.CeilToInt(haz.ActiveUntilTime / dt), 0, totalTicks)
                    : (short)totalTicks;

                byte shape = haz.IsCircle ? (byte)1 : (haz.IsObb ? (byte)2 : (byte)0);
                float halfX = (shape == 2) ? haz.ObbHalfSize.x : (shape == 1 ? haz.CircleRadius : hExt.x);
                float halfY = (shape == 2) ? haz.ObbHalfSize.y : (shape == 1 ? haz.CircleRadius : hExt.y);
                float cos = 1f, sin = 0f, boundX = halfX, boundY = halfY;
                if (shape == 2)
                {
                    cos = Mathf.Cos(haz.ObbAngleRad);
                    sin = Mathf.Sin(haz.ObbAngleRad);
                    boundX = Mathf.Abs(cos) * halfX + Mathf.Abs(sin) * halfY;
                    boundY = Mathf.Abs(sin) * halfX + Mathf.Abs(cos) * halfY;
                }

                float minGroundY = (haz.GroundStopCenterY != 0f) ? haz.GroundStopCenterY : (state.ArenaGround + hExt.y);
                float landedHalfY = (haz.GroundLandedHalfY > 0f) ? haz.GroundLandedHalfY : halfY;
                bool overrideLandedShape = haz.GroundLandedHalfY > 0f;
                bool hasLanded = false;
                float landedX = baseCenter.x;
                float landedTime = 0f;

                bool hintClampArena = BossHints.Current.ClampHazardsToArena && !haz.IsExactProjectile && isChargingOrFast && haz.MaxVelPredictT >= 0f;
                bool useClampX = haz.ClampToArenaX || hintClampArena;

                // Iterative state for sine, bouncing, and homing projectiles
                float stepX = baseCenter.x;
                float stepY = baseCenter.y;
                float stepVx = vx;
                float stepVy = vy;
                float stepSineAng = haz.SineAngle;
                Vector2 stepHomingDir = haz.HomingDir;

                for (int t = 0; t < totalTicks; t++)
                {
                    float nextT = (t + 1) * dt;
                    float cx, cy;
                    float curHalfY = halfY;
                    float curBoundX = boundX;
                    float curBoundY = boundY;
                    float curCos = cos;
                    float curSin = sin;
                    byte curShape = shape;

                    if (haz.IsOrbiting)
                    {
                        float dAngle = haz.OrbitOmegaRad * nextT;
                        float orbitAng = haz.OrbitAngleRad + dAngle;
                        cx = haz.OrbitRootPos.x + haz.OrbitRootVel.x * nextT + Mathf.Cos(orbitAng) * haz.OrbitRadius;
                        cy = haz.OrbitRootPos.y + haz.OrbitRootVel.y * nextT + Mathf.Sin(orbitAng) * haz.OrbitRadius;
                        if (shape == 2)
                        {
                            float curAngle = haz.ObbAngleRad + dAngle;
                            curCos = Mathf.Cos(curAngle);
                            curSin = Mathf.Sin(curAngle);
                            curBoundX = Mathf.Abs(curCos) * halfX + Mathf.Abs(curSin) * halfY;
                            curBoundY = Mathf.Abs(curSin) * halfX + Mathf.Abs(curCos) * halfY;
                        }
                    }
                    else if (haz.IsSineProjectile)
                    {
                        stepSineAng += haz.SineOmega * dt;
                        stepX += stepVx * dt + haz.SineNormal.x * Mathf.Sin(stepSineAng) * haz.SineSize;
                        stepY += stepVy * dt + haz.SineNormal.y * Mathf.Sin(stepSineAng) * haz.SineSize;
                        cx = stepX;
                        cy = stepY;
                    }
                    else if (haz.BounceInArena)
                    {
                        stepX += stepVx * dt;
                        stepY += stepVy * dt;

                        if (stepVx < 0f && stepX - boundX <= state.ArenaLeft)
                        {
                            stepX = state.ArenaLeft + boundX;
                            stepVx = -stepVx;
                        }
                        else if (stepVx > 0f && stepX + boundX >= state.ArenaRight)
                        {
                            stepX = state.ArenaRight - boundX;
                            stepVx = -stepVx;
                        }

                        if (state.HasSolidFloor && stepVy < 0f && stepY - boundY <= state.ArenaGround)
                        {
                            stepY = state.ArenaGround + boundY;
                            stepVy = -stepVy;
                        }
                        else if (stepVy > 0f && stepY + boundY >= state.ArenaCeiling)
                        {
                            stepY = state.ArenaCeiling - boundY;
                            stepVy = -stepVy;
                        }

                        cx = stepX;
                        cy = stepY;
                    }
                    else if (haz.IsHoming)
                    {
                        float toX = haz.HomingTarget.x - stepX;
                        float toY = haz.HomingTarget.y - stepY;
                        if (toX * toX + toY * toY > 1f)
                        {
                            float curAngDeg = Mathf.Atan2(stepHomingDir.y, stepHomingDir.x) * Mathf.Rad2Deg;
                            float tgtAngDeg = Mathf.Atan2(toY, toX) * Mathf.Rad2Deg;
                            float alpha = Mathf.Min(1f, dt * haz.HomingRotSpeed);
                            float newAngRad = (curAngDeg + Mathf.DeltaAngle(curAngDeg, tgtAngDeg) * alpha) * Mathf.Deg2Rad;
                            stepHomingDir = new Vector2(Mathf.Cos(newAngRad), Mathf.Sin(newAngRad));
                        }

                        float spd = (haz.HomingSpeed > 1f)
                            ? haz.HomingSpeed
                            : Mathf.Sqrt(stepVx * stepVx + stepVy * stepVy);
                        float targetVx = stepHomingDir.x * spd;
                        float targetVy = stepHomingDir.y * spd;
                        float velBlend = (t < 12) ? Mathf.Min(1f, dt * 10f) : 1f;
                        stepVx += (targetVx - stepVx) * velBlend;
                        stepVy += (targetVy - stepVy) * velBlend;
                        stepX += stepVx * dt;
                        stepY += stepVy * dt;
                        cx = stepX;
                        cy = stepY;
                    }
                    else if (hasLanded)
                    {
                        float sinceLand = Mathf.Max(0f, nextT - landedTime - haz.PostLandDelay);
                        cx = landedX + haz.PostLandVelX * sinceLand;
                        cy = minGroundY;
                        curHalfY = landedHalfY;
                        curBoundY = overrideLandedShape ? landedHalfY : boundY;
                        if (overrideLandedShape) curShape = 0;
                    }
                    else
                    {
                        float velT;
                        if (haz.MaxVelPredictT < 0f)
                        {
                            velT = nextT;
                        }
                        else if (haz.MaxVelPredictT > 0f)
                        {
                            velT = Mathf.Min(nextT, haz.MaxVelPredictT);
                        }
                        else if (isPredictable)
                        {
                            velT = nextT;
                        }
                        else
                        {
                            float tau = isLargeBoss ? 0.28f : 0.45f;
                            velT = tau * (1f - Mathf.Exp(-nextT / tau));
                        }

                        float accT = (haz.MaxAccPredictT < 0f)
                            ? nextT
                            : (haz.MaxAccPredictT > 0f
                                ? Mathf.Min(nextT, haz.MaxAccPredictT)
                                : (haz.IsExactProjectile
                                    ? nextT
                                    : (isLargeBoss ? 0f : (isChargingOrFast ? Mathf.Min(nextT, 0.35f) : Mathf.Min(nextT, 0.20f)))));
                        float accHalfT2 = 0.5f * accT * accT;

                        cx = baseCenter.x + vx * velT + ax * accHalfT2;
                        cy = baseCenter.y + vy * velT + ay * accHalfT2;

                        if (useClampX)
                        {
                            if (haz.ClampToArenaX && !haz.ClampPadFromExtents)
                            {
                                cx = Mathf.Clamp(cx, state.ArenaLeft - haz.ClampPadX, state.ArenaRight + haz.ClampPadX);
                            }
                            else
                            {
                                float pad = Mathf.Max(0f, hExt.x - 20f);
                                float minX = state.ArenaLeft + pad;
                                float maxX = state.ArenaRight - pad;
                                if (minX <= maxX)
                                    cx = Mathf.Clamp(cx, minX, maxX);
                            }
                        }

                        if (clampGround && cy < minGroundY)
                        {
                            cy = minGroundY;
                            if (freezeXOnGround)
                            {
                                hasLanded = true;
                                landedX = cx;
                                landedTime = nextT;
                                curHalfY = landedHalfY;
                                curBoundY = overrideLandedShape ? landedHalfY : boundY;
                                if (overrideLandedShape) curShape = 0;
                            }
                        }
                    }

                    // Cap uncertainty so long lookahead horizons don't inflate boxes into solid walls
                    float uncertainty;
                    if (haz.IsUnknownSpawnProj)
                        uncertainty = Mathf.Min(28f + 160f * nextT, 65f);
                    else if (haz.IsHoming)
                        uncertainty = Mathf.Min(18f * nextT, 20f);
                    else if (haz.IsExactProjectile || haz.IsSynthetic)
                        uncertainty = 0f;
                    else
                        uncertainty = Mathf.Min(16f * nextT, 12f);

                    float extraX = (haz.ExpandXMax > 0f)
                        ? Mathf.Min(haz.ExpandXMax, haz.ExpandXSpeed * Mathf.Max(0f, nextT - haz.ExpandXDelay))
                        : 0f;

                    Hazards[t * HazardCount + col] = new BakedHazard
                    {
                        Name = haz.Name,
                        RootInstanceId = haz.RootInstanceId,
                        CenterX = cx + extraX * 0.5f,
                        CenterY = cy,
                        HalfX = halfX + extraX * 0.5f,
                        HalfY = curHalfY,
                        BoundHalfX = curBoundX + uncertainty + extraX * 0.5f,
                        BoundHalfY = curBoundY + uncertainty,
                        Cos = curCos,
                        Sin = curSin,
                        Uncertainty = uncertainty,
                        Shape = curShape,
                        SmokeWide = smokeWide,
                        IsPredictable = isPredictable,
                        IsHardHazard = haz.IsExactProjectile || haz.IsSynthetic,
                        ActiveFromTick = activeFromTick,
                        ActiveUntilTick = activeUntilTick
                    };
                }
            }
        }

        private static bool IsHazardRelevant(WorldState state, TrackedEntity haz, float dt, bool isPlane)
        {
            Bounds hb = haz.Bounds;
            Vector3 hSize = hb.size;
            bool isLargeBoss = !haz.IsExactProjectile && (hSize.x >= 140f || hSize.y >= 180f);
            bool isChargingOrFast = Mathf.Abs(haz.Velocity.x) > 150f ||
                                    (!isLargeBoss && Mathf.Abs(haz.Acceleration.x) > 250f);
            bool hintClampArena = BossHints.Current.ClampHazardsToArena && !haz.IsExactProjectile &&
                                  isChargingOrFast && haz.MaxVelPredictT >= 0f;
            bool clampGround = haz.StopAtGroundY ||
                               (!haz.IsOrbiting && !haz.BounceInArena && state.HasSolidFloor && !state.FloorIsDangerous &&
                                (haz.Acceleration.y < -200f || (!haz.IsExactProjectile && haz.Velocity.y < -250f)) &&
                                hb.center.y >= state.ArenaGround);

            if (haz.IsOrbiting || haz.IsSineProjectile || haz.BounceInArena || haz.IsHoming ||
                haz.IsSynthetic || haz.ClampToArenaX || hintClampArena ||
                haz.ExpandXMax > 0f || clampGround)
            {
                return true;
            }

            Vector2 baseCenter = haz.HasSmoothRoot
                ? haz.RootSmoothPos + haz.RootLocalOffset
                : (haz.IsObb ? haz.ObbCenter : (Vector2)hb.center);
            float halfX = haz.IsObb ? haz.ObbHalfSize.x : (haz.IsCircle ? haz.CircleRadius : hb.extents.x);
            float halfY = haz.IsObb ? haz.ObbHalfSize.y : (haz.IsCircle ? haz.CircleRadius : hb.extents.y);
            float boundX = halfX;
            float boundY = halfY;
            if (haz.IsObb)
            {
                float cos = Mathf.Abs(Mathf.Cos(haz.ObbAngleRad));
                float sin = Mathf.Abs(Mathf.Sin(haz.ObbAngleRad));
                boundX = cos * halfX + sin * halfY;
                boundY = sin * halfX + cos * halfY;
            }

            float marginX = boundX + 24f;
            float marginY = boundY + 24f;
            float horizonT = (isPlane ? PlaneManeuvers.TotalHorizon : GroundManeuvers.TotalHorizon) * dt;
            float minX = baseCenter.x, maxX = baseCenter.x;
            float minY = baseCenter.y, maxY = baseCenter.y;
            ExpandQuadraticRange(baseCenter.x, haz.Velocity.x, 0.5f * haz.Acceleration.x, horizonT, ref minX, ref maxX);
            ExpandQuadraticRange(baseCenter.y, haz.Velocity.y, 0.5f * haz.Acceleration.y, horizonT, ref minY, ref maxY);
            minX -= marginX;
            maxX += marginX;
            minY -= marginY;
            maxY += marginY;

            float regionMinY;
            float regionMaxY;
            if (isPlane)
            {
                regionMinY = state.ArenaGround;
                regionMaxY = state.ArenaCeiling;
            }
            else
            {
                regionMinY = state.PlayerPos.y - 650f;
                regionMaxY = state.PlayerPos.y + 650f;
            }

            const float FarMargin = 950f;
            if (maxX < state.ArenaLeft - FarMargin || minX > state.ArenaRight + FarMargin ||
                maxY < regionMinY - FarMargin || minY > regionMaxY + FarMargin)
            {
                return false;
            }
            return true;
        }

        private static void ExpandQuadraticRange(float p0, float v, float halfA, float T, ref float min, ref float max)
        {
            float end = p0 + v * T + halfA * T * T;
            if (end < min) min = end;
            if (end > max) max = end;
            if (Mathf.Abs(halfA) > 0.0001f)
            {
                float tv = -v / (2f * halfA);
                if (tv > 0f && tv < T)
                {
                    float mid = p0 + v * tv + halfA * tv * tv;
                    if (mid < min) min = mid;
                    if (mid > max) max = mid;
                }
            }
        }
    }
}