using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ChessQueenHints : BossHintModule
    {
        private static readonly FieldInfo _deadField =
            typeof(ChessQueenLevelQueen).GetField("dead", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _barrelField =
            typeof(ChessQueenLevelCannon).GetField("barrelTransform", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _spawnPointField =
            typeof(ChessQueenLevelCannon).GetField("bulletSpawnPoint", BindingFlags.Instance | BindingFlags.NonPublic);

        private ChessQueenLevelQueen _queen;
        private ChessQueenLevelCannon[] _cannons = new ChessQueenLevelCannon[0];

        public override void ClearRefs()
        {
            _queen = null;
            _cannons = new ChessQueenLevelCannon[0];
        }

        public override void CacheComponents()
        {
            if (_queen == null)
                _queen = Object.FindObjectOfType<ChessQueenLevelQueen>();
            if (_cannons.Length == 0)
                _cannons = Object.FindObjectsOfType<ChessQueenLevelCannon>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_queen == null) return;
            if (_deadField != null && (bool)_deadField.GetValue(_queen)) return;

            if (_queen.activeLightning != null && !_queen.activeLightning.isGone)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _queen.activeLightning.transform.position.x;
                hints.AvoidHalfWidth = 145f;
            }
            else if (_queen.state == ChessQueenLevelQueen.States.Lightning)
            {
                // Avoid sitting stationary under queen during lightning anticipation
                hints.HasAvoidColumn = true;
                hints.AvoidX = _queen.transform.position.x;
                hints.AvoidHalfWidth = 110f;
            }

            ChessQueenLevelCannon activeCannon = null;
            for (int i = 0; i < _cannons.Length; i++)
            {
                if (_cannons[i] != null && _cannons[i].IsActive)
                {
                    activeCannon = _cannons[i];
                    break;
                }
            }

            if (activeCannon == null) return;

            hints.HasPreferredX = true;
            hints.PreferredX = activeCannon.transform.position.x;

            // Only fire the active cannon when its barrel is aimed close enough to hit queen
            var barrel = _barrelField?.GetValue(activeCannon) as Transform;
            var spawnPt = _spawnPointField?.GetValue(activeCannon) as Transform;
            if (barrel != null && spawnPt != null && barrel.up.y > 0.15f)
            {
                float dy = _queen.transform.position.y - spawnPt.position.y;
                float hitX = spawnPt.position.x + (barrel.up.x / barrel.up.y) * dy;
                float aimErr = Mathf.Abs(hitX - _queen.transform.position.x);

                if (aimErr < 170f)
                {
                    hints.DeferParrySwitches = false;
                    hints.HasJumpTarget = true;
                    hints.JumpTargetPos = activeCannon.transform.position;
                }
                else
                {
                    hints.DeferParrySwitches = true;
                }
            }
        }
    }
}