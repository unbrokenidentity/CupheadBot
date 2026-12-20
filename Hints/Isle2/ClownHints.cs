using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ClownHints : BossHintModule
    {
        private static readonly FieldInfo _notDashingField =
            typeof(ClownLevelClown).GetField("notDashing", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _coasterPropsField =
            typeof(ClownLevelCoaster).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);

        private ClownLevelClown _clown;
        private ClownLevelClownSwing _clownSwing;
        private ClownLevelCoaster _coaster;
        private Collider2D _coasterCollider;
        private float _prevClownX;
        private bool _hasPrevClownX;

        public override int RefreshInterval => 10;

        public override void ClearRefs()
        {
            _clown = null;
            _clownSwing = null;
            _coaster = null;
            _coasterCollider = null;
            _prevClownX = 0f;
            _hasPrevClownX = false;
        }

        public override void CacheComponents()
        {
            if (_clown == null) _clown = Object.FindObjectOfType<ClownLevelClown>();
            if (_clownSwing == null) _clownSwing = Object.FindObjectOfType<ClownLevelClownSwing>();

            if (_coaster == null)
            {
                _coaster = Object.FindObjectOfType<ClownLevelCoaster>();
                _coasterCollider = (_coaster != null) ? _coaster.GetComponent<Collider2D>() : null;
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            bool coasterActive = IsFrontCoasterActive() || HasCoasterInState(state);
            if (coasterActive)
                hints.DeferParrySwitches = true;

            if (IsSwingActive() && state.Platforms.Count > 0)
            {
                hints.PreferHighPlatforms = true;
                return;
            }

            if (TryGetHorseBody(state, out Vector2 horseCenter))
            {
                hints.HasPreferredX = true;
                hints.PreferredX = (horseCenter.x < 0f) ? 200f : -200f;
                if (coasterActive && horseCenter.y < 130f)
                    hints.AddAvoidColumn(horseCenter.x, 175f);
                return;
            }

            if (_clown != null && _clown.gameObject.activeInHierarchy &&
                _clown.state == ClownLevelClown.State.BumperCar &&
                _notDashingField != null && !(bool)_notDashingField.GetValue(_clown))
            {
                // Bumper car is preparing or executing its horizontal dash to +/-390
                hints.HasAvoidColumn = true;
                hints.AvoidX = _clown.transform.position.x;
                hints.AvoidHalfWidth = 140f;
            }
        }

        public override bool IsPlatformDying(WorldState state, TrackedEntity plat)
        {
            // During the swing phase, treat floor coaster cars as undesirable compared to elevated swings
            return IsSwingActive() && plat.Name.StartsWith("Clown_Coaster_");
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            bool inState = HasCoasterInState(state);
            if (!inState && !IsFrontCoasterActive())
                return;

            if (_coaster == null && inState)
            {
                _coaster = Object.FindObjectOfType<ClownLevelCoaster>();
                _coasterCollider = (_coaster != null) ? _coaster.GetComponent<Collider2D>() : null;
            }

            float coasterSpeed = GetCoasterSpeed(state);
            Vector2 coasterVel = new Vector2(-coasterSpeed, 0f);

            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name.StartsWith("Clown_Coaster_") || hz.Name == "NoseRoot")
                {
                    hz.Velocity = coasterVel;
                    hz.Acceleration = Vector2.zero;
                    hz.IsExactProjectile = true;
                    state.Hazards[i] = hz;
                }
            }

            for (int i = 0; i < state.Parryables.Count; i++)
            {
                var pr = state.Parryables[i];
                if (pr.Name == "NoseRoot")
                {
                    pr.Velocity = coasterVel;
                    pr.Acceleration = Vector2.zero;
                    state.Parryables[i] = pr;
                }
            }

            // Coaster cars are children of ClownLevelCoaster: standing ON top is safe,
            // but overlapping them from the ground triggers ClownLevelCoaster.OnCollisionPlayer
            float botY = state.ArenaGround - 30f;
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var pl = state.Platforms[i];
                if (!pl.Name.StartsWith("Clown_Coaster_"))
                    continue;

                pl.Velocity = coasterVel;
                pl.Acceleration = Vector2.zero;
                state.Platforms[i] = pl;

                if (pl.Name.StartsWith("Clown_Coaster_Dummy"))
                    continue;

                float topY = pl.Bounds.max.y - 6f;
                if (topY <= botY)
                    continue;

                float cy = (topY + botY) * 0.5f;
                float sy = Mathf.Max(20f, topY - botY);
                var syn = new TrackedEntity
                {
                    InstanceId = pl.InstanceId ^ 0x4C6F12,
                    RootInstanceId = pl.RootInstanceId,
                    Name = "Syn_CoasterBody",
                    Bounds = new Bounds(new Vector3(pl.Bounds.center.x, cy, 0f), new Vector3(pl.Bounds.size.x, sy, 0f)),
                    Velocity = coasterVel,
                    Acceleration = Vector2.zero,
                    IsExactProjectile = true,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(syn);
                state.AllDebug.Add(syn);
            }
        }

        public override void PostProcessEntities(WorldState state)
        {
            bool isBumperCar = _clown != null && _clown.gameObject.activeInHierarchy &&
                               _clown.state == ClownLevelClown.State.BumperCar;
            float rootVx = 0f;
            bool hasRootVx = false;
            bool activeDash = false;

            if (isBumperCar)
            {
                float cx = _clown.transform.position.x;
                float dt = Mathf.Max(Time.fixedDeltaTime, 0.008f);
                if (_hasPrevClownX)
                {
                    rootVx = (cx - _prevClownX) / dt;
                    hasRootVx = true;
                }
                _prevClownX = cx;
                _hasPrevClownX = true;

                bool notDashing = _notDashingField != null && (bool)_notDashingField.GetValue(_clown);
                bool windupOrEnd = _clown.animator != null &&
                                   (_clown.animator.GetCurrentAnimatorStateInfo(0).IsName("Dash_Start") ||
                                    _clown.animator.GetCurrentAnimatorStateInfo(0).IsName("Dash_End"));
                activeDash = !notDashing && !windupOrEnd && Mathf.Abs(rootVx) >= 600f;
            }
            else
            {
                _hasPrevClownX = false;
            }

            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (isBumperCar && hz.Name == "Clown")
                {
                    if (hasRootVx)
                        hz.Velocity = new Vector2(rootVx, 0f);
                    hz.Acceleration = Vector2.zero;

                    if (activeDash)
                    {
                        // Bumper car dashes horizontally until +/-390 (250px from arena edge)
                        hz.MaxVelPredictT = -1f;
                        hz.ClampToArenaX = true;
                        hz.ClampPadFromExtents = false;
                        hz.ClampPadX = -240f;
                    }
                    else
                    {
                        hz.MaxVelPredictT = 0.16f;
                        hz.MaxAccPredictT = 0.05f;
                    }
                    state.Hazards[i] = hz;
                }
                else if (hz.Name.Contains("Horseshoe"))
                {
                    hz.Acceleration = Vector2.zero;
                    hz.IsExactProjectile = true;
                    state.Hazards[i] = hz;
                }
            }
        }

        private bool IsSwingActive()
        {
            return _clownSwing != null &&
                   _clownSwing.gameObject.activeInHierarchy &&
                   _clownSwing.state != ClownLevelClownSwing.State.Intro &&
                   _clownSwing.state != ClownLevelClownSwing.State.Death;
        }

        private static bool TryGetHorseBody(WorldState state, out Vector2 center)
        {
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                if (state.Hazards[i].Name == "ClownHorseBody")
                {
                    center = state.Hazards[i].Bounds.center;
                    return true;
                }
            }
            center = Vector2.zero;
            return false;
        }

        private bool IsFrontCoasterActive()
        {
            return _coaster != null &&
                   _coaster.gameObject.activeInHierarchy &&
                   _coasterCollider != null &&
                   _coasterCollider.enabled;
        }

        private float GetCoasterSpeed(WorldState state)
        {
            if (_coaster != null && _coasterPropsField != null)
            {
                var props = _coasterPropsField.GetValue(_coaster) as LevelProperties.Clown.Coaster;
                if (props != null && props.coasterSpeed > 1f)
                    return props.coasterSpeed;
            }

            float sum = 0f;
            int count = 0;
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var pl = state.Platforms[i];
                if (pl.Name.StartsWith("Clown_Coaster_") && pl.Velocity.x < -50f)
                {
                    sum += -pl.Velocity.x;
                    count++;
                }
            }
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name.StartsWith("Clown_Coaster_Main") && hz.Velocity.x < -50f)
                {
                    sum += -hz.Velocity.x;
                    count++;
                }
            }
            return (count > 0) ? (sum / count) : 420f;
        }

        private static bool HasCoasterInState(WorldState state)
        {
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                if (state.Platforms[i].Name.StartsWith("Clown_Coaster_"))
                    return true;
            }
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var name = state.Hazards[i].Name;
                if (name.StartsWith("Clown_Coaster_") || name == "NoseRoot")
                    return true;
            }
            return false;
        }
    }
}