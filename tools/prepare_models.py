#!/usr/bin/env python3
"""Turn the source models in Models/Weapons/<item>/ into what the mod loads in-game.

    pip install pillow numpy pycollada
    python tools/prepare_models.py

For each weapon folder it takes the first of: .obj, .dae (.fbx is not read: export
.obj or .dae from Blender instead), then writes

    Mods/CattsCraptasticModPack/Models/<item>/model.obj   one v/vt/vn per vertex,
                                                           already in Unity's
                                                           left-handed space
    Mods/CattsCraptasticModPack/Models/<item>/model.mtl
    Mods/CattsCraptasticModPack/Models/<item>/*.png        textures, max 2048px

and adds the item to Models/models.xml (fit settings you can tweak in-game
without rebuilding; existing entries are kept).
"""
import os
import re
import shutil
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "Models", "Weapons")
OUT = os.path.join(ROOT, "Mods", "CattsCraptasticModPack", "Models")
MAX_TEX = 2048
MAX_NORMAL = 1024
MAX_TRIS = 60000
NORMAL_HINT = re.compile(r"(normal|norm|_n$|n$|bump)", re.I)


class Mesh:
    """Unified vertices + per-material triangle lists."""

    def __init__(self):
        self.pos, self.uv, self.nrm = [], [], []
        self.groups = {}  # material -> [i, j, k, ...]
        self.materials = {}  # material -> {"diffuse": path, "normal": path, "color": (r,g,b)}
        self._index = {}

    def vertex(self, p, t, n):
        key = (p, t, n)
        i = self._index.get(key)
        if i is None:
            i = self._index[key] = len(self.pos)
            self.pos.append(p)
            self.uv.append(t)
            self.nrm.append(n)
        return i

    def tris(self):
        return sum(len(v) for v in self.groups.values()) // 3


# ---------------------------------------------------------------------------
def read_mtl(path, folder):
    mats, cur = {}, None
    if not os.path.exists(path):
        return mats
    for line in open(path, encoding="utf-8", errors="replace"):
        parts = line.strip().split(None, 1)
        if len(parts) < 2:
            continue
        key, rest = parts[0].lower(), parts[1].strip()
        if key == "newmtl":
            cur = mats.setdefault(rest, {})
        elif cur is None:
            continue
        elif key == "map_kd":
            cur["diffuse"] = os.path.join(folder, rest.split()[-1])
        elif key in ("map_bump", "bump", "norm", "map_kn"):
            cur["normal"] = os.path.join(folder, rest.split()[-1])
        elif key == "kd":
            cur["color"] = tuple(float(x) for x in rest.split()[:3])
    return mats


def read_obj(path):
    folder = os.path.dirname(path)
    m = Mesh()
    P, T, N = [], [], []
    mat = "default"
    for line in open(path, encoding="utf-8", errors="replace"):
        parts = line.split()
        if not parts:
            continue
        k = parts[0]
        if k == "v":
            P.append(tuple(float(x) for x in parts[1:4]))
        elif k == "vt":
            T.append(tuple(float(x) for x in parts[1:3]))
        elif k == "vn":
            N.append(tuple(float(x) for x in parts[1:4]))
        elif k == "mtllib":
            m.materials.update(read_mtl(os.path.join(folder, line.split(None, 1)[1].strip()), folder))
        elif k == "usemtl":
            mat = line.split(None, 1)[1].strip() if len(parts) > 1 else "default"
        elif k == "f":
            idx = []
            for c in parts[1:]:
                s = c.split("/")
                pi = int(s[0]); pi = pi - 1 if pi > 0 else len(P) + pi
                ti = int(s[1]) if len(s) > 1 and s[1] else None
                ni = int(s[2]) if len(s) > 2 and s[2] else None
                if ti is not None: ti = ti - 1 if ti > 0 else len(T) + ti
                if ni is not None: ni = ni - 1 if ni > 0 else len(N) + ni
                idx.append(m.vertex(P[pi], T[ti] if ti is not None else (0.0, 0.0),
                                    N[ni] if ni is not None else None))
            g = m.groups.setdefault(mat, [])
            for i in range(1, len(idx) - 1):  # fan-triangulate
                g += [idx[0], idx[i], idx[i + 1]]
    return m


