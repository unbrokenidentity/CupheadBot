using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class PirateHints : BossHintModule
    {
        private static readonly FieldInfo _beamField =
            typeof(PirateLevelBoat).GetField("beam", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _hasTransformedField =
            typeof(PirateLevelBoat).GetField("hasTransformed", BindingFlags.Instance | BindingFlags.NonPublic);

        private PirateLevelBarrel _barrel;
        private PirateLevelShark _shark;
        private PirateLevelBoat _boat;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _barrel = null;
            _shark = null;
            _boat = null;
        }

        public override void CacheComponents()
        {
            if (_barrel == null) _barrel = Object.FindObjectOfType<PirateLevelBarrel>();
            if (_shark == null) _shark = Object.FindObjectOfType<PirateLevelShark>();
            if (_boat == null) _boat = Object.FindObjectOfType<PirateLevelBoat>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_barrel != null && _barrel.gameObject.activeInHierarchy && _barrel.transform.position.y < 230f)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _barrel.transform.position.x;
                hints.AvoidHalfWidth = 95f;
            }
            else if (_shark != null && _shark.gameObject.activeInHierarchy &&
                     _shark.state == PirateLevelShark.State.Swim)
            {
                // Shark is about to bite up on the left side after the fin passes
                hints.HasPreferredX = true;
                hints.PreferredX = 120f;
            }

            if (_boat != null && _boat.gameObject.activeInHierarchy)
            {
                bool transformed = _hasTransformedField != null && (bool)_hasTransformedField.GetValue(_boat);
                if (transformed)
                {
                    hints.HasSafeBounds = true;
                    hints.SafeLeft = state.ArenaLeft + 40f;
                    hints.SafeRight = 180f;

                    object beamVal = _beamField?.GetValue(_boat);
                    if (IsBeamActive(beamVal))
                        hints.PreferLowPlatforms = true;
                }
            }
        }

        private static bool IsBeamActive(object beamVal)
        {
            if (beamVal == null) return false;
            if (beamVal is GameObject go)
                return go != null && go.activeInHierarchy;
            if (beamVal is Behaviour beh)
                return beh != null && beh.enabled && beh.gameObject.activeInHierarchy;
            if (beamVal is Collider2D col)
                return col != null && col.enabled && col.gameObject.activeInHierarchy;
            if (beamVal is Component comp)
                return comp != null && comp.gameObject.activeInHierarchy;
            if (beamVal is UnityEngine.Object uo)
                return uo != null;
            return true;
        }
    }
}