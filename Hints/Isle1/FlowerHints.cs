using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class FlowerHints : BossHintModule
    {
        private static readonly FieldInfo _mainVineField =
            typeof(FlowerLevelFlower).GetField("mainVine", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _deadField =
            typeof(FlowerLevelFlower).GetField("isDead", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _seedSpawnedField =
            typeof(FlowerLevelEnemySeed).GetField("plantSpawned", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _chomperDeadField =
            typeof(FlowerLevelChomperSeed).GetField("isDead", BindingFlags.Instance | BindingFlags.NonPublic);

        private FlowerLevelFlower _flower;
        private GameObject _mainVine;
        private Collider2D _mainVineCol;
        private FlowerLevelEnemySeed[] _enemySeeds = new FlowerLevelEnemySeed[0];
        private FlowerLevelChomperSeed[] _chompers = new FlowerLevelChomperSeed[0];

        public override int RefreshInterval => 8;

        public override void ClearRefs()
        {
            _flower = null;
            _mainVine = null;
            _mainVineCol = null;
            _enemySeeds = new FlowerLevelEnemySeed[0];
            _chompers = new FlowerLevelChomperSeed[0];
        }

        public override void CacheComponents()
        {
            if (_flower == null)
            {
                _flower = Object.FindObjectOfType<FlowerLevelFlower>();
                if (_flower != null && _mainVineField != null)
                {
                    _mainVine = _mainVineField.GetValue(_flower) as GameObject;
                    if (_mainVine != null)
                        _mainVineCol = _mainVine.GetComponentInChildren<Collider2D>();
                }
            }

            if (_flower != null)
            {
                _enemySeeds = Object.FindObjectsOfType<FlowerLevelEnemySeed>();
                _chompers = Object.FindObjectsOfType<FlowerLevelChomperSeed>();
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_flower == null) return;
            if (_deadField != null && (bool)_deadField.GetValue(_flower)) return;

            hints.HasSafeBounds = true;
            hints.SafeLeft = state.ArenaLeft + 40f;
            hints.SafeRight = 210f;

            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name.StartsWith("Flower_VineHand"))
                    hints.AddAvoidColumn(hz.Bounds.center.x, 72f);
            }

            bool mainVineGrown = _mainVine != null && _mainVine.activeInHierarchy &&
                                 _mainVineCol != null && _mainVineCol.enabled &&
                                 _mainVineCol.bounds.size.x >= 200f;
            if (mainVineGrown)
                hints.ForceFloorDangerous = true;

            if (_flower.animator != null)
            {
                if (_flower.animator.GetBool("TopLaser"))
                {
                    hints.PreferLowPlatforms = true;
                    if (!mainVineGrown)
                    {
                        hints.HasPreferredX = true;
                        hints.PreferredX = -320f;
                    }
                }
                else if (_flower.animator.GetBool("BottomLaser"))
                {
                    hints.PreferHighPlatforms = true;
                }
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            if (_flower == null) return;
            if (_deadField != null && (bool)_deadField.GetValue(_flower)) return;

            for (int i = 0; i < _enemySeeds.Length; i++)
            {
                var seed = _enemySeeds[i];
                if (seed == null || !seed.gameObject.activeInHierarchy) continue;

                bool landed = _seedSpawnedField != null && (bool)_seedSpawnedField.GetValue(seed);
                if (!landed) continue;

                var col = seed.GetComponent<Collider2D>();
                if (col != null && col.enabled) continue;

                Vector3 c = new Vector3(seed.transform.position.x, state.ArenaGround + 28f, 0f);
                Vector3 sz = new Vector3(64f, 80f, 0f);
                var syn = new TrackedEntity
                {
                    InstanceId = seed.gameObject.GetInstanceID() ^ 0x71B301,
                    RootInstanceId = seed.gameObject.GetInstanceID(),
                    Name = "Syn_SeedSprout",
                    Bounds = new Bounds(c, sz),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    ActiveFromDelay = 0.35f,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(syn);
                state.AllDebug.Add(syn);
            }

            for (int i = 0; i < _chompers.Length; i++)
            {
                var chomper = _chompers[i];
                if (chomper == null || !chomper.gameObject.activeInHierarchy) continue;
                if (_chomperDeadField != null && (bool)_chomperDeadField.GetValue(chomper)) continue;

                var col = chomper.GetComponent<Collider2D>();
                if (col != null && col.enabled) continue;

                Vector3 c = new Vector3(chomper.transform.position.x, state.ArenaGround + 28f, 0f);
                Vector3 sz = new Vector3(64f, 80f, 0f);
                var syn = new TrackedEntity
                {
                    InstanceId = chomper.gameObject.GetInstanceID() ^ 0x71B302,
                    RootInstanceId = chomper.gameObject.GetInstanceID(),
                    Name = "Syn_ChomperSprout",
                    Bounds = new Bounds(c, sz),
                    Velocity = Vector2.zero,
                    Acceleration = Vector2.zero,
                    ActiveFromDelay = 0.35f,
                    IsHazard = true,
                    IsSynthetic = true
                };
                state.Hazards.Add(syn);
                state.AllDebug.Add(syn);
            }
        }
    }
}