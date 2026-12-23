using UnityEngine;

namespace CupheadBot
{
    public struct TacticalHints
    {
        public bool HasPreferredX;
        public float PreferredX;
        public bool HasPreferredY;
        public float PreferredY;
        public bool PreferLowPlatforms;
        public bool PreferHighPlatforms;
        public bool PreferDuck;
        public bool HoldFire;
        public bool ForceFloorDangerous;
        public bool FloorTouchIsHazard;
        public bool ClampHazardsToArena;

        // Per-boss GroundScorer overrides (0 = use default)
        public float WallMarginOverride;
        public float WallPenaltyScale;
        public float PreemptJumpDist;
        public float MinParryWallDist;
        public bool PreferParries;

        public bool HasPendingParrySwitch;
        public Vector2 PendingParrySwitchPos;

        public bool HasAvoidColumn;
        public float AvoidX;
        public float AvoidHalfWidth;
        private int _extraAvoidColumnCount;
        private float _extraAvoidX1, _extraAvoidHalfW1;
        private float _extraAvoidX2, _extraAvoidHalfW2;
        private float _extraAvoidX3, _extraAvoidHalfW3;
        private float _extraAvoidX4, _extraAvoidHalfW4;
        private float _extraAvoidX5, _extraAvoidHalfW5;

        public bool HasSafeBounds;
        public float SafeLeft;
        public float SafeRight;

        public bool HasAvoidPlaneY;
        public float AvoidPlaneY;
        public float AvoidPlaneHalfH;
        private int _extraAvoidPlaneYCount;
        private float _extraAvoidPlaneY1, _extraAvoidPlaneHalfH1;
        private float _extraAvoidPlaneY2, _extraAvoidPlaneHalfH2;
        private float _extraAvoidPlaneY3, _extraAvoidPlaneHalfH3;

        public bool ChessParryFromAboveOnly;
        public bool DeferParrySwitches;

        public bool HasJumpTarget;
        public Vector2 JumpTargetPos;

        public int AvoidColumnCount => (HasAvoidColumn ? 1 : 0) + _extraAvoidColumnCount;
        public int AvoidPlaneYCount => (HasAvoidPlaneY ? 1 : 0) + _extraAvoidPlaneYCount;

        public void AddAvoidColumn(float x, float halfWidth)
        {
            if (!HasAvoidColumn)
            {
                HasAvoidColumn = true;
                AvoidX = x;
                AvoidHalfWidth = halfWidth;
                return;
            }

            switch (_extraAvoidColumnCount)
            {
                case 0: _extraAvoidX1 = x; _extraAvoidHalfW1 = halfWidth; _extraAvoidColumnCount = 1; break;
                case 1: _extraAvoidX2 = x; _extraAvoidHalfW2 = halfWidth; _extraAvoidColumnCount = 2; break;
                case 2: _extraAvoidX3 = x; _extraAvoidHalfW3 = halfWidth; _extraAvoidColumnCount = 3; break;
                case 3: _extraAvoidX4 = x; _extraAvoidHalfW4 = halfWidth; _extraAvoidColumnCount = 4; break;
                case 4: _extraAvoidX5 = x; _extraAvoidHalfW5 = halfWidth; _extraAvoidColumnCount = 5; break;
            }
        }

        public bool GetAvoidColumn(int index, out float x, out float halfWidth)
        {
            if (!HasAvoidColumn || index < 0 || index >= AvoidColumnCount)
            {
                x = 0f;
                halfWidth = 0f;
                return false;
            }
            switch (index)
            {
                case 0: x = AvoidX; halfWidth = AvoidHalfWidth; return true;
                case 1: x = _extraAvoidX1; halfWidth = _extraAvoidHalfW1; return true;
                case 2: x = _extraAvoidX2; halfWidth = _extraAvoidHalfW2; return true;
                case 3: x = _extraAvoidX3; halfWidth = _extraAvoidHalfW3; return true;
                case 4: x = _extraAvoidX4; halfWidth = _extraAvoidHalfW4; return true;
                case 5: x = _extraAvoidX5; halfWidth = _extraAvoidHalfW5; return true;
                default: x = 0f; halfWidth = 0f; return false;
            }
        }

