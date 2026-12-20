using System;
using UnityEngine;

namespace CupheadBot
{
    internal struct BakedPlaneHazard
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
    }

    internal struct BakedPlaneParry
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

    internal static class PlaneFrameCache
    {
        public static BakedPlaneHazard[] Hazards = new BakedPlaneHazard[PlaneManeuvers.Horizon * 64];
        public static int HazardCount = 0;

        public static BakedPlaneParry[] Parries = new BakedPlaneParry[16];
        public static int ParryCount = 0;
        public static bool HasActiveSwitch = false;

        public static void PrepareFrame(WorldState state, float dt)
        {
            BakeParries(state);
            BakeHazards(state, dt);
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

                Parries[k] = new BakedPlaneParry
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
            int needed = PlaneManeuvers.Horizon * HazardCount;
            if (needed > Hazards.Length)
                Array.Resize(ref Hazards, needed);

            for (int h = 0; h < HazardCount; h++)
            {
                var haz = state.Hazards[h];
                Bounds hb = haz.Bounds;
                Vector3 hSize = hb.size;
                Vector3 hExt = hb.extents;
                Vector2 baseCenter = haz.IsObb ? haz.ObbCenter : (Vector2)hb.center;

                float vx = haz.Velocity.x;
                float vy = haz.Velocity.y;
                float ax = haz.Acceleration.x;
                float ay = haz.Acceleration.y;

                bool isLargeBoss = !haz.IsExactProjectile && (hSize.x >= 140f || hSize.y >= 180f);
                bool isFastBossMove = isLargeBoss && (Mathf.Abs(vx) >= 200f || Mathf.Abs(vy) >= 200f);
                bool isChargingOrFast = Mathf.Abs(vx) > 150f || (!isLargeBoss && Mathf.Abs(ax) > 250f);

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

                for (int t = 0; t < PlaneManeuvers.Horizon; t++)
                {
                    float nextT = (t + 1) * dt;
                    float velT = isFastBossMove
                        ? Mathf.Min(nextT, 0.35f)
                        : (isLargeBoss ? Mathf.Min(nextT, 0.18f) : nextT);
                    float accT = haz.IsExactProjectile
                        ? nextT
                        : (isLargeBoss ? Mathf.Min(nextT, 0.12f) : (isChargingOrFast ? Mathf.Min(nextT, 0.30f) : Mathf.Min(nextT, 0.20f)));
                    float accHalfT2 = 0.5f * accT * accT;

                    float cx, cy;
                    float curBoundX = boundX;
                    float curBoundY = boundY;
                    float curCos = cos;
                    float curSin = sin;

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
                    else
                    {
                        cx = baseCenter.x + vx * velT + ax * accHalfT2;
                        cy = baseCenter.y + vy * velT + ay * accHalfT2;
                    }

                    float uncertainty = (haz.IsExactProjectile || haz.IsSynthetic) ? 0f : (12f * nextT);

                    Hazards[t * HazardCount + h] = new BakedPlaneHazard
                    {
                        RootInstanceId = haz.RootInstanceId,
                        CenterX = cx,
                        CenterY = cy,
                        HalfX = halfX,
                        HalfY = halfY,
                        BoundHalfX = curBoundX + uncertainty,
                        BoundHalfY = curBoundY + uncertainty,
                        Cos = curCos,
                        Sin = curSin,
                        Uncertainty = uncertainty,
                        Shape = shape
                    };
                }
            }
        }
    }
}