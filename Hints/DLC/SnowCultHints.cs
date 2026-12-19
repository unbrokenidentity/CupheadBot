using UnityEngine;

namespace CupheadBot
{
    internal sealed class SnowCultHints : BossHintModule
    {
        private SnowCultLevelWizard _snowWizard;
        private SnowCultLevelYeti _snowYeti;
        private SnowCultLevelJackFrost _jackFrost;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _snowWizard = null;
            _snowYeti = null;
            _jackFrost = null;
        }

        public override void CacheComponents()
        {
            if (_snowWizard == null)
                _snowWizard = Object.FindObjectOfType<SnowCultLevelWizard>();
            if (_snowYeti == null)
                _snowYeti = Object.FindObjectOfType<SnowCultLevelYeti>();
            if (_jackFrost == null)
                _jackFrost = Object.FindObjectOfType<SnowCultLevelJackFrost>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_jackFrost != null && _jackFrost.gameObject.activeInHierarchy && !_jackFrost.dead)
            {
                hints.ForceFloorDangerous = true;
                if (state.Platforms.Count > 0 && state.PlayerPos.y < _jackFrost.transform.position.y - 260f)
                    hints.PreferHighPlatforms = true;
                return;
            }

            if (_snowWizard != null && !_snowWizard.dead &&
                _snowWizard.state == SnowCultLevelWizard.States.Whale)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _snowWizard.transform.position.x;
                hints.AvoidHalfWidth = 240f;
            }
            else if (_snowYeti != null && _snowYeti.gameObject.activeInHierarchy &&
                     _snowYeti.inBallForm && _snowYeti.state == SnowCultLevelYeti.States.Move)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _snowYeti.transform.position.x;
                hints.AvoidHalfWidth = 200f;
            }

            if (state.Platforms.Count > 0 && (!state.FloorIsDangerous || state.PlayerPos.y < 500f))
            {
                hints.PreferHighPlatforms = true;
            }
        }
    }
}