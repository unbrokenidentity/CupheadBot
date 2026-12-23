using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    public static partial class WorldScanner
    {
        private static readonly FieldInfo _sineNormalField =
            typeof(BasicSineProjectile).GetField("normalized", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _sineAngleField =
            typeof(BasicSineProjectile).GetField("angle", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _bounceSpeedField =
            typeof(BouncingProjectile).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _bounceVelField =
            typeof(BouncingProjectile).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _homingVelField =
            typeof(HomingProjectile).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _homingMoveSpeedField =
            typeof(HomingProjectile).GetField("homingMoveSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _homingRotSpeedField =
            typeof(HomingProjectile).GetField("rotationSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _homingDirField =
            typeof(HomingProjectile).GetField("homingDirection", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _homingTrackGroundField =
            typeof(HomingProjectile).GetField("trackGround", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _homingPlayerField =
            typeof(HomingProjectile).GetField("player", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _dogPointField =
            typeof(ClownLevelDogBalloon).GetField("pointAtPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _dogVelField =
            typeof(ClownLevelDogBalloon).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly Dictionary<Type, bool> _usesBaseBasicProjMove = new Dictionary<Type, bool>();
        private static readonly BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static void ExtractExactProjectileKinematics(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (TryExtractBossKinematics(proj, state, hasPrevPos, colId, center, dt, ref entity))
                return;

            if (proj is ClownLevelDogBalloon dog)
            {
                if (dog.state == ClownLevelDogBalloon.State.Unspawned ||
                    (dog.animator != null && dog.animator.GetCurrentAnimatorStateInfo(0).IsName("Intro")))
                {
                    entity.Velocity = Vector2.zero;
                    entity.Acceleration = Vector2.zero;
                    entity.IsExactProjectile = true;
                }
                else if (_dogPointField != null && _dogVelField != null)
                {
                    Vector2 dir = ReadVector2(_dogPointField, dog);
                    float spd = ReadFloat(_dogVelField, dog);
                    entity.Velocity = dir * spd;
                    entity.Acceleration = Vector2.zero;
                    entity.IsExactProjectile = true;
                    if (entity.IsCircle)
                        entity.CircleRadius += 10f;
                }
                return;
            }

            if (proj is FlyingCowboyLevelSpinningBullet)
            {
                Vector2 rootPos = proj.transform.position;
                _currRootPositions[colId] = rootPos;

                Vector2 rel = center - rootPos;
                float radius = rel.magnitude;
                float angleRad = Mathf.Atan2(rel.y, rel.x);
                float angleDeg = angleRad * Mathf.Rad2Deg;
                _currOrbitAngles[colId] = angleDeg;

                if (_prevRootPositions.TryGetValue(colId, out Vector2 prevRootPos) &&
                    _prevOrbitAngles.TryGetValue(colId, out float prevAngleDeg) &&
                    radius > 1f)
                {
                    Vector2 rawRootVel = (rootPos - prevRootPos) / dt;
                    Vector2 rootVel = _prevRootVels.TryGetValue(colId, out Vector2 prevRootVel)
                        ? Vector2.Lerp(prevRootVel, rawRootVel, 0.5f)
                        : rawRootVel;
                    _currRootVels[colId] = rootVel;

                    entity.IsOrbiting = true;
                    entity.OrbitRootPos = rootPos;
                    entity.OrbitRootVel = rootVel;
                    entity.OrbitRadius = radius;
                    entity.OrbitAngleRad = angleRad;
                    entity.OrbitOmegaRad = (Mathf.DeltaAngle(prevAngleDeg, angleDeg) / dt) * Mathf.Deg2Rad;
                    entity.IsExactProjectile = true;
                }
                return;
            }

            if (proj is FlyingCowboyLevelBeans)
            {
                Vector2 rootPos = proj.transform.position;
                _currRootPositions[colId] = rootPos;

                if (_prevRootPositions.TryGetValue(colId, out Vector2 prevRootPos))
                {
                    float rawVx = (rootPos.x - prevRootPos.x) / dt;
                    float vx = _prevRootVels.TryGetValue(colId, out Vector2 prevRootVel)
                        ? Mathf.Lerp(prevRootVel.x, rawVx, 0.5f)
                        : rawVx;
                    _currRootVels[colId] = new Vector2(vx, 0f);
                    entity.Velocity = new Vector2(vx, Mathf.Clamp(entity.Velocity.y, -160f, 160f));
                    entity.Acceleration = Vector2.zero;
                }
                return;
            }

            if (proj is OldManLevelTurretProjectile turret)
            {
                entity.IsExactProjectile = true;
                entity.Velocity = (Vector2)(turret.transform.up * turret.Speed);
                entity.Acceleration = Vector2.zero;
                return;
            }

            if (proj is FlowerLevelPollenProjectile pollen)
            {
                entity.IsExactProjectile = true;
                entity.Velocity = (Vector2)(pollen.transform.right * pollen.Speed);
                entity.Acceleration = Vector2.zero;
                return;
            }

            // Must be checked before BasicProjectile because BasicSineProjectile inherits from it
            if (proj is BasicSineProjectile sine)
            {
                entity.Velocity = MathUtils.AngleToDirection(sine.rotation) * sine.velocity;
                entity.Acceleration = Vector2.zero;
                entity.IsExactProjectile = true;
                if (_sineNormalField != null && _sineAngleField != null && Mathf.Abs(sine.sinSize) > 0.001f)
                {
                    Vector2 norm = ReadVector2(_sineNormalField, sine);
                    if (norm.sqrMagnitude > 0.01f)
                    {
                        entity.IsSineProjectile = true;
                        entity.SineNormal = norm;
                        entity.SineAngle = ReadFloat(_sineAngleField, sine);
                        entity.SineOmega = sine.sinVelocity;
                        entity.SineSize = sine.sinSize;
                    }
                }
                return;
            }

            if (proj is BasicProjectile bp)
            {
                ExtractBasicProjectileKinematics(bp, hasPrevPos, ref entity);
                return;
            }

            if (proj is BouncingProjectile bounce && _bounceSpeedField != null && _bounceVelField != null)
            {
                entity.IsExactProjectile = true;
                if (bounce.isMoving)
                {
                    float spd = ReadFloat(_bounceSpeedField, bounce);
                    Vector2 vel = ReadVector2(_bounceVelField, bounce);
                    entity.Velocity = vel * spd;
                    entity.BounceInArena = true;
                }
                else
                {
                    entity.Velocity = Vector2.zero;
                }
                entity.Acceleration = Vector2.zero;
                return;
            }

            if (proj is HomingProjectile homing && _homingVelField != null)
            {
                ExtractHomingProjectileKinematics(homing, state, hasPrevPos, ref entity);
                return;
            }

            if (proj is OldManLevelGnomeProjectile gp && gp.IsFlying && _gnomeProjSpeedField != null && _gnomeProjGravField != null)
            {
                entity.IsExactProjectile = true;
                Vector2 spd = ReadVector2(_gnomeProjSpeedField, gp);
                float grav = ReadFloat(_gnomeProjGravField, gp);
                entity.Velocity = spd;
                entity.Acceleration = new Vector2(0f, grav);
                return;
            }

            if (proj is OldManLevelSpitProjectile sp && _spitProjSpeedField != null && _spitProjGravField != null)
            {
                entity.IsExactProjectile = true;
                Vector2 spd = ReadVector2(_spitProjSpeedField, sp);
                float grav = ReadFloat(_spitProjGravField, sp);
                entity.Velocity = spd;
                entity.Acceleration = new Vector2(grav, 0f);
                return;
            }

            if (proj is OldManLevelGoose goose && _gooseSpeedField != null)
            {
                entity.IsExactProjectile = true;
                float spd = ReadFloat(_gooseSpeedField, goose);
                entity.Velocity = new Vector2(-spd, 0f);
                entity.Acceleration = Vector2.zero;
            }
        }

        private static bool UsesBaseBasicProjMove(Type type)
        {
            if (_usesBaseBasicProjMove.TryGetValue(type, out bool cached))
                return cached;

            MethodInfo move = type.GetMethod("Move", InstanceFlags);
            bool usesBase = move != null && move.DeclaringType == typeof(BasicProjectile);
            _usesBaseBasicProjMove[type] = usesBase;
            return usesBase;
        }

        private static void ApplyBasicProjectileFormula(BasicProjectile bp, ref TrackedEntity entity)
        {
            float accumGrav = ReadFloat(_bpAccumGravField, bp);
            entity.IsExactProjectile = true;
            entity.Velocity = (Vector2)(bp.transform.right * bp.Speed) - new Vector2(0f, accumGrav);
            entity.Acceleration = new Vector2(0f, -bp.Gravity);
        }

        private static void ExtractBasicProjectileKinematics(BasicProjectile bp, bool hasPrevPos, ref TrackedEntity entity)
        {
            entity.IsExactProjectile = true;
            if (UsesBaseBasicProjMove(bp.GetType()))
            {
                ApplyBasicProjectileFormula(bp, ref entity);
            }
            else
            {
                if (!hasPrevPos && entity.Velocity.sqrMagnitude < 1f && Mathf.Abs(bp.Speed) > 1f)
                {
                    // Avoid zero velocity on the first spawn tick of BasicProjectile subclasses
                    float accumGrav = ReadFloat(_bpAccumGravField, bp);
                    entity.Velocity = (Vector2)(bp.transform.right * bp.Speed) - new Vector2(0f, accumGrav);
                }
                entity.Acceleration = new Vector2(0f, -bp.Gravity);
            }
        }

        private static void ExtractHomingProjectileKinematics(
            HomingProjectile homing, WorldState state, bool hasPrevPos, ref TrackedEntity entity)
        {
            if (!homing.HomingEnabled)
            {
                entity.Velocity = Vector2.zero;
                entity.Acceleration = Vector2.zero;
                return;
            }

            Vector2 curVel = ReadVector2(_homingVelField, homing);
            if (curVel.sqrMagnitude > 0.01f || !hasPrevPos)
                entity.Velocity = curVel;
            entity.Acceleration = Vector2.zero;

            if (_homingMoveSpeedField != null && _homingRotSpeedField != null && _homingDirField != null)
            {
                float moveSpd = ReadFloat(_homingMoveSpeedField, homing);
                float rotSpd = ReadFloat(_homingRotSpeedField, homing);
                Vector2 hDir = ReadVector2(_homingDirField, homing);
                bool trackGround = ReadBool(_homingTrackGroundField, homing);

                Vector2 targetCenter = state.PlayerBounds.center;
                if (_homingPlayerField != null)
                {
                    var targetPlayer = _homingPlayerField.GetValue(homing) as AbstractPlayerController;
                    if (targetPlayer != null && !targetPlayer.IsDead)
                        targetCenter = targetPlayer.center;
                }
                if (trackGround)
                    targetCenter.y = state.ArenaGround;

                if (hDir.sqrMagnitude > 0.01f && rotSpd > 0.01f)
                {
                    entity.IsHoming = true;
                    entity.HomingDir = hDir.normalized;
                    entity.HomingSpeed = moveSpd;
                    entity.HomingRotSpeed = rotSpd;
                    entity.HomingTarget = targetCenter;
                }
            }
        }
    }
}