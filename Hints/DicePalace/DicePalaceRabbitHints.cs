using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceRabbitHints : BossHintModule
    {
        private static readonly FieldInfo _isMagicParryTopField =
            typeof(DicePalaceRabbitLevelRabbit).GetField("isMagicParryTop", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalaceRabbitLevelRabbit _rabbit;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _rabbit = null;
        }

        public override void CacheComponents()
        {
            if (_rabbit == null)
                _rabbit = Object.FindObjectOfType<DicePalaceRabbitLevelRabbit>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_rabbit == null || !_rabbit.gameObject.activeInHierarchy) return;

            if (_rabbit.state == DicePalaceRabbitLevelRabbit.State.MagicParry)
            {
                if (state.Parryables.Count > 0)
                {
                    Vector2 bestPos = state.Parryables[0].Bounds.center;
                    float bestDist = float.MaxValue;
                    Vector2 p = state.PlayerBounds.center;

                    for (int i = 0; i < state.Parryables.Count; i++)
                    {
                        Vector2 c = state.Parryables[i].Bounds.center;
                        float d = (c - p).sqrMagnitude;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestPos = c;
                        }
                    }

                    hints.HasPreferredX = true;
                    hints.PreferredX = bestPos.x;
                    hints.HasJumpTarget = true;
                    hints.JumpTargetPos = bestPos;
                    return;
                }

                bool fromTop = _isMagicParryTopField != null && (bool)_isMagicParryTopField.GetValue(_rabbit);
                if (!fromTop)
                    hints.PreferHighPlatforms = true;
                return;
            }

            hints.HasPreferredX = true;
            hints.PreferredX = 0f;
        }
    }
}