def read_dae(path):
    import collada
    folder = os.path.dirname(path)
    d = collada.Collada(path, ignore=[collada.common.DaeUnsupportedError,
                                      collada.common.DaeBrokenRefError])
    unit = d.assetInfo.unitmeter or 1.0
    up = d.assetInfo.upaxis or "Y_UP"
    bind = {}
    for c in d.controllers:
        if hasattr(c, "bind_shape_matrix") and hasattr(c, "geometry"):
            bind[c.geometry.id] = np.asarray(c.bind_shape_matrix)
    images = {os.path.basename(i.path.replace("file://", "")): i for i in d.images}
    m = Mesh()
    for g in d.geometries:
        M = bind.get(g.id, np.eye(4))
        for p in g.primitives:
            if not hasattr(p, "vertex_index"):
                continue
            mat = p.material or "default"
            V = (np.c_[p.vertex, np.ones(len(p.vertex))] @ M.T)[:, :3] * unit
            if up == "Z_UP":
                V = V[:, [0, 2, 1]] * [1, 1, -1]
            Nn = p.normal @ M[:3, :3].T if p.normal is not None else None
            if Nn is not None and up == "Z_UP":
                Nn = Nn[:, [0, 2, 1]] * [1, 1, -1]
            T = p.texcoordset[0] if p.texcoordset else None
            vi = np.asarray(p.vertex_index).reshape(-1, 3)
            ti = np.asarray(p.texcoord_indexset[0]).reshape(-1, 3) if T is not None else None
            ni = np.asarray(p.normal_index).reshape(-1, 3) if Nn is not None else None
            grp = m.groups.setdefault(mat, [])
            for f in range(len(vi)):
                for k in range(3):
                    grp.append(m.vertex(tuple(V[vi[f, k]]),
                                        tuple(T[ti[f, k]]) if T is not None else (0.0, 0.0),
                                        tuple(Nn[ni[f, k]]) if Nn is not None else None))
            info = m.materials.setdefault(mat, {})
            # first image whose name the material's effect mentions, else first image
            eff = ""
            for mm in d.materials:
                if mm.id == mat or mm.name == mat:
                    eff = str(mm.effect.diffuse)
            hit = next((n for n in images if n.lower().split(".")[0] in eff.lower()), None)
            hit = hit or next((n for n in images if not NORMAL_HINT.search(n.split(".")[0])), None)
            if hit:
                info["diffuse"] = os.path.join(folder, hit)
    return m


# ---------------------------------------------------------------------------
def save_texture(src, dst_dir, name, limit=MAX_TEX):
    if not src or not os.path.exists(src):
        # case-insensitive / extension-agnostic lookup
        if src:
            base = os.path.splitext(os.path.basename(src))[0].lower()
            for f in os.listdir(os.path.dirname(src)):
                if os.path.splitext(f)[0].lower() == base and f.lower().endswith((".png", ".jpg", ".jpeg", ".tga", ".dds")):
                    src = os.path.join(os.path.dirname(src), f)
                    break
            else:
                return None
        else:
            return None
    img = Image.open(src)
    img = img.convert("RGBA" if img.mode in ("RGBA", "LA", "P") else "RGB")
    if max(img.size) > limit:
        s = limit / max(img.size)
        img = img.resize((max(1, int(img.width * s)), max(1, int(img.height * s))), Image.LANCZOS)
    out = name + ".png"
    img.save(os.path.join(dst_dir, out), optimize=True)
    return out


def guess_normal(folder, used):
    for f in sorted(os.listdir(folder)):
        stem, ext = os.path.splitext(f)
        if ext.lower() in (".png", ".jpg", ".tga") and f not in used and NORMAL_HINT.search(stem):
            return os.path.join(folder, f)
    return None


