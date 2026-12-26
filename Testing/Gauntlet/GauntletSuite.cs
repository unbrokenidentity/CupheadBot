using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace CupheadBot
{
    internal sealed class GauntletEntry
    {
        public Levels Level;
        public global::Level.Mode Mode = global::Level.Mode.Normal;
        public float TimeoutSec = 180f;

        public bool HasPrimaryWeapon;
        public Weapon PrimaryWeapon;
        public bool HasSecondaryWeapon;
        public Weapon SecondaryWeapon;
        public bool HasSuper;
        public Super EquippedSuper;
        public bool HasCharm;
        public Charm EquippedCharm;
    }

    internal sealed class GauntletSuite
    {
        public float TimeScale = 3.0f;
        public float DefaultTimeoutSec = 180f;
        public bool StopOnFail = false;
        public bool SaveFailBlackBox = true;
        public bool SavePassBlackBox = false;
        public readonly List<GauntletEntry> Entries = new List<GauntletEntry>(48);

        public static string SuiteFilePath => Path.Combine(Paths.BepInExRootPath, "CupheadBot_Suite.txt");

        public static GauntletSuite LoadOrCreateDefault()
        {
            string path = SuiteFilePath;
            if (!File.Exists(path))
                WriteDefaultSuiteFile(path);

            return Parse(File.ReadAllLines(path));
        }

        private static GauntletSuite Parse(string[] lines)
        {
            var suite = new GauntletSuite();
            if (lines == null) return suite;

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                if (raw == null) continue;

                int hashIdx = raw.IndexOf('#');
                if (hashIdx >= 0) raw = raw.Substring(0, hashIdx);
                string line = raw.Trim();
                if (line.Length == 0) continue;

                // Global setting: Key=Value (no '|')
                if (line.IndexOf('|') < 0 && line.IndexOf('=') > 0)
                {
                    ParseGlobalSetting(suite, line);
                    continue;
                }

                string[] parts = line.Split('|');
                string levelStr = parts[0].Trim();
                if (!TryParseEnum(levelStr, out Levels lvl))
                    continue;

                var entry = new GauntletEntry
                {
                    Level = lvl,
                    Mode = Level.Mode.Normal,
                    TimeoutSec = suite.DefaultTimeoutSec
                };

                if (parts.Length >= 2)
                {
                    string modeStr = parts[1].Trim();
                    if (modeStr.Length > 0 && TryParseEnum(modeStr, out Level.Mode mode))
                        entry.Mode = mode;
                }

                for (int p = 2; p < parts.Length; p++)
                    ParseEntryOption(entry, parts[p].Trim());

                suite.Entries.Add(entry);
            }

            return suite;
        }

        private static void ParseGlobalSetting(GauntletSuite suite, string line)
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) return;

            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string val = line.Substring(eq + 1).Trim();

            if (key == "timescale")
            {
                if (float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ts))
                    suite.TimeScale = Math.Max(1.0f, Math.Min(ts, 8.0f));
            }
            else if (key == "defaulttimeout")
            {
                if (float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float to))
                    suite.DefaultTimeoutSec = Math.Max(15f, to);
            }
            else if (key == "stoponfail")
            {
                if (bool.TryParse(val, out bool b))
                    suite.StopOnFail = b;
            }
            else if (key == "savefailblackbox")
            {
                if (bool.TryParse(val, out bool b))
                    suite.SaveFailBlackBox = b;
            }
            else if (key == "savepassblackbox")
            {
                if (bool.TryParse(val, out bool b))
                    suite.SavePassBlackBox = b;
            }
        }

        private static void ParseEntryOption(GauntletEntry entry, string token)
        {
            if (token.Length == 0) return;
            int eq = token.IndexOf('=');
            if (eq <= 0) return;

            string key = token.Substring(0, eq).Trim().ToLowerInvariant();
            string val = token.Substring(eq + 1).Trim();

            if (key == "timeout")
            {
                if (float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float to))
                    entry.TimeoutSec = Math.Max(15f, to);
            }
            else if (key == "primary")
            {
                if (TryParseEnum(val, out Weapon w)) { entry.HasPrimaryWeapon = true; entry.PrimaryWeapon = w; }
            }
            else if (key == "secondary")
            {
                if (TryParseEnum(val, out Weapon w)) { entry.HasSecondaryWeapon = true; entry.SecondaryWeapon = w; }
            }
            else if (key == "super")
            {
                if (TryParseEnum(val, out Super s)) { entry.HasSuper = true; entry.EquippedSuper = s; }
            }
            else if (key == "charm")
            {
                if (TryParseEnum(val, out Charm c)) { entry.HasCharm = true; entry.EquippedCharm = c; }
            }
        }

        private static bool TryParseEnum<TEnum>(string value, out TEnum result) where TEnum : struct
        {
            result = default(TEnum);
            if (string.IsNullOrEmpty(value)) return false;
            try
            {
                result = (TEnum)Enum.Parse(typeof(TEnum), value, true);
                return Enum.IsDefined(typeof(TEnum), result);
            }
            catch
            {
                return false;
            }
        }

        private static void WriteDefaultSuiteFile(string path)
        {
            string content =
@"# CupheadBot Gauntlet Suite
# Controls: F5 = Start/Stop Gauntlet, F6 = Skip current boss
# Format: Level | Mode(Easy/Normal/Hard) | optional: timeout=180 | primary=... | secondary=... | super=... | charm=...

TimeScale=3.0
DefaultTimeout=180
StopOnFail=false
SaveFailBlackBox=true
SavePassBlackBox=false

# --- Default Smoke Suite (uncomment more bosses below for full regression) ---
Veggies | Normal
Slime | Normal
Frogs | Normal
Flower | Normal
FlyingBlimp | Normal
Clown | Normal
Dragon | Normal
Bee | Normal

# --- Full Boss Roster Reference ---
# Baroness | Normal
# FlyingBird | Normal
# FlyingGenie | Normal
# Pirate | Normal
# Mouse | Normal
# Robot | Normal
# FlyingMermaid | Normal
# SallyStagePlay | Normal
# Train | Normal
# Devil | Normal
# DicePalaceMain | Normal
# DicePalaceBooze | Normal
# DicePalaceChips | Normal
# DicePalaceCigar | Normal
# DicePalaceDomino | Normal
# DicePalaceEightBall | Normal
# DicePalaceFlyingHorse | Normal
# DicePalaceFlyingMemory | Normal
# DicePalacePachinko | Normal
# DicePalaceRabbit | Normal
# DicePalaceRoulette | Normal
# Airplane | Normal
# RumRunners | Normal
# OldMan | Normal
# SnowCult | Normal
# FlyingCowboy | Normal
# Saltbaker | Normal
# ChessPawn | Normal
# ChessKnight | Normal
# ChessBishop | Normal
# ChessRook | Normal
# ChessQueen | Normal
# ChessKing | Normal
";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }
    }
}