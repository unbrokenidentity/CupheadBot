using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ChessBishopHints : BossHintModule
    {
        private static readonly FieldInfo _deadField =
            typeof(ChessBishopLevelBishop).GetField("dead", BindingFlags.Instance | BindingFlags.NonPublic);

        private ChessBishopLevelBishop _bishop;
        private ChessBishopLevelCandle[] _candles = new ChessBishopLevelCandle[0];

        public override void ClearRefs()
        {
            _bishop = null;
            _candles = new ChessBishopLevelCandle[0];
        }

        public override void CacheComponents()
        {
            if (_bishop == null)
                _bishop = Object.FindObjectOfType<ChessBishopLevelBishop>();
            if (_candles.Length == 0)
                _candles = Object.FindObjectsOfType<ChessBishopLevelCandle>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_bishop != null && _deadField != null && (bool)_deadField.GetValue(_bishop))
                return;

            // Prioritize extinguishing the nearest lit candle so bishop becomes parryable again
            ChessBishopLevelCandle nearestLit = null;
            float bestDist = float.MaxValue;
            Vector2 pPos = state.PlayerBounds.center;

            for (int i = 0; i < _candles.Length; i++)
            {
                var c = _candles[i];
                if (c == null || !c.gameObject.activeInHierarchy || !c.isLit) continue;

                float d = ((Vector2)c.transform.position - pPos).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    nearestLit = c;
                }
            }

            if (nearestLit != null)
            {
                Vector2 cPos = nearestLit.transform.position;
                hints.HasPreferredX = true;
                hints.PreferredX = cPos.x;

                if (cPos.y > state.ArenaGround + 115f)
                {
                    hints.HasJumpTarget = true;
                    hints.JumpTargetPos = cPos;
                }
                return;
            }

            // All candles are out seek the parryable bishop head
            if (state.Parryables.Count > 0)
            {
                Vector2 parryPos = state.Parryables[0].Bounds.center;
                hints.HasPreferredX = true;
                hints.PreferredX = parryPos.x;
                hints.HasJumpTarget = true;
                hints.JumpTargetPos = parryPos;
            }
            else
            {
                hints.HasPreferredX = true;
                hints.PreferredX = 0f;
            }
        }
    }
}