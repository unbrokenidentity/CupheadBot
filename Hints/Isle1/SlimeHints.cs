using UnityEngine;

namespace CupheadBot
{
    internal sealed class SlimeHints : BossHintModule
    {
        private SlimeLevelSlime[] _slimes = new SlimeLevelSlime[0];
        private SlimeLevelTombstone _tombstone;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _slimes = new SlimeLevelSlime[0];
            _tombstone = null;
        }

        public override void CacheComponents()
        {
            _slimes = Object.FindObjectsOfType<SlimeLevelSlime>();
            if (_tombstone == null)
                _tombstone = Object.FindObjectOfType<SlimeLevelTombstone>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_tombstone != null && _tombstone.gameObject.activeInHierarchy &&
                _tombstone.state != SlimeLevelTombstone.State.Init)
            {
                if (_tombstone.state == SlimeLevelTombstone.State.Smash)
                {
                    // Move out from underneath the tombstone before it slams down
                    hints.HasAvoidColumn = true;
                    hints.AvoidX = _tombstone.transform.position.x;
                    hints.AvoidHalfWidth = 145f;
                }
                return;
            }

            for (int i = 0; i < _slimes.Length; i++)
            {
                var slime = _slimes[i];
                if (slime == null || !slime.gameObject.activeInHierarchy) continue;
                if (slime.state == SlimeLevelSlime.State.Punch)
                {
                    // Local scale X is -1 when facing right, +1 when facing left
                    float punchDir = (slime.transform.localScale.x < 0f) ? 1f : -1f;
                    hints.HasAvoidColumn = true;
                    hints.AvoidX = slime.transform.position.x + punchDir * 190f;
                    hints.AvoidHalfWidth = 180f;
                    break;
                }
            }
        }
    }
}