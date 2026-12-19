using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace CattsCraptasticModPack.Patches
{
    /// <summary>
    /// Prestige stats. While a starred weapon's stats are being evaluated its quality
    /// is temporarily raised to MaxQuality (so a 1-star Lv1 gun uses vanilla Q6
    /// numbers), then BonusEffects get +BonusPerEffectiveLevel per effective level above 6.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_EffectManager_GetValue
    {
        public struct State
        {
            public ItemValue Item;
            public int OriginalQuality;
            public int EffectiveLevel;
            public bool Bonus;
        }

        [ThreadStatic] static int depth;
        static HashSet<PassiveEffects> bonusEffects;

        static IEnumerable<MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(EffectManager)).Where(m =>
                m.Name == "GetValue" && m.ReturnType == typeof(float) &&
                m.GetParameters().Any(p => p.ParameterType == typeof(ItemValue)));

        static void Prefix(object[] __args, out State __state)
        {
            __state = default;
            if (depth++ > 0) return;

            ItemValue iv = null;
            EntityAlive entity = null;
            PassiveEffects? effect = null;
            foreach (var a in __args)
            {
                if (a is ItemValue v) iv = v;
                else if (a is EntityAlive e) entity = e;
                else if (a is PassiveEffects p) effect = p;
            }
            if (iv == null || iv.IsEmpty())
                iv = entity?.inventory?.holdingItemItemValue;
            if (iv == null || iv.IsEmpty()) return;

            int q = Compat.GetQuality(iv);
            if (q <= 0) return;
            int stars = Compat.GetInt(iv, WeaponProgress.KeyStars);
            if (stars <= 0) return;

            if (bonusEffects == null)
                bonusEffects = new HashSet<PassiveEffects>(Settings.Split(Settings.BonusEffects)
                    .Select(n => Enum.TryParse(n, true, out PassiveEffects pe) ? (PassiveEffects?)pe : null)
                    .Where(x => x.HasValue).Select(x => x.Value));

            __state.Item = iv;
            __state.OriginalQuality = q;
            __state.EffectiveLevel = WeaponProgress.EffectiveLevel(iv, q, stars);
            __state.Bonus = effect.HasValue && bonusEffects.Contains(effect.Value);
            if (q < Settings.MaxQuality)
                Compat.SetQuality(iv, Settings.MaxQuality);
        }

        static void Postfix(ref float __result, State __state)
        {
            depth--;
            if (__state.Item == null) return;
            if (Compat.GetQuality(__state.Item) != __state.OriginalQuality)
                Compat.SetQuality(__state.Item, __state.OriginalQuality);
            int over = __state.EffectiveLevel - Settings.MaxQuality;
            if (__state.Bonus && over > 0)
                __result *= 1f + Settings.BonusPerEffectiveLevel * over;
        }

        // Keep depth balanced if the original throws.
        static Exception Finalizer(Exception __exception, State __state)
        {
            if (__exception != null)
            {
                depth = 0;
                if (__state.Item != null) Compat.SetQuality(__state.Item, __state.OriginalQuality);
            }
            return __exception;
        }
    }

    /// <summary>Adds stars and XP to the item name in the item info window.</summary>
    [HarmonyPatch]
    public static class Patch_ItemInfoWindow_Name
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            var t = AccessTools.TypeByName("XUiC_ItemInfoWindow");
            if (t == null) yield break;
            foreach (var name in new[] { "GetBindingValueInternal", "GetBindingValue" })
            {
                var m = AccessTools.DeclaredMethod(t, name);
                if (m != null) { yield return m; yield break; }
            }
        }

        // __0 = ref string value, __1 = binding name (positional: names vary by build)
        static void Postfix(object __instance, ref string __0, string __1)
        {
            if (__1 != "itemname") return;
            var stack = Traverse.Create(__instance).Field("itemStack").GetValue<ItemStack>();
            if (stack?.itemValue == null) return;
            __0 += WeaponProgress.Describe(stack.itemValue);
        }
    }

    /// <summary>
    /// Vanilla POIs only go up to tier 6. Any POI lookup asked for tier 7+ is
    /// remapped onto Settings.HighTierPoiTiers so tier 7..70 quests find a building.
    /// Patches every prefab-returning method on the POI/quest managers that takes a
    /// difficulty/tier argument; the log lists what was hooked.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_PoiTierRemap
    {
        static readonly Dictionary<MethodBase, int[]> tierArgs = new Dictionary<MethodBase, int[]>();

        static bool ReturnsPrefabs(MethodInfo m)
        {
            var rt = m.ReturnType;
            return rt.Name.Contains("Prefab") || (rt.IsGenericType && rt.GetGenericArguments().Any(a => a.Name.Contains("Prefab")));
        }

        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var typeName in new[] { "DynamicPrefabDecorator", "QuestEventManager" })
            {
                var t = AccessTools.TypeByName(typeName);
                if (t == null) continue;
                foreach (var m in AccessTools.GetDeclaredMethods(t))
                {
                    if (m.IsAbstract || m.IsGenericMethodDefinition || !ReturnsPrefabs(m)) continue;
                    var idx = m.GetParameters()
                        .Select((p, i) => new { p, i })
                        .Where(x => (x.p.Name.IndexOf("difficulty", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     x.p.Name.IndexOf("tier", StringComparison.OrdinalIgnoreCase) >= 0) &&
                                    (x.p.ParameterType == typeof(byte) || x.p.ParameterType == typeof(int) ||
                                     x.p.ParameterType == typeof(ushort) || x.p.ParameterType == typeof(sbyte)))
                        .Select(x => x.i).ToArray();
                    if (idx.Length == 0) continue;
                    tierArgs[m] = idx;
                    Log.Out("[Catts] POI tier remap on " + t.Name + "." + m.Name);
                    yield return m;
                }
            }
        }

        static void Prefix(MethodBase __originalMethod, object[] __args)
        {
            if (!tierArgs.TryGetValue(__originalMethod, out var idx)) return;
            foreach (int i in idx)
            {
                int tier = Convert.ToInt32(__args[i]);
                if (tier <= Settings.VanillaMaxTier) continue;
                var map = Settings.HighTierPoiTiers;
                int mapped = map.Length == 0 ? Settings.VanillaMaxTier
                    : map[(tier - Settings.VanillaMaxTier - 1) % map.Length];
                __args[i] = Convert.ChangeType(mapped, __args[i].GetType());
            }
        }
    }
}
