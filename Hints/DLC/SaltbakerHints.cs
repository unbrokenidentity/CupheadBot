using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class SaltbakerHints : BossHintModule
    {
        private static readonly FieldInfo _saltLeftField =
            typeof(SaltbakerLevelPillarHandler).GetField("leftPillar", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _saltRightField =
            typeof(SaltbakerLevelPillarHandler).GetField("rightPillar", BindingFlags.Instance | BindingFlags.NonPublic);

        private SaltbakerLevelPillarHandler _saltPillarHandler;
        private GameObject _saltLeftPillar;
        private GameObject _saltRightPillar;

        public override void ClearRefs()
        {
            _saltPillarHandler = null;
            _saltLeftPillar = null;
            _saltRightPillar = null;
        }

        public override void CacheComponents()
        {
            if (_saltPillarHandler == null)
            {
                _saltPillarHandler = Object.FindObjectOfType<SaltbakerLevelPillarHandler>();
                if (_saltPillarHandler != null)
                {
                    _saltLeftPillar = _saltLeftField?.GetValue(_saltPillarHandler) as GameObject;
                    _saltRightPillar = _saltRightField?.GetValue(_saltPillarHandler) as GameObject;
                }
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_saltPillarHandler != null && _saltLeftPillar != null && _saltRightPillar != null &&
                _saltLeftPillar.activeInHierarchy && _saltRightPillar.activeInHierarchy)
            {
                hints.ForceFloorDangerous = true;
                hints.HasSafeBounds = true;
                hints.SafeLeft = _saltLeftPillar.transform.position.x + 110f;
                hints.SafeRight = _saltRightPillar.transform.position.x - 110f;
            }
        }
    }
}