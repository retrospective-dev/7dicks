using System;
using System.Linq;
using System.Reflection;

namespace AscensionOverhaul
{
    /// <summary>
    /// Reflection shims for members whose exact shape has shifted between 7DTD
    /// builds (ItemValue.Quality type, the metadata API, inventory refresh).
    /// Resolved once, so per-call cost is a delegate/MethodInfo invoke.
    /// </summary>
    internal static class Compat
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // ---- quality ------------------------------------------------------
        static readonly FieldInfo qualityField = typeof(ItemValue).GetField("Quality", All);
        static readonly PropertyInfo qualityProp = typeof(ItemValue).GetProperty("Quality", All);

        public static int GetQuality(ItemValue iv)
        {
            object v = qualityField != null ? qualityField.GetValue(iv) : qualityProp?.GetValue(iv, null);
            return v == null ? 0 : Convert.ToInt32(v);
        }

        public static void SetQuality(ItemValue iv, int q)
        {
            if (qualityField != null)
                qualityField.SetValue(iv, Convert.ChangeType(q, qualityField.FieldType));
            else if (qualityProp != null && qualityProp.CanWrite)
                qualityProp.SetValue(iv, Convert.ChangeType(q, qualityProp.PropertyType), null);
        }

        // ---- metadata (saved + synced with the item) ----------------------
        static readonly MethodInfo getMeta = typeof(ItemValue).GetMethods(All)
            .FirstOrDefault(m => m.Name == "GetMetadata" && m.GetParameters().Length == 1);
        static readonly MethodInfo setMeta = typeof(ItemValue).GetMethods(All)
            .Where(m => m.Name == "SetMetadata" && m.GetParameters().Length >= 2)
            .OrderBy(m => m.GetParameters().Length == 3 ? 0 : 1).FirstOrDefault();
        static bool warned;

        public static int GetInt(ItemValue iv, string key)
        {
            if (getMeta == null) { WarnOnce(); return 0; }
            object v;
            try { v = getMeta.Invoke(iv, new object[] { key }); }
            catch { return 0; }
            if (v == null) return 0;
            // Some builds return a TypedMetadataValue wrapper.
            var unwrap = v.GetType().GetMethod("GetValue", Type.EmptyTypes);
            if (unwrap != null && !(v is IConvertible)) v = unwrap.Invoke(v, null);
            try { return Convert.ToInt32(v); } catch { return 0; }
        }

        public static void SetInt(ItemValue iv, string key, int value)
        {
            if (setMeta == null) { WarnOnce(); return; }
            var ps = setMeta.GetParameters();
            var args = new object[ps.Length];
            args[0] = key;
            args[1] = ps[1].ParameterType == typeof(object) ? (object)value : Convert.ChangeType(value, ps[1].ParameterType);
            if (ps.Length == 3)
            {
                var tagType = ps[2].ParameterType;
                if (tagType.IsEnum)
                {
                    var name = Enum.GetNames(tagType).FirstOrDefault(n => n.StartsWith("Int", StringComparison.OrdinalIgnoreCase))
                               ?? Enum.GetNames(tagType)[0];
                    args[2] = Enum.Parse(tagType, name);
                }
                else args[2] = tagType == typeof(string) ? "int" : null;
            }
            setMeta.Invoke(iv, args);
        }

        static void WarnOnce()
        {
            if (warned) return;
            warned = true;
            Log.Error("[Ascension] ItemValue metadata API not found - weapon XP/stars cannot be stored on this build.");
        }

        // ---- inventory refresh -------------------------------------------
        public static void RefreshInventory(Inventory inv, int slot, ItemStack stack)
        {
            TryInvoke(inv, "SetItem", slot, stack);
            TryInvoke(inv, "CallOnToolbeltChangedInternal");
            TryInvoke(inv, "notifyListeners");
        }

        public static object TryInvoke(object target, string name, params object[] args)
        {
            var m = target.GetType().GetMethods(All).FirstOrDefault(x =>
                x.Name == name && x.GetParameters().Length == args.Length &&
                x.GetParameters().Select((p, i) => args[i] == null || p.ParameterType.IsInstanceOfType(args[i])).All(b => b));
            if (m == null) return null;
            try { return m.Invoke(target, args); }
            catch (Exception e) { Log.Warning("[Ascension] " + name + ": " + e.InnerException?.Message); return null; }
        }

        public static string EntityClassName(EntityAlive e)
        {
            try { return EntityClass.list[e.entityClass].entityClassName ?? ""; }
            catch { return ""; }
        }
    }
}
