using System;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace AscensionOverhaul
{
    /// <summary>Entry point. The game finds IModApi implementations in Mods/*/ *.dll.</summary>
    public class AscensionMod : IModApi
    {
        public static string ModDir { get; private set; }

        public void InitMod(Mod _modInstance)
        {
            ModDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            Settings.Load(Path.Combine(ModDir, "Settings.xml"));

            // Patch each class on its own so one API change in a future build
            // disables only that feature instead of the whole mod.
            var harmony = new Harmony("ascension.overhaul");
            foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length == 0)
                    continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    Log.Out("[Ascension] patched " + type.Name);
                }
                catch (Exception e)
                {
                    Log.Warning("[Ascension] " + type.Name + " not applied: " + e.Message);
                }
            }
            Log.Out("[Ascension] loaded. Weapon XP + prestige, quest tiers up to " + Settings.MaxQuestTier);
        }
    }
}
