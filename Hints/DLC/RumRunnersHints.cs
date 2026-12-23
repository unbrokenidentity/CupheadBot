using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class RumRunnersHints : BossHintModule
    {
        private static readonly FieldInfo _onLeftField =
            typeof(RumRunnersLevelAnteater).GetField("onLeft", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _snoutField =
            typeof(RumRunnersLevelAnteater).GetField("snout", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mobBossField =
            typeof(RumRunnersLevelAnteater).GetField("mobBoss", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mobBegunField =
            typeof(RumRunnersLevelMobBoss).GetField("begun", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _laserWarnRenderersField =
            typeof(RumRunnersLevelLaser).GetField("warningRenderers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _laserChildCollidersField =
            typeof(RumRunnersLevelLaser).GetField("childColliders", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mineExplodingField =
            typeof(RumRunnersLevelMine).GetField("exploding", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _mineTimerField =
            typeof(RumRunnersLevelMine).GetField("timer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormLaser1Field =
            typeof(RumRunnersLevelWorm).GetField("laserGroup1", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormLaser2Field =
            typeof(RumRunnersLevelWorm).GetField("laserGroup2", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormSpeed1Field =
            typeof(RumRunnersLevelWorm).GetField("groupSpeed1", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _wormSpeed2Field =
            typeof(RumRunnersLevelWorm).GetField("groupSpeed2", BindingFlags.Instance | BindingFlags.NonPublic);

        private RumRunnersLevelAnteater _anteater;
        private RumRunnersLevelSnout _snout;
        private RumRunnersLevelMobBoss _mobBoss;
        private RumRunnersLevelWorm _worm;
        private RumRunnersLevelLaser[] _lasers = new RumRunnersLevelLaser[0];
        private RumRunnersLevelMine[] _mines = new RumRunnersLevelMine[0];
        private RumRunnersLevelGrub[] _grubs = new RumRunnersLevelGrub[0];

        public override int RefreshInterval => 10;

        public override void ClearRefs()
        {
            _anteater = null;
            _snout = null;
            _mobBoss = null;
            _worm = null;
            _lasers = new RumRunnersLevelLaser[0];
            _mines = new RumRunnersLevelMine[0];
            _grubs = new RumRunnersLevelGrub[0];
        }

        public override void CacheComponents()
        {
            if (_anteater == null)
            {
                _anteater = Object.FindObjectOfType<RumRunnersLevelAnteater>();
                if (_anteater != null)
                {
                    if (_snoutField != null)
                        _snout = _snoutField.GetValue(_anteater) as RumRunnersLevelSnout;
                    if (_mobBossField != null)
                        _mobBoss = _mobBossField.GetValue(_anteater) as RumRunnersLevelMobBoss;
                }
            }

            if (_anteater == null || !_anteater.gameObject.activeInHierarchy)
            {
                if (_worm == null)
                    _worm = Object.FindObjectOfType<RumRunnersLevelWorm>();
                _lasers = Object.FindObjectsOfType<RumRunnersLevelLaser>();
                _mines = Object.FindObjectsOfType<RumRunnersLevelMine>();
                _grubs = Object.FindObjectsOfType<RumRunnersLevelGrub>();
            }
            else
            {
                if (_lasers.Length > 0) _lasers = new RumRunnersLevelLaser[0];
                if (_mines.Length > 0) _mines = new RumRunnersLevelMine[0];
                if (_grubs.Length > 0) _grubs = new RumRunnersLevelGrub[0];
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_anteater == null || !_anteater.gameObject.activeInHierarchy)
                return;

            bool mobBegun = _mobBoss != null && _mobBegunField != null && (bool)_mobBegunField.GetValue(_mobBoss);
            if (mobBegun)
                return;

            bool onLeft = _onLeftField != null && (bool)_onLeftField.GetValue(_anteater);
            hints.HasSafeBounds = true;
            hints.SafeLeft = onLeft ? -240f : (state.ArenaLeft + 60f);
            hints.SafeRight = onLeft ? (state.ArenaRight - 60f) : 240f;
            hints.HasPreferredX = true;
            hints.PreferredX = onLeft ? 280f : -280f;

            if (_snout != null && _snout.isAttacking)
            {
                float snoutY = _snout.transform.position.y;
                if (Mathf.Abs(state.PlayerBounds.center.y - snoutY) < 130f)
                {
                    bool outsideSnoutBody = onLeft ? (state.PlayerPos.x > -270f) : (state.PlayerPos.x < 270f);
                    if (snoutY < state.ArenaGround + 180f)
                    {
                        if (outsideSnoutBody && state.PlayerPos.y < snoutY - 60f)
                            hints.PreferDuck = true;
                    }
                    else if (snoutY > 100f)
                    {
                        hints.PreferLowPlatforms = true;
                    }
                    else if (state.PlayerPos.y >= snoutY - 30f)
                    {
                        hints.PreferHighPlatforms = true;
                    }
                    else
                    {
                        hints.PreferLowPlatforms = true;
                    }
                }
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            for (int i = 0; i < _grubs.Length; i++)
            {
                var grub = _grubs[i];
                if (grub == null || !grub.gameObject.activeInHierarchy || !grub.startedEntering || grub.moving)
                    continue;

                var col = grub.GetComponent<Collider2D>();
                if (col != null && col.enabled && col.gameObject.activeInHierarchy)
                    continue;

                const float radius = 56f;
                Vector3 pos = grub.transform.position + new Vector3(0f, -10f, 0f);
                var grubSyn = new TrackedEntity
                {
                    InstanceId = grub.gameObject.GetInstanceID() ^ 0x3D92B7,
                    RootInstanceId = grub.gameObject.GetInstanceID(),
                    Name = "Syn_GrubEnter",
                    Bounds = new Bounds(pos, new Vector3(radius * 2f, radius * 2f, 0f)),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    IsCircle = true,
                    CircleRadius = radius,
                    ActiveFromDelay = 0.20f,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(grubSyn);
                state.AllDebug.Add(grubSyn);
            }

            for (int i = 0; i < _mines.Length; i++)
            {
                var mine = _mines[i];
                if (mine == null || !mine.gameObject.activeInHierarchy) continue;
                if (mine.transform.position.y > 450f) continue;

                var col = mine.GetComponent<Collider2D>();
                if (col != null && col.enabled && col.gameObject.activeInHierarchy) continue;

                bool exploding = _mineExplodingField != null && (bool)_mineExplodingField.GetValue(mine);
                float timer = (_mineTimerField != null) ? (float)_mineTimerField.GetValue(mine) : 99f;
                float radius = (exploding || timer <= 0.8f) ? 108f : 88f;
                Vector3 pos = mine.transform.position;

                var mineSyn = new TrackedEntity
                {
                    InstanceId = mine.gameObject.GetInstanceID() ^ 0x4E81C3,
                    RootInstanceId = mine.gameObject.GetInstanceID(),
                    Name = exploding ? "Syn_MineExplode" : "Syn_MineArmed",
                    Bounds = new Bounds(pos, new Vector3(radius * 2f, radius * 2f, 0f)),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    IsCircle = true,
                    CircleRadius = radius,
                    ActiveFromDelay = exploding ? 0f : Mathf.Max(0f, timer - 0.8f),
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(mineSyn);
                state.AllDebug.Add(mineSyn);
            }

            RumRunnersLevelLaser wormL1 = (_worm != null) ? (_wormLaser1Field?.GetValue(_worm) as RumRunnersLevelLaser) : null;
            RumRunnersLevelLaser wormL2 = (_worm != null) ? (_wormLaser2Field?.GetValue(_worm) as RumRunnersLevelLaser) : null;

            for (int i = 0; i < _lasers.Length; i++)
            {
                var laser = _lasers[i];
                if (laser == null || !laser.gameObject.activeInHierarchy) continue;

                var warnRenderers = _laserWarnRenderersField?.GetValue(laser) as SpriteRenderer[];
                bool warnVisible = warnRenderers != null && warnRenderers.Length > 0 &&
                                   warnRenderers[0] != null && warnRenderers[0].color.a > 0.15f;
                bool turningOn = laser.animator != null && laser.animator.GetBool("On");
                if (!warnVisible && !turningOn)
                    continue;

                var children = _laserChildCollidersField?.GetValue(laser) as CollisionChild[];
                if (children == null) continue;

                float omegaRad = 0f;
                bool hasOmega = false;
                if (_worm != null && _worm.gameObject.activeInHierarchy)
                {
                    if (laser == wormL1 && _wormSpeed1Field != null)
                    {
                        omegaRad = (float)_wormSpeed1Field.GetValue(_worm) * Mathf.Deg2Rad;
                        hasOmega = true;
                    }
                    else if (laser == wormL2 && _wormSpeed2Field != null)
                    {
                        omegaRad = (float)_wormSpeed2Field.GetValue(_worm) * Mathf.Deg2Rad;
                        hasOmega = true;
                    }
                }

                Vector2 pivot = laser.transform.position;
                if (pivot.sqrMagnitude < 100f && laser.transform.parent != null)
                    pivot = laser.transform.parent.position;

                for (int c = 0; c < children.Length; c++)
                {
                    if (children[c] == null) continue;
                    var box = children[c].GetComponent<BoxCollider2D>();
                    if (box == null || (box.enabled && box.gameObject.activeInHierarchy)) continue;

                    Vector3 lossy = box.transform.lossyScale;
                    Vector2 half = new Vector2(
                        Mathf.Abs(box.size.x * lossy.x) * 0.5f,
                        Mathf.Abs(box.size.y * lossy.y) * 0.5f + 6f);
                    Vector2 center = box.transform.TransformPoint(box.offset);
                    float angleRad = box.transform.eulerAngles.z * Mathf.Deg2Rad;
                    float absCos = Mathf.Abs(Mathf.Cos(angleRad));
                    float absSin = Mathf.Abs(Mathf.Sin(angleRad));
                    float aabbW = (absCos * half.x + absSin * half.y) * 2f;
                    float aabbH = (absSin * half.x + absCos * half.y) * 2f;

                    Vector2 rel = center - pivot;
                    float radius = rel.magnitude;

                    var syn = new TrackedEntity
                    {
                        InstanceId = box.GetInstanceID() ^ 0x5B21A4,
                        RootInstanceId = box.GetInstanceID(),
                        Name = "Syn_GrammoLaserWarn",
                        Bounds = new Bounds(center, new Vector3(aabbW, aabbH, 0f)),
                        Velocity = Vector2.zero,
                        Acceleration = Vector2.zero,
                        IsObb = true,
                        ObbCenter = center,
                        ObbHalfSize = half,
                        ObbAngleRad = angleRad,
                        IsOrbiting = hasOmega && radius > 20f,
                        OrbitRootPos = pivot,
                        OrbitRootVel = Vector2.zero,
                        OrbitRadius = radius,
                        OrbitAngleRad = Mathf.Atan2(rel.y, rel.x),
                        OrbitOmegaRad = omegaRad,
                        ActiveFromDelay = 0.55f,
                        IsHazard = true,
                        IsSynthetic = true
                    };
                    state.Hazards.Add(syn);
                    state.AllDebug.Add(syn);
                }
            }

            if (_anteater == null || !_anteater.gameObject.activeInHierarchy || _snout == null || !_snout.isAttacking)
                return;

            bool mobBegun = _mobBoss != null && _mobBegunField != null && (bool)_mobBegunField.GetValue(_mobBoss);
            if (mobBegun)
                return;

            bool onLeft = _onLeftField != null && (bool)_onLeftField.GetValue(_anteater);
            float snoutY = _snout.transform.position.y;
            float cx = onLeft ? -570f : 570f;
            Bounds synBounds = new Bounds(new Vector3(cx, snoutY - 30f, 0f), new Vector3(500f, 180f, 0f));
            if (state.PlayerBounds.Intersects(synBounds))
                return;

            var snoutSyn = new TrackedEntity
            {
                InstanceId = _snout.gameObject.GetInstanceID() ^ 0x6C42E1,
                RootInstanceId = _snout.gameObject.GetInstanceID(),
                Name = "Syn_SnoutLane",
                Bounds = synBounds,
                Velocity = Vector2.zero,
                Acceleration = Vector2.zero,
                ActiveFromDelay = 0.20f,
                IsHazard = true,
                IsSynthetic = true
            };
            state.Hazards.Add(snoutSyn);
            state.AllDebug.Add(snoutSyn);
        }
    }
}