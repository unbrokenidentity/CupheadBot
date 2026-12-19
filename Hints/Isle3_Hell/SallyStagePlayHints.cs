using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class SallyStagePlayHints : BossHintModule
    {
        private static readonly FieldInfo _isTeleportingField =
            typeof(SallyStagePlayLevelSally).GetField("isTeleporting", BindingFlags.Instance | BindingFlags.NonPublic);

        private SallyStagePlayLevelSally _sally;
        private SallyStagePlayLevelAngel _angel;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _sally = null;
            _angel = null;
        }

        public override void CacheComponents()
        {
            if (_sally == null) _sally = Object.FindObjectOfType<SallyStagePlayLevelSally>();
            if (_angel == null) _angel = Object.FindObjectOfType<SallyStagePlayLevelAngel>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_angel != null && _angel.gameObject.activeInHierarchy)
            {
                if (_angel.state == SallyStagePlayLevelAngel.State.Wave)
                    hints.PreferHighPlatforms = true;
                return;
            }

            if (_sally != null && _sally.gameObject.activeInHierarchy &&
                _isTeleportingField != null && (bool)_isTeleportingField.GetValue(_sally) &&
                _sally.transform.position.y > state.ArenaGround + 160f)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _sally.transform.position.x;
                hints.AvoidHalfWidth = 100f;
            }
        }
    }
}