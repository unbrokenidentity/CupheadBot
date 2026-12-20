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

        private RumRunnersLevelAnteater _anteater;
        private RumRunnersLevelSnout _snout;
        private RumRunnersLevelMobBoss _mobBoss;
        private RumRunnersLevelLaser[] _lasers = new RumRunnersLevelLaser[0];

        public override int RefreshInterval => 10;

        public override void ClearRefs()
        {
            _anteater = null;
            _snout = null;
            _mobBoss = null;
            _lasers = new RumRunnersLevelLaser[0];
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
                _lasers = Object.FindObjectsOfType<RumRunnersLevelLaser>();
            else if (_lasers.Length > 0)
                _lasers = new RumRunnersLevelLaser[0];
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
            hints.SafeLeft = onLeft ? -220f : (state.ArenaLeft + 80f);
            hints.SafeRight = onLeft ? (state.ArenaRight - 80f) : 220f;
            hints.HasPreferredX = true;
            hints.PreferredX = onLeft ? 280f : -280f;

            if (_snout != null && _snout.isAttacking)
            {
                float snoutY = _snout.transform.position.y;
                if (Mathf.Abs(state.PlayerBounds.center.y - snoutY) < 130f)
                {
                    if (snoutY < state.ArenaGround + 120f)
                        hints.PreferHighPlatforms = true;
                    else if (snoutY > 100f)
                        hints.PreferLowPlatforms = true;
                    else if (state.PlayerPos.y >= snoutY - 30f)
                        hints.PreferHighPlatforms = true;
                    else
                        hints.PreferLowPlatforms = true;
                }
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            for (int i = 0; i < _lasers.Length; i++)
            {
                var laser = _lasers[i];
                if (laser == null || !laser.gameObject.activeInHierarchy) continue;

                var warnRenderers = _laserWarnRenderersField?.GetValue(laser) as SpriteRenderer[];
                if (warnRenderers == null || warnRenderers.Length == 0 || warnRenderers[0] == null || warnRenderers[0].color.a <= 0.15f)
                    continue;

                var children = _laserChildCollidersField?.GetValue(laser) as CollisionChild[];
                if (children == null) continue;

                for (int c = 0; c < children.Length; c++)
                {
                    if (children[c] == null) continue;
                    var box = children[c].GetComponent<BoxCollider2D>();
                    if (box == null || (box.enabled && box.gameObject.activeInHierarchy)) continue;

                    Vector3 lossy = box.transform.lossyScale;
                    Vector2 half = new Vector2(
                        Mathf.Abs(box.size.x * lossy.x) * 0.5f,
                        Mathf.Abs(box.size.y * lossy.y) * 0.5f);
                    Vector2 center = box.transform.TransformPoint(box.offset);
                    float angleRad = box.transform.eulerAngles.z * Mathf.Deg2Rad;
                    float absCos = Mathf.Abs(Mathf.Cos(angleRad));
                    float absSin = Mathf.Abs(Mathf.Sin(angleRad));
                    float aabbW = (absCos * half.x + absSin * half.y) * 2f;
                    float aabbH = (absSin * half.x + absCos * half.y) * 2f;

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
            float cx = onLeft ? -360f : 360f;
            Bounds synBounds = new Bounds(new Vector3(cx, snoutY, 0f), new Vector3(580f, 120f, 0f));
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
                IsHazard = true,
                IsSynthetic = true
            };
            state.Hazards.Add(snoutSyn);
            state.AllDebug.Add(snoutSyn);
        }
    }
}