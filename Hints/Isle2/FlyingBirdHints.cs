using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlyingBirdHints : BossHintModule
    {
        private FlyingBirdLevelBird _bird;

        public override void ClearRefs()
        {
            _bird = null;
        }

        public override void CacheComponents()
        {
            if (_bird == null)
                _bird = Object.FindObjectOfType<FlyingBirdLevelBird>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_bird == null) return;

            if (_bird.state == FlyingBirdLevelBird.State.Lasers ||
                _bird.state == FlyingBirdLevelBird.State.LasersEnding)
            {
                hints.HasAvoidPlaneY = true;
                hints.AvoidPlaneY = _bird.transform.position.y;
                hints.AvoidPlaneHalfH = 80f;
            }
        }
    }
}