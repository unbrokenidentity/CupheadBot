using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class VeggiesHints : BossHintModule
    {
        private static readonly FieldInfo _carrotDeadField =
            typeof(VeggiesLevelCarrot).GetField("dead", BindingFlags.Instance | BindingFlags.NonPublic);

        private VeggiesLevelPotato _potato;
        private VeggiesLevelOnion _onion;
        private VeggiesLevelCarrot _carrot;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _potato = null;
            _onion = null;
            _carrot = null;
        }

        public override void CacheComponents()
        {
            if (_potato == null) _potato = Object.FindObjectOfType<VeggiesLevelPotato>();
            if (_onion == null) _onion = Object.FindObjectOfType<VeggiesLevelOnion>();
            if (_carrot == null) _carrot = Object.FindObjectOfType<VeggiesLevelCarrot>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_onion != null && _onion.gameObject.activeInHierarchy &&
                _onion.state != VeggiesLevelOnion.State.Complete)
            {
                // Onion sits in the center with tear streams on both sides; stay on either outer side
                hints.HasAvoidColumn = true;
                hints.AvoidX = _onion.transform.position.x;
                hints.AvoidHalfWidth = 135f;

                hints.HasPreferredX = true;
                hints.PreferredX = (state.PlayerPos.x >= _onion.transform.position.x) ? 340f : -340f;
                return;
            }

            bool carrotAlive = _carrot != null && _carrot.gameObject.activeInHierarchy &&
                               (_carrotDeadField == null || !(bool)_carrotDeadField.GetValue(_carrot));
            if (carrotAlive || (_potato != null && _potato.gameObject.activeInHierarchy &&
                                _potato.state != VeggiesLevelPotato.State.Complete))
            {
                hints.HasPreferredX = true;
                hints.PreferredX = -350f;
            }
        }
    }
}