def write_model(m, item, src_folder):
    dst = os.path.join(OUT, item)
    if os.path.isdir(dst):
        shutil.rmtree(dst)
    os.makedirs(dst)

    P = np.array(m.pos, dtype=np.float64)
    center = (P.min(0) + P.max(0)) / 2
    P = P - center
    P[:, 0] *= -1  # right-handed (OBJ/DAE) -> Unity left-handed

    used = {os.path.basename(v) for mt in m.materials.values() for v in mt.values() if isinstance(v, str)}
    if len(m.groups) == 1:
        only = m.materials.setdefault(next(iter(m.groups)), {})
        if "normal" not in only:
            g = guess_normal(src_folder, used)
            if g:
                only["normal"] = g

    with open(os.path.join(dst, "model.mtl"), "w", newline="\n") as f:
        for i, name in enumerate(m.groups):
            info = m.materials.get(name, {})
            f.write("newmtl m%d\n" % i)
            c = info.get("color")
            if c:
                f.write("Kd %.4f %.4f %.4f\n" % c)
            d = save_texture(info.get("diffuse"), dst, "m%d_diffuse" % i)
            if d:
                f.write("map_Kd %s\n" % d)
            n = save_texture(info.get("normal"), dst, "m%d_normal" % i, MAX_NORMAL)
            if n:
                f.write("map_Bump %s\n" % n)

    has_n = all(n is not None for n in m.nrm)
    with open(os.path.join(dst, "model.obj"), "w", newline="\n") as f:
        f.write("# Catts unified OBJ: one v/vt/vn per vertex, Unity handedness, centered\n")
        f.write("mtllib model.mtl\n")
        for p in P:
            f.write("v %.5f %.5f %.5f\n" % tuple(p))
        for t in m.uv:
            f.write("vt %.5f %.5f\n" % tuple(t[:2]))
        if has_n:
            for n in m.nrm:
                f.write("vn %.5f %.5f %.5f\n" % (-n[0], n[1], n[2]))
        for i, (name, idx) in enumerate(m.groups.items()):
            f.write("usemtl m%d\n" % i)
            for k in range(0, len(idx), 3):
                a, b, c = idx[k] + 1, idx[k + 1] + 1, idx[k + 2] + 1
                f.write("f %d %d %d\n" % (a, c, b))  # flip winding with the X mirror
    size = P.max(0) - P.min(0)
    return size


def ensure_config(items):
    path = os.path.join(OUT, "models.xml")
    if os.path.exists(path):
        root = ET.parse(path).getroot()
    else:
        root = ET.Element("models")
        root.append(ET.Comment(
            " Per-weapon fit. The model is scaled and centred onto the vanilla weapon it replaces. "
            "rotate = extra x,y,z degrees; flip = true if it points backwards; "
            "scale = multiplier after fitting; offset = x,y,z metres; "
            "hide = all (hide every vanilla part) or static (keep skinned meshes, e.g. first-person arms). "))
    have = {e.get("item") for e in root.findall("model")}
    for item in items:
        if item not in have:
            root.append(ET.Element("model", {"item": item, "file": "%s/model.obj" % item, "rotate": "0,0,0",
                                             "flip": "false", "scale": "1", "offset": "0,0,0", "hide": "static"}))
    ET.indent(root, space="  ")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(root, encoding="unicode") + "\n")


def main():
    if not os.path.isdir(SRC):
        sys.exit("no Models/Weapons folder")
    done = []
    for item in sorted(os.listdir(SRC)):
        folder = os.path.join(SRC, item)
        if not os.path.isdir(folder):
            continue
        files = {f.lower(): os.path.join(folder, f) for f in os.listdir(folder)}
        obj = next((v for k, v in files.items() if k.endswith(".obj")), None)
        dae = next((v for k, v in files.items() if k.endswith(".dae")), None)
        if obj:
            m, src = read_obj(obj), obj
        elif dae:
            m, src = read_dae(dae), dae
        else:
            print("SKIP %-26s no .obj or .dae (export .fbx to .obj/.dae first)" % item)
            continue
        if m.tris() > MAX_TRIS:
            print("WARN %-26s %d triangles - heavy, consider decimating" % (item, m.tris()))
        size = write_model(m, item, folder)
        print("OK   %-26s %-26s %6d tris %d mats  size %.2f x %.2f x %.2f" % (
            item, os.path.basename(src), m.tris(), len(m.groups), *size))
        done.append(item)
    if done:
        ensure_config(done)
        print("wrote", os.path.relpath(os.path.join(OUT, "models.xml"), ROOT))


if __name__ == "__main__":
    main()
