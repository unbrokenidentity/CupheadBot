using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceRouletteHints : BossHintModule
    {
        private static readonly FieldInfo _onRightField =
            typeof(DicePalaceRouletteLevelRoulette).GetField("onRight", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalaceRouletteLevelRoulette _roulette;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _roulette = null;
        }

        public override void CacheComponents()
        {
            if (_roulette == null)
                _roulette = Object.FindObjectOfType<DicePalaceRouletteLevelRoulette>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_roulette == null || !_roulette.gameObject.activeInHierarchy) return;
            if (_roulette.state == DicePalaceRouletteLevelRoulette.State.Death) return;

            if (_roulette.state == DicePalaceRouletteLevelRoulette.State.Twirl)
            {
                hints.PreferHighPlatforms = true;
                hints.AddAvoidColumn(_roulette.transform.position.x, 150f);

                // Seek a platform ParrySwitch if no elevated platform is currently open
                if (state.Platforms.Count == 0 && state.Parryables.Count > 0)
                {
                    Vector2 bestPos = Vector2.zero;
                    float bestDist = float.MaxValue;
                    bool found = false;
                    Vector2 p = state.PlayerBounds.center;

                    for (int i = 0; i < state.Parryables.Count; i++)
                    {
                        if (!state.Parryables[i].IsParrySwitch) continue;
                        Vector2 c = state.Parryables[i].Bounds.center;
                        float d = (c - p).sqrMagnitude;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestPos = c;
                            found = true;
                        }
                    }

                    if (found)
                    {
                        hints.HasPreferredX = true;
                        hints.PreferredX = bestPos.x;
                        hints.HasJumpTarget = true;
                        hints.JumpTargetPos = bestPos;
                    }
                }
                return;
            }

            bool onRight = _onRightField != null && (bool)_onRightField.GetValue(_roulette);
            hints.HasPreferredX = true;
            hints.PreferredX = onRight ? -240f : 240f;
        }
    }
}