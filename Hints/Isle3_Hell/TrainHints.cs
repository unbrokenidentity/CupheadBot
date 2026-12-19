using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class TrainHints : BossHintModule
    {
        private static readonly FieldInfo _cartPosField =
            typeof(TrainLevelPlatform).GetField("position", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _leftSwitchField =
            typeof(TrainLevelPlatform).GetField("leftSwitch", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _rightSwitchField =
            typeof(TrainLevelPlatform).GetField("rightSwitch", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _skeletonPosField =
            typeof(TrainLevelSkeleton).GetField("currentPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _skeletonDeadField =
            typeof(TrainLevelSkeleton).GetField("dead", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo _tailStateField =
            typeof(TrainLevelEngineBoss).GetField("_tailState", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _tailSwitchField =
            typeof(TrainLevelEngineBoss).GetField("tailSwitch", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _engineDeadField =
            typeof(TrainLevelEngineBoss).GetField("dead", BindingFlags.Instance | BindingFlags.NonPublic);

        private TrainLevelPlatform _cart;
        private ParrySwitch _leftSwitch;
        private ParrySwitch _rightSwitch;
        private TrainLevelSkeleton _skeleton;
        private TrainLevelEngineBoss _engine;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _cart = null;
            _leftSwitch = null;
            _rightSwitch = null;
            _skeleton = null;
            _engine = null;
        }

        public override void CacheComponents()
        {
            if (_cart == null)
            {
                _cart = Object.FindObjectOfType<TrainLevelPlatform>();
                if (_cart != null)
                {
                    _leftSwitch = _leftSwitchField?.GetValue(_cart) as ParrySwitch;
                    _rightSwitch = _rightSwitchField?.GetValue(_cart) as ParrySwitch;
                }
            }
            if (_skeleton == null) _skeleton = Object.FindObjectOfType<TrainLevelSkeleton>();
            if (_engine == null) _engine = Object.FindObjectOfType<TrainLevelEngineBoss>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            hints.ForceFloorDangerous = true;
            hints.DeferParrySwitches = true;

            if (_cart == null) return;

            hints.HasPreferredX = true;
            hints.PreferredX = _cart.transform.position.x;

            TrainLevelPlatform.CartPosition cartPos = (_cartPosField != null)
                ? (TrainLevelPlatform.CartPosition)_cartPosField.GetValue(_cart)
                : TrainLevelPlatform.CartPosition.Left;

            // Phase 2: move the handcar under the skeleton's head (both hands slap the other two slots)
            bool skeletonAlive = _skeleton != null && _skeleton.gameObject.activeInHierarchy &&
                                 (_skeletonDeadField == null || !(bool)_skeletonDeadField.GetValue(_skeleton));
            if (skeletonAlive && _skeletonPosField != null)
            {
                var skelPos = (TrainLevelSkeleton.Position)_skeletonPosField.GetValue(_skeleton);
                int desiredCartIdx = (skelPos == TrainLevelSkeleton.Position.Left) ? 0
                                   : (skelPos == TrainLevelSkeleton.Position.Center) ? 1 : 2;

                if ((int)cartPos != desiredCartIdx)
                {
                    ParrySwitch targetSw = ((int)cartPos > desiredCartIdx) ? _leftSwitch : _rightSwitch;
                    TrySeekSwitch(state, targetSw, ref hints);
                }
                return;
            }

            // Phase 4: move handcar right when the engine tail switch is ready, then parry the tail
            bool engineAlive = _engine != null && _engine.gameObject.activeInHierarchy &&
                               (_engineDeadField == null || !(bool)_engineDeadField.GetValue(_engine));
            if (engineAlive && _tailStateField != null)
            {
                var tailState = (TrainLevelEngineBoss.TailState)_tailStateField.GetValue(_engine);
                if (tailState == TrainLevelEngineBoss.TailState.On)
                {
                    if (cartPos != TrainLevelPlatform.CartPosition.Right)
                    {
                        TrySeekSwitch(state, _rightSwitch, ref hints);
                    }
                    else
                    {
                        var tailSw = _tailSwitchField?.GetValue(_engine) as TrainLevelEngineBossTail;
                        if (tailSw != null && tailSw.gameObject.activeInHierarchy && tailSw.IsParryable)
                        {
                            hints.DeferParrySwitches = false;
                            hints.PreferredX = tailSw.transform.position.x;
                            hints.HasJumpTarget = true;
                            hints.JumpTargetPos = tailSw.transform.position;
                        }
                    }
                }
            }
        }

        private static void TrySeekSwitch(WorldState state, ParrySwitch sw, ref TacticalHints hints)
        {
            if (sw == null || !sw.gameObject.activeInHierarchy || !sw.IsParryable)
                return;

            hints.PreferredX = sw.transform.position.x;
            hints.HasJumpTarget = true;
            hints.JumpTargetPos = sw.transform.position;
            hints.DeferParrySwitches = Mathf.Abs(state.PlayerPos.x - sw.transform.position.x) > 55f;
        }
    }
}