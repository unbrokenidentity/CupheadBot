using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DragonHints : BossHintModule
    {
        private static readonly FieldInfo _levelPropsField =
            typeof(DragonLevel).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _leftTorchField =
            typeof(DragonLevelLeftSideDragon).GetField("torch", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _leftCounterField =
            typeof(DragonLevelLeftSideDragon).GetField("Counter", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _leftMiddleHeadField =
            typeof(DragonLevelLeftSideDragon).GetField("middleHead", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _marcherPropsField =
            typeof(DragonLevelFireMarcher).GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _marcherWantsJumpField =
            typeof(DragonLevelFireMarcher).GetField("wantsToJump", BindingFlags.Instance | BindingFlags.NonPublic);

        private DragonLevelTail _dragonTail;
        private DragonLevelLeftSideDragon _leftDragon;
        private DragonLevelDragon _dragon;
        private BoxCollider2D _torchCollider;
        private Animator _middleHeadAnim;
        private DragonLevelFireMarcher[] _fireMarchers = new DragonLevelFireMarcher[0];

        public override int RefreshInterval => 10;

        public override void ClearRefs()
        {
            _dragonTail = null;
            _leftDragon = null;
            _dragon = null;
            _torchCollider = null;
            _middleHeadAnim = null;
            _fireMarchers = new DragonLevelFireMarcher[0];
        }

        public override void CacheComponents()
        {
            if (_dragonTail == null) _dragonTail = Object.FindObjectOfType<DragonLevelTail>();
            if (_leftDragon == null) _leftDragon = Object.FindObjectOfType<DragonLevelLeftSideDragon>();
            if (_dragon == null) _dragon = Object.FindObjectOfType<DragonLevelDragon>();

            if (_leftDragon != null && _torchCollider == null && _leftMiddleHeadField != null)
            {
                var mh = _leftMiddleHeadField.GetValue(_leftDragon) as Transform;
                if (mh != null)
                {
                    _middleHeadAnim = mh.GetComponent<Animator>();
                    foreach (var col in mh.GetComponentsInChildren<BoxCollider2D>(true))
                    {
                        if (col != null && col.gameObject.name == "Torch")
                        {
                            _torchCollider = col;
                            break;
                        }
                    }
                    if (_torchCollider == null)
                        _torchCollider = mh.GetComponent<BoxCollider2D>();
                }
            }

            if (_leftDragon != null &&
                (_leftDragon.state == DragonLevelLeftSideDragon.State.Fire ||
                 _leftDragon.state == DragonLevelLeftSideDragon.State.Transition))
                _fireMarchers = Object.FindObjectsOfType<DragonLevelFireMarcher>();
            else if (_fireMarchers.Length > 0)
                _fireMarchers = new DragonLevelFireMarcher[0];
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            hints.ForceFloorDangerous = true;
            hints.WallMarginOverride = 190f;
            hints.WallPenaltyScale = 0.8f;

            if (_dragon != null && _dragon.gameObject.activeInHierarchy)
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft - 200f;
                hints.SafeRight = Mathf.Min(290f, _dragon.transform.position.x - 15f);
            }

            if (_dragonTail != null && _dragonTail.state == DragonLevelTail.State.Tail &&
                _dragonTail.transform.position.y > -1060f && state.PlayerPos.y < 330f)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _dragonTail.transform.position.x;
                hints.AvoidHalfWidth = 95f;
            }

            if (_leftDragon != null)
            {
                if (_leftDragon.state == DragonLevelLeftSideDragon.State.Fire)
                {
                    hints.HasSafeBounds = true;
                    hints.SafeLeft = _leftDragon.transform.position.x + 170f;
                    hints.SafeRight = state.ArenaRight - 40f;
                    hints.PreferHighPlatforms = true;
                }
                else if (_leftDragon.state == DragonLevelLeftSideDragon.State.Transition)
                {
                    hints.HasSafeBounds = true;
                    hints.SafeLeft = _leftDragon.transform.position.x + 175f;
                    hints.SafeRight = state.ArenaRight - 40f;
                    hints.PreferHighPlatforms = true;
                }
                else if (_leftDragon.state == DragonLevelLeftSideDragon.State.ThreeHeads)
                {
                    hints.HasSafeBounds = true;
                    hints.SafeLeft = _leftDragon.transform.position.x + 175f;
                    hints.SafeRight = state.ArenaRight - 40f;
                    hints.HasPreferredX = true;
                    hints.PreferredX = 140f;

                    bool torchActive = _torchCollider != null && _torchCollider.enabled && _torchCollider.gameObject.activeInHierarchy;
                    bool torchThreat = TryGetTorchTiming(out float torchDelay, out float torchY, out _);
                    if (torchActive || (torchThreat && torchDelay <= 0.85f))
                    {
                        float effectiveY = torchActive ? _torchCollider.transform.TransformPoint(_torchCollider.offset).y : torchY;
                        if (state.PlayerPos.y >= effectiveY + 55f)
                            hints.PreferHighPlatforms = true;
                        else
                            hints.PreferLowPlatforms = true;
                    }
                    else if (state.PlayerPos.y < -120f || state.PlayerPos.y > 0f)
                    {
                        hints.PreferHighPlatforms = true;
                    }
                }
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            if (_leftDragon == null || !_leftDragon.gameObject.activeInHierarchy ||
                _leftDragon.state != DragonLevelLeftSideDragon.State.ThreeHeads)
            {
                return;
            }

            if (_torchCollider != null && _torchCollider.enabled && _torchCollider.gameObject.activeInHierarchy)
                return;

            if (!TryGetTorchTiming(out float activeDelay, out float torchY, out float torchHeight))
                return;

            if (activeDelay > 0.85f)
                return;

            float leftX = -125f;
            float rightX = state.ArenaRight - 10f;
            float cx = (leftX + rightX) * 0.5f;
            float width = Mathf.Max(100f, rightX - leftX);
            int baseId = (_torchCollider != null) ? _torchCollider.GetInstanceID() : _leftDragon.gameObject.GetInstanceID();

            var syn = new TrackedEntity
            {
                InstanceId = baseId ^ 0x544F52,
                RootInstanceId = baseId,
                Name = "Syn_DragonTorch",
                Bounds = new Bounds(new Vector3(cx, torchY, 0f), new Vector3(width, torchHeight, 0f)),
                Velocity = Vector2.zero,
                Acceleration = Vector2.zero,
                ActiveFromDelay = activeDelay,
                IsHazard = true,
                IsSynthetic = true
            };
            state.Hazards.Add(syn);
            state.AllDebug.Add(syn);
        }

        private bool TryGetTorchTiming(out float activeDelay, out float centerY, out float height)
        {
            activeDelay = 99f;
            centerY = 22f;
            height = 104f;

            if (_leftDragon == null || _leftDragon.animator == null)
                return false;

            var anim = _leftDragon.animator;
            var info4 = anim.GetCurrentAnimatorStateInfo(4);
            bool isWarn1 = info4.IsName("Torch_Warning_One");
            bool isWarn2 = info4.IsName("Torch_Warning_Two");
            bool isCont = info4.IsName("Torch_Continue") || info4.IsName("Torch_Continue_Two");
            bool torchPending = _leftTorchField != null && (bool)_leftTorchField.GetValue(_leftDragon);

            if (!isWarn1 && !isWarn2 && !isCont && (!torchPending || info4.IsName("Torch_End")))
                return false;

            int warnDur1 = 18;
            int warnDur2 = 12;
            var lvl = Level.Current as DragonLevel;
            if (lvl != null && _levelPropsField != null)
            {
                var props = _levelPropsField.GetValue(lvl) as LevelProperties.Dragon;
                if (props != null && props.CurrentState != null && props.CurrentState.blowtorch != null)
                {
                    warnDur1 = props.CurrentState.blowtorch.warningDurationOne;
                    warnDur2 = props.CurrentState.blowtorch.warningDurationTwo;
                }
            }

            int counter = (_leftCounterField != null) ? (int)_leftCounterField.GetValue(_leftDragon) : 0;
            float loopLen = info4.length > 0.01f ? info4.length : 0.20f;
            float fracRem = 1f - (info4.normalizedTime % 1f);

            bool torchOn = _middleHeadAnim != null && _middleHeadAnim.GetBool("TorchOn");
            if (isCont)
            {
                if (torchOn && _middleHeadAnim != null)
                {
                    var mhInfo = _middleHeadAnim.GetCurrentAnimatorStateInfo(0);
                    float mhLen = mhInfo.length > 0.01f ? mhInfo.length : 0.25f;
                    activeDelay = Mathf.Clamp((1f - Mathf.Clamp01(mhInfo.normalizedTime)) * mhLen - 0.03f, 0f, 0.35f);
                }
                else
                {
                    activeDelay = Mathf.Max(0.04f, (1f - Mathf.Clamp01(info4.normalizedTime)) * loopLen);
                }
            }
            else if (isWarn1)
            {
                activeDelay = Mathf.Max(0f, 0.28f + (Mathf.Max(0, warnDur1 - counter) + fracRem) * loopLen);
            }
            else if (isWarn2)
            {
                activeDelay = Mathf.Max(0f, 0.20f + (Mathf.Max(0, warnDur2 - counter) + fracRem) * loopLen);
            }
            else
            {
                activeDelay = Mathf.Max(0.45f, warnDur1 * loopLen + 0.28f);
            }

            if (_torchCollider != null)
            {
                float colY = _torchCollider.transform.TransformPoint(_torchCollider.offset).y;
                centerY = Mathf.Clamp(colY, 15f, 28f);
                height = Mathf.Max(100f, Mathf.Abs(_torchCollider.size.y * _torchCollider.transform.lossyScale.y) + 8f);
            }
            else if (_leftMiddleHeadField != null)
            {
                var mh = _leftMiddleHeadField.GetValue(_leftDragon) as Transform;
                if (mh != null) centerY = mh.position.y;
            }

            return true;
        }

        public override void PostProcessEntities(WorldState state)
        {
            bool isThreeHeads = _leftDragon != null &&
                                (_leftDragon.state == DragonLevelLeftSideDragon.State.ThreeHeads ||
                                 _leftDragon.state == DragonLevelLeftSideDragon.State.Transition);

            for (int i = state.Targets.Count - 1; i >= 0; i--)
            {
                if (state.Targets[i].Name.StartsWith("Dragon_Potion_"))
                    state.Targets.RemoveAt(i);
            }

            for (int i = state.Hazards.Count - 1; i >= 0; i--)
            {
                var hz = state.Hazards[i];
                if (hz.Name.StartsWith("Dragon_FireMarcher"))
                {
                    bool foundFm = TryGetFireMarcherKinematics(hz.RootInstanceId, out bool wantsJump, out bool inJumpAnim, out float moveSpd, out float grav);
                    bool airborne = foundFm
                        ? (inJumpAnim || (wantsJump && (Mathf.Abs(hz.Velocity.y) > 100f || hz.Bounds.min.y > -255f)))
                        : (Mathf.Abs(hz.Velocity.y) > 80f || hz.Bounds.min.y > -255f);
                    if (airborne)
                    {
                        hz.IsExactProjectile = true;
                        hz.MaxVelPredictT = -1f;
                        hz.MaxAccPredictT = -1f;
                        hz.StopAtGroundY = false;
                        hz.Acceleration = new Vector2(0f, -(foundFm ? grav : 2100f));
                    }
                    else if (foundFm && wantsJump)
                    {
                        hz.Velocity = Vector2.zero;
                        hz.Acceleration = Vector2.zero;
                        hz.MaxVelPredictT = 0.08f;
                        hz.MaxAccPredictT = 0f;
                    }
                    else
                    {
                        if (foundFm && moveSpd > 1f)
                            hz.Velocity = new Vector2(moveSpd, 0f);
                        else
                            hz.Velocity.y = 0f;
                        hz.Acceleration = Vector2.zero;
                        hz.IsExactProjectile = true;
                        hz.MaxVelPredictT = -1f;
                        hz.MaxAccPredictT = 0f;
                    }
                    state.Hazards[i] = hz;
                    continue;
                }

                if (hz.Name.StartsWith("Dragon_Potion_"))
                {
                    hz.IsExactProjectile = true;
                    hz.Acceleration = Vector2.zero;
                    hz.MaxVelPredictT = -1f;
                    hz.MaxAccPredictT = 0f;
                    state.Hazards[i] = hz;
                    continue;
                }

                if (hz.Name == "Tail")
                {
                    if (hz.Bounds.max.y < state.PitY && (_dragonTail == null || _dragonTail.state == DragonLevelTail.State.Idle))
                    {
                        state.Hazards.RemoveAt(i);
                        continue;
                    }
                    hz.Velocity.x = 0f;
                    hz.Acceleration = Vector2.zero;
                    hz.MaxAccPredictT = 0f;
                    hz.MaxVelPredictT = 0.06f;
                    state.Hazards[i] = hz;
                    continue;
                }

                if (hz.Name == "Head" || hz.Name == "DamageBox" || hz.Name == "Fire" ||
                    (isThreeHeads && (hz.Name == "TopLayer" || hz.Name == "MidLayer" || hz.Name == "BottomLayer")))
                {
                    hz.Velocity = Vector2.zero;
                    hz.Acceleration = Vector2.zero;
                    hz.MaxAccPredictT = 0f;
                    hz.MaxVelPredictT = -1f;
                    state.Hazards[i] = hz;
                    continue;
                }

                if (hz.Name != "Torch") continue;

                if (hz.Bounds.size.y < 100f)
                {
                    Vector3 bCenter = hz.Bounds.center;
                    Vector3 bSize = hz.Bounds.size;
                    bSize.y = 100f;
                    hz.Bounds = new Bounds(bCenter, bSize);
                }

                // The middle head flamethrower grows from a small box to a near-arena-wide beam
                // in ~0.15s while its transform stays put. Model its predicted width growth so
                // the planner starts escaping before the full beam covers the arena.
                float targetRight = Mathf.Max(hz.Bounds.max.x, state.ArenaRight - 20f);
                float centerX = hz.Bounds.center.x;
                float halfX = hz.Bounds.extents.x;
                float desiredHalf = Mathf.Max(halfX, targetRight - centerX);
                float extra = desiredHalf - halfX;
                if (extra > 1f)
                {
                    hz.ExpandXMax = extra;
                    hz.ExpandXSpeed = Mathf.Max(extra / 0.15f, 3000f);
                    hz.ExpandXDelay = 0f;
                }
                hz.IsExactProjectile = true;
                hz.Velocity = Vector2.zero;
                hz.Acceleration = Vector2.zero;
                state.Hazards[i] = hz;
            }
        }

        private bool TryGetFireMarcherKinematics(
            int rootId, out bool wantsToJump, out bool inJumpAnim, out float moveSpeed, out float gravity)
        {
            wantsToJump = false;
            inJumpAnim = false;
            moveSpeed = 0f;
            gravity = 2100f;

            for (int i = 0; i < _fireMarchers.Length; i++)
            {
                var fm = _fireMarchers[i];
                if (fm == null || !fm.gameObject.activeInHierarchy) continue;
                if (fm.gameObject.GetInstanceID() != rootId) continue;

                wantsToJump = _marcherWantsJumpField != null && (bool)_marcherWantsJumpField.GetValue(fm);
                if (fm.animator != null)
                {
                    var info = fm.animator.GetCurrentAnimatorStateInfo(0);
                    inJumpAnim = info.IsName("Jump_Start") || info.IsName("Jump_Loop");
                }
                var props = _marcherPropsField?.GetValue(fm) as LevelProperties.Dragon.FireMarchers;
                if (props != null)
                {
                    moveSpeed = props.moveSpeed;
                    gravity = props.gravity;
                }
                return true;
            }
            return false;
        }
    }
}
