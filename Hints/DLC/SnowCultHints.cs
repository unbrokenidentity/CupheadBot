using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class SnowCultHints : BossHintModule
    {
        private static readonly FieldInfo _pillarDelayField =
            typeof(SnowCultLevelIcePillar).GetField("timeToDelay", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _yetiBallField =
            typeof(SnowCultLevelYeti).GetField("ball", BindingFlags.Instance | BindingFlags.NonPublic);

        private SnowCultLevelWizard _snowWizard;
        private SnowCultLevelYeti _snowYeti;
        private GameObject _yetiBall;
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
            _yetiBall = null;
            _jackFrost = null;
            _icePillars = new SnowCultLevelIcePillar[0];
            _pillarStartElapsed.Clear();
        }

        public override void CacheComponents()
        {
            if (_snowWizard == null)
                _snowWizard = Object.FindObjectOfType<SnowCultLevelWizard>();
            if (_snowYeti == null)
            {
                _snowYeti = Object.FindObjectOfType<SnowCultLevelYeti>();
                if (_snowYeti != null && _yetiBallField != null)
                    _yetiBall = _yetiBallField.GetValue(_snowYeti) as GameObject;
            }
            if (_jackFrost == null)
                _jackFrost = Object.FindObjectOfType<SnowCultLevelJackFrost>();

            if (_snowYeti != null && _snowYeti.gameObject.activeInHierarchy)
                _icePillars = Object.FindObjectsOfType<SnowCultLevelIcePillar>();
            else if (_icePillars.Length > 0)
                _icePillars = new SnowCultLevelIcePillar[0];
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            bool wizardAlive = _snowWizard != null && _snowWizard.gameObject.activeInHierarchy && !_snowWizard.dead;
            bool yetiAlive = _snowYeti != null && _snowYeti.gameObject.activeInHierarchy;

            if (!wizardAlive && !yetiAlive &&
                _jackFrost != null && _jackFrost.gameObject.activeInHierarchy && !_jackFrost.dead)
            {
                // The phase 3 pit only activates after the player climbs above -80f onto a platform
                if (state.PitY > -90000f || state.PlayerPos.y > -100f)
                    hints.ForceFloorDangerous = true;

                if (state.Platforms.Count > 0 && state.PlayerPos.y < _jackFrost.transform.position.y - 260f)
                    hints.PreferHighPlatforms = true;
                return;
            }

            if (wizardAlive && _snowWizard.state == SnowCultLevelWizard.States.Whale)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _snowWizard.transform.position.x;
                hints.AvoidHalfWidth = 305f;
            }
            else if (yetiAlive)
            {
                hints.ClampHazardsToArena = true;

                if (_snowYeti.inBallForm && _snowYeti.state == SnowCultLevelYeti.States.Move)
                {
                    hints.HasAvoidColumn = true;
                    hints.AvoidX = _snowYeti.transform.position.x;
                    hints.AvoidHalfWidth = 200f;

                    bool isDashAnim = false;
                    if (_snowYeti.animator != null)
                    {
                        var info0 = _snowYeti.animator.GetCurrentAnimatorStateInfo(0);
                        var info1 = (_snowYeti.animator.layerCount > 1)
                            ? _snowYeti.animator.GetCurrentAnimatorStateInfo(1)
                            : default(AnimatorStateInfo);
                        isDashAnim = info0.IsName("Dash") || info1.IsName("DashBall");
                    }

                    if (isDashAnim && state.PlayerPos.y < state.ArenaGround + 180f)
                    {
                        hints.HasJumpTarget = true;
                        hints.JumpTargetPos = new Vector2(state.PlayerPos.x, state.ArenaGround + 245f);
                    }
                }

                for (int i = 0; i < _icePillars.Length; i++)
                {
                    if (IsPillarTelegraphingSoon(_icePillars[i], false, out float px, out _))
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
            // Wizard Whale drops a 490x300 hitbox below Wizard; inject warning once Wizard drops to y <= 220
            if (_snowWizard != null && _snowWizard.gameObject.activeInHierarchy && !_snowWizard.dead &&
                _snowWizard.state == SnowCultLevelWizard.States.Whale && _snowWizard.transform.position.y <= 220f)
            {
                bool alreadyActive = false;
                for (int i = 0; i < state.Hazards.Count; i++)
                {
                    if (state.Hazards[i].Name == "WhaleCollision")
                    {
                        alreadyActive = true;
                        break;
                    }
                }

                if (!alreadyActive)
                {
                    Vector3 c = new Vector3(_snowWizard.transform.position.x, -150f, 0f);
                    Vector3 sz = new Vector3(496f, 304f, 0f);
                    var whaleSyn = new TrackedEntity
                    {
                        InstanceId = _snowWizard.gameObject.GetInstanceID() ^ 0x6D12A9,
                        RootInstanceId = _snowWizard.gameObject.GetInstanceID(),
                        Name = "Syn_WhaleDrop",
                        Bounds = new Bounds(c, sz),
                        Velocity = Vector2.zero,
                        Acceleration = Vector2.zero,
                        ActiveFromDelay = 0.35f,
                        IsHazard = true,
                        IsSynthetic = true
                    };
                    state.Hazards.Add(whaleSyn);
                    state.AllDebug.Add(whaleSyn);
                }
            }

            if (_icePillars.Length == 0) return;

            for (int i = 0; i < _icePillars.Length; i++)
            {
                var p = _icePillars[i];
                if (!IsPillarTelegraphingSoon(p, true, out float px, out float activeDelay))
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
                    ActiveFromDelay = activeDelay,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(syn);
                state.AllDebug.Add(syn);
            }
        }

        public override void PostProcessEntities(WorldState state)
        {
            bool yetiBallActive = _snowYeti != null && _snowYeti.gameObject.activeInHierarchy &&
                                  _yetiBall != null && _yetiBall.activeInHierarchy && _snowYeti.animator != null &&
                                  _snowYeti.animator.layerCount > 1 && _snowYeti.animator.GetCurrentAnimatorStateInfo(1).IsName("DashBall");

            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name == "Ball")
                {
                    if (yetiBallActive && hz.Velocity.sqrMagnitude < 100f)
                        hz.Velocity = new Vector2(hz.Bounds.center.x >= 0f ? -1772f : 1772f, 0f);

                    if (Mathf.Abs(hz.Velocity.x) >= 600f || Mathf.Abs(hz.Velocity.y) >= 600f)
                    {
                        hz.MaxVelPredictT = -1f;
                        hz.MaxAccPredictT = -1f;
                        hz.ClampToArenaX = false;
                    }
                    state.Hazards[i] = hz;
                }
            }
        }

        private bool IsPillarTelegraphingSoon(SnowCultLevelIcePillar p, bool advanceTimer, out float posX, out float activeDelay)
        {
            posX = 0f;
            activeDelay = 0f;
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

            if (advanceTimer && !CupheadTime.IsPaused())
            {
                elapsed += CupheadTime.FixedDelta;
                _pillarStartElapsed[id] = elapsed;
            }

            float remaining = delay - elapsed;
            if (remaining > 0.70f) return false;

            posX = p.transform.position.x;
            activeDelay = Mathf.Max(0f, remaining);
            return true;
        }
    }
}