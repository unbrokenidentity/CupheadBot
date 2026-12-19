using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class SnowCultHints : BossHintModule
    {
        private static readonly FieldInfo _pillarDelayField =
            typeof(SnowCultLevelIcePillar).GetField("timeToDelay", BindingFlags.Instance | BindingFlags.NonPublic);

        private SnowCultLevelWizard _snowWizard;
        private SnowCultLevelYeti _snowYeti;
        private SnowCultLevelJackFrost _jackFrost;
        private SnowCultLevelIcePillar[] _icePillars = new SnowCultLevelIcePillar[0];
        private readonly Dictionary<int, float> _pillarStartElapsed = new Dictionary<int, float>(16);

        public override int RefreshInterval => 25;

        public override int GetMaxRefreshCooldown()
        {
            if (_snowYeti != null && _snowYeti.gameObject.activeInHierarchy &&
                _snowYeti.state == SnowCultLevelYeti.States.IcePillar)
            {
                return 4;
            }
            return RefreshInterval;
        }

        public override void ClearRefs()
        {
            _snowWizard = null;
            _snowYeti = null;
            _jackFrost = null;
            _icePillars = new SnowCultLevelIcePillar[0];
            _pillarStartElapsed.Clear();
        }

        public override void CacheComponents()
        {
            if (_snowWizard == null)
                _snowWizard = Object.FindObjectOfType<SnowCultLevelWizard>();
            if (_snowYeti == null)
                _snowYeti = Object.FindObjectOfType<SnowCultLevelYeti>();
            if (_jackFrost == null)
                _jackFrost = Object.FindObjectOfType<SnowCultLevelJackFrost>();

            if (_snowYeti != null && _snowYeti.gameObject.activeInHierarchy)
                _icePillars = Object.FindObjectsOfType<SnowCultLevelIcePillar>();
            else if (_icePillars.Length > 0)
                _icePillars = new SnowCultLevelIcePillar[0];
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_jackFrost != null && _jackFrost.gameObject.activeInHierarchy && !_jackFrost.dead)
            {
                // The phase 3 pit only activates after the player climbs above -80f onto a platform
                if (state.PitY > -90000f || state.PlayerPos.y > -100f)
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
            else if (_snowYeti != null && _snowYeti.gameObject.activeInHierarchy)
            {
                hints.ClampHazardsToArena = true;

                if (_snowYeti.inBallForm && _snowYeti.state == SnowCultLevelYeti.States.Move)
                {
                    hints.HasAvoidColumn = true;
                    hints.AvoidX = _snowYeti.transform.position.x;
                    hints.AvoidHalfWidth = 200f;
                }

                for (int i = 0; i < _icePillars.Length; i++)
                {
                    if (IsPillarTelegraphingSoon(_icePillars[i], false, out float px))
                        hints.AddAvoidColumn(px, 55f);
                }
            }

            if (state.Platforms.Count > 0 && (!state.FloorIsDangerous || state.PlayerPos.y < 760f))
            {
                hints.PreferHighPlatforms = true;
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            if (_icePillars.Length == 0) return;

            for (int i = 0; i < _icePillars.Length; i++)
            {
                var p = _icePillars[i];
                if (!IsPillarTelegraphingSoon(p, true, out float px))
                    continue;

                Vector3 c = new Vector3(px, -151f, 0f);
                Vector3 sz = new Vector3(58f, 282f, 0f);
                var syn = new TrackedEntity
                {
                    InstanceId = p.gameObject.GetInstanceID() ^ 0x2E71B4,
                    RootInstanceId = p.gameObject.GetInstanceID(),
                    Name = "Syn_IcePillar",
                    Bounds = new Bounds(c, sz),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(syn);
                state.AllDebug.Add(syn);
            }
        }

        private bool IsPillarTelegraphingSoon(SnowCultLevelIcePillar p, bool advanceTimer, out float posX)
        {
            posX = 0f;
            if (p == null || !p.gameObject.activeInHierarchy) return false;

            int id = p.gameObject.GetInstanceID();
            var col = p.GetComponent<Collider2D>();
            if (col != null && col.enabled)
            {
                _pillarStartElapsed.Remove(id);
                return false;
            }

            if (p.animator == null) return false;
            var info = p.animator.GetCurrentAnimatorStateInfo(0);
            if (!info.IsName("IceBlade_StartA") && !info.IsName("IceBlade_StartB"))
            {
                _pillarStartElapsed.Remove(id);
                return false;
            }

            float delay = (_pillarDelayField != null) ? (float)_pillarDelayField.GetValue(p) : 0.4f;
            if (!_pillarStartElapsed.TryGetValue(id, out float elapsed))
                elapsed = 0f;

            if (advanceTimer)
            {
                elapsed += Mathf.Max(CupheadTime.FixedDelta, 0.008f);
                _pillarStartElapsed[id] = elapsed;
            }

            float remaining = delay - elapsed;
            if (remaining > 0.70f) return false;

            posX = p.transform.position.x;
            return true;
        }
    }
}