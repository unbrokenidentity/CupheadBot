using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlyingCowboyHints : BossHintModule
    {
        private static readonly FieldInfo _cactusField =
            typeof(FlyingCowboyLevelCowboy).GetField("cactus", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _meatDeadField =
            typeof(FlyingCowboyLevelMeat).GetField("isDead", BindingFlags.Instance | BindingFlags.NonPublic);

        private FlyingCowboyLevelCowboy _cowboy;
        private GameObject _cactus;
        private FlyingCowboyLevelMeat _meat;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _cowboy = null;
            _cactus = null;
            _meat = null;
        }

        public override void CacheComponents()
        {
            if (_cowboy == null)
            {
                _cowboy = Object.FindObjectOfType<FlyingCowboyLevelCowboy>();
                if (_cowboy != null && _cactusField != null)
                    _cactus = _cactusField.GetValue(_cowboy) as GameObject;
            }
            if (_meat == null)
                _meat = Object.FindObjectOfType<FlyingCowboyLevelMeat>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_cowboy != null && _cowboy.gameObject.activeInHierarchy && !_cowboy.IsDead)
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 60f;
                hints.SafeRight = 180f;

                if (_cowboy.state == FlyingCowboyLevelCowboy.State.BeamAttack)
                {
                    hints.HasAvoidPlaneY = true;
                    hints.AvoidPlaneY = (_cactus != null && _cactus.activeInHierarchy)
                        ? _cactus.transform.position.y
                        : (_cowboy.onBottom ? -150f : 150f);
                    hints.AvoidPlaneHalfH = 135f;
                }
                else if (_cowboy.state == FlyingCowboyLevelCowboy.State.Vacuum)
                {
                    hints.HasPreferredX = true;
                    hints.PreferredX = -320f;
                }
                else if (_cowboy.state == FlyingCowboyLevelCowboy.State.Ricochet)
                {
                    hints.HasPreferredX = true;
                    hints.PreferredX = -300f;
                }
                return;
            }

            if (_meat != null && _meat.gameObject.activeInHierarchy)
            {
                if (_meatDeadField != null && (bool)_meatDeadField.GetValue(_meat))
                    return;

                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 60f;
                hints.SafeRight = 150f;
                hints.HasPreferredX = true;
                hints.PreferredX = -260f;
            }
        }
    }
}