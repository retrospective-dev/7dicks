using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
        public string Shader = "auto";
        public bool Aim = true;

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
                        Shader = ((string)e.Attribute("shader") ?? "auto").ToLowerInvariant(),
                        Aim = !string.Equals((string)e.Attribute("aim"), "off", StringComparison.OrdinalIgnoreCase),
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

            // Work in the root's *metric* space (its local space times its world scale), so a
            // non-uniformly scaled parent can't skew the model.
            Vector3 L = root.lossyScale;
            L = new Vector3(Mathf.Max(Mathf.Abs(L.x), 1e-6f), Mathf.Max(Mathf.Abs(L.y), 1e-6f), Mathf.Max(Mathf.Abs(L.z), 1e-6f));

            // Size of the vanilla weapon: only parts that are actually shown (not spare LODs
            // or attachments that are switched off). Skinned parts use their bone-space bounds.
            bool any = false;
            var vb = new Bounds();
            foreach (var r in hide)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                Bounds b; Transform space;
                if (r is SkinnedMeshRenderer smr)
                {
                    b = smr.localBounds;
                    space = smr.rootBone != null ? smr.rootBone : smr.transform;
                }
                else
                {
                    var m = r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (m == null) continue;
                    b = m.bounds; space = r.transform;
                }
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                                        (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = Vector3.Scale(root.InverseTransformPoint(space.TransformPoint(c)), L);
                    if (!any) { vb = new Bounds(p, Vector3.zero); any = true; }
                    else vb.Encapsulate(p);
                }
            }
            if (!any) return;

            var template = hide.FirstOrDefault(r => r.enabled && r.gameObject.activeInHierarchy) ?? hide[0];
            foreach (var r in hide) r.enabled = false;

            // Rotate the model's longest/middle axes onto the vanilla ones, then scale to length.
            var mb = def.Mesh.bounds;
            Axes(mb.size, out var mLong, out var mMid);
            Axes(vb.size, out var vLong, out var vMid);
            Quaternion fit = Quaternion.LookRotation(vLong, vMid) * Quaternion.Inverse(Quaternion.LookRotation(mLong, mMid));
            if (def.Flip) fit = Quaternion.AngleAxis(180f, vMid) * fit;
            fit = fit * Quaternion.Euler(def.Rotate);
            float scale = Vector3.Scale(vb.size, Abs(vLong)).magnitude /
                          Mathf.Max(1e-5f, Vector3.Scale(mb.size, Abs(mLong)).magnitude) * def.Scale;

            // Bake rotation into a mesh copy so the object itself needs no rotation (no skew),
            // then undo the parent's scale per axis.
            var mesh = UnityEngine.Object.Instantiate(def.Mesh);
            mesh.name = def.Mesh.name;
            var verts = def.Mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] = fit * (verts[i] - mb.center);
            mesh.vertices = verts;
            var nrm = def.Mesh.normals;
            if (nrm != null && nrm.Length == verts.Length)
            {
                for (int i = 0; i < nrm.Length; i++) nrm[i] = fit * nrm[i];
                mesh.normals = nrm;
            }
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            var go = new GameObject(Marker);
            go.layer = template.gameObject.layer;
            go.transform.SetParent(root, false);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(scale / L.x, scale / L.y, scale / L.z);
            var basePos = vb.center + def.Offset;
            go.transform.localPosition = new Vector3(basePos.x / L.x, basePos.y / L.y, basePos.z / L.z);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<HiddenKeeper>().Hidden = hide.ToArray();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = template.shadowCastingMode;
            mr.sharedMaterials = BuildMaterials(def, template.sharedMaterial);
            if (def.Aim) go.AddComponent<AimClear>();
            var own = go.AddComponent<OwnedAssets>();
            own.Mesh = mesh;
            own.Materials = mr.sharedMaterials;

            ModelHooks.LogOnce("ok_" + def.Item + "_" + root.name, "[Catts] custom model on " + def.Item + " (" + root.name +
                ", size " + vb.size.ToString("F2") + ", scale " + scale.ToString("F3") + ", lossy " + L.ToString("F2") +
                ", hid " + hide.Count + ": " + string.Join(", ", hide.Select(r => r.name).Take(6)) + ")");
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

        static readonly HashSet<string> loggedShaders = new HashSet<string>();
        static Shader standard;
        static bool standardLooked;

        static bool IsAlbedo(string p) =>
            p == "_maintex" || p.Contains("albedo") || p.Contains("basemap") || p.Contains("basecolor") ||
            p.Contains("diffuse") || p == "_mainmap";

        /// <summary>A material from the vanilla weapon if its shader takes a normal 2D colour
        /// texture, otherwise Unity's Standard shader; models.xml shader="standard" forces it.</summary>
        static Material[] BuildMaterials(ModelDef def, Material template)
        {
            Shader sh = template != null ? template.shader : null;
            bool usable = sh != null && def.Shader != "standard" && AlbedoProps(sh).Any();
            if (sh != null && loggedShaders.Add(sh.name))
                Log.Out("[Catts] weapon shader " + sh.name + " textures: " + string.Join(", ", TexProps(sh).Select(t => t.name + ":" + t.dim)));
            if (!usable)
            {
                if (!standardLooked)
                {
                    standardLooked = true;
                    standard = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Bumped Diffuse") ?? Shader.Find("Legacy Shaders/Diffuse");
                    Log.Out("[Catts] fallback shader: " + (standard != null ? standard.name : "none"));
                }
                if (standard == null) usable = sh != null;
            }

            var mats = new Material[def.Mesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++)
            {
                Material m;
                if (usable && sh != null)
                {
                    m = new Material(template);
                    m.shaderKeywords = new string[0];
                }
                else m = new Material(standard);
                m.name = "Catts_" + def.Item + "_" + i;
                var diff = def.Diffuse[i] ?? Texture2D.whiteTexture;
                foreach (var t in TexProps(m.shader))
                {
                    string p = t.name.ToLowerInvariant();
                    if (t.dim != TextureDimension.Tex2D) continue;
                    if (IsAlbedo(p)) m.SetTexture(t.name, diff);
                    else if (p.Contains("bump") || p.Contains("normal")) m.SetTexture(t.name, def.Normal[i] ?? FlatNormal());
                    else if (p.Contains("emission")) m.SetTexture(t.name, Texture2D.blackTexture);
                    else m.SetTexture(t.name, null);
                }
                if (m.HasProperty("_MainTex")) m.mainTexture = diff;
                foreach (var c in new[] { "_Color", "_BaseColor", "_Tint" })
                    if (m.HasProperty(c)) m.SetColor(c, def.Tint[i]);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                if (def.Normal[i] != null) m.EnableKeyword("_NORMALMAP");
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.35f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.2f);
                mats[i] = m;
            }
            return mats;
        }

        static IEnumerable<(string name, TextureDimension dim)> TexProps(Shader sh)
        {
            int n = sh.GetPropertyCount();
            for (int i = 0; i < n; i++)
                if (sh.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Texture)
                    yield return (sh.GetPropertyName(i), sh.GetPropertyTextureDimension(i));
        }

        static IEnumerable<string> AlbedoProps(Shader sh) =>
            TexProps(sh).Where(t => t.dim == TextureDimension.Tex2D && IsAlbedo(t.name.ToLowerInvariant())).Select(t => t.name);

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

    /// <summary>
    /// While the local player aims down sights, slides the custom model down until it sits
    /// below the camera's centre line, so you look over it instead of into it.
    /// </summary>
    public class AimClear : MonoBehaviour
    {
        static PropertyInfo aimProp;
        static FieldInfo aimField;
        static bool looked;
        Vector3 basePos;
        float drop;
        MeshFilter mf;

        void Start()
        {
            basePos = transform.localPosition;
            mf = GetComponent<MeshFilter>();
        }

        static bool Aiming()
        {
            var p = GameManager.Instance?.World?.GetPrimaryPlayer();
            if (p == null) return false;
            if (!looked)
            {
                looked = true;
                aimProp = p.GetType().GetProperty("AimingGun", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (aimProp == null) aimField = p.GetType().GetField("AimingGun", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Log.Out("[Catts] aim check: " + (aimProp != null ? "property" : aimField != null ? "field" : "not found"));
            }
            object v = aimProp != null ? aimProp.GetValue(p, null) : aimField?.GetValue(p);
            return v is bool b && b;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            float target = 0f;
            if (cam != null && mf != null && mf.sharedMesh != null && Aiming() &&
                (transform.position - cam.transform.position).sqrMagnitude < 4f)
            {
                // highest point of the model in camera space, measured at the un-dropped position
                transform.localPosition = basePos;
                var b = mf.sharedMesh.bounds;
                float top = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                                        (i & 4) == 0 ? b.min.z : b.max.z);
                    top = Mathf.Max(top, cam.transform.InverseTransformPoint(transform.TransformPoint(c)).y);
                }
                target = Mathf.Max(0f, top + 0.015f);
            }
            drop = Mathf.MoveTowards(drop, target, Time.deltaTime * 2f);
            if (drop <= 0f && target <= 0f) { transform.localPosition = basePos; return; }
            // move straight down in camera space, expressed in the parent's space
            var worldDown = cam != null ? -cam.transform.up : Vector3.down;
            var parent = transform.parent;
            var localDown = parent != null ? parent.InverseTransformVector(worldDown) : worldDown;
            transform.localPosition = basePos + localDown * drop;
        }
    }

    /// <summary>Frees the per-instance mesh and materials when the weapon model goes away.</summary>
    public class OwnedAssets : MonoBehaviour
    {
        public Mesh Mesh;
        public Material[] Materials;

        void OnDestroy()
        {
            if (Mesh != null) Destroy(Mesh);
            if (Materials != null) foreach (var m in Materials) if (m != null) Destroy(m);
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
