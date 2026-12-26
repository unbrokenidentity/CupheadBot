using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    public static partial class WorldScanner
    {
        private static int ResolveCollidableRootId(Collider2D col, int fallbackId)
        {
            var cc = col.GetComponent<CollisionChild>();
            if (cc != null && _collisionParentField != null)
            {
                var parentObj = _collisionParentField.GetValue(cc) as AbstractCollidableObject;
                if (parentObj != null)
                    return parentObj.gameObject.GetInstanceID();
            }
            var aco = col.GetComponentInParent<AbstractCollidableObject>();
            return (aco != null) ? aco.gameObject.GetInstanceID() : fallbackId;
        }

        private static bool IsStandingOnAnyPlatform(WorldState state)
        {
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var p = state.Platforms[i];
                if (state.PlayerPos.x >= p.Bounds.min.x - 25f &&
                    state.PlayerPos.x <= p.Bounds.max.x + 25f &&
                    state.PlayerPos.y <= p.Bounds.max.y + 15f &&
                    state.PlayerPos.y >= p.Bounds.min.y - 25f &&
                    Mathf.Abs(state.PlayerPos.y - p.Bounds.max.y) < 45f)
                {
                    return true;
                }
            }
            return false;
        }

        private static Vector2 GetColliderCenter(Collider2D col, out bool isObb, out Vector2 obbHalf, out float obbRad)
        {
            isObb = false;
            obbHalf = Vector2.zero;
            obbRad = 0f;

            var box = col as BoxCollider2D;
            if (box != null)
            {
                float angleDeg = col.transform.eulerAngles.z;
                if (Mathf.Abs(Mathf.DeltaAngle(angleDeg, 0f)) > 2f)
                {
                    isObb = true;
                    Vector3 lossy = col.transform.lossyScale;
                    obbHalf = new Vector2(
                        Mathf.Abs(box.size.x * lossy.x) * 0.5f,
                        Mathf.Abs(box.size.y * lossy.y) * 0.5f);
                    obbRad = angleDeg * Mathf.Deg2Rad;
                    return col.transform.TransformPoint(box.offset);
                }
            }

            return col.bounds.center;
        }

        private static bool HasDirectPlayerDamageDealer(Collider2D col)
        {
            _monoBuffer.Clear();
            col.GetComponents<MonoBehaviour>(_monoBuffer);

            for (int i = 0; i < _monoBuffer.Count; i++)
            {
                MonoBehaviour mb = _monoBuffer[i];
                if (mb == null || !mb.enabled) continue;

                if (CheckMonoForPlayerDealer(mb))
                    return true;
            }
            return false;
        }

        private static bool HasPlayerDamageDealer(Collider2D col)
        {
            _monoBuffer.Clear();
            col.GetComponentsInParent<MonoBehaviour>(false, _monoBuffer);

            for (int i = 0; i < _monoBuffer.Count; i++)
            {
                MonoBehaviour mb = _monoBuffer[i];
                if (mb == null || !mb.enabled) continue;

                if (CheckMonoForPlayerDealer(mb))
                    return true;

                var cc = mb as CollisionChild;
                if (cc != null)
                {
                    if (_collisionParentField != null)
                    {
                        var parentObj = _collisionParentField.GetValue(cc) as AbstractCollidableObject;
                        if (parentObj != null && parentObj.enabled && CheckMonoForPlayerDealer(parentObj))
                            return true;
                    }
                    if (HasDelegatePlayerDealer(_ccOnPlayerCollisionField, cc) ||
                        HasDelegatePlayerDealer(_ccOnAnyCollisionField, cc))
                        return true;
                }
            }
            return false;
        }

        private static bool HasDelegatePlayerDealer(FieldInfo eventField, object instance)
        {
            if (eventField == null || instance == null) return false;
            var del = eventField.GetValue(instance) as Delegate;
            if (del == null) return false;

            Delegate[] list = del.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                var mb = list[i].Target as MonoBehaviour;
                if (mb != null && mb.enabled && CheckMonoForPlayerDealer(mb))
                    return true;
            }
            return false;
        }

        private static bool CheckMonoForPlayerDealer(MonoBehaviour mb)
        {
            FieldInfo[] fields = GetDealerFields(mb.GetType());
            for (int f = 0; f < fields.Length; f++)
            {
                var dealer = fields[f].GetValue(mb) as DamageDealer;
                if (dealer == null) continue;

                if (_damageTypesField != null)
                {
                    var types = _damageTypesField.GetValue(dealer) as DamageDealer.DamageTypesManager;
                    if (types != null && types.Player)
                        return true;
                }
                else
                {
                    return true;
                }
            }
            return false;
        }

        private static FieldInfo[] GetDealerFields(Type type)
        {
            if (_dealerFieldsCache.TryGetValue(type, out FieldInfo[] cached))
                return cached;

            var list = new List<FieldInfo>();
            Type cur = type;
            while (cur != null && cur != typeof(MonoBehaviour) && cur != typeof(object))
            {
                var fields = cur.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (fields[i].FieldType == typeof(DamageDealer))
                        list.Add(fields[i]);
                }
                cur = cur.BaseType;
            }

            cached = list.ToArray();
            _dealerFieldsCache[type] = cached;
            return cached;
        }
    }
}