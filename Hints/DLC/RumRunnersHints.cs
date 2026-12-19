using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class RumRunnersHints : BossHintModule
    {
        private static readonly FieldInfo _onLeftField =
            typeof(RumRunnersLevelAnteater).GetField("onLeft", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mobBossField =
            typeof(RumRunnersLevelAnteater).GetField("mobBoss", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mobBegunField =
            typeof(RumRunnersLevelMobBoss).GetField("begun", BindingFlags.Instance | BindingFlags.NonPublic);

        private RumRunnersLevelAnteater _anteater;
        private RumRunnersLevelMobBoss _mobBoss;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _anteater = null;
            _mobBoss = null;
        }

        public override void CacheComponents()
        {
            if (_anteater == null)
                _anteater = Object.FindObjectOfType<RumRunnersLevelAnteater>();

            if (_anteater != null && _mobBoss == null && _mobBossField != null)
                _mobBoss = _mobBossField.GetValue(_anteater) as RumRunnersLevelMobBoss;
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_anteater == null || !_anteater.gameObject.activeInHierarchy)
                return;

            bool mobBegun = _mobBoss != null && _mobBegunField != null && (bool)_mobBegunField.GetValue(_mobBoss);
            if (mobBegun)
                return;

            bool onLeft = _onLeftField != null && (bool)_onLeftField.GetValue(_anteater);
            hints.HasSafeBounds = true;
            hints.SafeLeft = onLeft ? (state.ArenaLeft + 180f) : (state.ArenaLeft + 40f);
            hints.SafeRight = onLeft ? (state.ArenaRight - 40f) : (state.ArenaRight - 180f);
        }
    }
}