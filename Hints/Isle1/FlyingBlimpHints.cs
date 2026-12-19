using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlyingBlimpHints : BossHintModule
    {
        private FlyingBlimpLevelBlimpLady _blimpLady;

        public override void ClearRefs()
        {
            _blimpLady = null;
        }

        public override void CacheComponents()
        {
            if (_blimpLady == null)
                _blimpLady = Object.FindObjectOfType<FlyingBlimpLevelBlimpLady>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_blimpLady == null) return;

            if (_blimpLady.state == FlyingBlimpLevelBlimpLady.State.Taurus ||
                _blimpLady.state == FlyingBlimpLevelBlimpLady.State.Dash)
            {
                hints.HasAvoidPlaneY = true;
                hints.AvoidPlaneY = _blimpLady.transform.position.y;
                hints.AvoidPlaneHalfH = 110f;
            }
        }
    }
}