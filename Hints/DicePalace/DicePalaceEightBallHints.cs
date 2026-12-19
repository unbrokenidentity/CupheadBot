using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceEightBallHints : BossHintModule
    {
        private DicePalaceEightBallLevelEightBall _eightBall;
        private Collider2D _eightBallCollider;

        public override void ClearRefs()
        {
            _eightBall = null;
            _eightBallCollider = null;
        }

        public override void CacheComponents()
        {
            if (_eightBall == null)
            {
                _eightBall = Object.FindObjectOfType<DicePalaceEightBallLevelEightBall>();
                if (_eightBall != null)
                    _eightBallCollider = _eightBall.GetComponent<Collider2D>();
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_eightBall == null || !_eightBall.gameObject.activeInHierarchy) return;
            if (_eightBallCollider != null && !_eightBallCollider.enabled) return;

            // Pool balls drop from both side edges (+/-640), so stay near the center
            hints.HasSafeBounds = true;
            hints.SafeLeft = state.ArenaLeft + 140f;
            hints.SafeRight = state.ArenaRight - 140f;
            hints.HasPreferredX = true;
            hints.PreferredX = 0f;
        }
    }
}