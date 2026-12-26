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
            if (_bird != null && _bird.gameObject.activeInHierarchy &&
                (_bird.state == FlyingBirdLevelBird.State.Lasers ||
                 _bird.state == FlyingBirdLevelBird.State.LasersEnding))
            {
                hints.HasAvoidPlaneY = true;
                hints.AvoidPlaneY = _bird.transform.position.y;
                hints.AvoidPlaneHalfH = 80f;
            }

            bool hasNurse = false;
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name == "FlyingBird_Nurse" || hz.Name.StartsWith("FlyingBird_Nurse ("))
                {
                    hasNurse = true;
                    hints.AddAvoidColumn(hz.Bounds.center.x, 70f);
                }
            }
            if (hasNurse || state.BossStateName == "BirdRevival")
            {
                hints.HasPreferredX = true;
                hints.PreferredX = -470f;
                hints.HasPreferredY = true;
                hints.PreferredY = -140f;
                return;
            }

            bool hasEgg = false;
            bool hasSmallBird = false;
            Vector2 smallBirdPos = Vector2.zero;
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name == "FlyingBird_SmallBird_Egg")
                {
                    hasEgg = true;
                }
                else if (hz.Name == "Sprite")
                {
                    hasSmallBird = true;
                    smallBirdPos = hz.Bounds.center;
                }
            }

            if (hasEgg || state.BossStateName == "HouseDeath")
            {
                if (!hasSmallBird && state.Targets.Count > 0)
                    smallBirdPos = state.Targets[0].Bounds.center;

                hints.HasPreferredX = true;
                hints.PreferredX = (smallBirdPos.x > -240f)
                    ? -470f
                    : Mathf.Clamp(smallBirdPos.x + 360f, -480f, 220f);
                hints.HasPreferredY = true;
                hints.PreferredY = Mathf.Clamp(smallBirdPos.y, -170f, 170f);
            }
        }

        public override void PostProcessEntities(WorldState state)
        {
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name.StartsWith("FlyingBird_Feather"))
                {
                    hz.Acceleration = Vector2.zero;
                    hz.IsExactProjectile = true;
                    state.Hazards[i] = hz;
                }
                else if (hz.Name == "FlyingBird_SmallBird_Egg")
                {
                    hz.Acceleration = Vector2.zero;
                    hz.MaxVelPredictT = 0.28f;
                    state.Hazards[i] = hz;
                }
            }
        }
    }
}
