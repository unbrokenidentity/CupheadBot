using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlyingMermaidHints : BossHintModule
    {
        private FlyingMermaidLevelMerdusa _merdusa;
        private FlyingMermaidLevelMerdusaHead _merdusaHead;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _merdusa = null;
            _merdusaHead = null;
        }

        public override void CacheComponents()
        {
            if (_merdusa == null)
                _merdusa = Object.FindObjectOfType<FlyingMermaidLevelMerdusa>();
            if (_merdusaHead == null)
                _merdusaHead = Object.FindObjectOfType<FlyingMermaidLevelMerdusaHead>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_merdusaHead != null && _merdusaHead.gameObject.activeInHierarchy &&
                (_merdusaHead.state == FlyingMermaidLevelMerdusaHead.State.HeadBlast ||
                 _merdusaHead.state == FlyingMermaidLevelMerdusaHead.State.Both))
            {
                hints.HasAvoidPlaneY = true;
                hints.AvoidPlaneY = _merdusaHead.transform.position.y;
                hints.AvoidPlaneHalfH = 85f;
            }
            else if (_merdusa != null && _merdusa.gameObject.activeInHierarchy &&
                     _merdusa.state == FlyingMermaidLevelMerdusa.State.Zap)
            {
                hints.HasAvoidPlaneY = true;
                hints.AvoidPlaneY = _merdusa.transform.position.y;
                hints.AvoidPlaneHalfH = 110f;
            }
        }
    }
}