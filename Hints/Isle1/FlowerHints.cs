using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlowerHints : BossHintModule
    {
        private static readonly FieldInfo _mainVineField =
            typeof(FlowerLevelFlower).GetField("mainVine", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _deadField =
            typeof(FlowerLevelFlower).GetField("isDead", BindingFlags.Instance | BindingFlags.NonPublic);

        private FlowerLevelFlower _flower;
        private GameObject _mainVine;

        public override void ClearRefs()
        {
            _flower = null;
            _mainVine = null;
        }

        public override void CacheComponents()
        {
            if (_flower == null)
            {
                _flower = Object.FindObjectOfType<FlowerLevelFlower>();
                if (_flower != null && _mainVineField != null)
                    _mainVine = _mainVineField.GetValue(_flower) as GameObject;
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_flower == null) return;
            if (_deadField != null && (bool)_deadField.GetValue(_flower)) return;

            if (_mainVine != null && _mainVine.activeInHierarchy)
                hints.ForceFloorDangerous = true;

            if (_flower.animator != null)
            {
                if (_flower.animator.GetBool("TopLaser"))
                    hints.PreferLowPlatforms = true;
                else if (_flower.animator.GetBool("BottomLaser"))
                    hints.PreferHighPlatforms = true;
            }
        }
    }
}