        public bool IsXInAvoidColumn(float x, float extraMargin = 0f)
        {
            if (!HasAvoidColumn) return false;
            if (Mathf.Abs(x - AvoidX) < AvoidHalfWidth + extraMargin) return true;

            if (_extraAvoidColumnCount >= 1 && Mathf.Abs(x - _extraAvoidX1) < _extraAvoidHalfW1 + extraMargin) return true;
            if (_extraAvoidColumnCount >= 2 && Mathf.Abs(x - _extraAvoidX2) < _extraAvoidHalfW2 + extraMargin) return true;
            if (_extraAvoidColumnCount >= 3 && Mathf.Abs(x - _extraAvoidX3) < _extraAvoidHalfW3 + extraMargin) return true;
            if (_extraAvoidColumnCount >= 4 && Mathf.Abs(x - _extraAvoidX4) < _extraAvoidHalfW4 + extraMargin) return true;
            if (_extraAvoidColumnCount >= 5 && Mathf.Abs(x - _extraAvoidX5) < _extraAvoidHalfW5 + extraMargin) return true;
            return false;
        }

        public void AddAvoidPlaneY(float y, float halfH)
        {
            if (!HasAvoidPlaneY)
            {
                HasAvoidPlaneY = true;
                AvoidPlaneY = y;
                AvoidPlaneHalfH = halfH;
                return;
            }

            switch (_extraAvoidPlaneYCount)
            {
                case 0: _extraAvoidPlaneY1 = y; _extraAvoidPlaneHalfH1 = halfH; _extraAvoidPlaneYCount = 1; break;
                case 1: _extraAvoidPlaneY2 = y; _extraAvoidPlaneHalfH2 = halfH; _extraAvoidPlaneYCount = 2; break;
                case 2: _extraAvoidPlaneY3 = y; _extraAvoidPlaneHalfH3 = halfH; _extraAvoidPlaneYCount = 3; break;
            }
        }

        public bool GetAvoidPlaneY(int index, out float y, out float halfH)
        {
            if (!HasAvoidPlaneY || index < 0 || index >= AvoidPlaneYCount)
            {
                y = 0f;
                halfH = 0f;
                return false;
            }
            switch (index)
            {
                case 0: y = AvoidPlaneY; halfH = AvoidPlaneHalfH; return true;
                case 1: y = _extraAvoidPlaneY1; halfH = _extraAvoidPlaneHalfH1; return true;
                case 2: y = _extraAvoidPlaneY2; halfH = _extraAvoidPlaneHalfH2; return true;
                case 3: y = _extraAvoidPlaneY3; halfH = _extraAvoidPlaneHalfH3; return true;
                default: y = 0f; halfH = 0f; return false;
            }
        }

        public bool IsYInAvoidPlane(float y)
        {
            if (!HasAvoidPlaneY) return false;
            if (Mathf.Abs(y - AvoidPlaneY) < AvoidPlaneHalfH) return true;

            if (_extraAvoidPlaneYCount >= 1 && Mathf.Abs(y - _extraAvoidPlaneY1) < _extraAvoidPlaneHalfH1) return true;
            if (_extraAvoidPlaneYCount >= 2 && Mathf.Abs(y - _extraAvoidPlaneY2) < _extraAvoidPlaneHalfH2) return true;
            if (_extraAvoidPlaneYCount >= 3 && Mathf.Abs(y - _extraAvoidPlaneY3) < _extraAvoidPlaneHalfH3) return true;
            return false;
        }
    }

    internal abstract class BossHintModule
    {
        public virtual int RefreshInterval => 45;

        public virtual int GetMaxRefreshCooldown() => RefreshInterval;

        public abstract void ClearRefs();

        public abstract void CacheComponents();

        public abstract void UpdateHints(WorldState state, ref TacticalHints hints);

        public virtual void InjectSyntheticHazards(WorldState state) { }

        public virtual void PostProcessEntities(WorldState state) { }

        public virtual bool IsPlatformDying(WorldState state, TrackedEntity plat) => false;

        public virtual string GetDebugState() => string.Empty;

        public virtual string GetDebugState(WorldState state) => GetDebugState();
    }
}