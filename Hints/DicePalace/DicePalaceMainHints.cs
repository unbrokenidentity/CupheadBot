using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceMainHints : BossHintModule
    {
        private static readonly FieldInfo _diceField =
            typeof(DicePalaceMainLevelGameManager).GetField("dice", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalaceMainLevelGameManager _gameManager;
        private DicePalaceMainLevelDice _dice;
        private Collider2D _diceCollider;
        private DicePalaceMainLevelKingDice _kingDice;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _gameManager = null;
            _dice = null;
            _diceCollider = null;
            _kingDice = null;
        }

        public override void CacheComponents()
        {
            if (_gameManager == null)
                _gameManager = Object.FindObjectOfType<DicePalaceMainLevelGameManager>();
            if (_gameManager != null && _dice == null && _diceField != null)
            {
                _dice = _diceField.GetValue(_gameManager) as DicePalaceMainLevelDice;
                if (_dice != null)
                    _diceCollider = _dice.GetComponent<Collider2D>();
            }
            if (_kingDice == null)
                _kingDice = Object.FindObjectOfType<DicePalaceMainLevelKingDice>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_dice != null && _dice.gameObject.activeInHierarchy && _dice.waitingToRoll &&
                (_diceCollider == null || _diceCollider.enabled))
            {
                Vector3 dicePos = _dice.transform.position;
                hints.HasPreferredX = true;
                hints.PreferredX = dicePos.x;
                hints.HasPendingParrySwitch = true;
                hints.PendingParrySwitchPos = dicePos;
                hints.HasJumpTarget = true;
                hints.JumpTargetPos = dicePos;
                return;
            }

            if (_kingDice != null && _kingDice.gameObject.activeInHierarchy && _kingDice.animator != null)
            {
                if (_kingDice.animator.GetBool("IsBattling"))
                {
                    if (_kingDice.animator.GetBool("IsAttacking"))
                    {
                        bool onLeft = _kingDice.animator.GetBool("OnLeftAttack");
                        hints.HasSafeBounds = true;
                        hints.SafeLeft = onLeft ? (state.ArenaLeft + 240f) : (state.ArenaLeft + 120f);
                        hints.SafeRight = onLeft ? (state.ArenaRight - 120f) : (state.ArenaRight - 240f);
                        hints.HasPreferredX = true;
                        hints.PreferredX = onLeft ? 120f : -120f;
                    }
                    else
                    {
                        hints.HasPreferredX = true;
                        hints.PreferredX = 0f;
                    }
                }
            }
        }
    }
}