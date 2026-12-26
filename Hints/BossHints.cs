using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    public static class BossHints
    {
        public static TacticalHints Current;
        private static readonly List<string> _reflectionWarnings = new List<string>(16);
        public static List<string> GetReflectionWarnings() => _reflectionWarnings;

        private static readonly ChessPawnHints _chessPawnHints = new ChessPawnHints();

        private static readonly Dictionary<Levels, BossHintModule> _modules = new Dictionary<Levels, BossHintModule>
        {
            // Isle 1
            { Levels.Veggies, new VeggiesHints() },
            { Levels.Slime, new SlimeHints() },
            { Levels.Frogs, new FrogsHints() },
            { Levels.Flower, new FlowerHints() },
            { Levels.FlyingBlimp, new FlyingBlimpHints() },

            // Isle 2
            { Levels.Baroness, new BaronessHints() },
            { Levels.Clown, new ClownHints() },
            { Levels.Dragon, new DragonHints() },
            { Levels.FlyingBird, new FlyingBirdHints() },
            { Levels.FlyingGenie, new FlyingGenieHints() },

            // Isle 3 & Inkwell Hell
            { Levels.Bee, new BeeHints() },
            { Levels.Pirate, new PirateHints() },
            { Levels.Mouse, new MouseHints() },
            { Levels.Robot, new RobotHints() },
            { Levels.FlyingMermaid, new FlyingMermaidHints() },
            { Levels.SallyStagePlay, new SallyStagePlayHints() },
            { Levels.Train, new TrainHints() },
            { Levels.Devil, new DevilHints() },

            // King Dice & Minibosses
            { Levels.DicePalaceMain, new DicePalaceMainHints() },
            { Levels.DicePalaceBooze, new DicePalaceBoozeHints() },
            { Levels.DicePalaceChips, new DicePalaceChipsHints() },
            { Levels.DicePalaceCigar, new DicePalaceCigarHints() },
            { Levels.DicePalaceDomino, new DicePalaceDominoHints() },
            { Levels.DicePalaceEightBall, new DicePalaceEightBallHints() },
            { Levels.DicePalaceFlyingHorse, new DicePalaceFlyingHorseHints() },
            { Levels.DicePalaceFlyingMemory, new DicePalaceFlyingMemoryHints() },
            { Levels.DicePalacePachinko, new DicePalacePachinkoHints() },
            { Levels.DicePalaceRabbit, new DicePalaceRabbitHints() },
            { Levels.DicePalaceRoulette, new DicePalaceRouletteHints() },

            // DLC
            { Levels.Airplane, new AirplaneHints() },
            { Levels.RumRunners, new RumRunnersHints() },
            { Levels.OldMan, new OldManHints() },
            { Levels.SnowCult, new SnowCultHints() },
            { Levels.FlyingCowboy, new FlyingCowboyHints() },
            { Levels.Saltbaker, new SaltbakerHints() },

            // King's Leap (chess)
            { Levels.ChessPawn, _chessPawnHints },
            { Levels.ChessKnight, new ChessKnightHints() },
            { Levels.ChessBishop, new ChessBishopHints() },
            { Levels.ChessRook, new ChessRookHints() },
            { Levels.ChessQueen, new ChessQueenHints() },
            { Levels.ChessKing, new ChessKingHints() }
        };

        private static Level _cachedLevel;
        private static BossHintModule _activeModule;
        private static int _refreshCooldown;

        // Cached generic level-properties reflection for boss phase state extraction
        private static FieldInfo _levelPropsField;
        private static PropertyInfo _propsCurrentStateProp;
        private static FieldInfo _stateNameField;
        private static readonly Dictionary<int, string> _bossStateNameCache = new Dictionary<int, string>(16);

        public static string ActiveModuleName => _activeModule != null ? _activeModule.GetType().Name : "None";
        public static string GetActiveModuleName() => ActiveModuleName;

        public static string GetActiveDebugState()
        {
            if (Level.Current == null || _activeModule == null)
                return string.Empty;
            return _activeModule.GetDebugState() ?? string.Empty;
        }

        public static string GetDebugState(WorldState state)
        {
            if (Level.Current == null) return string.Empty;
            string modState = _activeModule != null ? _activeModule.GetDebugState(state) : string.Empty;
            if (!string.IsNullOrEmpty(modState)) return modState;
            return TryGetGenericBossState();
        }

        private static void CacheGenericBossReflection(Level level)
        {
            _bossStateNameCache.Clear();
            _levelPropsField = null;
            _propsCurrentStateProp = null;
            _stateNameField = null;
            if (level == null) return;

            Type t = level.GetType();
            while (t != null && t != typeof(Level) && t != typeof(object))
            {
                FieldInfo f = t.GetField("properties", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f != null)
                {
                    _levelPropsField = f;
                    _propsCurrentStateProp = f.FieldType.GetProperty("CurrentState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.FlattenHierarchy);
                    if (_propsCurrentStateProp != null)
                        _stateNameField = _propsCurrentStateProp.PropertyType.GetField("stateName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.FlattenHierarchy);
                    break;
                }
                t = t.BaseType;
            }
        }

        private static string TryGetGenericBossState()
        {
            Level level = Level.Current;
            if (level == null || _levelPropsField == null || _propsCurrentStateProp == null || _stateNameField == null)
                return string.Empty;
            try
            {
                object props = _levelPropsField.GetValue(level);
                if (props == null) return string.Empty;
                object curState = _propsCurrentStateProp.GetValue(props, null);
                if (curState == null) return string.Empty;
                object nameObj = _stateNameField.GetValue(curState);
                if (nameObj == null) return string.Empty;

                int key = Convert.ToInt32(nameObj);
                if (!_bossStateNameCache.TryGetValue(key, out string cached))
                {
                    cached = nameObj.ToString();
                    _bossStateNameCache[key] = cached;
                }
                return cached;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static void Update(WorldState state)
        {
            Current = default(TacticalHints);

            var level = Level.Current;
            if (!state.InLevel || level == null)
            {
                _cachedLevel = null;
                _activeModule = null;
                ClearAllRefs();
                return;
            }

            if (level != _cachedLevel)
            {
                _cachedLevel = level;
                _refreshCooldown = 0;
                _reflectionWarnings.Clear();
                CacheGenericBossReflection(level);
                ClearAllRefs();
                _modules.TryGetValue(level.CurrentLevel, out _activeModule);
                if (_activeModule != null)
                    ValidateModuleReflection(_activeModule);
            }

            if (_activeModule == null)
                return;

            int maxCooldown = _activeModule.GetMaxRefreshCooldown();
            if (_refreshCooldown > maxCooldown)
                _refreshCooldown = maxCooldown;

            if (_refreshCooldown <= 0)
            {
                _refreshCooldown = _activeModule.RefreshInterval;
                _activeModule.CacheComponents();
            }
            else
            {
                _refreshCooldown--;
            }

            _activeModule.UpdateHints(state, ref Current);
        }

        public static void InjectSyntheticHazards(WorldState state)
        {
            if (Level.Current == null || _activeModule == null) return;
            _activeModule.InjectSyntheticHazards(state);
        }

        public static void PostProcessEntities(WorldState state)
        {
            if (Level.Current == null || _activeModule == null) return;
            _activeModule.PostProcessEntities(state);
        }

        public static bool IsPlatformDying(WorldState state, int platIdx)
        {
            if (platIdx < 0 || platIdx >= state.Platforms.Count)
                return false;
            if (state.Platforms[platIdx].PlatformDying)
                return true;
            if (_activeModule == null)
                return false;

            return _activeModule.IsPlatformDying(state, state.Platforms[platIdx]);
        }

        public static void ResetState()
        {
            Current = default(TacticalHints);
            _cachedLevel = null;
            _activeModule = null;
            _refreshCooldown = 0;
            _reflectionWarnings.Clear();
            ClearAllRefs();
        }

        private static void ClearAllRefs()
        {
            foreach (var module in _modules.Values)
                module.ClearRefs();
        }

        private static void ValidateModuleReflection(BossHintModule module)
        {
            var type = module.GetType();
            var fields = type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            for (int i = 0; i < fields.Length; i++)
            {
                if ((fields[i].FieldType == typeof(FieldInfo) || fields[i].FieldType == typeof(PropertyInfo)) &&
                    fields[i].GetValue(null) == null)
                {
                    string warn = type.Name + "." + fields[i].Name;
                    _reflectionWarnings.Add(warn);
                    UnityEngine.Debug.LogWarning("[CupheadBot] Null " + fields[i].FieldType.Name + " '" + fields[i].Name + "' in " + type.Name);
                }
            }
        }
    }
}