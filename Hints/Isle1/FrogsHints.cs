using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class FrogsHints : BossHintModule
    {
        private static readonly FieldInfo _handleField =
            typeof(FrogsLevelMorphed).GetField("handle", BindingFlags.Instance | BindingFlags.NonPublic);

        private FrogsLevelShort _short;
        private FrogsLevelMorphed _morphed;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _short = null;
            _morphed = null;
        }

        public override void CacheComponents()
        {
            if (_short == null) _short = Object.FindObjectOfType<FrogsLevelShort>();
            if (_morphed == null) _morphed = FrogsLevelMorphed.Current;
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_morphed != null && _morphed.gameObject.activeInHierarchy)
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 40f;
                hints.SafeRight = 140f;

                var handle = _handleField?.GetValue(_morphed) as FrogsLevelMorphedSwitch;
                if (handle != null && handle.enabled && _morphed.switchRoot != null)
                {
                    // Pull toward the slot machine lever so the bot parries it to start the damage window
                    hints.HasPreferredX = true;
                    hints.PreferredX = _morphed.switchRoot.position.x;
                    hints.HasJumpTarget = true;
                    hints.JumpTargetPos = _morphed.switchRoot.position;
                }
                else
                {
                    hints.HasPreferredX = true;
                    hints.PreferredX = -260f;
                }
                return;
            }

            if (_short != null && _short.gameObject.activeInHierarchy &&
                _short.state == FrogsLevelShort.State.Roll)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _short.transform.position.x;
                hints.AvoidHalfWidth = 160f;
            }
        }
    }
}