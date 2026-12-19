using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceFlyingMemoryHints : BossHintModule
    {
        private static readonly FieldInfo _cardsField =
            typeof(DicePalaceFlyingMemoryLevelGameManager).GetField("cards", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _checkForFlippedField =
            typeof(DicePalaceFlyingMemoryLevelGameManager).GetField("checkForFlipped", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalaceFlyingMemoryLevelGameManager _gameManager;
        private DicePalaceFlyingMemoryLevelStuffedToy _stuffedToy;
        private Collider2D _toyCollider;
        private DicePalaceFlyingMemoryLevelCard[,] _cards;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _gameManager = null;
            _stuffedToy = null;
            _toyCollider = null;
            _cards = null;
        }

        public override void CacheComponents()
        {
            if (_gameManager == null)
                _gameManager = DicePalaceFlyingMemoryLevelGameManager.Instance;
            if (_gameManager != null && _cards == null && _cardsField != null)
                _cards = _cardsField.GetValue(_gameManager) as DicePalaceFlyingMemoryLevelCard[,];
            if (_stuffedToy == null)
            {
                _stuffedToy = Object.FindObjectOfType<DicePalaceFlyingMemoryLevelStuffedToy>();
                if (_stuffedToy != null)
                    _toyCollider = _stuffedToy.GetComponent<Collider2D>();
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_stuffedToy == null || !_stuffedToy.gameObject.activeInHierarchy) return;
            if (_toyCollider != null && !_toyCollider.enabled) return;

            bool checkForFlipped = _gameManager != null && _checkForFlippedField != null &&
                                   (bool)_checkForFlippedField.GetValue(_gameManager);

            if (checkForFlipped && _cards != null && _stuffedToy.state == DicePalaceFlyingMemoryLevelStuffedToy.State.Closed)
            {
                DicePalaceFlyingMemoryLevelCard targetCard = FindBestCardToParry(state);
                if (targetCard != null)
                {
                    Vector3 cardPos = targetCard.transform.position;
                    hints.HasPreferredX = true;
                    hints.PreferredX = cardPos.x;
                    hints.HasJumpTarget = true;
                    hints.JumpTargetPos = cardPos;
                    hints.HasPendingParrySwitch = true;
                    hints.PendingParrySwitchPos = cardPos;
                    return;
                }
            }

            hints.HasPreferredX = true;
            hints.PreferredX = -220f;
        }

        private DicePalaceFlyingMemoryLevelCard FindBestCardToParry(WorldState state)
        {
            int cols = _cards.GetLength(0);
            int rows = _cards.GetLength(1);
            DicePalaceFlyingMemoryLevelCard firstFlipped = null;

            for (int x = 0; x < cols; x++)
            {
                for (int y = 0; y < rows; y++)
                {
                    var c = _cards[x, y];
                    if (c != null && c.flippedUp && !c.permanentlyFlipped)
                    {
                        firstFlipped = c;
                        break;
                    }
                }
                if (firstFlipped != null) break;
            }

            if (firstFlipped != null)
            {
                for (int x = 0; x < cols; x++)
                {
                    for (int y = 0; y < rows; y++)
                    {
                        var c = _cards[x, y];
                        if (c == null || c == firstFlipped || c.permanentlyFlipped || c.flippedUp) continue;
                        if (c.card != firstFlipped.card) continue;

                        var col = c.GetComponent<Collider2D>();
                        if (col != null && col.enabled)
                            return c;
                    }
                }
                return null;
            }

            DicePalaceFlyingMemoryLevelCard nearest = null;
            float bestDist = float.MaxValue;
            Vector2 p = state.PlayerBounds.center;

            for (int x = 0; x < cols; x++)
            {
                for (int y = 0; y < rows; y++)
                {
                    var c = _cards[x, y];
                    if (c == null || c.permanentlyFlipped || c.flippedUp) continue;

                    var col = c.GetComponent<Collider2D>();
                    if (col == null || !col.enabled) continue;

                    float d = ((Vector2)c.transform.position - p).sqrMagnitude;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        nearest = c;
                    }
                }
            }
            return nearest;
        }
    }
}