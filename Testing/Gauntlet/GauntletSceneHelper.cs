using System;
using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal static class GauntletSceneHelper
    {
        private static MethodInfo _setModeMethod;
        private static MethodInfo _loadLevelMethod;
        private static bool _reflectionInit;

        private static MethodInfo _getLoadoutMethod;
        private static PropertyInfo _loadoutsProp;
        private static FieldInfo _loadoutsField;
        private static FieldInfo _primaryField;
        private static FieldInfo _secondaryField;
        private static FieldInfo _superField;
        private static FieldInfo _charmField;

        private static void EnsureReflection()
        {
            if (_reflectionInit) return;
            _reflectionInit = true;

            _setModeMethod = typeof(Level).GetMethod(
                "SetCurrentMode",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new Type[] { typeof(Level.Mode) },
                null);

            MethodInfo[] methods = typeof(SceneLoader).GetMethods(BindingFlags.Public | BindingFlags.Static);
            MethodInfo fallback = null;
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (m.Name != "LoadLevel") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length >= 2 && ps[0].ParameterType == typeof(Levels))
                {
                    // Prefer the shortest overload starting with (Levels, Transition, ...)
                    if (fallback == null || ps.Length < fallback.GetParameters().Length)
                        fallback = m;
                }
            }
            _loadLevelMethod = fallback;

            _loadoutsProp = typeof(PlayerData).GetProperty("Loadouts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _loadoutsField = typeof(PlayerData).GetField("Loadouts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Type loadoutsType = _loadoutsProp != null ? _loadoutsProp.PropertyType : (_loadoutsField != null ? _loadoutsField.FieldType : null);
            if (loadoutsType != null)
            {
                _getLoadoutMethod = loadoutsType.GetMethod(
                    "GetPlayerLoadout",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new Type[] { typeof(PlayerId) },
                    null);

                if (_getLoadoutMethod != null)
                {
                    Type loType = _getLoadoutMethod.ReturnType;
                    _primaryField = loType.GetField("primaryWeapon", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    _secondaryField = loType.GetField("secondaryWeapon", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    _superField = loType.GetField("super", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    _charmField = loType.GetField("charm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                }
            }
        }

        public static void ApplyLoadoutIfSpecified(GauntletEntry entry)
        {
            if (entry == null) return;
            if (!entry.HasPrimaryWeapon && !entry.HasSecondaryWeapon && !entry.HasSuper && !entry.HasCharm)
                return;

            EnsureReflection();
            if (PlayerData.Data == null || _getLoadoutMethod == null)
                return;

            try
            {
                object loadoutsObj = _loadoutsProp != null
                    ? _loadoutsProp.GetValue(PlayerData.Data, null)
                    : (_loadoutsField != null ? _loadoutsField.GetValue(PlayerData.Data) : null);

                if (loadoutsObj == null) return;
                object p1Loadout = _getLoadoutMethod.Invoke(loadoutsObj, new object[] { PlayerId.PlayerOne });
                if (p1Loadout == null) return;

                if (entry.HasPrimaryWeapon && _primaryField != null) _primaryField.SetValue(p1Loadout, entry.PrimaryWeapon);
                if (entry.HasSecondaryWeapon && _secondaryField != null) _secondaryField.SetValue(p1Loadout, entry.SecondaryWeapon);
                if (entry.HasSuper && _superField != null) _superField.SetValue(p1Loadout, entry.EquippedSuper);
                if (entry.HasCharm && _charmField != null) _charmField.SetValue(p1Loadout, entry.EquippedCharm);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CupheadBot] Failed to apply Gauntlet loadout: " + ex.Message);
            }
        }

        public static bool LoadLevel(Levels level, Level.Mode mode)
        {
            EnsureReflection();
            if (_loadLevelMethod == null)
            {
                Debug.LogError("[CupheadBot] Could not find SceneLoader.LoadLevel(Levels, ...) overload.");
                return false;
            }

            try
            {
                if (_setModeMethod != null)
                    _setModeMethod.Invoke(null, new object[] { mode });

                ParameterInfo[] ps = _loadLevelMethod.GetParameters();
                object[] args = new object[ps.Length];
                args[0] = level;

                for (int i = 1; i < ps.Length; i++)
                {
                    Type pt = ps[i].ParameterType;
                    if (pt == typeof(SceneLoader.Transition))
                    {
                        args[i] = SceneLoader.Transition.Fade;
                    }
                    else if ((ps[i].Attributes & ParameterAttributes.HasDefault) != 0)
                    {
                        args[i] = ps[i].DefaultValue;
                    }
                    else if (pt.IsEnum)
                    {
                        Array vals = Enum.GetValues(pt);
                        args[i] = vals.Length > 0 ? vals.GetValue(0) : Activator.CreateInstance(pt);
                    }
                    else if (pt == typeof(bool))
                    {
                        args[i] = false;
                    }
                    else
                    {
                        args[i] = pt.IsValueType ? Activator.CreateInstance(pt) : null;
                    }
                }

                _loadLevelMethod.Invoke(null, args);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[CupheadBot] SceneLoader.LoadLevel failed: " + ex);
                return false;
            }
        }
    }
}