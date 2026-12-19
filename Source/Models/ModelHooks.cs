using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace CattsCraptasticModPack.Models
{
    /// <summary>Every item model the game spawns (held, first person, dropped, other players) goes through ItemClass.CloneModel.</summary>
    [HarmonyPatch]
    public static class Patch_ItemClass_CloneModel
    {
        static IEnumerable<MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(ItemClass))
                .Where(m => m.Name == "CloneModel" && m.ReturnType == typeof(Transform));

        static void Postfix(object[] __args, Transform __result)
        {
            if (__result == null || !ModelHooks.Enabled) return;
            foreach (var a in __args)
                if (a is ItemValue iv) { WeaponModels.Apply(__result, iv); return; }
        }
    }

    /// <summary>Safety net in case a build creates held models another way: checks the local player's toolbelt models.</summary>
    public class ModelPoller : MonoBehaviour
    {
        static FieldInfo modelsField;
        float next;

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.3f;
            var player = GameManager.Instance?.World?.GetPrimaryPlayer();
            var inv = player?.inventory;
            if (inv == null) return;

            if (modelsField == null)
                modelsField = typeof(Inventory).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(f => f.FieldType == typeof(Transform[]));
            if (!(modelsField?.GetValue(inv) is Transform[] models)) return;
            for (int i = 0; i < models.Length; i++)
            {
                var t = models[i];
                if (t == null || t.Find(WeaponModels.Marker) != null) continue;
                WeaponModels.Apply(t, inv.GetItem(i)?.itemValue);
            }
        }
    }

    public static class ModelHooks
    {
        public static bool Enabled { get; private set; }

        public static void Init(string modDir)
        {
            // Dedicated servers render nothing: skip loading models there.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            WeaponModels.Load(modDir);
            if (!WeaponModels.Any) return;
            Enabled = true;
            var go = new GameObject("CattsModelPoller");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<ModelPoller>();
        }
    }
}
