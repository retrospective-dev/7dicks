using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace CattsCraptasticModPack.Models
{
    /// <summary>
    /// Hooks every method on ItemClass that spawns an item model (name contains "CloneModel"),
    /// whatever its exact signature in this game build. Patched by hand in ModelHooks.Init,
    /// so a renamed method only disables this hook, never the mod.
    /// </summary>
    public static class CloneModelHook
    {
        public static void Postfix(object[] __args, object __result)
        {
            if (!ModelHooks.Enabled || __result == null) return;
            try
            {
                Transform t = __result as Transform ?? (__result as GameObject)?.transform;
                if (t == null) return;
                foreach (var a in __args)
                {
                    if (a is ItemValue iv) { WeaponModels.Apply(t, iv); return; }
                    if (a is ItemStack st && st.itemValue != null) { WeaponModels.Apply(t, st.itemValue); return; }
                }
            }
            catch (Exception e) { ModelHooks.LogOnce("hook", "[Catts] model hook error: " + e.Message); }
        }
    }

    /// <summary>
    /// Main mechanism: every 0.25 s look at what each player in the world is holding
    /// and swap the model. Works no matter how the game spawned it.
    /// </summary>
    public class ModelPoller : MonoBehaviour
    {
        float next;

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            try
            {
                var world = GameManager.Instance?.World;
                if (world == null) return;
                foreach (var p in ModelHooks.Players(world))
                    ModelHooks.CheckPlayer(p);
            }
            catch (Exception e) { ModelHooks.LogOnce("poll", "[Catts] model poller error: " + e); }
        }
    }

    public static class ModelHooks
    {
        public static bool Enabled { get; private set; }

        static readonly HashSet<string> logged = new HashSet<string>();
        public static void LogOnce(string key, string msg)
        {
            if (logged.Add(key)) Log.Out(msg);
        }

        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static void Init(string modDir)
        {
            // Dedicated servers render nothing: skip loading models there.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            WeaponModels.Load(modDir);
            if (!WeaponModels.Any) return;
            Enabled = true;

            var go = new GameObject("CattsModelPoller");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<ModelPoller>();
            Log.Out("[Catts] model poller started");

            try
            {
                var harmony = new Harmony("catts.craptastic.models");
                var post = new HarmonyMethod(typeof(CloneModelHook).GetMethod(nameof(CloneModelHook.Postfix)));
                int n = 0;
                foreach (var m in typeof(ItemClass).GetMethods(All))
                {
                    if (m.IsAbstract || m.IsGenericMethodDefinition || m.DeclaringType != typeof(ItemClass)) continue;
                    if (m.Name.IndexOf("CloneModel", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (m.ReturnType != typeof(Transform) && m.ReturnType != typeof(GameObject)) continue;
                    try { harmony.Patch(m, postfix: post); n++; Log.Out("[Catts] model hook on ItemClass." + m.Name); }
                    catch (Exception e) { Log.Warning("[Catts] model hook on ItemClass." + m.Name + " failed: " + e.Message); }
                }
                if (n == 0)
                    Log.Out("[Catts] no ItemClass.CloneModel in this build; using the poller only. Model methods: " +
                            string.Join(", ", typeof(ItemClass).GetMethods(All)
                                .Where(m => m.Name.IndexOf("model", StringComparison.OrdinalIgnoreCase) >= 0)
                                .Select(m => m.Name).Distinct()));
            }
            catch (Exception e) { Log.Warning("[Catts] model hook setup failed: " + e.Message); }
        }

        // ------------------------------------------------------------------ players
        static FieldInfo playersField;
        static PropertyInfo playersProp;

        public static IEnumerable<EntityPlayer> Players(World world)
        {
            var local = world.GetPrimaryPlayer();
            if (local != null) yield return local;

            if (playersField == null && playersProp == null)
            {
                playersField = typeof(World).GetField("Players", All);
                if (playersField == null) playersProp = typeof(World).GetProperty("Players", All);
            }
            object dict = playersField != null ? playersField.GetValue(world) : playersProp?.GetValue(world, null);
            if (dict == null) yield break;
            var listF = dict.GetType().GetField("list", All);
            var list = (listF?.GetValue(dict) ?? dict) as IEnumerable;
            if (list == null) yield break;
            foreach (var o in list)
                if (o is EntityPlayer p && p != local) yield return p;
        }

        // ------------------------------------------------------------------ inventory
        static bool scanned;
        static MethodInfo holdTransformMethod;      // Inventory.GetHoldingItemTransform()
        static FieldInfo modelsArrayField;          // Transform[] models
        static FieldInfo holdingDataField;          // ItemInventoryData holdingItemData
        static FieldInfo dataModelField;            // ItemInventoryData.model
        static PropertyInfo holdingValueProp;       // Inventory.holdingItemItemValue
        static FieldInfo holdingValueField;
        static FieldInfo holdingIdxField;
        static PropertyInfo holdingIdxProp;

        static void Scan()
        {
            scanned = true;
            var t = typeof(Inventory);
            holdTransformMethod = t.GetMethods(All).FirstOrDefault(m =>
                m.ReturnType == typeof(Transform) && m.GetParameters().Length == 0 &&
                m.Name.IndexOf("Holding", StringComparison.OrdinalIgnoreCase) >= 0);
            modelsArrayField = t.GetFields(All).FirstOrDefault(f => f.FieldType == typeof(Transform[]));
            holdingDataField = t.GetFields(All).FirstOrDefault(f =>
                f.Name.IndexOf("holdingItemData", StringComparison.OrdinalIgnoreCase) >= 0);
            if (holdingDataField != null)
                dataModelField = holdingDataField.FieldType.GetFields(All).FirstOrDefault(f => f.FieldType == typeof(Transform));
            holdingValueProp = t.GetProperty("holdingItemItemValue", All);
            if (holdingValueProp == null) holdingValueField = t.GetField("holdingItemItemValue", All);
            holdingIdxField = t.GetField("holdingItemIdx", All);
            if (holdingIdxField == null) holdingIdxProp = t.GetProperty("holdingItemIdx", All);

            Log.Out("[Catts] model poller: holdTransform=" + (holdTransformMethod?.Name ?? "none") +
                    " modelsArray=" + (modelsArrayField?.Name ?? "none") +
                    " holdingData=" + (holdingDataField?.Name ?? "none") + "." + (dataModelField?.Name ?? "none") +
                    " holdingValue=" + (holdingValueProp?.Name ?? holdingValueField?.Name ?? "none"));
        }

        static ItemValue HoldingValue(Inventory inv)
        {
            object v = holdingValueProp != null ? holdingValueProp.GetValue(inv, null) : holdingValueField?.GetValue(inv);
            if (v is ItemValue iv) return iv;
            object idx = holdingIdxField != null ? holdingIdxField.GetValue(inv) : holdingIdxProp?.GetValue(inv, null);
            return idx is int i ? inv.GetItem(i)?.itemValue : null;
        }

        public static void CheckPlayer(EntityPlayer p)
        {
            var inv = p?.inventory;
            if (inv == null) return;
            if (!scanned) Scan();

            var held = HoldingValue(inv);
            if (held != null && WeaponModels.Has(held))
            {
                if (holdTransformMethod != null) Try(holdTransformMethod.Invoke(inv, null) as Transform, held);
                if (holdingDataField != null && dataModelField != null)
                {
                    var data = holdingDataField.GetValue(inv);
                    if (data != null) Try(dataModelField.GetValue(data) as Transform, held);
                }
            }

            if (modelsArrayField?.GetValue(inv) is Transform[] models)
                for (int i = 0; i < models.Length; i++)
                {
                    if (models[i] == null) continue;
                    var iv = inv.GetItem(i)?.itemValue;
                    if (iv != null && WeaponModels.Has(iv)) Try(models[i], iv);
                }
        }

        static void Try(Transform t, ItemValue iv)
        {
            if (t == null || t.Find(WeaponModels.Marker) != null) return;
            WeaponModels.Apply(t, iv);
        }
    }
}
