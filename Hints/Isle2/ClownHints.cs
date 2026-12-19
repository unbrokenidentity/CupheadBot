using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ClownHints : BossHintModule
    {
        private static readonly FieldInfo _notDashingField =
            typeof(ClownLevelClown).GetField("notDashing", BindingFlags.Instance | BindingFlags.NonPublic);

        private ClownLevelClown _clown;
        private ClownLevelClownSwing _clownSwing;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _clown = null;
            _clownSwing = null;
        }

        public override void CacheComponents()
        {
            if (_clown == null) _clown = Object.FindObjectOfType<ClownLevelClown>();
            if (_clownSwing == null) _clownSwing = Object.FindObjectOfType<ClownLevelClownSwing>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_clownSwing != null && _clownSwing.gameObject.activeInHierarchy &&
                _clownSwing.state != ClownLevelClownSwing.State.Intro &&
                _clownSwing.state != ClownLevelClownSwing.State.Death &&
                state.Platforms.Count > 0)
            {
                hints.PreferHighPlatforms = true;
                return;
            }

            if (_clown != null && _clown.gameObject.activeInHierarchy &&
                _clown.state == ClownLevelClown.State.BumperCar &&
                _notDashingField != null && !(bool)_notDashingField.GetValue(_clown))
            {
                // Bumper car is preparing or executing its horizontal dash
                hints.HasAvoidColumn = true;
                hints.AvoidX = _clown.transform.position.x;
                hints.AvoidHalfWidth = 140f;
            }
        }
    }
}