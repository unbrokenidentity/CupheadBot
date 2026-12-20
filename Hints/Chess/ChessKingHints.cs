using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ChessKingHints : BossHintModule
    {
        private static readonly FieldInfo _challengeField =
            typeof(ChessKingLevelKing).GetField("challengeActivated", BindingFlags.Instance | BindingFlags.NonPublic);

        private ChessKingLevelKing _king;

        public override void ClearRefs()
        {
            _king = null;
        }

        public override void CacheComponents()
        {
            if (_king == null)
                _king = Object.FindObjectOfType<ChessKingLevelKing>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_king == null) return;

            bool challengeActive = _challengeField != null && (bool)_challengeField.GetValue(_king);
            if (challengeActive)
            {
                // Touching the floor after starting the parry chain fails the trial and triggers an attack
                hints.ForceFloorDangerous = true;
                hints.FloorTouchIsHazard = true;
            }

            if (state.Parryables.Count > 0)
            {
                // Prefer active ParryPoint switches first, then king himself once he becomes parryable
                Vector2 target = state.Parryables[0].Bounds.center;
                bool foundSwitch = false;
                for (int i = 0; i < state.Parryables.Count; i++)
                {
                    if (state.Parryables[i].IsParrySwitch)
                    {
                        target = state.Parryables[i].Bounds.center;
                        foundSwitch = true;
                        break;
                    }
                }

                if (!foundSwitch && _king.GOT_PARRIED)
                    return;

                hints.HasPreferredX = true;
                hints.PreferredX = target.x;
                hints.HasPendingParrySwitch = true;
                hints.PendingParrySwitchPos = target;
                hints.HasJumpTarget = true;
                hints.JumpTargetPos = target;
            }
            else if (!challengeActive)
            {
                hints.HasPreferredX = true;
                hints.PreferredX = 0f;
            }
        }
    }
}