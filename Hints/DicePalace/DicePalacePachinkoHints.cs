using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalacePachinkoHints : BossHintModule
    {
        private static readonly FieldInfo _beamField =
            typeof(DicePalacePachinkoLevelPachinko).GetField("beam", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalacePachinkoLevelPachinko _pachinko;
        private GameObject _beam;

        public override int RefreshInterval => 20;

        public override void ClearRefs()
        {
            _pachinko = null;
            _beam = null;
        }

        public override void CacheComponents()
        {
            if (_pachinko == null)
            {
                _pachinko = Object.FindObjectOfType<DicePalacePachinkoLevelPachinko>();
                if (_pachinko != null && _beamField != null)
                    _beam = _beamField.GetValue(_pachinko) as GameObject;
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_pachinko == null || !_pachinko.gameObject.activeInHierarchy) return;

            // Avoid the column beneath Pachinko as soon as the beam warning activates
            if (_beam != null && _beam.activeInHierarchy)
            {
                float px = _pachinko.transform.position.x;
                hints.AddAvoidColumn(px, 125f);
                hints.HasPreferredX = true;
                hints.PreferredX = (px >= 0f) ? -220f : 220f;
            }
            else
            {
                hints.HasPreferredX = true;
                hints.PreferredX = 0f;
            }
        }
    }
}