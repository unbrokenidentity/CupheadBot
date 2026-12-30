using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace CupheadBot
{
    public static partial class FlightRecorder
    {
        private static readonly Collider2D[] _auditColliderBuf = new Collider2D[64];
        private static readonly List<MonoBehaviour> _auditMonoBuf = new List<MonoBehaviour>(16);
        private static readonly StringBuilder _compSb = new StringBuilder(128);

        private static readonly FieldInfo _receiverPlayerField =
            typeof(PlayerDamageReceiver).GetField("player", BindingFlags.Instance | BindingFlags.NonPublic);

        private struct TakeDamagePreState
        {
            public bool Valid;
            public int PreHp;
            public bool PreShield;
            public bool PreCanTake;
            public bool PreSuperInv;
            public PlayerDamageReceiver.State PreState;
        }

        private static void RefreshLiveAuditIfNeeded()
        {
            if (_lastWorldState != null && _lastWorldState.InLevel)
                _liveAuditCount = CaptureRawColliderAudit(_lastWorldState, _liveAuditColliders);
            else
                _liveAuditCount = 0;
        }

        private static int CaptureRawColliderAudit(WorldState state, ColliderAuditEntry[] dst)
        {
            if (state == null || !state.InLevel) return 0;

            Vector2 center = state.PlayerBounds.size.x > 0.1f ? (Vector2)state.PlayerBounds.center : state.PlayerPos;
            Vector2 pHalf = state.PlayerBounds.size.x > 0.1f ? (Vector2)state.PlayerBounds.extents : new Vector2(25f, 52f);
            Vector2 boxSize = pHalf * 2f + new Vector2(500f, 500f);

            int rawCount = Physics2D.OverlapBoxNonAlloc(center, boxSize, 0f, _auditColliderBuf);
            int outCount = 0;

            // Pick closest colliders to player hurtbox up to dst.Length
            for (int k = 0; k < dst.Length; k++)
            {
                float bestDist = float.MaxValue;
                int bestIdx = -1;

                for (int i = 0; i < rawCount; i++)
                {
                    Collider2D col = _auditColliderBuf[i];
                    if (col == null) continue;
                    int layer = col.gameObject.layer;
                    if (layer == (int)Layers.Player || layer == (int)Layers.PlayerHurt || layer == (int)Layers.PlayerTrigger)
                        continue;

                    int id = col.GetInstanceID();
                    bool already = false;
                    for (int j = 0; j < outCount; j++)
                    {
                        if (dst[j].InstanceId == id) { already = true; break; }
                    }
                    if (already) continue;

                    Bounds b = col.bounds;
                    float dist = CollisionMath.DistanceBoxBox(center, pHalf, b.center, b.extents);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0) break;
                if (outCount >= 6 && bestDist > 220f) break;

                Collider2D c = _auditColliderBuf[bestIdx];
                int cid = c.GetInstanceID();
                dst[outCount++] = new ColliderAuditEntry
                {
                    InstanceId = cid,
                    Name = c.gameObject.name,
                    LayerName = LayerMask.LayerToName(c.gameObject.layer),
                    Tag = c.gameObject.tag,
                    Enabled = c.enabled && c.gameObject.activeInHierarchy,
                    IsTrigger = c.isTrigger,
                    Bounds = c.bounds,
                    DistToPlayerBounds = bestDist,
                    Components = BuildComponentList(c),
                    TrackedStatus = ClassifyTrackedStatus(state, c, cid)
                };
            }

            return outCount;
        }

        private static string BuildComponentList(Collider2D col)
        {
            _compSb.Length = 0;
            _auditMonoBuf.Clear();
            col.GetComponents(_auditMonoBuf);
            for (int i = 0; i < _auditMonoBuf.Count && i < 5; i++)
            {
                if (_auditMonoBuf[i] == null) continue;
                if (_compSb.Length > 0) _compSb.Append(',');
                _compSb.Append(_auditMonoBuf[i].GetType().Name);
            }

            if (col.transform.parent != null)
            {
                _auditMonoBuf.Clear();
                col.transform.parent.GetComponents(_auditMonoBuf);
                for (int i = 0; i < _auditMonoBuf.Count && i < 3; i++)
                {
                    if (_auditMonoBuf[i] == null) continue;
                    if (_compSb.Length > 0) _compSb.Append(',');
                    _compSb.Append("P:").Append(_auditMonoBuf[i].GetType().Name);
                }
            }
            return _compSb.ToString();
        }

        private static string ClassifyTrackedStatus(WorldState state, Collider2D col, int id)
        {
            for (int i = 0; i < state.Hazards.Count; i++)
                if (state.Hazards[i].InstanceId == id) return "Hazard";
            for (int i = 0; i < state.Platforms.Count; i++)
                if (state.Platforms[i].InstanceId == id) return "Platform";
            for (int i = 0; i < state.Parryables.Count; i++)
                if (state.Parryables[i].InstanceId == id) return "Parry";
            for (int i = 0; i < state.Targets.Count; i++)
                if (state.Targets[i].InstanceId == id) return "Target";

            int layer = col.gameObject.layer;
            if (layer == (int)Layers.Bounds_Ground) return "Ground";
            if (layer == (int)Layers.Bounds_Walls || layer == (int)Layers.Bounds_Ceiling) return "Bounds";
            if (col.gameObject.CompareTag("Parry")) return "PlayerParry";
            return "IGNORED_BY_SCANNER";
        }

        [HarmonyPatch(typeof(PlayerDamageReceiver), "TakeDamage", new Type[] { typeof(DamageDealer.DamageInfo) })]
        private static class Patch_PlayerTakeDamage
        {
            private static void Prefix(PlayerDamageReceiver __instance, out TakeDamagePreState __state)
            {
                __state = default(TakeDamagePreState);
                var player = (_receiverPlayerField != null)
                    ? (_receiverPlayerField.GetValue(__instance) as AbstractPlayerController)
                    : __instance.GetComponent<AbstractPlayerController>();

                if (player == null || player.id != PlayerId.PlayerOne || player.stats == null)
                    return;

                __state = new TakeDamagePreState
                {
                    Valid = true,
                    PreHp = player.stats.Health,
                    PreShield = player.stats.ChaliceShieldOn,
                    PreCanTake = player.CanTakeDamage,
                    PreSuperInv = player.stats.SuperInvincible,
                    PreState = __instance.state
                };
            }

            private static void Postfix(PlayerDamageReceiver __instance, DamageDealer.DamageInfo info, TakeDamagePreState __state)
            {
                if (!__state.Valid || !BotInput.Enabled || info == null)
                    return;

                var player = (_receiverPlayerField != null)
                    ? (_receiverPlayerField.GetValue(__instance) as AbstractPlayerController)
                    : __instance.GetComponent<AbstractPlayerController>();
                if (player == null || player.stats == null)
                    return;

                int postHp = player.stats.Health;
                bool postShield = player.stats.ChaliceShieldOn;

                var dmg = new DamageAuditInfo
                {
                    Damage = info.damage,
                    Source = info.damageSource,
                    Direction = info.direction,
                    Origin = info.origin,
                    StoneTime = info.stoneTime,
                    PreReceiverState = __state.PreState,
                    PreCanTakeDamage = __state.PreCanTake,
                    PreSuperInvincible = __state.PreSuperInv,
                    PreChaliceShield = __state.PreShield,
                    PostChaliceShield = postShield
                };

                if (postHp < __state.PreHp)
                {
                    StartIncident(IncidentKind.Damage, __state.PreHp, postHp, true, dmg);
                }
                else if (__state.PreShield && !postShield)
                {
                    StartIncident(IncidentKind.ShieldBreak, __state.PreHp, postHp, true, dmg);
                }
                else if (info.stoneTime > 0f)
                {
                    StartIncident(IncidentKind.Stoned, __state.PreHp, postHp, true, dmg);
                }
            }
        }

        [HarmonyPatch(typeof(LevelPlayerController), "OnPitKnockUp")]
        private static class Patch_OnPitKnockUp
        {
            private static void Prefix(LevelPlayerController __instance)
            {
                if (!BotInput.Enabled || __instance == null || __instance.id != PlayerId.PlayerOne || __instance.stats == null)
                    return;

                // Record PitKnockUp even if PitSaver/FloatCharm prevents HP loss
                var dmg = new DamageAuditInfo
                {
                    Damage = 1f,
                    Source = DamageDealer.DamageSource.Pit,
                    Direction = DamageDealer.Direction.Neutral,
                    Origin = __instance.transform.position,
                    StoneTime = 0f,
                    PreReceiverState = __instance.damageReceiver != null ? __instance.damageReceiver.state : PlayerDamageReceiver.State.Vulnerable,
                    PreCanTakeDamage = __instance.CanTakeDamage,
                    PreSuperInvincible = __instance.stats.SuperInvincible,
                    PreChaliceShield = __instance.stats.ChaliceShieldOn,
                    PostChaliceShield = __instance.stats.ChaliceShieldOn
                };
                StartIncident(IncidentKind.PitKnockUp, __instance.stats.Health, __instance.stats.Health, true, dmg);
            }
        }
    }
}