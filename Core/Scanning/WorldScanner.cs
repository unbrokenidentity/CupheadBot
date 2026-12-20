using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    public static partial class WorldScanner
    {
        private static readonly Collider2D[] _colliderBuffer = new Collider2D[512];
        private static readonly List<MonoBehaviour> _monoBuffer = new List<MonoBehaviour>(16);

        private static readonly Dictionary<int, Vector2> _prevPositions = new Dictionary<int, Vector2>(256);
        private static readonly Dictionary<int, Vector2> _currPositions = new Dictionary<int, Vector2>(256);
        private static readonly Dictionary<int, Vector2> _prevVelocities = new Dictionary<int, Vector2>(256);
        private static readonly Dictionary<int, Vector2> _currVelocities = new Dictionary<int, Vector2>(256);

        private static readonly Dictionary<int, Vector2> _prevRootPositions = new Dictionary<int, Vector2>(64);
        private static readonly Dictionary<int, Vector2> _currRootPositions = new Dictionary<int, Vector2>(64);
        private static readonly Dictionary<int, Vector2> _prevRootVels = new Dictionary<int, Vector2>(64);
        private static readonly Dictionary<int, Vector2> _currRootVels = new Dictionary<int, Vector2>(64);
        private static readonly Dictionary<int, float> _prevOrbitAngles = new Dictionary<int, float>(64);
        private static readonly Dictionary<int, float> _currOrbitAngles = new Dictionary<int, float>(64);
        private static readonly Dictionary<int, float> _prevLaserAngles = new Dictionary<int, float>(16);
        private static readonly Dictionary<int, float> _currLaserAngles = new Dictionary<int, float>(16);
        private static readonly Dictionary<int, float> _prevLaserOmegas = new Dictionary<int, float>(16);
        private static readonly Dictionary<int, float> _currLaserOmegas = new Dictionary<int, float>(16);

        private static readonly Dictionary<Type, FieldInfo[]> _dealerFieldsCache = new Dictionary<Type, FieldInfo[]>();
        private static readonly FieldInfo _damageTypesField =
            typeof(DamageDealer).GetField("damageTypes", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _collisionParentField =
            typeof(CollisionChild).GetField("collisionParent", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _bpAccumGravField =
            typeof(BasicProjectile).GetField("_accumulativeGravity", BindingFlags.Instance | BindingFlags.NonPublic);

        // Exact physics fields for custom boss projectiles
        private static readonly FieldInfo _gnomeProjSpeedField =
            typeof(OldManLevelGnomeProjectile).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _gnomeProjGravField =
            typeof(OldManLevelGnomeProjectile).GetField("gravity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _spitProjSpeedField =
            typeof(OldManLevelSpitProjectile).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _spitProjGravField =
            typeof(OldManLevelSpitProjectile).GetField("gravity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _gooseSpeedField =
            typeof(OldManLevelGoose).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _wormLaser1Field =
            typeof(RumRunnersLevelWorm).GetField("laserGroup1", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormLaser2Field =
            typeof(RumRunnersLevelWorm).GetField("laserGroup2", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormSpeed1Field =
            typeof(RumRunnersLevelWorm).GetField("groupSpeed1", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormSpeed2Field =
            typeof(RumRunnersLevelWorm).GetField("groupSpeed2", BindingFlags.Instance | BindingFlags.NonPublic);

        private static RumRunnersLevelWorm _cachedRumWorm;
        private static float _dangerousFloorTimer = 0f;

        public static void Scan(WorldState state)
        {
            state.Grounds.Clear();
            state.Hazards.Clear();
            state.Targets.Clear();
            state.Parryables.Clear();
            state.Platforms.Clear();
            state.AllDebug.Clear();

            if (!PlayerScanner.ScanArenaAndPlayer(state, out bool levelChanged))
            {
                _dangerousFloorTimer = 0f;
                _cachedRumWorm = null;
                BossHints.Update(state);
                return;
            }

            if (levelChanged)
            {
                _dangerousFloorTimer = 0f;
                _cachedRumWorm = null;
                _prevPositions.Clear();
                _prevVelocities.Clear();
                _prevRootPositions.Clear();
                _prevRootVels.Clear();
                _prevOrbitAngles.Clear();
                _prevLaserAngles.Clear();
                _prevLaserOmegas.Clear();
            }

            _dangerousFloorTimer = Mathf.Max(0f, _dangerousFloorTimer - Time.fixedDeltaTime);
            ScanColliders(state, CupheadLevelCamera.Current);
        }

        private static void ScanColliders(WorldState state, CupheadLevelCamera cam)
        {
            _currPositions.Clear();
            _currVelocities.Clear();
            _currRootPositions.Clear();
            _currRootVels.Clear();
            _currOrbitAngles.Clear();
            _currLaserAngles.Clear();
            _currLaserOmegas.Clear();

            float dt = Mathf.Max(Time.fixedDeltaTime, 0.0001f);
            bool sawFloorHazard = false;

            Rect scanRect = cam.CalculateContainsBounds(new Vector2(650f, 400f));
            int count = Physics2D.OverlapBoxNonAlloc(scanRect.center, scanRect.size, 0f, _colliderBuffer);

            for (int i = 0; i < count; i++)
            {
                Collider2D col = _colliderBuffer[i];
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                    continue;

                int layer = col.gameObject.layer;
                if (layer == (int)Layers.Player ||
                    layer == (int)Layers.PlayerHurt ||
                    layer == (int)Layers.PlayerTrigger ||
                    layer == (int)Layers.Loader ||
                    col.CompareTag("Player") ||
                    col.CompareTag("PlayerProjectile"))
                {
                    continue;
                }

                bool hasOwnPlatform = col.GetComponent<LevelPlatform>() != null;
                bool hasOwnDealer = HasDirectPlayerDamageDealer(col);
                bool isHazardChild = (!hasOwnPlatform && (col.GetComponent<CollisionChild>() != null || hasOwnDealer)) ||
                                     col.GetComponent<ClownLevelRiders>() != null ||
                                     col.CompareTag("EnemyProjectile");
                var platform = isHazardChild ? null : col.GetComponentInParent<LevelPlatform>();
                int id = col.GetInstanceID();
                Vector2 center = GetColliderCenter(col, out bool isObb, out Vector2 obbHalf, out float obbRad);
                _currPositions[id] = center;

                bool hasPrevPos = _prevPositions.TryGetValue(id, out Vector2 prevPos);
                bool hasPrevVel = _prevVelocities.TryGetValue(id, out Vector2 prevVel);
                Vector2 vel = Vector2.zero;
                Vector2 accel = Vector2.zero;

                if (hasPrevPos)
                {
                    Vector2 rawVel = (center - prevPos) / dt;
                    // Reject huge single-frame teleports (>80 px/tick) while allowing 24fps stepped boss animations (e.g. Cactus lunge)
                    if (rawVel.sqrMagnitude > 4800f * 4800f)
                    {
                        vel = hasPrevVel ? prevVel : Vector2.zero;
                    }
                    else
                    {
                        vel = hasPrevVel ? Vector2.Lerp(prevVel, rawVel, 0.5f) : rawVel;
                        if (hasPrevVel)
                        {
                            Vector2 rawAccel = (rawVel - prevVel) / dt;
                            if (rawAccel.sqrMagnitude < 7500f * 7500f)
                                accel = rawAccel * 0.5f;
                        }
                    }
                    _currVelocities[id] = vel;
                }
                else if (col.attachedRigidbody != null && col.attachedRigidbody.velocity.sqrMagnitude > 1f)
                {
                    vel = col.attachedRigidbody.velocity;
                    _currVelocities[id] = vel;
                }

                bool isCircle = col is CircleCollider2D;
                float circleRadius = isCircle ? Mathf.Min(col.bounds.extents.x, col.bounds.extents.y) : 0f;

                var entity = new TrackedEntity
                {
                    InstanceId = id,
                    RootInstanceId = id,
                    Name = col.gameObject.name,
                    Bounds = col.bounds,
                    Velocity = vel,
                    Acceleration = accel,
                    IsCircle = isCircle,
                    CircleRadius = circleRadius,
                    IsObb = isObb,
                    ObbCenter = center,
                    ObbHalfSize = obbHalf,
                    ObbAngleRad = obbRad
                };

                if (platform != null)
                {
                    entity.IsPlatform = true;
                    entity.CanFallThrough = platform.canFallThrough;
                    state.Platforms.Add(entity);
                    state.AllDebug.Add(entity);
                    continue;
                }

                if (layer == (int)Layers.Bounds_Ground)
                {
                    state.Grounds.Add(col.bounds);
                    continue;
                }

                if (layer == (int)Layers.Bounds_Walls || layer == (int)Layers.Bounds_Ceiling)
                    continue;

                if (state.IsChessBoss && col.bounds.center.y > state.ArenaGround + 550f && vel.y >= -50f)
                {
                    var pawn = col.GetComponentInParent<ChessPawnLevelPawn>();
                    if (pawn != null && !pawn.inUse)
                        continue;
                }

                var receiver = col.GetComponent<DamageReceiver>();
                if (receiver == null)
                {
                    var receiverChild = col.GetComponent<DamageReceiverChild>();
                    if (receiverChild != null)
                        receiver = receiverChild.Receiver;
                }
                if (receiver != null && receiver.enabled &&
                    (receiver.type == DamageReceiver.Type.Enemy || receiver.type == DamageReceiver.Type.Other))
                {
                    entity.IsTarget = true;
                    state.Targets.Add(entity);
                }

                var proj = col.GetComponentInParent<AbstractProjectile>();
                if (proj != null && !proj.dead)
                {
                    entity.RootInstanceId = proj.gameObject.GetInstanceID();
                    if (proj.CanParry)
                        entity.IsParryable = true;

                    ExtractExactProjectileKinematics(proj, hasPrevPos, id, center, dt, ref entity);
                }
                else
                {
                    // Suppress 24fps animation collider-shift acceleration spikes on stationary/slow boss bodies
                    if ((entity.Bounds.size.x >= 140f || entity.Bounds.size.y >= 150f) &&
                        Mathf.Abs(entity.Velocity.x) < 150f && Mathf.Abs(entity.Velocity.y) < 150f)
                    {
                        entity.Acceleration = Vector2.zero;
                    }

                    if (isHazardChild && entity.Name == "Damage Shit!" && col.GetComponentInParent<AbstractFrogsLevelSlotBullet>() != null)
                    {
                        entity.IsExactProjectile = true;
                        entity.Acceleration = Vector2.zero;
                    }

                    if (isHazardChild && col.GetComponentInParent<RumRunnersLevelSnout>() != null)
                    {
                        entity.IsHazard = true;
                    }

                    var grammoLaser = col.GetComponentInParent<RumRunnersLevelLaser>();
                    var boxCol = col as BoxCollider2D;
                    if (grammoLaser != null && boxCol != null)
                    {
                        Vector3 lossy = col.transform.lossyScale;
                        Vector2 half = new Vector2(
                            Mathf.Abs(boxCol.size.x * lossy.x) * 0.5f,
                            Mathf.Abs(boxCol.size.y * lossy.y) * 0.5f + 6f);
                        Vector2 boxCenter = col.transform.TransformPoint(boxCol.offset);
                        float angleDeg = col.transform.eulerAngles.z;

                        entity.IsObb = true;
                        entity.ObbCenter = boxCenter;
                        entity.ObbHalfSize = half;
                        entity.ObbAngleRad = angleDeg * Mathf.Deg2Rad;

                        Vector2 pivot = grammoLaser.transform.position;
                        Vector2 rel = boxCenter - pivot;
                        if (rel.sqrMagnitude < 100f && grammoLaser.transform.parent != null)
                        {
                            pivot = grammoLaser.transform.parent.position;
                            rel = boxCenter - pivot;
                        }

                        float radius = rel.magnitude;
                        _currLaserAngles[id] = angleDeg;

                        float omega = 0f;
                        bool hasExactOmega = false;
                        if (_cachedRumWorm == null)
                            _cachedRumWorm = UnityEngine.Object.FindObjectOfType<RumRunnersLevelWorm>();

                        if (_cachedRumWorm != null && _cachedRumWorm.gameObject.activeInHierarchy)
                        {
                            var l1 = _wormLaser1Field?.GetValue(_cachedRumWorm) as RumRunnersLevelLaser;
                            var l2 = _wormLaser2Field?.GetValue(_cachedRumWorm) as RumRunnersLevelLaser;
                            if (grammoLaser == l1 && _wormSpeed1Field != null)
                            {
                                omega = (float)_wormSpeed1Field.GetValue(_cachedRumWorm) * Mathf.Deg2Rad;
                                hasExactOmega = true;
                            }
                            else if (grammoLaser == l2 && _wormSpeed2Field != null)
                            {
                                omega = (float)_wormSpeed2Field.GetValue(_cachedRumWorm) * Mathf.Deg2Rad;
                                hasExactOmega = true;
                            }
                        }

                        if (!hasExactOmega && radius > 20f && _prevLaserAngles.TryGetValue(id, out float prevAngleDeg))
                        {
                            float rawOmega = (Mathf.DeltaAngle(prevAngleDeg, angleDeg) / dt) * Mathf.Deg2Rad;
                            omega = _prevLaserOmegas.TryGetValue(id, out float prevOmega)
                                ? Mathf.Lerp(prevOmega, rawOmega, 0.5f)
                                : rawOmega;
                            _currLaserOmegas[id] = omega;
                            hasExactOmega = true;
                        }

                        if (radius > 20f && hasExactOmega)
                        {
                            entity.IsOrbiting = true;
                            entity.OrbitRootPos = pivot;
                            entity.OrbitRootVel = Vector2.zero;
                            entity.OrbitRadius = radius;
                            entity.OrbitAngleRad = Mathf.Atan2(rel.y, rel.x);
                            entity.OrbitOmegaRad = omega;
                            entity.IsExactProjectile = true;
                            entity.Acceleration = Vector2.zero;
                        }
                    }

                    var parrySwitch = col.GetComponentInParent<ParrySwitch>();
                    if (parrySwitch != null && parrySwitch.enabled && parrySwitch.IsParryable)
                    {
                        var therm = parrySwitch as OldManLevelParryThermometer;
                        if (therm == null || !therm.isActivated)
                        {
                            entity.IsParryable = true;
                            entity.IsParrySwitch = true;
                            entity.RootInstanceId = parrySwitch.gameObject.GetInstanceID();
                            if (parrySwitch is RumRunnersLevelSnoutTongue)
                            {
                                entity.IsHazard = true;
                                entity.IsExactProjectile = true;
                                entity.Acceleration = Vector2.zero;
                            }
                        }
                    }
                    else
                    {
                        entity.RootInstanceId = ResolveCollidableRootId(col, id);
                    }
                }

                if (entity.IsParryable)
                {
                    if (!state.IsChessBoss || entity.Bounds.center.y <= state.ArenaGround + 450f || entity.Velocity.y < -50f)
                        state.Parryables.Add(entity);
                }

                if (proj != null)
                {
                    if (!proj.dead && proj.GetDamagesType(DamageReceiver.Type.Player))
                        entity.IsHazard = true;
                }
                else if (HasPlayerDamageDealer(col) || col.CompareTag("EnemyProjectile") || col.GetComponent<ClownLevelRiders>() != null)
                {
                    entity.IsHazard = true;
                }

                if (entity.IsHazard)
                {
                    state.Hazards.Add(entity);

                    if (entity.Bounds.min.y <= state.ArenaGround + 60f &&
                        entity.Bounds.max.y <= state.ArenaGround + 160f &&
                        entity.Bounds.size.x >= 260f &&
                        entity.Bounds.min.x < 0f &&
                        entity.Bounds.max.x > state.ArenaLeft + 220f &&
                        Mathf.Abs(entity.Velocity.x) < 60f)
                    {
                        sawFloorHazard = true;
                    }
                }

                if (entity.IsHazard || entity.IsTarget || entity.IsParryable)
                    state.AllDebug.Add(entity);
            }

            bool standingOnGroundCollider = state.Grounded && !IsStandingOnAnyPlatform(state);
            state.HasSolidFloor = state.Grounds.Count > 0 || PlayerScanner.IsNamedGroundActive() || standingOnGroundCollider;

            if (sawFloorHazard && state.Platforms.Count > 0)
                _dangerousFloorTimer = 10f;
            else if (state.Platforms.Count == 0)
                _dangerousFloorTimer = 0f;

            float highestGroundY = -99999f;
            for (int i = 0; i < state.Grounds.Count; i++)
            {
                if (state.Grounds[i].max.y > highestGroundY)
                    highestGroundY = state.Grounds[i].max.y;
            }
            if (PlayerScanner.IsNamedGroundActive() && state.ArenaGround > highestGroundY)
                highestGroundY = state.ArenaGround;

            bool pitBlocksFloor = state.PitY > -90000f && (highestGroundY <= -90000f || state.PitY >= highestGroundY - 30f);
            bool activePitThreat = state.PitY > -90000f && (!state.HasSolidFloor || state.Platforms.Count > 0 || pitBlocksFloor);
            bool effectiveFloorHazard = state.Platforms.Count > 0 && (sawFloorHazard || _dangerousFloorTimer > 0f);

            state.FloorIsDangerous = !state.HasSolidFloor || activePitThreat || effectiveFloorHazard;

            // Update boss hints AFTER colliders & floor state are populated so hints see fresh Platforms/Parryables/Hazards
            BossHints.Update(state);
            BossHints.InjectSyntheticHazards(state);

            if (BossHints.Current.ForceFloorDangerous)
                state.FloorIsDangerous = true;

            _prevPositions.Clear();
            foreach (var kv in _currPositions)
                _prevPositions[kv.Key] = kv.Value;

            _prevVelocities.Clear();
            foreach (var kv in _currVelocities)
                _prevVelocities[kv.Key] = kv.Value;

            _prevRootPositions.Clear();
            foreach (var kv in _currRootPositions)
                _prevRootPositions[kv.Key] = kv.Value;

            _prevRootVels.Clear();
            foreach (var kv in _currRootVels)
                _prevRootVels[kv.Key] = kv.Value;

            _prevOrbitAngles.Clear();
            foreach (var kv in _currOrbitAngles)
                _prevOrbitAngles[kv.Key] = kv.Value;

            _prevLaserAngles.Clear();
            foreach (var kv in _currLaserAngles)
                _prevLaserAngles[kv.Key] = kv.Value;

            _prevLaserOmegas.Clear();
            foreach (var kv in _currLaserOmegas)
                _prevLaserOmegas[kv.Key] = kv.Value;
        }
    }
}