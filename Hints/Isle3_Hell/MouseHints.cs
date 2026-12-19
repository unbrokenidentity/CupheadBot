using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class MouseHints : BossHintModule
    {
        private static readonly FieldInfo _leftFlameSpriteField =
            typeof(MouseLevelBrokenCanMouse).GetField("leftFlameSprite", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _rightFlameSpriteField =
            typeof(MouseLevelBrokenCanMouse).GetField("rightFlameSprite", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _flameOnField =
            typeof(MouseLevelBrokenCanMouse).GetField("flameOn", BindingFlags.Instance | BindingFlags.NonPublic);

        private MouseLevelBrokenCanMouse _brokenCan;
        private SpriteRenderer _leftFlameSprite;
        private SpriteRenderer _rightFlameSprite;
        private MouseLevelCat _cat;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _brokenCan = null;
            _leftFlameSprite = null;
            _rightFlameSprite = null;
            _cat = null;
        }

        public override void CacheComponents()
        {
            if (_brokenCan == null)
            {
                _brokenCan = Object.FindObjectOfType<MouseLevelBrokenCanMouse>();
                if (_brokenCan != null)
                {
                    if (_leftFlameSpriteField != null)
                        _leftFlameSprite = _leftFlameSpriteField.GetValue(_brokenCan) as SpriteRenderer;
                    if (_rightFlameSpriteField != null)
                        _rightFlameSprite = _rightFlameSpriteField.GetValue(_brokenCan) as SpriteRenderer;
                }
            }
            if (_cat == null)
                _cat = Object.FindObjectOfType<MouseLevelCat>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_cat != null && _cat.gameObject.activeInHierarchy &&
                _cat.state != MouseLevelCat.State.Init && _cat.state != MouseLevelCat.State.Dying)
            {
                hints.HasPreferredX = true;
                hints.PreferredX = 0f;
                return;
            }

            if (_brokenCan != null && _brokenCan.gameObject.activeInHierarchy &&
                _brokenCan.state != MouseLevelBrokenCanMouse.State.Dying)
            {
                bool flameOn = _flameOnField != null && (bool)_flameOnField.GetValue(_brokenCan);
                bool leftCharging = _leftFlameSprite != null && _leftFlameSprite.enabled && _leftFlameSprite.gameObject.activeInHierarchy;
                bool rightCharging = _rightFlameSprite != null && _rightFlameSprite.enabled && _rightFlameSprite.gameObject.activeInHierarchy;

                if (flameOn || leftCharging || rightCharging)
                {
                    if (_brokenCan.state == MouseLevelBrokenCanMouse.State.Down)
                        hints.PreferHighPlatforms = true;
                    else if (_brokenCan.state == MouseLevelBrokenCanMouse.State.Up)
                        hints.PreferLowPlatforms = true;
                }
            }
        }
    }
}