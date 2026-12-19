using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class DicePalaceCigarHints : BossHintModule
    {
        private static readonly FieldInfo _onRightSpawnField =
            typeof(DicePalaceCigarLevelCigar).GetField("onRightSpawn", BindingFlags.Instance | BindingFlags.NonPublic);

        private DicePalaceCigarLevelCigar _cigar;
        private Collider2D _cigarCollider;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _cigar = null;
            _cigarCollider = null;
        }

        public override void CacheComponents()
        {
            if (_cigar == null)
            {
                _cigar = Object.FindObjectOfType<DicePalaceCigarLevelCigar>();
                if (_cigar != null)
                    _cigarCollider = _cigar.GetComponent<Collider2D>();
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_cigar == null || !_cigar.gameObject.activeInHierarchy) return;
            if (_cigarCollider != null && !_cigarCollider.enabled) return;

            bool onRight = _onRightSpawnField != null && (bool)_onRightSpawnField.GetValue(_cigar);

            // Cross over to the opposite ashtray early when cigar teleports
            hints.HasPreferredX = true;
            hints.PreferredX = onRight ? -340f : 340f;
            hints.AddAvoidColumn(_cigar.transform.position.x, 120f);
        }
    }
}