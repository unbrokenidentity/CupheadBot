using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class AirplaneHints : BossHintModule
    {
        private static readonly FieldInfo _laserAnimatorsField =
            typeof(AirplaneLevelLeader).GetField("laserAnimator", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _lasersToShootField =
            typeof(AirplaneLevelLeader).GetField("lasersToShoot", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _levelPropsField =
            typeof(AirplaneLevel).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _catRootField =
            typeof(AirplaneLevelBulldogCatAttack).GetField("root", BindingFlags.Instance | BindingFlags.NonPublic);

        private AirplaneLevelPlayerPlane _playerPlane;
        private AirplaneLevelBulldogCatAttack _catAttack;
        private Transform _catRoot;
        private Animator[] _laserAnimators;
        private BoxCollider2D[] _beamColliders;
        private float _warningDuration = 0.6f;
        private float _horzWarningElapsed = 0f;
        private bool _horzWarningArmed = false;
        private bool _horzPreJumpStarted = false;
        private bool _horzPreJumpDone = false;

        public override int RefreshInterval => 15;

        public override void ClearRefs()
        {
            _playerPlane = null;
            _catAttack = null;
            _catRoot = null;
            _laserAnimators = null;
            _beamColliders = null;
            _warningDuration = 0.6f;
            _horzWarningElapsed = 0f;
            _horzWarningArmed = false;
            _horzPreJumpStarted = false;
            _horzPreJumpDone = false;
        }

        public override void CacheComponents()
        {
            if (_playerPlane == null)
                _playerPlane = Object.FindObjectOfType<AirplaneLevelPlayerPlane>();

            if (_catAttack == null)
            {
                _catAttack = Object.FindObjectOfType<AirplaneLevelBulldogCatAttack>();
                if (_catAttack != null && _catRootField != null)
                    _catRoot = _catRootField.GetValue(_catAttack) as Transform;
            }

            var level = Level.Current as AirplaneLevel;
            if (level != null)
            {
                if (_levelPropsField != null)
                {
                    var props = _levelPropsField.GetValue(level) as LevelProperties.Airplane;
                    if (props != null && props.CurrentState != null && props.CurrentState.laser != null)
                        _warningDuration = Mathf.Max(0.15f, props.CurrentState.laser.warningTime);
                }

                if (level.leader != null && level.leader.gameObject.activeInHierarchy)
                {
                    if (_laserAnimators == null && _laserAnimatorsField != null)
                    {
                        _laserAnimators = _laserAnimatorsField.GetValue(level.leader) as Animator[];
                        if (_laserAnimators != null)
                        {
                            _beamColliders = new BoxCollider2D[_laserAnimators.Length];
                            for (int i = 0; i < _laserAnimators.Length; i++)
                                _beamColliders[i] = FindBeamCollider(_laserAnimators[i]);
                        }
                    }
                }
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            // Keep the bot on top of the player airplane platform at all times
            hints.ForceFloorDangerous = true;

            if (_playerPlane != null)
            {
                float planeX = _playerPlane.transform.position.x;
                hints.HasPreferredX = true;
                hints.PreferredX = planeX;

                // Stay on the opposite half of the airplane when the giant cat attack is active
                if (IsCatAttackThreatening(out _))
                {
                    float awayOffset = (_catAttack.transform.position.x < planeX) ? 175f : -175f;
                    hints.PreferredX = Mathf.Clamp(planeX + awayOffset, state.ArenaLeft + 150f, state.ArenaRight - 150f);
                }
            }

            var level = Level.Current as AirplaneLevel;
            if (level != null && level.leader != null && level.leader.gameObject.activeInHierarchy &&
                !level.leader.camRotatedHorizontally && _laserAnimators != null)
            {
                List<int> lasersToShoot = _lasersToShootField?.GetValue(level.leader) as List<int>;
                bool anyHorzWarning = false;
                bool anyHorzFiringPending = false;
                float horzLaserY = -237f;

                for (int i = 0; i < _laserAnimators.Length; i++)
                {
                    var anim = _laserAnimators[i];
                    if (anim == null || !anim.gameObject.activeInHierarchy) continue;

                    if (!IsLaserThreatening(anim, level.leader.IsAttacking, lasersToShoot, i, out bool isExplicitWarning, out bool isFiringOnly, out bool isNonThreatState))
                        continue;

                    var beamCol = (_beamColliders != null && i < _beamColliders.Length) ? _beamColliders[i] : null;
                    if (beamCol != null && TryGetBeamGeometry(beamCol, out Vector2 center, out Vector2 half, out float angleRad))
                    {
                        float absCos = Mathf.Abs(Mathf.Cos(angleRad));
                        float absSin = Mathf.Abs(Mathf.Sin(angleRad));
                        float aabbHalfX = absCos * half.x + absSin * half.y;
                        float aabbHalfY = absSin * half.x + absCos * half.y;

                        if (aabbHalfX > 360f && aabbHalfY < 90f)
                        {
                            bool beamActive = beamCol.enabled && beamCol.gameObject.activeInHierarchy;
                            if (isExplicitWarning)
                                _horzWarningArmed = true;

                            if (!beamActive && !isNonThreatState && (_horzWarningArmed || isFiringOnly))
                            {
                                anyHorzWarning = true;
                                if (isFiringOnly) anyHorzFiringPending = true;
                                horzLaserY = center.y;
                            }
                        }
                        else if (aabbHalfX < 200f)
                        {
                            hints.AddAvoidColumn(center.x, Mathf.Max(80f, aabbHalfX + 35f));
                        }
                    }
                    else if (Mathf.Abs(anim.transform.position.x) <= 450f)
                    {
                        hints.AddAvoidColumn(anim.transform.position.x, 100f);
                    }
                }

                if (anyHorzWarning)
                {
                    if (!CupheadTime.IsPaused())
                        _horzWarningElapsed += CupheadTime.FixedDelta;

                    if (!state.Grounded && state.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                        _horzPreJumpStarted = true;
                    else if (_horzPreJumpStarted && !state.Grounded && state.JumpState != LevelPlayerMotor.JumpManager.State.Hold)
                        _horzPreJumpDone = true;

                    float jumpLeadStart = Mathf.Max(0f, _warningDuration - 0.30f);
                    bool shouldPreJump = !_horzPreJumpDone &&
                                         (_horzWarningElapsed >= jumpLeadStart || anyHorzFiringPending) &&
                                         (state.Grounded || state.JumpState == LevelPlayerMotor.JumpManager.State.Hold);

                    if (shouldPreJump && horzLaserY < state.PlayerPos.y + 160f)
                    {
                        // Execute one full prejump right before fireStart so jump is released cleanly to parry the pink beam
                        float targetX = (_playerPlane != null) ? _playerPlane.transform.position.x : state.PlayerPos.x;
                        hints.HasJumpTarget = true;
                        hints.JumpTargetPos = new Vector2(targetX, horzLaserY + 210f);
                    }
                }
                else
                {
                    _horzWarningElapsed = 0f;
                    _horzWarningArmed = false;
                    _horzPreJumpStarted = false;
                    _horzPreJumpDone = false;
                }
            }
            else
            {
                _horzWarningElapsed = 0f;
                _horzWarningArmed = false;
                _horzPreJumpStarted = false;
                _horzPreJumpDone = false;
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            if (_catRoot != null && IsCatAttackThreatening(out bool isCatAimingOrShooting) && isCatAimingOrShooting)
            {
                // Guard the cat projectile muzzle point so the bot ducks or stays away instead of eating point blank spawns
                Vector3 c = _catRoot.position;
                Vector3 sz = new Vector3(120f, 105f, 0f);
                var catSyn = new TrackedEntity
                {
                    InstanceId = _catAttack.gameObject.GetInstanceID() ^ 0x3C71B2,
                    RootInstanceId = _catAttack.gameObject.GetInstanceID(),
                    Name = "Syn_BulldogCatMuzzle",
                    Bounds = new Bounds(c, sz),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    ActiveFromDelay = 0.15f,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(catSyn);
                state.AllDebug.Add(catSyn);
            }

            var level = Level.Current as AirplaneLevel;
            if (level == null || level.leader == null || !level.leader.gameObject.activeInHierarchy ||
                level.leader.camRotatedHorizontally || _laserAnimators == null || _beamColliders == null)
            {
                return;
            }

            List<int> lasersToShoot = _lasersToShootField?.GetValue(level.leader) as List<int>;

            for (int i = 0; i < _laserAnimators.Length; i++)
            {
                var anim = _laserAnimators[i];
                var beamCol = _beamColliders[i];
                if (anim == null || beamCol == null || !anim.gameObject.activeInHierarchy) continue;

                // Only inject synthetic warning beam before the real collider activates
                if (beamCol.enabled && beamCol.gameObject.activeInHierarchy) continue;

                if (!IsLaserThreatening(anim, level.leader.IsAttacking, lasersToShoot, i, out bool isExplicitWarning, out bool isFiringOnly, out _))
                    continue;

                if (!TryGetBeamGeometry(beamCol, out Vector2 center, out Vector2 half, out float angleRad))
                    continue;

                float absCos = Mathf.Abs(Mathf.Cos(angleRad));
                float absSin = Mathf.Abs(Mathf.Sin(angleRad));
                float aabbHalfX = absCos * half.x + absSin * half.y;
                float aabbHalfY = absSin * half.x + absCos * half.y;

                bool isHorizontal = aabbHalfX > 360f && aabbHalfY < 90f;
                float activeDelay = 0f;
                if (isHorizontal)
                {
                    activeDelay = isFiringOnly ? 0f : Mathf.Max(0f, _warningDuration - _horzWarningElapsed);
                }
                else if (isExplicitWarning)
                {
                    var info = anim.GetCurrentAnimatorStateInfo(0);
                    float remainingFrac = Mathf.Clamp01(1f - info.normalizedTime);
                    activeDelay = Mathf.Max(0f, _warningDuration * remainingFrac);
                }

                Vector2 paddedHalf = half + new Vector2(14f, 14f);
                bool isObb = Mathf.Abs(Mathf.DeltaAngle(beamCol.transform.eulerAngles.z, 0f)) > 2f;

                var syn = new TrackedEntity
                {
                    InstanceId = beamCol.GetInstanceID() ^ 0x4A19E3,
                    RootInstanceId = beamCol.GetInstanceID(),
                    Name = "Syn_AirplaneLaser",
                    Bounds = new Bounds(center, new Vector3(aabbHalfX * 2f, aabbHalfY * 2f, 0f)),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    IsObb = isObb,
                    ObbCenter = center,
                    ObbHalfSize = paddedHalf,
                    ObbAngleRad = angleRad,
                    ActiveFromDelay = activeDelay,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(syn);
                state.AllDebug.Add(syn);
            }
        }

        private bool IsCatAttackThreatening(out bool isAimingOrShooting)
        {
            isAimingOrShooting = false;
            if (_catAttack == null || !_catAttack.gameObject.activeInHierarchy || !_catAttack.isAttacking)
                return false;

            if (_catAttack.animator != null)
            {
                var info = _catAttack.animator.GetCurrentAnimatorStateInfo(0);
                if (info.IsName("Exit") || info.IsName("None"))
                    return false;

                isAimingOrShooting = info.IsName("Idle") || info.IsName("ShootA") || info.IsName("ShootB");
            }
            return true;
        }

        private static BoxCollider2D FindBeamCollider(Animator anim)
        {
            if (anim == null) return null;
            var cols = anim.GetComponentsInChildren<BoxCollider2D>(true);
            BoxCollider2D best = null;
            float bestMaxLen = 0f;
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null) continue;
                float maxLen = Mathf.Max(c.size.x, c.size.y);
                if (maxLen >= 300f && maxLen > bestMaxLen)
                {
                    bestMaxLen = maxLen;
                    best = c;
                }
            }
            return best;
        }

        private static bool TryGetBeamGeometry(BoxCollider2D beamCol, out Vector2 center, out Vector2 half, out float angleRad)
        {
            Vector3 lossy = beamCol.transform.lossyScale;
            half = new Vector2(
                Mathf.Abs(beamCol.size.x * lossy.x) * 0.5f,
                Mathf.Abs(beamCol.size.y * lossy.y) * 0.5f);

            if (Mathf.Max(half.x, half.y) < 120f)
            {
                center = Vector2.zero;
                angleRad = 0f;
                return false;
            }

            center = beamCol.transform.TransformPoint(beamCol.offset);
            angleRad = beamCol.transform.eulerAngles.z * Mathf.Deg2Rad;
            return true;
        }

        private static bool IsLaserThreatening(
            Animator anim, bool leaderAttacking, List<int> lasersToShoot, int idx,
            out bool isExplicitWarning, out bool isFiringOnly, out bool isNonThreatState)
        {
            var info = anim.GetCurrentAnimatorStateInfo(0);
            isFiringOnly = info.IsName("FireStart") || info.IsName("Fire") || info.IsName("FireLoop") || info.IsName("FireHold");
            isExplicitWarning = info.IsName("WarningStart") || info.IsName("Warning") || info.IsName("WarningLoop") || info.IsName("WarningHold");
            isNonThreatState = info.IsName("Off") || info.IsName("In") || info.IsName("End") || info.IsName("Out") ||
                               info.IsName("SecretOpen") || info.IsName("HoldOpen") || info.IsName("Dead") ||
                               info.IsName("StayOut") || info.IsName("Idle") || info.IsName("None");

            if (isFiringOnly || isExplicitWarning) return true;
            if (!leaderAttacking || lasersToShoot == null || !lasersToShoot.Contains(idx))
                return false;

            return !isNonThreatState;
        }
    }
}