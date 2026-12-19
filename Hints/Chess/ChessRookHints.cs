using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ChessRookHints : BossHintModule
    {
        private static readonly FieldInfo _deadField =
            typeof(ChessRookLevelRook).GetField("dead", BindingFlags.Instance | BindingFlags.NonPublic);

        private ChessRookLevelRook _rook;

        public override void ClearRefs()
        {
            _rook = null;
        }

        public override void CacheComponents()
        {
            if (_rook == null)
                _rook = Object.FindObjectOfType<ChessRookLevelRook>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_rook == null) return;
            if (_deadField != null && (bool)_deadField.GetValue(_rook)) return;

            hints.HasSafeBounds = true;
            hints.SafeLeft = state.ArenaLeft + 80f;
            hints.SafeRight = _rook.transform.position.x - 170f;

            // Find the nearest incoming pink cannonball and position slightly to its left so parrying knocks it into rook
            float bestDist = float.MaxValue;
            Vector2 bestPos = Vector2.zero;
            bool found = false;

            for (int i = 0; i < state.Parryables.Count; i++)
            {
                var p = state.Parryables[i];
                Vector2 c = p.Bounds.center;
                if (c.y < state.ArenaGround + 55f || c.y > state.ArenaGround + 360f) continue;

                float d = ((Vector2)state.PlayerBounds.center - c).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    bestPos = c + p.Velocity * 0.14f;
                    found = true;
                }
            }

            if (found)
            {
                float targetX = Mathf.Clamp(bestPos.x - 34f, hints.SafeLeft + 20f, hints.SafeRight - 30f);
                hints.HasPreferredX = true;
                hints.PreferredX = targetX;

                if (bestPos.y < state.ArenaGround + 240f)
                {
                    hints.HasJumpTarget = true;
                    hints.JumpTargetPos = new Vector2(targetX, bestPos.y);
                }
            }
            else
            {
                hints.HasPreferredX = true;
                hints.PreferredX = -150f;
            }
        }
    }
}