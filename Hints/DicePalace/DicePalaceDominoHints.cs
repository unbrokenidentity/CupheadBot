using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceDominoHints : BossHintModule
    {
        private DicePalaceDominoLevelDomino _domino;

        public override void ClearRefs()
        {
            _domino = null;
        }

        public override void CacheComponents()
        {
            if (_domino == null)
                _domino = Object.FindObjectOfType<DicePalaceDominoLevelDomino>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_domino == null || !_domino.gameObject.activeInHierarchy) return;

            hints.HasSafeBounds = true;
            hints.SafeLeft = state.ArenaLeft + 40f;
            hints.SafeRight = state.ArenaRight - 200f;
            hints.HasPreferredX = true;
            hints.PreferredX = -240f;
        }
    }
}