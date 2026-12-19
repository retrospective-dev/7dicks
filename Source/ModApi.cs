using System;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace CattsCraptasticModPack
{
    /// <summary>Entry point. The game finds IModApi implementations in Mods/*/ *.dll.</summary>
    public class CattsMod : IModApi
    {
        public static string ModDir { get; private set; }

        public void InitMod(Mod _modInstance)
        {
            ModDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            Settings.Load(Path.Combine(ModDir, "Settings.xml"));
            Models.ModelHooks.Init(ModDir);

            // Patch each class on its own so one API change in a future build
            // disables only that feature instead of the whole mod.
            var harmony = new Harmony("catts.craptastic");
            foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length == 0)
                    continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    Log.Out("[Catts] patched " + type.Name);
                }
                catch (Exception e)
                {
                    Log.Warning("[Catts] " + type.Name + " not applied: " + e.Message);
                }
            }
            Log.Out("[Catts] loaded. Weapon XP + prestige, quest tiers up to " + Settings.MaxQuestTier);
        }
    }
}
