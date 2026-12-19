using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DevilHints : BossHintModule
    {
        private static readonly FieldInfo _middleGroundField =
            typeof(DevilLevelSittingDevil).GetField("middleGround", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _spiderHeadField =
            typeof(DevilLevelSittingDevil).GetField("spiderHead", BindingFlags.Instance | BindingFlags.NonPublic);

        private DevilLevelSittingDevil _sittingDevil;
        private GameObject _middleGround;
        private DevilLevelSpiderHead _spiderHead;

        private DevilLevelGiantHead _giantHead;
        private DevilLevelPlatform[] _platforms = new DevilLevelPlatform[0];

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _sittingDevil = null;
            _middleGround = null;
            _spiderHead = null;
            _giantHead = null;
            _platforms = new DevilLevelPlatform[0];
        }

        public override void CacheComponents()
        {
            if (_sittingDevil == null)
            {
                _sittingDevil = Object.FindObjectOfType<DevilLevelSittingDevil>();
                if (_sittingDevil != null)
                {
                    _middleGround = _middleGroundField?.GetValue(_sittingDevil) as GameObject;
                    _spiderHead = _spiderHeadField?.GetValue(_sittingDevil) as DevilLevelSpiderHead;
                }
            }
            if (_giantHead == null)
                _giantHead = Object.FindObjectOfType<DevilLevelGiantHead>();

            if (_giantHead != null)
                _platforms = Object.FindObjectsOfType<DevilLevelPlatform>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_giantHead != null && _giantHead.gameObject.activeInHierarchy)
            {
                hints.ForceFloorDangerous = true;
                return;
            }

            if (_sittingDevil != null && _sittingDevil.gameObject.activeInHierarchy)
            {
                // Phase 1 finished: jump into the center hole to advance to phase 2
                if (_middleGround != null && !_middleGround.activeInHierarchy && !DevilLevelHole.PHASE_1_COMPLETE)
                {
                    hints.HasPreferredX = true;
                    hints.PreferredX = 0f;
                    return;
                }

                if (_spiderHead != null && _spiderHead.state != DevilLevelSpiderHead.State.Idle)
                {
                    hints.HasAvoidColumn = true;
                    hints.AvoidX = _spiderHead.transform.position.x;
                    hints.AvoidHalfWidth = 130f;
                }
            }
        }

        public override bool IsPlatformDying(WorldState state, TrackedEntity plat)
        {
            for (int i = 0; i < _platforms.Length; i++)
            {
                var p = _platforms[i];
                if (p == null) continue;
                if (Mathf.Abs(p.transform.position.x - plat.Bounds.center.x) < 65f)
                {
                    if (p.state == DevilLevelPlatform.State.Lowering || p.state == DevilLevelPlatform.State.Dead)
                        return true;
                }
            }
            return false;
        }
    }
}