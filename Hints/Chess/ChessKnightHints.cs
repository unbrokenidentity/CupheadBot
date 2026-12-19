using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ChessKnightHints : BossHintModule
    {
        private static readonly FieldInfo _pinkField =
            typeof(ChessKnightLevelKnight).GetField("pink", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _facingLeftField =
            typeof(ChessKnightLevelKnight).GetField("facingLeft", BindingFlags.Instance | BindingFlags.NonPublic);

        private ChessKnightLevelKnight _knight;
        private ParrySwitch _pinkSwitch;

        public override void ClearRefs()
        {
            _knight = null;
            _pinkSwitch = null;
        }

        public override void CacheComponents()
        {
            if (_knight == null)
            {
                _knight = Object.FindObjectOfType<ChessKnightLevelKnight>();
                if (_knight != null && _pinkField != null)
                    _pinkSwitch = _pinkField.GetValue(_knight) as ParrySwitch;
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_knight == null || _knight.state == ChessKnightLevelKnight.State.Death)
                return;

            float kx = _knight.transform.position.x;
            bool facingLeft = (_facingLeftField != null)
                ? (bool)_facingLeftField.GetValue(_knight)
                : (_knight.transform.localScale.x > 0f);
            float faceDir = facingLeft ? -1f : 1f;

            if (_knight.state == ChessKnightLevelKnight.State.Long)
            {
                // Avoid dash lane in front of the knight and reposition behind or far away
                hints.HasAvoidColumn = true;
                hints.AvoidX = kx + faceDir * 220f;
                hints.AvoidHalfWidth = 230f;

                hints.HasPreferredX = true;
                hints.PreferredX = Mathf.Clamp(kx - faceDir * 220f, state.ArenaLeft + 150f, state.ArenaRight - 150f);
                return;
            }

            if (_knight.state == ChessKnightLevelKnight.State.Short)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = kx + faceDir * 150f;
                hints.AvoidHalfWidth = 170f;

                hints.HasPreferredX = true;
                hints.PreferredX = Mathf.Clamp(kx - faceDir * 230f, state.ArenaLeft + 150f, state.ArenaRight - 150f);
                return;
            }

            if (_knight.state == ChessKnightLevelKnight.State.Up)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = kx;
                hints.AvoidHalfWidth = 180f;

                hints.HasPreferredX = true;
                hints.PreferredX = Mathf.Clamp((kx >= 0f) ? (kx - 280f) : (kx + 280f), state.ArenaLeft + 150f, state.ArenaRight - 150f);
                return;
            }

            if (_pinkSwitch != null && _pinkSwitch.gameObject.activeInHierarchy && _pinkSwitch.IsParryable)
            {
                hints.HasPreferredX = true;
                hints.PreferredX = _pinkSwitch.transform.position.x;
                hints.HasJumpTarget = true;
                hints.JumpTargetPos = _pinkSwitch.transform.position;
            }
            else
            {
                // Wait at safe spacing while parry plume is on cooldown
                hints.HasPreferredX = true;
                hints.PreferredX = (kx >= 0f) ? -250f : 250f;
            }
        }
    }
}