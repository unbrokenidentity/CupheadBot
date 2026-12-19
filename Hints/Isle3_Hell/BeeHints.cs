using UnityEngine;

namespace CupheadBot
{
    internal sealed class BeeHints : BossHintModule
    {
        private BeeLevelQueen _queen;
        private BeeLevelAirplane _airplane;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _queen = null;
            _airplane = null;
        }

        public override void CacheComponents()
        {
            if (_queen == null) _queen = Object.FindObjectOfType<BeeLevelQueen>();
            if (_airplane == null) _airplane = Object.FindObjectOfType<BeeLevelAirplane>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            // Platforms scroll downward into honey/pit, so always climb higher
            hints.ForceFloorDangerous = true;
            hints.PreferHighPlatforms = true;

            if (_queen != null && _queen.gameObject.activeInHierarchy &&
                _queen.state == BeeLevelQueen.State.Chain)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _queen.transform.position.x;
                hints.AvoidHalfWidth = 140f;
            }
            else if (_airplane != null && _airplane.gameObject.activeInHierarchy &&
                     _airplane.state == BeeLevelAirplane.State.Wing)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _airplane.transform.position.x;
                hints.AvoidHalfWidth = 175f;
            }
        }
    }
}