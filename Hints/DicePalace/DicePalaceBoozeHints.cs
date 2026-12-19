using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceBoozeHints : BossHintModule
    {
        private DicePalaceBoozeLevelTumbler _tumbler;
        private DicePalaceBoozeLevelDecanter _decanter;
        private DicePalaceBoozeLevelMartini _martini;

        public override int RefreshInterval => 30;

        public override void ClearRefs()
        {
            _tumbler = null;
            _decanter = null;
            _martini = null;
        }

        public override void CacheComponents()
        {
            if (_tumbler == null) _tumbler = Object.FindObjectOfType<DicePalaceBoozeLevelTumbler>();
            if (_decanter == null) _decanter = Object.FindObjectOfType<DicePalaceBoozeLevelDecanter>();
            if (_martini == null) _martini = Object.FindObjectOfType<DicePalaceBoozeLevelMartini>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            bool anyAlive = (_tumbler != null && _tumbler.gameObject.activeInHierarchy) ||
                            (_decanter != null && _decanter.gameObject.activeInHierarchy) ||
                            (_martini != null && _martini.gameObject.activeInHierarchy);
            if (!anyAlive) return;

            // All three tipsy troop bosses stand on the right side of the arena
            hints.HasSafeBounds = true;
            hints.SafeLeft = state.ArenaLeft + 40f;
            hints.SafeRight = state.ArenaRight - 220f;
            hints.HasPreferredX = true;
            hints.PreferredX = -300f;
        }
    }
}