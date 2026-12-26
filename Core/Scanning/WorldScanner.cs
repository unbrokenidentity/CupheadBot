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
        private static readonly Dictionary<int, float> _prevMoveFixedTime = new Dictionary<int, float>(256);
        private static readonly Dictionary<int, float> _currMoveFixedTime = new Dictionary<int, float>(256);
        private static int _prevScanFrameCount = -1;

        private static readonly Dictionary<int, Vector2> _prevRootPositions = new Dictionary<int, Vector2>(64);
        private static readonly Dictionary<int, Vector2> _currRootPositions = new Dictionary<int, Vector2>(64);
        private static readonly Dictionary<int, Vector2> _prevRootObjPositions = new Dictionary<int, Vector2>(256);
        private static readonly Dictionary<int, Vector2> _currRootObjPositions = new Dictionary<int, Vector2>(256);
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
        private static readonly FieldInfo _ccOnPlayerCollisionField =
            typeof(CollisionChild).GetField("OnPlayerCollision", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _ccOnAnyCollisionField =
            typeof(CollisionChild).GetField("OnAnyCollision", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _bpAccumGravField =
            typeof(BasicProjectile).GetField("_accumulativeGravity", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _cloudSpeedField =
            typeof(DragonLevelCloudPlatform).GetField("speed", BindingFlags.Instance | BindingFlags.NonPublic);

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
                _cachedRumWorm = null;
                BossHints.Update(state);
                return;
            }

            if (levelChanged)
            {
                _cachedRumWorm = null;
                _prevPositions.Clear();
                _prevVelocities.Clear();
                _prevMoveFixedTime.Clear();
                _prevScanFrameCount = -1;
                _prevRootPositions.Clear();
                _prevRootObjPositions.Clear();
                _prevRootVels.Clear();
                _prevOrbitAngles.Clear();
                _prevLaserAngles.Clear();
                _prevLaserOmegas.Clear();
            }

            ScanColliders(state, CupheadLevelCamera.Current);
        }

        private static void ScanColliders(WorldState state, CupheadLevelCamera cam)
        {
            _currPositions.Clear();
            _currVelocities.Clear();
            _currMoveFixedTime.Clear();
            _currRootPositions.Clear();
            _currRootObjPositions.Clear();
            _currRootVels.Clear();
            _currOrbitAngles.Clear();
            _currLaserAngles.Clear();
            _currLaserOmegas.Clear();

            int curFrame = Time.frameCount;
            bool sameRenderFrame = (curFrame == _prevScanFrameCount);
            _prevScanFrameCount = curFrame;
            float nowFixed = Time.fixedTime;
            float dt = Mathf.Max(Time.fixedDeltaTime, 0.0001f);
            float arenaWidth = Mathf.Max(400f, state.ArenaRight - state.ArenaLeft);
            bool instantFullFloorHazard = false;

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
                var proj = col.GetComponentInParent<AbstractProjectile>();
                int id = col.GetInstanceID();
                Vector2 center = GetColliderCenter(col, out bool isObb, out Vector2 obbHalf, out float obbRad);
                _currPositions[id] = center;

                bool useSmoothRoot = platform == null && proj == null;
                Vector2 rootObjPos = center;
                bool hasPrevRootObjPos = false;
                Vector2 prevRootObjPos = Vector2.zero;
                if (useSmoothRoot)
                {
                    // Track the collider's actual world center: boss colliders (Dragon Torch/layers,
                    // etc.) animate BoxCollider2D.offset/size while their transform stays stationary,
                    // so tracking transform.position gave a false v=(0,0).
                    rootObjPos = center;
                    _currRootObjPositions[id] = rootObjPos;
                    hasPrevRootObjPos = _prevRootObjPositions.TryGetValue(id, out prevRootObjPos);
                }

                bool hasPrevPos = _prevPositions.TryGetValue(id, out Vector2 prevPos);
                bool hasPrevVel = _prevVelocities.TryGetValue(id, out Vector2 prevVel);
                bool hasPrevMoveTime = _prevMoveFixedTime.TryGetValue(id, out float prevMoveTime);
                Vector2 vel = Vector2.zero;
                Vector2 accel = Vector2.zero;

                if (useSmoothRoot && hasPrevRootObjPos)
                {
                    Vector2 delta = rootObjPos - prevRootObjPos;
                    if (delta.sqrMagnitude < 0.0001f)
                    {
                        float sinceMove = hasPrevMoveTime ? (nowFixed - prevMoveTime) : 999f;
                        if (sameRenderFrame || sinceMove <= 0.045f)
                        {
                            vel = hasPrevVel ? prevVel : Vector2.zero;
                            if (hasPrevMoveTime) _currMoveFixedTime[id] = prevMoveTime;
                        }
                        else
                        {
                            vel = hasPrevVel ? prevVel * 0.5f : Vector2.zero;
                            if (vel.sqrMagnitude < 4f) vel = Vector2.zero;
                            _currMoveFixedTime[id] = nowFixed;
                        }
                    }
                    else
                    {
                        float moveDt = hasPrevMoveTime ? Mathf.Clamp(nowFixed - prevMoveTime, dt, 0.5f) : dt;
                        Vector2 rawVel = delta / moveDt;
                        if (rawVel.sqrMagnitude > 4800f * 4800f)
                        {
                            vel = hasPrevVel ? prevVel : Vector2.zero;
                        }
                        else
                        {
                            vel = hasPrevVel ? Vector2.Lerp(prevVel, rawVel, 0.5f) : rawVel;
                            if (hasPrevVel)
                            {
                                Vector2 rawAccel = (rawVel - prevVel) / moveDt;
                                if (rawAccel.sqrMagnitude < 7500f * 7500f)
                                    accel = rawAccel * 0.5f;
                            }
                        }
                        _currMoveFixedTime[id] = nowFixed;
                    }
                    _currVelocities[id] = vel;
                }
                else if (useSmoothRoot)
                {
                    _currMoveFixedTime[id] = nowFixed;
                }
                else if (hasPrevPos)
                {
                    Vector2 delta = center - prevPos;
                    if (delta.sqrMagnitude < 0.0001f && sameRenderFrame)
                    {
                        vel = hasPrevVel ? prevVel : Vector2.zero;
                        if (hasPrevMoveTime) _currMoveFixedTime[id] = prevMoveTime;
                    }
                    else
                    {
                        float moveDt = hasPrevMoveTime ? Mathf.Clamp(nowFixed - prevMoveTime, dt, 0.5f) : dt;
                        Vector2 rawVel = delta / moveDt;
                        // Reject huge single-frame teleports (>80 px/tick) while allowing 24fps stepped boss animations
                        if (rawVel.sqrMagnitude > 4800f * 4800f)
                        {
                            vel = hasPrevVel ? prevVel : Vector2.zero;
                        }
                        else
                        {
                            if (platform != null && hasPrevVel)
                            {
                                vel = (rawVel.sqrMagnitude < 1f && prevVel.sqrMagnitude > 100f)
                                    ? prevVel
                                    : Vector2.Lerp(prevVel, rawVel, 0.2f);
                            }
                            else
                            {
                                vel = hasPrevVel ? Vector2.Lerp(prevVel, rawVel, 0.5f) : rawVel;
                                if (hasPrevVel && platform == null)
                                {
                                    Vector2 rawAccel = (rawVel - prevVel) / moveDt;
                                    if (rawAccel.sqrMagnitude < 7500f * 7500f)
                                        accel = rawAccel * 0.5f;
                                }
                            }
                        }
                        _currMoveFixedTime[id] = nowFixed;
                    }
                    _currVelocities[id] = vel;
                }
                else if (col.attachedRigidbody != null && col.attachedRigidbody.velocity.sqrMagnitude > 1f)
                {
                    vel = col.attachedRigidbody.velocity;
                    _currVelocities[id] = vel;
                    _currMoveFixedTime[id] = nowFixed;
                }
                else
                {
                    _currMoveFixedTime[id] = nowFixed;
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
                    ObbAngleRad = obbRad,
                    HasSmoothRoot = useSmoothRoot,
                    RootSmoothPos = rootObjPos,
                    RootLocalOffset = useSmoothRoot ? (center - rootObjPos) : Vector2.zero
                };

                if (platform != null)
                {
                    if (platform is DragonLevelCloudPlatform cloudPlat && _cloudSpeedField != null)
                    {
                        float cloudSpd = ReadFloat(_cloudSpeedField, cloudPlat);
                        entity.Velocity = new Vector2(-DragonLevel.SPEED * cloudSpd, 0f);
                        entity.Acceleration = Vector2.zero;
                    }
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

                var projRef = proj;
                if (projRef != null && !projRef.dead)
                {
                    entity.RootInstanceId = proj.gameObject.GetInstanceID();
                    if (proj.CanParry)
                        entity.IsParryable = true;

                    ExtractExactProjectileKinematics(proj, state, hasPrevPos, id, center, dt, ref entity);
                    if (!hasPrevPos && !entity.IsExactProjectile && entity.Velocity.sqrMagnitude < 4f)
                        entity.IsUnknownSpawnProj = true;
                }
                else
                {
                    // Suppress 24fps animation collider-shift acceleration spikes on stationary/slow non-projectile colliders
                    if (Mathf.Abs(entity.Velocity.x) < 150f && Mathf.Abs(entity.Velocity.y) < 150f)
                    {
                        entity.Acceleration = Vector2.zero;
                    }
                    else if (Mathf.Abs(entity.Acceleration.x) > 800f && Mathf.Abs(entity.Velocity.x) < 250f)
                    {
                        entity.Acceleration.x = 0f;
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
                                omega = ReadFloat(_wormSpeed1Field, _cachedRumWorm) * Mathf.Deg2Rad;
                                hasExactOmega = true;
                            }
                            else if (grammoLaser == l2 && _wormSpeed2Field != null)
                            {
                                omega = ReadFloat(_wormSpeed2Field, _cachedRumWorm) * Mathf.Deg2Rad;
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

                    // Instantaneous (no sticky timer) detection only if a stationary hazard covers >60% of the floor
                    if (entity.Bounds.min.y <= state.ArenaGround + 60f &&
                        entity.Bounds.max.y <= state.ArenaGround + 160f &&
                        entity.Bounds.size.x >= arenaWidth * 0.60f &&
                        Mathf.Abs(entity.Velocity.x) < 25f &&
                        Mathf.Abs(entity.Velocity.y) < 25f)
                    {
                        instantFullFloorHazard = true;
                    }
                }

                if (entity.IsHazard || entity.IsTarget || entity.IsParryable)
                    state.AllDebug.Add(entity);
            }

            bool standingOnGroundCollider = state.Grounded && !IsStandingOnAnyPlatform(state);
            state.HasSolidFloor = state.Grounds.Count > 0 || PlayerScanner.IsNamedGroundActive() || standingOnGroundCollider;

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
            bool effectiveFloorHazard = state.Platforms.Count > 0 && instantFullFloorHazard;

            state.FloorIsDangerous = !state.HasSolidFloor || activePitThreat || effectiveFloorHazard;

            // Update boss hints AFTER colliders & floor state are populated so hints see fresh Platforms/Parryables/Hazards
            BossHints.Update(state);
            BossHints.InjectSyntheticHazards(state);
            BossHints.PostProcessEntities(state);

            if (BossHints.Current.ForceFloorDangerous)
                state.FloorIsDangerous = true;

            _prevPositions.Clear();
            foreach (var kv in _currPositions)
                _prevPositions[kv.Key] = kv.Value;

            _prevVelocities.Clear();
            foreach (var kv in _currVelocities)
                _prevVelocities[kv.Key] = kv.Value;

            _prevMoveFixedTime.Clear();
            foreach (var kv in _currMoveFixedTime)
                _prevMoveFixedTime[kv.Key] = kv.Value;

            _prevRootPositions.Clear();
            foreach (var kv in _currRootPositions)
                _prevRootPositions[kv.Key] = kv.Value;

            _prevRootObjPositions.Clear();
            foreach (var kv in _currRootObjPositions)
                _prevRootObjPositions[kv.Key] = kv.Value;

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