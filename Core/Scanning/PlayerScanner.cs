using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal static class PlayerScanner
    {
        private static readonly FieldInfo _velMgrField = typeof(LevelPlayerMotor).GetField("velocityManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _jmpMgrField = typeof(LevelPlayerMotor).GetField("jumpManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _dshMgrField = typeof(LevelPlayerMotor).GetField("dashManager", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _curWeaponField = typeof(LevelPlayerWeaponManager).GetField("currentWeapon", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planePosField = typeof(PlanePlayerMotor).GetField("pos", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeShrinkCooldownField = typeof(PlanePlayerAnimationController).GetField("shrinkCooldownTimeLeft", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeCurWeaponField = typeof(PlanePlayerWeaponManager).GetField("currentWeapon", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _planeParryTimeField = typeof(PlanePlayerParryController).GetField("timeSinceParry", BindingFlags.Instance | BindingFlags.NonPublic);

        private static Level _cachedLevel;
        private static LevelPit[] _cachedPits = new LevelPit[0];
        private static GameObject _cachedGroundObj;
        private static int _pitRefreshCooldown = 0;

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
                levelChanged = true;
            }

            state.InLevel = true;
            state.Started = level.Started;
            state.Mode = level.playerMode;
            state.IsChessBoss = Level.IsChessBoss;

            Rect camBounds = cam.Bounds;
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

            ScanPlayer(state);
            return true;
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
            if (player == null || player.IsDead) return;

            state.PlayerPos = player.transform.position;
            if (player.collider != null)
                state.PlayerBounds = player.collider.bounds;

            if (player.stats != null)
            {
                state.PlayerHP = player.stats.Health;
                state.PlayerMaxHP = player.stats.HealthMax;
                state.SuperMeter = player.stats.SuperMeter;
                state.IsChalice = player.stats.isChalice;
                state.ControlsReversed = player.stats.ReverseTime > 0f;
                state.PlaneIsStoned = player.stats.StoneTime > 0f;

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

            var lp = player as LevelPlayerController;
            if (lp != null && lp.motor != null)
            {
                var m = lp.motor;
                state.Grounded = m.Grounded;
                state.Dashing = m.Dashing;
                state.Ducking = m.Ducking;
                state.GravityReversed = m.GravityReversed;
                state.ChaliceDoubleJumped = m.ChaliceDoubleJumped;
                state.JumpState = m.JumpState;
                state.DashState = m.DashState;
                state.DashDir = m.DashDirection;

                var vm = _velMgrField?.GetValue(m) as LevelPlayerMotor.VelocityManager;
                if (vm != null) state.VelYNorm = vm.y;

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
                }

                if (lp.weaponManager != null && _curWeaponField != null)
                {
                    state.CurrentWeapon = (Weapon)_curWeaponField.GetValue(lp.weaponManager);
                }
            }

            var pp = player as PlanePlayerController;
            if (pp != null && pp.motor != null)
            {
                state.PlaneShrunk = pp.Shrunk;
                state.PlaneWeaponBusy = pp.WeaponBusy;
                state.PlaneParrying = pp.Parrying;
                if (pp.animationController != null)
                {
                    state.PlaneShrinking = pp.animationController.Shrinking;
                    state.PlaneShrinkState = pp.animationController.ShrinkState;
                    state.PlaneShrinkCooldown = (_planeShrinkCooldownField != null)
                        ? Mathf.Max(0f, (float)_planeShrinkCooldownField.GetValue(pp.animationController))
                        : 0f;
                }

                if (pp.weaponManager != null && _planeCurWeaponField != null)
                    state.PlaneWeapon = (Weapon)_planeCurWeaponField.GetValue(pp.weaponManager);
                else
                    state.PlaneWeapon = Weapon.plane_weapon_peashot;

                state.PlaneCanSwitchToBomb = PlayerData.Data != null &&
                    (PlayerData.Data.IsUnlocked(PlayerId.PlayerOne, Weapon.plane_weapon_bomb) || Level.IsTowerOfPower);

                if (pp.parryController != null)
                {
                    state.PlaneParryState = pp.parryController.State;
                    state.PlaneParryCooldown = (_planeParryTimeField != null && pp.parryController.State == PlanePlayerParryController.ParryState.Cooldown)
                        ? Mathf.Max(0f, PlanePlayerParryController.COOLDOWN_DURATION - (float)_planeParryTimeField.GetValue(pp.parryController))
                        : 0f;
                }

                object posObj = _planePosField?.GetValue(pp.motor);
                state.PlaneTargetPos = (posObj is Vector2) ? (Vector2)posObj : state.PlayerPos;
            }
        }
    }
}