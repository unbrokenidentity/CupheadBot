using UnityEngine;

namespace CupheadBot
{
    internal sealed class BaronessHints : BossHintModule
    {
        private BaronessLevelCastle _castle;

        public override void ClearRefs()
        {
            _castle = null;
        }

        public override void CacheComponents()
        {
            if (_castle == null)
                _castle = Object.FindObjectOfType<BaronessLevelCastle>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_castle == null) return;

            if (_castle.state == BaronessLevelCastle.State.Chase)
            {
                // Keep away from the scrolling castle wall and teeth on the right
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 40f;
                hints.SafeRight = _castle.transform.position.x - 200f;

                hints.HasPreferredX = true;
                hints.PreferredX = -280f;
            }
        }
    }
}