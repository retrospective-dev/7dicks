using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CattsCraptasticModPack
{
    /// <summary>Values from Mods/CattsCraptasticModPack/Settings.xml (all optional).</summary>
    public static class Settings
    {
        // Weapon XP
        public static float XpMultiplier = 1f;
        public static float XpPerKill = 10f;
        public static float XpPerVictimHealth = 0.05f;   // + 5% of the victim's max HP
        public static float BossXpMultiplier = 5f;
        public static float BaseXpPerLevel = 150f;        // XP for level 1 -> 2
        public static float LevelXpExponent = 1.35f;      // growth per level
        public static float StarXpScale = 0.35f;          // each star makes levelling 35% slower
        public static string WeaponTags = "gun,melee,weapon,bow";

        // Prestige
        public static int MaxQuality = 6;
        public static int MaxStars = 10;
        public static int LevelsPerStar = 5;              // star 1 at Lv1 == effective Lv6
        public static float BonusPerEffectiveLevel = 0.06f; // +6% per effective level above MaxQuality
        public static string BonusEffects = "EntityDamage,BlockDamage";
        public static string StarGlyph = "\u2605";
        public static string StarColor = "ffd700";

        // Quests
        public static int MaxQuestTier = 70;
        public static int VanillaMaxTier = 6;
        public static int[] HighTierPoiTiers = { 4, 5, 6, 5, 6, 6 };

        public static void Load(string path)
        {
            if (!File.Exists(path))
            {
                Log.Out("[Catts] no Settings.xml, using defaults");
                return;
            }
            try
            {
                var values = XDocument.Load(path).Root.Elements("setting")
                    .Where(e => e.Attribute("name") != null && e.Attribute("value") != null)
                    .ToDictionary(e => e.Attribute("name").Value, e => e.Attribute("value").Value,
                        StringComparer.OrdinalIgnoreCase);

                foreach (var f in typeof(Settings).GetFields())
                {
                    if (!values.TryGetValue(f.Name, out var raw))
                        continue;
                    if (f.FieldType == typeof(int[]))
                        f.SetValue(null, raw.Split(',').Select(s => int.Parse(s.Trim(), CultureInfo.InvariantCulture)).ToArray());
                    else
                        f.SetValue(null, Convert.ChangeType(raw, f.FieldType, CultureInfo.InvariantCulture));
                }
            }
            catch (Exception e)
            {
                Log.Error("[Catts] bad Settings.xml: " + e.Message);
            }
        }

        public static IEnumerable<string> Split(string csv) =>
            csv.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0);
    }
}
