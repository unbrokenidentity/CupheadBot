using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    public static partial class WorldScanner
    {
        private static readonly FieldInfo _bounceSpeedField =
            typeof(BouncingProjectile).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _bounceVelField =
            typeof(BouncingProjectile).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _homingVelField =
            typeof(HomingProjectile).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _dogPointField =
            typeof(ClownLevelDogBalloon).GetField("pointAtPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _dogVelField =
            typeof(ClownLevelDogBalloon).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);

        private static void ExtractExactProjectileKinematics(
            AbstractProjectile proj, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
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
                    Vector3 dir = (Vector3)_dogPointField.GetValue(dog);
                    float spd = (float)_dogVelField.GetValue(dog);
                    entity.Velocity = new Vector2(dir.x, dir.y) * spd;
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
                return;
            }

            if (proj is BasicProjectile bp)
            {
                entity.IsExactProjectile = true;
                if (!hasPrevPos && bp.GetType() == typeof(BasicProjectile))
                {
                    float accumGrav = (_bpAccumGravField != null) ? (float)_bpAccumGravField.GetValue(bp) : 0f;
                    entity.Velocity = (Vector2)(bp.transform.right * bp.Speed) - new Vector2(0f, accumGrav);
                }
                entity.Acceleration = new Vector2(0f, -bp.Gravity);
                return;
            }

            if (proj is BouncingProjectile bounce && _bounceSpeedField != null && _bounceVelField != null)
            {
                entity.IsExactProjectile = true;
                if (bounce.isMoving)
                {
                    float spd = (float)_bounceSpeedField.GetValue(bounce);
                    Vector3 vel = (Vector3)_bounceVelField.GetValue(bounce);
                    entity.Velocity = new Vector2(vel.x, vel.y) * spd;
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
                if (!hasPrevPos)
                {
                    entity.Velocity = (Vector2)_homingVelField.GetValue(homing);
                }
                entity.Acceleration = Vector2.zero;
                return;
            }

            if (proj is OldManLevelGnomeProjectile gp && gp.IsFlying && _gnomeProjSpeedField != null && _gnomeProjGravField != null)
            {
                entity.IsExactProjectile = true;
                Vector3 spd = (Vector3)_gnomeProjSpeedField.GetValue(gp);
                float grav = (float)_gnomeProjGravField.GetValue(gp);
                entity.Velocity = new Vector2(spd.x, spd.y);
                entity.Acceleration = new Vector2(0f, grav);
                return;
            }

            if (proj is OldManLevelSpitProjectile sp && _spitProjSpeedField != null && _spitProjGravField != null)
            {
                entity.IsExactProjectile = true;
                Vector3 spd = (Vector3)_spitProjSpeedField.GetValue(sp);
                float grav = (float)_spitProjGravField.GetValue(sp);
                entity.Velocity = new Vector2(spd.x, spd.y);
                entity.Acceleration = new Vector2(grav, 0f);
                return;
            }

            if (proj is OldManLevelGoose goose && _gooseSpeedField != null)
            {
                entity.IsExactProjectile = true;
                float spd = (float)_gooseSpeedField.GetValue(goose);
                entity.Velocity = new Vector2(-spd, 0f);
                entity.Acceleration = Vector2.zero;
            }
        }
    }
}