using UnityEngine;

namespace CupheadBot
{
    public static class CollisionMath
    {
        public static float DistanceBoxBox(Vector2 c1, Vector2 h1, Vector2 c2, Vector2 h2)
        {
            float dx = Mathf.Abs(c1.x - c2.x) - (h1.x + h2.x);
            float dy = Mathf.Abs(c1.y - c2.y) - (h1.y + h2.y);
            if (dx <= 0f && dy <= 0f) return Mathf.Max(dx, dy);
            if (dx > 0f && dy > 0f) return Mathf.Sqrt(dx * dx + dy * dy);
            return Mathf.Max(dx, dy);
        }

        public static float DistanceBoxCircle(Vector2 boxC, Vector2 boxH, Vector2 cirC, float r)
        {
            float dx = Mathf.Max(Mathf.Abs(cirC.x - boxC.x) - boxH.x, 0f);
            float dy = Mathf.Max(Mathf.Abs(cirC.y - boxC.y) - boxH.y, 0f);
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        // Exact 2D SAT overlap check between an axis-aligned player box and a rotated box.
        public static float DistanceBoxOBB(Vector2 boxC, Vector2 boxH, Vector2 obbC, Vector2 obbH, float angleRad)
        {
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);
            Vector2 ax = new Vector2(cos, sin);
            Vector2 ay = new Vector2(-sin, cos);
            Vector2 d = obbC - boxC;

            // Test world X and Y axes
            float projObbX = Mathf.Abs(ax.x) * obbH.x + Mathf.Abs(ay.x) * obbH.y;
            float gapX = Mathf.Abs(d.x) - (boxH.x + projObbX);

            float projObbY = Mathf.Abs(ax.y) * obbH.x + Mathf.Abs(ay.y) * obbH.y;
            float gapY = Mathf.Abs(d.y) - (boxH.y + projObbY);

            if (gapX > 0f && gapY > 0f) return Mathf.Sqrt(gapX * gapX + gapY * gapY);
            if (gapX > 0f) return gapX;
            if (gapY > 0f) return gapY;

            // Test OBB local axes
            float projBoxAx = Mathf.Abs(ax.x) * boxH.x + Mathf.Abs(ax.y) * boxH.y;
            float gapAx = Mathf.Abs(Vector2.Dot(d, ax)) - (projBoxAx + obbH.x);
            if (gapAx > 0f) return gapAx;

            float projBoxAy = Mathf.Abs(ay.x) * boxH.x + Mathf.Abs(ay.y) * boxH.y;
            float gapAy = Mathf.Abs(Vector2.Dot(d, ay)) - (projBoxAy + obbH.y);
            if (gapAy > 0f) return gapAy;

            return Mathf.Max(Mathf.Max(gapX, gapY), Mathf.Max(gapAx, gapAy));
        }

        public static float DistanceToEntity(Vector2 boxC, Vector2 boxH, in TrackedEntity entity, Vector2 futureCenter)
        {
            if (entity.IsCircle)
                return DistanceBoxCircle(boxC, boxH, futureCenter, entity.CircleRadius);

            if (entity.IsObb)
                return DistanceBoxOBB(boxC, boxH, futureCenter, entity.ObbHalfSize, entity.ObbAngleRad);

            return DistanceBoxBox(boxC, boxH, futureCenter, entity.Bounds.extents);
        }
    }
}