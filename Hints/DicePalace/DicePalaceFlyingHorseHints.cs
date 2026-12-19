using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceFlyingHorseHints : BossHintModule
    {
        private DicePalaceFlyingHorseLevelHorse _horse;
        private Collider2D _horseCollider;

        public override void ClearRefs()
        {
            _horse = null;
            _horseCollider = null;
        }

        public override void CacheComponents()
        {
            if (_horse == null)
            {
                _horse = Object.FindObjectOfType<DicePalaceFlyingHorseLevelHorse>();
                if (_horse != null)
                    _horseCollider = _horse.GetComponent<Collider2D>();
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_horse == null || !_horse.gameObject.activeInHierarchy) return;
            if (_horseCollider != null && !_horseCollider.enabled) return;

            hints.HasSafeBounds = true;
            hints.SafeLeft = state.ArenaLeft + 60f;
            hints.SafeRight = 120f;
            hints.HasPreferredX = true;
            hints.PreferredX = -300f;
        }
    }
}