using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal static class PlayerScanner
    {
        private static readonly FieldInfo _velMgrField = typeof(LevelPlayerMotor).GetField("velocityManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _jmpMgrField = typeof(LevelPlayerMotor).GetField("jumpManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _dshMgrField = typeof(LevelPlayerMotor).GetField("dashManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _hitMgrField = typeof(LevelPlayerMotor).GetField("hitManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _allowInputField = typeof(LevelPlayerMotor).GetField("allowInput", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _groundBufInputField = typeof(LevelPlayerMotor).GetField("bufferedInput", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _groundBufTimerField = typeof(LevelPlayerMotor).GetField("timeSinceInputBuffered", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _dashParryCooldownField = typeof(LevelPlayerMotor.DashManager).GetField("chaliceParryCoolDown", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _dashParryCooldownTimerField = typeof(LevelPlayerMotor.DashManager).GetField("chaliceParryCoolDownTimer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _curWeaponField = typeof(LevelPlayerWeaponManager).GetField("currentWeapon", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _weaponExField = typeof(LevelPlayerWeaponManager).GetField("ex", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _exFiringField = typeof(LevelPlayerWeaponManager.ExState).GetField("firing", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo _exAirAbleField = typeof(LevelPlayerWeaponManager.ExState).GetField("airAble", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly FieldInfo _planePosField = typeof(PlanePlayerMotor).GetField("pos", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeExternalForcesField = typeof(PlanePlayerMotor).GetField("externalForces", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeBufInputField = typeof(PlanePlayerMotor).GetField("bufferedInput", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeBufTimerField = typeof(PlanePlayerMotor).GetField("timeSinceInputBuffered", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly List<string> _reflectionWarnings = new List<string>(32);
        private static bool _reflectionChecked = false;

        public static List<string> GetReflectionWarnings()
        {
            if (!_reflectionChecked)
            {
                _reflectionChecked = true;
                foreach (var f in typeof(PlayerScanner).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
                {
                    if (f.FieldType == typeof(FieldInfo) && f.GetValue(null) == null)
                        _reflectionWarnings.Add("Null FieldInfo: " + f.Name);
                }
            }
            return _reflectionWarnings;
        }
        private static readonly FieldInfo _planeDmgStunField = typeof(PlanePlayerMotor).GetField("damageStun", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeShrinkCooldownField = typeof(PlanePlayerAnimationController).GetField("shrinkCooldownTimeLeft", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeCurWeaponField = typeof(PlanePlayerWeaponManager).GetField("currentWeapon", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeParryTimeField = typeof(PlanePlayerParryController).GetField("timeSinceParry", BindingFlags.Instance | BindingFlags.NonPublic);

        private static Level _cachedLevel;
        private static LevelPit[] _cachedPits = new LevelPit[0];
        private static GameObject _cachedGroundObj;
        private static int _pitRefreshCooldown = 0;

        // Cached level-properties reflection for generic boss phase extraction
        private static FieldInfo _levelPropsField;
        private static PropertyInfo _propsCurStateProp;
        private static FieldInfo _stateNameField;
        private static readonly Dictionary<int, string> _bossStateNameCache = new Dictionary<int, string>(16);

        public static bool ScanArenaAndPlayer(WorldState state, out bool levelChanged)
        {
            levelChanged = false;
            var level = Level.Current;
            var cam = CupheadLevelCamera.Current;

            if (level == null || cam == null)
            {
                state.InLevel = false;
                _cachedLevel = null;
                return false;
            }

            if (level != _cachedLevel)
            {
                _cachedLevel = level;
                _cachedPits = UnityEngine.Object.FindObjectsOfType<LevelPit>();
                _cachedGroundObj = GameObject.Find("Level_Ground");
                _pitRefreshCooldown = 20;
                CacheLevelBossStateReflection(level);
                levelChanged = true;
            }

            state.InLevel = true;
            state.Started = level.Started;
            state.Mode = level.playerMode;
            state.IsChessBoss = Level.IsChessBoss;

            Rect camBounds = cam.Bounds;
            state.CameraBounds = camBounds;
            state.CameraRotates = level.CameraRotates;
            state.CameraRotationZ = Camera.main != null ? Camera.main.transform.rotation.eulerAngles.z : 0f;

            state.ArenaLeft = Mathf.Max(level.Left, camBounds.xMin);
            state.ArenaRight = Mathf.Min(level.Right, camBounds.xMax);
            state.ArenaGround = level.Ground;
            state.ArenaCeiling = level.Ceiling;

            state.PitY = FindHighestActivePitY();
            if (state.PitY <= -90000f)
            {
                if (_pitRefreshCooldown <= 0)
                {
                    _pitRefreshCooldown = 20;
                    _cachedPits = UnityEngine.Object.FindObjectsOfType<LevelPit>();
                    state.PitY = FindHighestActivePitY();
                }
                else
                {
                    _pitRefreshCooldown--;
                }
            }

            if (level.timeline != null)
            {
                state.BossMaxHP = level.timeline.health;
                state.BossRemainingHP = Mathf.Max(0f, level.timeline.health - level.timeline.damage);
            }
            else
            {
                state.BossMaxHP = 0f;
                state.BossRemainingHP = 0f;
            }

            state.BossStateName = ReadBossStateName(level);

            ScanPlayer(state);
            return true;
        }

        private static void CacheLevelBossStateReflection(Level level)
        {
            _bossStateNameCache.Clear();
            _levelPropsField = null;
            _propsCurStateProp = null;
            _stateNameField = null;
            if (level == null) return;

            Type t = level.GetType();
            while (t != null && t != typeof(Level) && t != typeof(object))
            {
                var f = t.GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f != null)
                {
                    _levelPropsField = f;
                    _propsCurStateProp = f.FieldType.GetProperty("CurrentState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.FlattenHierarchy);
                    if (_propsCurStateProp != null)
                        _stateNameField = _propsCurStateProp.PropertyType.GetField("stateName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.FlattenHierarchy);
                    break;
                }
                t = t.BaseType;
            }
        }

        private static string ReadBossStateName(Level level)
        {
            if (_levelPropsField == null || _propsCurStateProp == null || _stateNameField == null)
                return string.Empty;

            try
            {
                object props = _levelPropsField.GetValue(level);
                if (props == null) return string.Empty;
                object curState = _propsCurStateProp.GetValue(props, null);
                if (curState == null) return string.Empty;
                object nameObj = _stateNameField.GetValue(curState);
                if (nameObj == null) return string.Empty;

                int key = Convert.ToInt32(nameObj);
                if (!_bossStateNameCache.TryGetValue(key, out string cached))
                {
                    cached = nameObj.ToString();
                    _bossStateNameCache[key] = cached;
                }
                return cached;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static float FindHighestActivePitY()
        {
            float highest = -99999f;
            for (int i = 0; i < _cachedPits.Length; i++)
            {
                if (_cachedPits[i] != null && _cachedPits[i].gameObject.activeInHierarchy)
                {
                    float y = _cachedPits[i].transform.position.y + _cachedPits[i].ExtraOffset;
                    if (y > highest) highest = y;
                }
            }
            return highest;
        }

        public static bool IsNamedGroundActive()
        {
            return _cachedGroundObj != null && _cachedGroundObj.activeInHierarchy;
        }

        private static void ScanPlayer(WorldState state)
        {
            var player = PlayerManager.GetPlayer(PlayerId.PlayerOne);
            if (player == null) return;
            if (player.IsDead)
            {
                if (player.stats != null)
                {
                    state.PlayerHP = player.stats.Health;
                    state.PlayerMaxHP = player.stats.HealthMax;
                }
                state.CanTakeDamage = false;
                return;
            }

            state.PlayerPos = player.transform.position;
            state.FacingDir = player.transform.localScale.x >= 0f ? 1f : -1f;
            if (player.collider != null)
                state.PlayerBounds = player.collider.bounds;

            if (player.stats != null)
            {
                state.PlayerHP = player.stats.Health;
                state.PlayerMaxHP = player.stats.HealthMax;
                state.SuperMeter = player.stats.SuperMeter;
                state.IsChalice = player.stats.isChalice;
                state.ChaliceShieldOn = player.stats.ChaliceShieldOn;
                state.ControlsReversed = player.stats.ReverseTime > 0f;
                state.PlaneIsStoned = player.stats.StoneTime > 0f;
                state.CurseCharmLevel = player.stats.CurseCharmLevel;

                var loadout = player.stats.Loadout;
                state.PrimaryWeapon = loadout.primaryWeapon;
                state.SecondaryWeapon = loadout.secondaryWeapon;
                state.EquippedSuper = loadout.super;
                state.EquippedCharm = loadout.charm;

                state.HasSmokeDash = !Level.IsChessBoss &&
                    (loadout.charm == Charm.charm_smoke_dash || player.stats.CurseSmokeDash);
                state.HasFloatCharm = !Level.IsChessBoss && loadout.charm == Charm.charm_float;
            }

            state.CanTakeDamage = player.CanTakeDamage;
            state.IsPostHitInvuln = player.damageReceiver != null &&
                                    player.damageReceiver.state != PlayerDamageReceiver.State.Vulnerable;

            state.MotorBufferedInputId = -1;
            state.MotorBufferedTimer = 0.134f;
            state.MotorAllowInput = true;
            state.WeaponIsShooting = false;
            state.WeaponExFiring = false;
            state.WeaponExAirAble = true;
            state.GroundForceX = 0f;
            state.AirForceX = 0f;
            state.PlaneDamageStun = false;
            state.ColliderStateName = "None";
            state.ParryControllerStateName = "None";
            state.BufferedInputName = "None";
            state.BufferTimer = 99f;

            var lp = player as LevelPlayerController;
            if (lp != null && lp.motor != null)
            {
                var m = lp.motor;
                state.Grounded = m.Grounded;
                state.Dashing = m.Dashing;
                state.Ducking = m.Ducking;
                state.GravityReversed = m.GravityReversed;
                state.ChaliceDoubleJumped = m.ChaliceDoubleJumped;
                state.IsChaliceDuckDash = m.ChaliceDuckDashed;
                state.JumpState = m.JumpState;
                state.DashState = m.DashState;
                state.DashDir = m.DashDirection;

                state.MotorAllowInput = _allowInputField == null || (bool)_allowInputField.GetValue(m);
                if (_groundBufTimerField != null)
                    state.MotorBufferedTimer = (float)_groundBufTimerField.GetValue(m);
                if (_groundBufInputField != null && state.MotorBufferedTimer < LevelPlayerMotor.INPUT_BUFFER_TIME)
                    state.MotorBufferedInputId = Convert.ToInt32(_groundBufInputField.GetValue(m));

                var hm = _hitMgrField?.GetValue(m) as LevelPlayerMotor.HitManager;
                state.GroundHitState = hm != null ? hm.state : LevelPlayerMotor.HitManager.State.Inactive;

                var vm = _velMgrField?.GetValue(m) as LevelPlayerMotor.VelocityManager;
                if (vm != null)
                {
                    state.VelYNorm = vm.y;
                    state.GroundForceX = vm.GroundForce;
                    state.AirForceX = vm.AirForce;
                }

                var jm = _jmpMgrField?.GetValue(m) as LevelPlayerMotor.JumpManager;
                if (jm != null)
                {
                    state.JumpHoldTimer = jm.timer;
                    state.FloatTimer = jm.floatTimer;
                    state.TimeInAir = jm.timeInAir;
                }

                var dm = _dshMgrField?.GetValue(m) as LevelPlayerMotor.DashManager;
                if (dm != null)
                {
                    state.DashTimer = dm.timer;
                    state.TimeSinceGroundDash = dm.timeSinceGroundDash;
                    state.ChaliceParryCooldown = _dashParryCooldownField != null && (bool)_dashParryCooldownField.GetValue(dm);
                    state.ChaliceParryCooldownTimer = _dashParryCooldownTimerField != null ? (float)_dashParryCooldownTimerField.GetValue(dm) : 0f;
                }

                if (lp.colliderManager != null)
                {
                    state.GroundColliderState = lp.colliderManager.state;
                    state.ColliderStateName = lp.colliderManager.state.ToString();
                }
                else
                {
                    state.ColliderStateName = "None";
                }

                if (lp.parryController != null)
                {
                    state.GroundParryControllerState = lp.parryController.State;
                    state.ParryAttackUsed = lp.parryController.AttackParryUsed;
                    state.ParryControllerStateName = lp.parryController.State.ToString();
                }
                else
                {
                    state.ParryControllerStateName = "None";
                }

                object groundBufVal = _groundBufInputField != null ? _groundBufInputField.GetValue(m) : null;
                state.BufferedInputName = groundBufVal != null ? groundBufVal.ToString() : "None";
                state.BufferTimer = _groundBufTimerField != null ? (float)_groundBufTimerField.GetValue(m) : 99f;

                if (lp.weaponManager != null)
                {
                    state.WeaponIsShooting = lp.weaponManager.IsShooting;
                    if (_curWeaponField != null)
                        state.CurrentWeapon = (Weapon)_curWeaponField.GetValue(lp.weaponManager);
                    var exState = _weaponExField?.GetValue(lp.weaponManager) as LevelPlayerWeaponManager.ExState;
                    if (exState != null)
                    {
                        state.WeaponExFiring = _exFiringField != null && (bool)_exFiringField.GetValue(exState);
                        state.WeaponExAirAble = _exAirAbleField == null || (bool)_exAirAbleField.GetValue(exState);
                    }
                }
            }

            var pp = player as PlanePlayerController;
            if (pp != null && pp.motor != null)
            {
                state.PlaneShrunk = pp.Shrunk;
                state.PlaneWeaponBusy = pp.WeaponBusy;
                state.PlaneParrying = pp.Parrying;

                var pCol = pp.GetComponent<PlanePlayerColliderManager>();
                if (pCol != null)
                {
                    state.PlaneColliderState = pCol.state;
                    state.ColliderStateName = pCol.state.ToString();
                }
                else
                {
                    state.ColliderStateName = "None";
                }

                if (pp.animationController != null)
                {
                    state.PlaneShrinking = pp.animationController.Shrinking;
                    state.PlaneShrinkState = pp.animationController.ShrinkState;
                    state.PlaneShrinkCooldown = (_planeShrinkCooldownField != null)
                        ? Mathf.Max(0f, (float)_planeShrinkCooldownField.GetValue(pp.animationController))
                        : 0f;
                }

                if (pp.weaponManager != null)
                {
                    state.WeaponIsShooting = pp.weaponManager.IsShooting;
                    if (_planeCurWeaponField != null)
                        state.PlaneWeapon = (Weapon)_planeCurWeaponField.GetValue(pp.weaponManager);
                    else
                        state.PlaneWeapon = Weapon.plane_weapon_peashot;
                }

                state.PlaneCanSwitchToBomb = PlayerData.Data != null &&
                    (PlayerData.Data.IsUnlocked(PlayerId.PlayerOne, Weapon.plane_weapon_bomb) || Level.IsTowerOfPower);

                if (pp.parryController != null)
                {
                    state.PlaneParryState = pp.parryController.State;
                    state.ParryAttackUsed = pp.parryController.AttackParryUsed;
                    state.ParryControllerStateName = pp.parryController.State.ToString();
                    state.PlaneParryCooldown = (_planeParryTimeField != null && pp.parryController.State == PlanePlayerParryController.ParryState.Cooldown)
                        ? Mathf.Max(0f, PlanePlayerParryController.COOLDOWN_DURATION - (float)_planeParryTimeField.GetValue(pp.parryController))
                        : 0f;
                }
                else
                {
                    state.ParryControllerStateName = "None";
                }

                object planeBufVal = _planeBufInputField != null ? _planeBufInputField.GetValue(pp.motor) : null;
                state.BufferedInputName = planeBufVal != null ? planeBufVal.ToString() : "None";

                if (_planeBufTimerField != null)
                    state.MotorBufferedTimer = (float)_planeBufTimerField.GetValue(pp.motor);
                state.BufferTimer = _planeBufTimerField != null ? (float)_planeBufTimerField.GetValue(pp.motor) : 99f;
                if (_planeBufInputField != null && state.MotorBufferedTimer < 0.134f)
                    state.MotorBufferedInputId = Convert.ToInt32(_planeBufInputField.GetValue(pp.motor));
                state.PlaneDamageStun = _planeDmgStunField != null && (bool)_planeDmgStunField.GetValue(pp.motor);

                object posObj = _planePosField?.GetValue(pp.motor);
                state.PlaneTargetPos = (posObj is Vector2) ? (Vector2)posObj : state.PlayerPos;

                Vector2 extForce = Vector2.zero;
                var forces = _planeExternalForcesField?.GetValue(pp.motor) as List<PlanePlayerMotor.Force>;
                if (forces != null)
                {
                    for (int i = 0; i < forces.Count; i++)
                    {
                        var f = forces[i];
                        if (f != null && f.enabled)
                            extForce += f.force;
                    }
                }
                state.PlaneExternalForce = extForce;
            }
        }
    }
}