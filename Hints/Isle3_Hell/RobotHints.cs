using UnityEngine;

namespace CupheadBot
{
    internal sealed class RobotHints : BossHintModule
    {
        private RobotLevelRobot _robot;
        private RobotLevelHelihead _helihead;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _robot = null;
            _helihead = null;
        }

        public override void CacheComponents()
        {
            if (_robot == null) _robot = Object.FindObjectOfType<RobotLevelRobot>();
            if (_helihead == null) _helihead = Object.FindObjectOfType<RobotLevelHelihead>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_helihead != null && _helihead.gameObject.activeInHierarchy)
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 50f;
                hints.SafeRight = _helihead.transform.position.x - 170f;
            }
            else if (_robot != null && _robot.gameObject.activeInHierarchy)
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 50f;
                hints.SafeRight = _robot.transform.position.x - 180f;
            }
        }
    }
}