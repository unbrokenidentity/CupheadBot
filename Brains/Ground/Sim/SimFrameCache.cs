using System;
using UnityEngine;

namespace CupheadBot
{
    internal struct BakedHazard
    {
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
    }

    internal struct BakedPlatform
    {
        public float MinX;
        public float MaxX;
        public float TopY;
        public float VelX;
        public float VelY;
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
    }

    internal static class SimFrameCache
    {
        public static BakedHazard[] Hazards = new BakedHazard[GroundManeuvers.Horizon * 64];
        public static int HazardCount = 0;

        public static BakedPlatform[] Plats = new BakedPlatform[16];
        public static int PlatCount = 0;

        public static BakedGround[] Grounds = new BakedGround[16];
        public static int GroundCount = 0;

        public static BakedParry[] Parries = new BakedParry[16];
        public static int ParryCount = 0;
        public static bool HasActiveSwitch = false;

        public static void PrepareFrame(WorldState state, float dt)
        {
            BakePlatforms(state);
            BakeGrounds(state);
            BakeParries(state);
            BakeHazards(state, dt);
        }

        private static void BakePlatforms(WorldState state)
        {
            PlatCount = state.Platforms.Count;
            if (PlatCount > Plats.Length)
                Array.Resize(ref Plats, PlatCount);

            for (int p = 0; p < PlatCount; p++)
            {
                var plat = state.Platforms[p];
                Bounds b = plat.Bounds;
                Plats[p] = new BakedPlatform
                {
                    MinX = b.min.x,
                    MaxX = b.max.x,
                    TopY = b.max.y,
                    VelX = plat.Velocity.x,
                    VelY = plat.Velocity.y
                };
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
                    IsSwitch = parry.IsParrySwitch
                };
            }
        }

        private static void BakeHazards(WorldState state, float dt)
        {
            HazardCount = state.Hazards.Count;
            int needed = GroundManeuvers.Horizon * HazardCount;
            if (needed > Hazards.Length)
                Array.Resize(ref Hazards, needed);

            for (int h = 0; h < HazardCount; h++)
            {
                var haz = state.Hazards[h];
                Bounds hb = haz.Bounds;
                Vector3 hSize = hb.size;
                Vector3 hExt = hb.extents;
                Vector3 hMin = hb.min;
                Vector2 baseCenter = haz.IsObb ? haz.ObbCenter : (Vector2)hb.center;

                float vx = haz.Velocity.x;
                float vy = haz.Velocity.y;
                float ax = haz.Acceleration.x;
                float ay = haz.Acceleration.y;

                bool isLargeBoss = !haz.IsExactProjectile && (hSize.x >= 140f || hSize.y >= 180f);
                bool isFastBossMove = isLargeBoss && (Mathf.Abs(vx) >= 200f || Mathf.Abs(vy) >= 200f);
                bool isChargingOrFast = Mathf.Abs(vx) > 150f || (!isLargeBoss && Mathf.Abs(ax) > 250f);
                bool smokeWide = hSize.x >= 255f ||
                                 (state.FloorIsDangerous && hMin.y <= state.ArenaGround + 90f && hSize.y >= 80f);

                bool clampGround = haz.StopAtGroundY ||
                                   (!haz.IsOrbiting && state.HasSolidFloor && !state.FloorIsDangerous &&
                                    (ay < -200f || (!haz.IsExactProjectile && vy < -250f)) &&
                                    baseCenter.y >= state.ArenaGround);
                bool freezeXOnGround = haz.StopAtGroundY || (!haz.IsExactProjectile && clampGround && Mathf.Abs(vx) < 120f);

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

                for (int t = 0; t < GroundManeuvers.Horizon; t++)
                {
                    float nextT = (t + 1) * dt;
                    float velT = (haz.MaxVelPredictT < 0f)
                        ? nextT
                        : (haz.MaxVelPredictT > 0f
                            ? Mathf.Min(nextT, haz.MaxVelPredictT)
                            : (isFastBossMove ? Mathf.Min(nextT, 0.42f) : (isLargeBoss ? Mathf.Min(nextT, 0.18f) : nextT)));

                    float accT = (haz.MaxAccPredictT < 0f)
                        ? nextT
                        : (haz.MaxAccPredictT > 0f
                            ? Mathf.Min(nextT, haz.MaxAccPredictT)
                            : (haz.IsExactProjectile
                                ? nextT
                                : (isLargeBoss ? Mathf.Min(nextT, 0.12f) : (isChargingOrFast ? Mathf.Min(nextT, 0.35f) : Mathf.Min(nextT, 0.20f)))));
                    float accHalfT2 = 0.5f * accT * accT;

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

                    float uncertainty = (haz.IsExactProjectile || haz.IsSynthetic) ? 0f : (16f * nextT);
                    float extraX = (haz.ExpandXMax > 0f)
                        ? Mathf.Min(haz.ExpandXMax, haz.ExpandXSpeed * Mathf.Max(0f, nextT - haz.ExpandXDelay))
                        : 0f;

                    Hazards[t * HazardCount + h] = new BakedHazard
                    {
                        RootInstanceId = haz.RootInstanceId,
                        CenterX = cx,
                        CenterY = cy,
                        HalfX = halfX,
                        HalfY = curHalfY,
                        BoundHalfX = curBoundX + uncertainty + extraX,
                        BoundHalfY = curBoundY + uncertainty,
                        Cos = curCos,
                        Sin = curSin,
                        Uncertainty = uncertainty,
                        Shape = curShape,
                        SmokeWide = smokeWide
                    };
                }
            }
        }
    }
}