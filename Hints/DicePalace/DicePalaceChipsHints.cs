using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceChipsHints : BossHintModule
    {
        private static readonly FieldInfo _mainLayerField =
            typeof(DicePalaceChipsLevelChips).GetField("mainLayer", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalaceChipsLevelChips _chips;
        private Transform _mainLayer;

        public override void ClearRefs()
        {
            _chips = null;
            _mainLayer = null;
        }

        public override void CacheComponents()
        {
            if (_chips == null)
            {
                _chips = Object.FindObjectOfType<DicePalaceChipsLevelChips>();
                if (_chips != null && _mainLayerField != null)
                    _mainLayer = _mainLayerField.GetValue(_chips) as Transform;
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_chips == null || !_chips.gameObject.activeInHierarchy || _mainLayer == null)
                return;

            // Stay on the opposite side of the chip stack for maximum reaction time
            bool onRight = _mainLayer.localScale.x > 0f;
            hints.HasSafeBounds = true;
            hints.SafeLeft = onRight ? (state.ArenaLeft + 40f) : (state.ArenaLeft + 210f);
            hints.SafeRight = onRight ? (state.ArenaRight - 210f) : (state.ArenaRight - 40f);
            hints.HasPreferredX = true;
            hints.PreferredX = onRight ? -260f : 260f;
        }
    }
}