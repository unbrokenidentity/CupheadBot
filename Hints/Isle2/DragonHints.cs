using UnityEngine;

namespace CupheadBot
{
    internal sealed class DragonHints : BossHintModule
    {
        private DragonLevelTail _dragonTail;
        private DragonLevelLeftSideDragon _leftDragon;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _dragonTail = null;
            _leftDragon = null;
        }

        public override void CacheComponents()
        {
            if (_dragonTail == null) _dragonTail = Object.FindObjectOfType<DragonLevelTail>();
            if (_leftDragon == null) _leftDragon = Object.FindObjectOfType<DragonLevelLeftSideDragon>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            hints.ForceFloorDangerous = true;

            if (_dragonTail != null && _dragonTail.state == DragonLevelTail.State.Tail)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _dragonTail.transform.position.x;
                hints.AvoidHalfWidth = 110f;
            }

            if (_leftDragon != null &&
                (_leftDragon.state == DragonLevelLeftSideDragon.State.Fire ||
                 _leftDragon.state == DragonLevelLeftSideDragon.State.ThreeHeads))
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = _leftDragon.transform.position.x + 170f;
                hints.SafeRight = state.ArenaRight - 40f;
            }
        }
    }
}