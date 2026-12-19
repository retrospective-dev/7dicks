using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CattsCraptasticModPack.Models
{
    /// <summary>Fit settings from Models/models.xml.</summary>
    public class ModelDef
    {
        public string Item, File, Hide = "static";
        public Vector3 Rotate, Offset;
        public bool Flip;
        public float Scale = 1f;

        // loaded lazily on the main thread
        public Mesh Mesh;
        public Texture2D[] Diffuse, Normal;
        public Color[] Tint;
        public bool Failed;
    }

    /// <summary>
    /// Swaps the vanilla mesh of a weapon for a model from Mods/.../Models.
    /// The new model is scaled, rotated and centred onto the vanilla parts it hides,
    /// so it lands in the hand with no per-weapon setup; models.xml fine-tunes it.
    /// </summary>
    public static class WeaponModels
    {
        public const string Marker = "CattsModel";
        static readonly Dictionary<string, ModelDef> defs = new Dictionary<string, ModelDef>();
        static string dir;
        static Texture2D flatNormal;

        public static bool Any => defs.Count > 0;

        public static void Load(string modDir)
        {
            dir = Path.Combine(modDir, "Models");
            string cfg = Path.Combine(dir, "models.xml");
            if (!System.IO.File.Exists(cfg)) return;
            try
            {
                foreach (var e in XDocument.Load(cfg).Root.Elements("model"))
                {
                    var d = new ModelDef
                    {
                        Item = (string)e.Attribute("item"),
                        File = (string)e.Attribute("file"),
                        Rotate = Vec((string)e.Attribute("rotate")),
                        Offset = Vec((string)e.Attribute("offset")),
                        Flip = string.Equals((string)e.Attribute("flip"), "true", StringComparison.OrdinalIgnoreCase),
                        Scale = Float((string)e.Attribute("scale"), 1f),
                        Hide = ((string)e.Attribute("hide") ?? "static").ToLowerInvariant(),
                    };
                    if (!string.IsNullOrEmpty(d.Item) && !string.IsNullOrEmpty(d.File))
                        defs[d.Item] = d;
                }
                Log.Out("[Catts] " + defs.Count + " custom weapon model(s): " + string.Join(", ", defs.Keys));
            }
            catch (Exception ex)
            {
                Log.Error("[Catts] models.xml: " + ex.Message);
            }
        }

        public static bool Has(ItemValue iv) => iv?.ItemClass != null && defs.ContainsKey(iv.ItemClass.GetItemName());

        /// <summary>Apply to a spawned item model (held, first person or dropped).</summary>
        public static void Apply(Transform root, ItemValue iv)
        {
            if (root == null || iv?.ItemClass == null) return;
            if (!defs.TryGetValue(iv.ItemClass.GetItemName(), out var def)) return;
            if (root.Find(Marker) != null) return;
            try
            {
                if (!EnsureLoaded(def)) return;
                Swap(root, def);
            }
            catch (Exception ex)
            {
                def.Failed = true;
                Log.Error("[Catts] model for " + def.Item + " failed: " + ex);
            }
        }

        // -----------------------------------------------------------------
        static void Swap(Transform root, ModelDef def)
        {
            var hide = root.GetComponentsInChildren<Renderer>(true)
                .Where(r => (r is MeshRenderer || r is SkinnedMeshRenderer) && r.gameObject.name != Marker)
                .Where(r => def.Hide == "all" || !(r is SkinnedMeshRenderer) || !LooksLikeBody(r.name))
                .ToList();
            if (hide.Count == 0)
            {
                ModelHooks.LogOnce("nohide_" + def.Item, "[Catts] " + def.Item + ": no vanilla mesh found under " + root.name);
                return;
            }

            // Bounds of the vanilla parts in the root's local space.
            bool any = false;
            var vb = new Bounds();
            foreach (var r in hide)
            {
                Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (m == null) continue;
                var b = m.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                                        (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = root.InverseTransformPoint(r.transform.TransformPoint(c));
                    if (!any) { vb = new Bounds(p, Vector3.zero); any = true; }
                    else vb.Encapsulate(p);
                }
            }
            if (!any) return;

            var template = hide[0];
            foreach (var r in hide) r.enabled = false;

            var go = new GameObject(Marker);
            go.layer = template.gameObject.layer;
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = def.Mesh;
            go.AddComponent<HiddenKeeper>().Hidden = hide.ToArray();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = template.shadowCastingMode;
            mr.sharedMaterials = BuildMaterials(def, template.sharedMaterial);

            // Rotate the model's longest/middle axes onto the vanilla ones, then scale to length.
            var mb = def.Mesh.bounds;
            Axes(mb.size, out var mLong, out var mMid);
            Axes(vb.size, out var vLong, out var vMid);
            Quaternion fit = Quaternion.LookRotation(vLong, vMid) * Quaternion.Inverse(Quaternion.LookRotation(mLong, mMid));
            if (def.Flip) fit = Quaternion.AngleAxis(180f, vMid) * fit;
            float scale = Vector3.Scale(vb.size, Abs(vLong)).magnitude / Mathf.Max(1e-5f, Vector3.Scale(mb.size, Abs(mLong)).magnitude);

            go.transform.localRotation = fit * Quaternion.Euler(def.Rotate);
            go.transform.localScale = Vector3.one * scale * def.Scale;
            go.transform.localPosition = vb.center + def.Offset - go.transform.localRotation * (mb.center * scale * def.Scale);
            ModelHooks.LogOnce("ok_" + def.Item + "_" + root.name, "[Catts] custom model on " + def.Item + " (" + root.name +
                ", hid " + hide.Count + " part(s): " + string.Join(", ", hide.Select(r => r.name).Take(6)) + ")");
        }

        static bool LooksLikeBody(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("arm") || n.Contains("hand") || n.Contains("body") || n.Contains("glove") ||
                   n.Contains("sleeve") || n.Contains("player") || n.Contains("skin");
        }

        static void Axes(Vector3 size, out Vector3 longest, out Vector3 middle)
        {
            var axes = new[] { (size.x, Vector3.right), (size.y, Vector3.up), (size.z, Vector3.forward) }
                .OrderByDescending(a => a.Item1).ToArray();
            longest = axes[0].Item2;
            middle = axes[1].Item2;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static Material[] BuildMaterials(ModelDef def, Material template)
        {
            var mats = new Material[def.Mesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
                m.name = "Catts_" + def.Item + "_" + i;
                foreach (var prop in m.GetTexturePropertyNames())
                {
                    string p = prop.ToLowerInvariant();
                    if (p.Contains("main") || p.Contains("albedo") || p.Contains("base") || p.Contains("diffuse"))
                        m.SetTexture(prop, def.Diffuse[i] ?? Texture2D.whiteTexture);
                    else if (p.Contains("bump") || p.Contains("normal"))
                        m.SetTexture(prop, def.Normal[i] ?? FlatNormal());
                    else if (p.Contains("metal") || p.Contains("spec") || p.Contains("gloss") ||
                             p.Contains("occlusion") || p.Contains("mask") || p.Contains("emission") ||
                             p.Contains("detail"))
                        m.SetTexture(prop, p.Contains("emission") ? Texture2D.blackTexture : null);
                }
                if (m.HasProperty("_Color")) m.SetColor("_Color", def.Tint[i]);
                mats[i] = m;
            }
            return mats;
        }

        static Texture2D FlatNormal()
        {
            if (flatNormal != null) return flatNormal;
            flatNormal = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            flatNormal.SetPixel(0, 0, new Color(0.5f, 0.5f, 1f, 1f));
            flatNormal.Apply();
            return flatNormal;
        }

        // -----------------------------------------------------------------
        static bool EnsureLoaded(ModelDef def)
        {
            if (def.Failed) return false;
            if (def.Mesh != null) return true;
            string path = Path.Combine(dir, def.File);
            if (!System.IO.File.Exists(path))
            {
                def.Failed = true;
                Log.Error("[Catts] missing model file " + path);
                return false;
            }

            var pos = new List<Vector3>();
            var uv = new List<Vector2>();
            var nrm = new List<Vector3>();
            var groups = new List<List<int>>();
            var groupNames = new List<string>();
            string mtl = null;
            List<int> cur = null;
            foreach (var raw in System.IO.File.ReadLines(path))
            {
                var p = raw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                switch (p[0])
                {
                    case "v": pos.Add(new Vector3(F(p[1]), F(p[2]), F(p[3]))); break;
                    case "vt": uv.Add(new Vector2(F(p[1]), F(p[2]))); break;
                    case "vn": nrm.Add(new Vector3(F(p[1]), F(p[2]), F(p[3]))); break;
                    case "mtllib": mtl = p[1]; break;
                    case "usemtl":
                        cur = new List<int>();
                        groups.Add(cur);
                        groupNames.Add(p.Length > 1 ? p[1] : "");
                        break;
                    case "f":
                        if (cur == null) { cur = new List<int>(); groups.Add(cur); groupNames.Add(""); }
                        cur.Add(int.Parse(p[1]) - 1); cur.Add(int.Parse(p[2]) - 1); cur.Add(int.Parse(p[3]) - 1);
                        break;
                }
            }

            var mesh = new Mesh { name = "Catts_" + def.Item };
            if (pos.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(pos);
            if (uv.Count == pos.Count) mesh.SetUVs(0, uv);
            mesh.subMeshCount = groups.Count;
            for (int i = 0; i < groups.Count; i++) mesh.SetTriangles(groups[i], i);
            if (nrm.Count == pos.Count) mesh.SetNormals(nrm); else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            // materials, in usemtl order
            var mtlInfo = ReadMtl(mtl == null ? null : Path.Combine(Path.GetDirectoryName(path), mtl));
            def.Diffuse = new Texture2D[groups.Count];
            def.Normal = new Texture2D[groups.Count];
            def.Tint = new Color[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                mtlInfo.TryGetValue(groupNames[i], out var info);
                def.Diffuse[i] = LoadTex(path, info?.Diffuse, false);
                def.Normal[i] = LoadTex(path, info?.Normal, true);
                def.Tint[i] = def.Diffuse[i] != null ? Color.white : (info?.Color ?? Color.gray);
            }
            def.Mesh = mesh;
            return true;
        }

        class MtlInfo { public string Diffuse, Normal; public Color? Color; }

        static Dictionary<string, MtlInfo> ReadMtl(string path)
        {
            var d = new Dictionary<string, MtlInfo>();
            if (path == null || !System.IO.File.Exists(path)) return d;
            MtlInfo cur = null;
            foreach (var raw in System.IO.File.ReadLines(path))
            {
                var p = raw.Trim().Split((char[])null, 2, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) continue;
                switch (p[0].ToLowerInvariant())
                {
                    case "newmtl": cur = d[p[1]] = new MtlInfo(); break;
                    case "map_kd": if (cur != null) cur.Diffuse = p[1]; break;
                    case "map_bump": if (cur != null) cur.Normal = p[1]; break;
                    case "kd":
                        if (cur == null) break;
                        var c = p[1].Split(' ');
                        cur.Color = new Color(F(c[0]), F(c[1]), F(c[2]));
                        break;
                }
            }
            return d;
        }

        static Texture2D LoadTex(string modelPath, string file, bool linear)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string p = Path.Combine(Path.GetDirectoryName(modelPath), file);
            if (!System.IO.File.Exists(p)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = Path.GetFileNameWithoutExtension(p) };
            if (!t.LoadImage(System.IO.File.ReadAllBytes(p), true)) return null; // true = free CPU copy
            return t;
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static float Float(string s, float def) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : def;
        static Vector3 Vec(string s)
        {
            if (string.IsNullOrEmpty(s)) return Vector3.zero;
            var p = s.Split(',');
            return p.Length == 3 ? new Vector3(Float(p[0], 0), Float(p[1], 0), Float(p[2], 0)) : Vector3.zero;
        }
    }

    /// <summary>Keeps the vanilla parts hidden if the game re-enables them (view switches etc).</summary>
    public class HiddenKeeper : MonoBehaviour
    {
        public Renderer[] Hidden;

        void LateUpdate()
        {
            if (Hidden == null) return;
            for (int i = 0; i < Hidden.Length; i++)
                if (Hidden[i] != null && Hidden[i].enabled) Hidden[i].enabled = false;
        }
    }
}
