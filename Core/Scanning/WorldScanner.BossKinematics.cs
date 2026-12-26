using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    public static partial class WorldScanner
    {
        private delegate void BossKinematicsExtractor(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity);

        private static readonly Dictionary<Type, BossKinematicsExtractor> _bossKinematics =
            new Dictionary<Type, BossKinematicsExtractor>();

        private static readonly List<string> _reflectionWarnings = new List<string>(16);

        public static List<string> GetReflectionWarnings() => _reflectionWarnings;

        // Dragon
        private static readonly FieldInfo _meteorPropsField =
            typeof(DragonLevelMeteor).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _potionPropsField =
            typeof(DragonLevelPotion).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _potionSpeedField =
            typeof(LevelProperties.Dragon.Potions).GetField("potionSpeed", BindingFlags.Instance | BindingFlags.Public);

        // Bee
        private static readonly FieldInfo _beeTriangleForwardField =
            typeof(BeeLevelQueenTriangle).GetField("forward", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _beeTrianglePropsField =
            typeof(BeeLevelQueenTriangle).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _beeTriangleSpeedField =
            _beeTrianglePropsField != null ? _beeTrianglePropsField.FieldType.GetField("speed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        private static readonly FieldInfo _beeTurbineDirectionField =
            typeof(BeeLevelTurbineBullet).GetField("direction", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _beeTurbineVelocityField =
            typeof(BeeLevelTurbineBullet).GetField("velocity", BindingFlags.Instance | BindingFlags.NonPublic);

        // Robot
        private static readonly PropertyInfo _robotGemSpeedProp =
            typeof(RobotLevelGemProjectile).GetProperty("Speed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo _robotGemAccelerationField =
            typeof(RobotLevelGemProjectile).GetField("acceleration", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _robotOrbSpeedField =
            typeof(RobotLevelOrb).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);

        // Devil
        private static readonly FieldInfo _devilFireYVelocityField =
            typeof(DevilLevelFireball).GetField("yVelocity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _devilFireGravityField =
            typeof(DevilLevelFireball).GetField("gravity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _devilSkullPropsField =
            typeof(DevilLevelSkull).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _devilSkullInitialSpeedField =
            _devilSkullPropsField != null ? _devilSkullPropsField.FieldType.GetField("initialMoveSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;

        // Saltbaker
        private static readonly FieldInfo _saltCutterSpeedField =
            typeof(SaltbakerLevelCutter).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _saltCutterGoingLeftField =
            typeof(SaltbakerLevelCutter).GetField("goingLeft", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _saltPestleSpeedField =
            typeof(SaltbakerLevelPestle).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _saltPestleGravityField =
            typeof(SaltbakerLevelPestle).GetField("gravity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _saltHeartSpeedField =
            typeof(SaltbakerLevelHeart).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _saltHeartDirField =
            typeof(SaltbakerLevelHeart).GetField("dir", BindingFlags.Instance | BindingFlags.NonPublic);

        // Flying Mermaid
        private static readonly FieldInfo _mermaidTurtlePropsField =
            typeof(FlyingMermaidLevelTurtleCannonBall).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mermaidTurtleBulletSpeedField =
            _mermaidTurtlePropsField != null ? _mermaidTurtlePropsField.FieldType.GetField("bulletSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        private static readonly FieldInfo _mermaidFishPropsField =
            typeof(FlyingMermaidLevelFish).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mermaidFishSpeedField =
            _mermaidFishPropsField != null ? _mermaidFishPropsField.FieldType.GetField("flyingSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        private static readonly FieldInfo _mermaidFishGravityField =
            _mermaidFishPropsField != null ? _mermaidFishPropsField.FieldType.GetField("flyingGravity", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        private static readonly FieldInfo _mermaidPufferGravityField =
            typeof(FlyingMermaidLevelPufferfish).GetField("accumulatedGravity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mermaidYellDirectionField =
            typeof(FlyingMermaidLevelYellProjectile).GetField("direction", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mermaidYellLaunchSpeedField =
            typeof(FlyingMermaidLevelYellProjectile).GetField("launchSpeed", BindingFlags.Instance | BindingFlags.NonPublic);

        static WorldScanner()
        {
            Register(typeof(DragonLevelMeteor), ExtractDragonMeteor);
            Register(typeof(DragonLevelPotion), ExtractDragonPotion);
            Register(typeof(DragonLevelPeashot), ExtractBasicSubclass);

            Register(typeof(BeeLevelQueenTriangle), ExtractBeeTriangle);
            Register(typeof(BeeLevelTurbineBullet), ExtractBeeTurbineBullet);

            Register(typeof(RobotLevelGemProjectile), ExtractRobotGem);
            Register(typeof(RobotLevelHatchBombBot), ExtractRobotBombBot);
            Register(typeof(RobotLevelOrb), ExtractRobotOrb);

            Register(typeof(DevilLevelFireball), ExtractDevilFireball);
            Register(typeof(DevilLevelSplitDevilProjectile), ExtractBasicSubclass);
            Register(typeof(DevilLevelBomb), ExtractConstantVelocity);
            Register(typeof(DevilLevelSkull), ExtractDevilSkull);
            Register(typeof(DevilLevelHandProjectile), ExtractBasicSubclass);

            Register(typeof(SaltbakerLevelLime), ExtractBasicSubclass);
            Register(typeof(SaltbakerLevelStrawberry), ExtractBasicSubclass);
            Register(typeof(SaltbakerLevelSugarcube), ExtractBasicSubclass);
            Register(typeof(SaltbakerLevelDough), ExtractBasicSubclass);
            Register(typeof(SaltbakerLevelTurretBullet), ExtractBasicSubclass);
            Register(typeof(SaltbakerLevelCutter), ExtractSaltbakerCutter);
            Register(typeof(SaltbakerLevelPestle), ExtractSaltbakerPestle);
            Register(typeof(SaltbakerLevelHeart), ExtractSaltbakerHeart);
            Register(typeof(SaltbakerLevelJumper), ExtractConstantVelocity);

            Register(typeof(FlyingMermaidLevelEelBullet), ExtractBasicSubclass);
            Register(typeof(FlyingMermaidLevelFishSpreadProjectile), ExtractBasicSubclass);
            Register(typeof(FlyingMermaidLevelTurtleSpiralProjectile), ExtractBasicSubclass);
            Register(typeof(FlyingMermaidLevelTurtleCannonBall), ExtractMermaidTurtleCannonBall);
            Register(typeof(FlyingMermaidLevelFish), ExtractMermaidFish);
            Register(typeof(FlyingMermaidLevelPufferfish), ExtractMermaidPufferfish);
            Register(typeof(FlyingMermaidLevelYellProjectile), ExtractMermaidYellProjectile);
            Register(typeof(FlyingMermaidLevelFishSpinner), ExtractConstantVelocity);

            ValidateReflection();
        }

        private static void ValidateReflection()
        {
            FieldInfo[] fields = typeof(WorldScanner).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                if ((field.FieldType == typeof(FieldInfo) || field.FieldType == typeof(PropertyInfo)) &&
                    field.GetValue(null) == null)
                {
                    string msg = "Null " + field.FieldType.Name + " '" + field.Name + "'";
                    _reflectionWarnings.Add(msg);
                    Debug.LogWarning("[CupheadBot] " + msg + " in WorldScanner");
                }
            }
        }

        private static float ReadFloat(FieldInfo field, object instance)
        {
            if (field == null || instance == null) return 0f;
            return ToFloat(field.GetValue(instance));
        }

        private static float ReadFloat(PropertyInfo prop, object instance)
        {
            if (prop == null || instance == null) return 0f;
            return ToFloat(prop.GetValue(instance, null));
        }

        private static float ToFloat(object value)
        {
            if (value == null) return 0f;
            if (value is float f) return f;
            if (value is int i) return i;
            try
            {
                return Convert.ToSingle(value);
            }
            catch
            {
                return 0f;
            }
        }

        private static Vector2 ReadVector2(FieldInfo field, object instance)
        {
            if (field == null || instance == null) return Vector2.zero;
            object value = field.GetValue(instance);
            if (value is Vector2 v2) return v2;
            if (value is Vector3 v3) return new Vector2(v3.x, v3.y);
            return Vector2.zero;
        }

        private static bool ReadBool(FieldInfo field, object instance)
        {
            if (field == null || instance == null) return false;
            object value = field.GetValue(instance);
            return value is bool b && b;
        }

        private static void Register(Type type, BossKinematicsExtractor extractor)
        {
            _bossKinematics[type] = extractor;
        }

        private static bool TryExtractBossKinematics(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_bossKinematics.TryGetValue(proj.GetType(), out BossKinematicsExtractor extractor))
            {
                extractor(proj, state, hasPrevPos, colId, center, dt, ref entity);
                return true;
            }
            return false;
        }

        private static void ExtractDragonMeteor(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_meteorPropsField == null) return;
            var meteor = (DragonLevelMeteor)proj;
            var props = _meteorPropsField.GetValue(meteor) as DragonLevelMeteor.Properties;
            if (props == null) return;

            entity.IsExactProjectile = true;
            bool goingUp = entity.Velocity.y >= 0f;
            entity.Velocity = new Vector2(-props.speedX, 0f);
            entity.Acceleration = Vector2.zero;
            if (props.state != DragonLevelMeteor.State.Forward && props.timeY > 0.05f)
            {
                float omega = Mathf.PI / props.timeY;
                float yClamped = Mathf.Clamp(center.y, -300f, 300f);
                float phase = goingUp
                    ? -Mathf.Acos(yClamped / 300f)
                    : Mathf.Acos(yClamped / 300f);

                entity.IsSineProjectile = true;
                entity.SineNormal = new Vector2(0f, 1f);
                entity.SineAngle = phase + Mathf.PI;
                entity.SineOmega = omega;
                entity.SineSize = 300f * omega * dt;
            }
        }

        private static void ExtractDragonPotion(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_potionPropsField == null || _potionSpeedField == null) return;
            object props = _potionPropsField.GetValue(proj);
            if (props == null) return;

            float speed = ReadFloat(_potionSpeedField, props);
            entity.IsExactProjectile = true;
            entity.Velocity = (Vector2)proj.transform.right * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractBasicSubclass(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            var bp = proj as BasicProjectile;
            if (bp == null) return;
            ApplyBasicProjectileFormula(bp, ref entity);
        }

        private static void ExtractBeeTriangle(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_beeTriangleForwardField == null || _beeTrianglePropsField == null || _beeTriangleSpeedField == null)
                return;

            Vector2 forward = ReadVector2(_beeTriangleForwardField, proj);
            object props = _beeTrianglePropsField.GetValue(proj);
            float speed = props != null ? ReadFloat(_beeTriangleSpeedField, props) : 0f;
            entity.IsExactProjectile = true;
            entity.Velocity = forward * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractBeeTurbineBullet(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_beeTurbineDirectionField == null || _beeTurbineVelocityField == null)
                return;

            Vector2 d = ReadVector2(_beeTurbineDirectionField, proj);
            float speed = ReadFloat(_beeTurbineVelocityField, proj);
            if (d.sqrMagnitude < 0.0001f)
                d = entity.Velocity;
            if (d.sqrMagnitude < 0.0001f)
                d = (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = d.normalized * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractRobotGem(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            float speed = ReadFloat(_robotGemSpeedProp, proj);
            if (Mathf.Abs(speed) < 0.01f)
                return;

            Vector2 dir = entity.Velocity.sqrMagnitude > 25f
                ? entity.Velocity.normalized
                : (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = dir * speed;
            float accel = ReadFloat(_robotGemAccelerationField, proj);
            entity.Acceleration = dir * accel;
        }

        private static void ExtractRobotBombBot(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            var homing = proj as HomingProjectile;
            if (homing == null || _homingVelField == null) return;
            ExtractHomingProjectileKinematics(homing, state, hasPrevPos, ref entity);
        }

        private static void ExtractRobotOrb(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            float speed = ReadFloat(_robotOrbSpeedField, proj);
            if (Mathf.Abs(speed) < 0.01f)
            {
                ExtractConstantVelocity(proj, state, hasPrevPos, colId, center, dt, ref entity);
                return;
            }
            Vector2 dir = entity.Velocity.sqrMagnitude > 25f
                ? entity.Velocity.normalized
                : (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = dir * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractDevilFireball(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_devilFireYVelocityField == null || _devilFireGravityField == null)
                return;
            float yVel = ReadFloat(_devilFireYVelocityField, proj);
            float gravity = ReadFloat(_devilFireGravityField, proj);
            float xVel = entity.Velocity.x;
            if (Mathf.Abs(xVel) < 0.01f)
                xVel = proj.transform.right.x * 700f;
            entity.IsExactProjectile = true;
            entity.Velocity = new Vector2(xVel, yVel);
            entity.Acceleration = new Vector2(0f, gravity);
        }

        private static void ExtractConstantVelocity(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            entity.IsExactProjectile = entity.Velocity.sqrMagnitude > 1f;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractDevilSkull(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_devilSkullPropsField == null || _devilSkullInitialSpeedField == null)
            {
                ExtractConstantVelocity(proj, state, hasPrevPos, colId, center, dt, ref entity);
                return;
            }

            object props = _devilSkullPropsField.GetValue(proj);
            float speed = props != null ? ReadFloat(_devilSkullInitialSpeedField, props) : 0f;
            Vector2 dir = entity.Velocity.sqrMagnitude > 25f
                ? entity.Velocity.normalized
                : (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = dir * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractSaltbakerCutter(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_saltCutterSpeedField == null || _saltCutterGoingLeftField == null)
                return;
            float speed = ReadFloat(_saltCutterSpeedField, proj);
            bool goingLeft = ReadBool(_saltCutterGoingLeftField, proj);
            entity.IsExactProjectile = true;
            entity.Velocity = new Vector2(goingLeft ? -speed : speed, 0f);
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractSaltbakerPestle(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_saltPestleSpeedField == null || _saltPestleGravityField == null)
                return;
            Vector2 speed = ReadVector2(_saltPestleSpeedField, proj);
            float gravity = ReadFloat(_saltPestleGravityField, proj);
            entity.IsExactProjectile = true;
            entity.Velocity = speed;
            entity.Acceleration = new Vector2(0f, gravity);
        }

        private static void ExtractSaltbakerHeart(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_saltHeartSpeedField == null || _saltHeartDirField == null)
                return;
            float speed = ReadFloat(_saltHeartSpeedField, proj);
            Vector2 d = ReadVector2(_saltHeartDirField, proj);
            if (d.sqrMagnitude < 0.0001f)
                d = entity.Velocity.sqrMagnitude > 25f ? entity.Velocity : (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = d.normalized * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractMermaidTurtleCannonBall(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_mermaidTurtlePropsField == null || _mermaidTurtleBulletSpeedField == null)
            {
                ExtractConstantVelocity(proj, state, hasPrevPos, colId, center, dt, ref entity);
                return;
            }
            object props = _mermaidTurtlePropsField.GetValue(proj);
            float speed = props != null ? ReadFloat(_mermaidTurtleBulletSpeedField, props) : 0f;
            Vector2 dir = entity.Velocity.sqrMagnitude > 25f
                ? entity.Velocity.normalized
                : (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = dir * speed;
            entity.Acceleration = Vector2.zero;
        }

        private static void ExtractMermaidFish(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_mermaidFishPropsField == null || _mermaidFishSpeedField == null)
            {
                ExtractConstantVelocity(proj, state, hasPrevPos, colId, center, dt, ref entity);
                return;
            }
            object props = _mermaidFishPropsField.GetValue(proj);
            float speed = props != null ? ReadFloat(_mermaidFishSpeedField, props) : 0f;
            float gravity = (props != null) ? ReadFloat(_mermaidFishGravityField, props) : 0f;
            Vector2 dir = entity.Velocity.sqrMagnitude > 25f
                ? entity.Velocity.normalized
                : (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = dir * speed;
            entity.Acceleration = new Vector2(0f, gravity);
        }

        private static void ExtractMermaidPufferfish(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            float gravity = ReadFloat(_mermaidPufferGravityField, proj);
            entity.IsExactProjectile = entity.Velocity.sqrMagnitude > 1f;
            entity.Acceleration = new Vector2(0f, gravity);
        }

        private static void ExtractMermaidYellProjectile(
            AbstractProjectile proj, WorldState state, bool hasPrevPos, int colId, Vector2 center, float dt, ref TrackedEntity entity)
        {
            if (_mermaidYellDirectionField == null || _mermaidYellLaunchSpeedField == null)
                return;
            Vector2 dir = ReadVector2(_mermaidYellDirectionField, proj);
            float speed = ReadFloat(_mermaidYellLaunchSpeedField, proj);
            if (dir.sqrMagnitude < 0.0001f)
                dir = (Vector2)proj.transform.right;
            entity.IsExactProjectile = true;
            entity.Velocity = dir.normalized * speed;
            entity.Acceleration = Vector2.zero;
        }
    }
}
