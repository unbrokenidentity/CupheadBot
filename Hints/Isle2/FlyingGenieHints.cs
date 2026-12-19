using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlyingGenieHints : BossHintModule
    {
        private static readonly FieldInfo _pyramidsField =
            typeof(FlyingGenieLevelGenieTransform).GetField("pyramids", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _beamsField =
            typeof(FlyingGenieLevelPyramid).GetField("beams", BindingFlags.Instance | BindingFlags.NonPublic);

        private FlyingGenieLevelGenie _genie;
        private FlyingGenieLevelGenieTransform _genieTransform;
        private List<FlyingGenieLevelPyramid> _pyramids;
        private int _pyramidIdleHash;
        private bool _hasPyramidIdleHash;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _genie = null;
            _genieTransform = null;
            _pyramids = null;
            _pyramidIdleHash = 0;
            _hasPyramidIdleHash = false;
        }

        public override void CacheComponents()
        {
            if (_genie == null)
                _genie = Object.FindObjectOfType<FlyingGenieLevelGenie>();
            if (_genieTransform == null)
                _genieTransform = Object.FindObjectOfType<FlyingGenieLevelGenieTransform>();
            if (_genieTransform != null && _pyramids == null && _pyramidsField != null)
                _pyramids = _pyramidsField.GetValue(_genieTransform) as List<FlyingGenieLevelPyramid>;
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_genie != null && _genie.gameObject.activeInHierarchy)
            {
                if (_genie.state == FlyingGenieLevelGenie.State.Dead) return;

                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 60f;
                hints.HasPreferredX = true;

                if (_genie.state == FlyingGenieLevelGenie.State.Disappear)
                {
                    hints.SafeRight = 100f;
                    hints.PreferredX = -380f;
                }
                else if (_genie.state == FlyingGenieLevelGenie.State.Coffin)
                {
                    hints.SafeRight = 160f;
                    hints.PreferredX = -340f;
                }
                else
                {
                    hints.SafeRight = 140f;
                    hints.PreferredX = -320f;
                }
                return;
            }

            if (_genieTransform != null && _genieTransform.gameObject.activeInHierarchy)
            {
                if (_genieTransform.state == FlyingGenieLevelGenieTransform.State.Dead) return;

                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft + 60f;
                hints.SafeRight = 120f;
                hints.HasPreferredX = true;
                hints.PreferredX = -320f;

                if (_genieTransform.state == FlyingGenieLevelGenieTransform.State.Giant && _pyramids != null)
                {
                    for (int i = 0; i < _pyramids.Count; i++)
                    {
                        var pyr = _pyramids[i];
                        if (pyr == null || !pyr.gameObject.activeInHierarchy) continue;

                        var col = pyr.GetComponent<Collider2D>();
                        if (!_hasPyramidIdleHash && pyr.animator != null && (col == null || !col.enabled))
                        {
                            _pyramidIdleHash = pyr.animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                            _hasPyramidIdleHash = true;
                        }

                        if (col != null && !col.enabled) continue;

                        bool animBusy = _hasPyramidIdleHash && pyr.animator != null &&
                                        pyr.animator.GetCurrentAnimatorStateInfo(0).shortNameHash != _pyramidIdleHash;
                        if (animBusy || IsAnyBeamAttacking(pyr))
                        {
                            // Cross-beams fire horizontally and vertically from each active pyramid
                            hints.AddAvoidColumn(pyr.transform.position.x, 58f);
                            hints.AddAvoidPlaneY(pyr.transform.position.y, 58f);
                        }
                    }
                }
            }
        }

        private static bool IsAnyBeamAttacking(FlyingGenieLevelPyramid pyr)
        {
            var beams = _beamsField?.GetValue(pyr) as GameObject[];
            if (beams == null) return false;

            for (int b = 0; b < beams.Length; b++)
            {
                if (beams[b] == null) continue;
                var anim = beams[b].GetComponent<Animator>();
                if (anim != null && anim.GetBool("IsAttacking"))
                    return true;
            }
            return false;
        }
    }
}