"""Offline acceptance check for models/out/<name>.obj + .anchors.json (plain Python 3, no dependencies).

    python models/tools/validate.py [name ...]      (no names = every model in specs.json)

Checks (UNITY coordinates = OBJ with X negated, same as the QoL loader):
  * only v / vn / f / usemtl / o / g / s / # lines; every face a triangle with v//vn indices in range
  * every face under a usemtl whose name is in the vanilla whitelist (palette.json) and in the model's spec list
  * triangle count <= maxTris; no degenerate triangles
  * bounding box inside spec bounds (+0.005) and at least minSize; optional X symmetry
  * vertex normals unit length; each triangle's winding agrees with its vertex normals (>= 97 %)
  * every connected part encloses positive volume (outward-facing, not inside out)
  * anchors.json has exactly the required keys, the right number of values, inside anchorBox
Exit code 0 = all pass.
"""

import json
import math
import os
import sys

TOOLS = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.dirname(TOOLS)
OUT = os.path.join(MODELS, "out")


def load(path):
    with open(path, encoding="utf-8") as fh:
        return {k: v for k, v in json.load(fh).items() if not k.startswith("_")}


def sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def parse(path):
    v, vn, tris, errors = [], [], [], []
    cur = None
    with open(path, encoding="utf-8") as fh:
        for no, raw in enumerate(fh, 1):
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            tag, _, rest = line.partition(" ")
            if tag == "v":
                v.append(tuple(float(x) for x in rest.split()[:3]))
            elif tag == "vn":
                vn.append(tuple(float(x) for x in rest.split()[:3]))
            elif tag == "usemtl":
                cur = rest.strip()
            elif tag == "f":
                parts = rest.split()
                if len(parts) != 3:
                    errors.append("line %d: face with %d corners (not triangulated)" % (no, len(parts)))
                    continue
                corner = []
                for p in parts:
                    f = p.split("/")
                    vi = int(f[0])
                    ni = int(f[2]) if len(f) >= 3 and f[2] else 0
                    corner.append((vi - 1 if vi > 0 else len(v) + vi, ni - 1 if ni > 0 else (len(vn) + ni if ni < 0 else -1)))
                tris.append((cur, corner))
            elif tag in ("o", "g", "s"):
                pass
            else:
                errors.append("line %d: unexpected '%s'" % (no, tag))
    return v, vn, tris, errors


def check(name, spec, palette):
    res = []

    def ok(cond, what):
        res.append(("PASS" if cond else "FAIL", what))
        return cond

    obj = os.path.join(OUT, name + ".obj")
    if not ok(os.path.exists(obj), "%s.obj exists" % name):
        return res
    v, vn, tris, errors = parse(obj)
    ok(not errors, "syntax: " + ("ok" if not errors else "; ".join(errors[:5])))
    bad_idx = [t for t in tris if any(c[0] < 0 or c[0] >= len(v) or c[1] < 0 or c[1] >= len(vn) for c in t[1])]
    ok(not bad_idx, "indices in range, every corner has a normal (%d bad)" % len(bad_idx))
    if bad_idx:
        return res
    U = [(-p[0], p[1], p[2]) for p in v]  # Unity coordinates
    mats = sorted(set(t[0] for t in tris), key=str)
    allowed = set(spec.get("materials", palette.keys()))
    ok(all(m in palette for m in mats), "usemtl names are vanilla: %s" % ", ".join(map(str, mats)))
    ok(all(m in allowed for m in mats), "usemtl names within the spec list")
    ok(len(tris) <= spec["maxTris"], "triangles %d <= %d" % (len(tris), spec["maxTris"]))
    degenerate = 0
    agree = 0
    for _, c in tris:
        a, b, d = (v[c[0][0]], v[c[1][0]], v[c[2][0]])
        n = cross(sub(b, a), sub(d, a))
        ln = math.sqrt(dot(n, n))
        if ln < 1e-9:
            degenerate += 1
            continue
        avg = [0.0, 0.0, 0.0]
        for k in range(3):
            nn = vn[c[k][1]]
            avg = [avg[i] + nn[i] for i in range(3)]
        if dot(n, avg) > 0:
            agree += 1
    ok(degenerate == 0, "degenerate triangles: %d" % degenerate)
    frac = agree / max(1, len(tris) - degenerate)
    ok(frac >= 0.97, "winding agrees with normals: %.1f %%" % (100 * frac))
    lens = [math.sqrt(dot(n, n)) for n in vn]
    ok(all(abs(l - 1) < 2e-3 for l in lens), "normals unit length")
    lo = [min(p[i] for p in U) for i in range(3)]
    hi = [max(p[i] for p in U) for i in range(3)]
    b = spec["bounds"]
    tol = 0.005
    ok(all(lo[i] >= b["min"][i] - tol and hi[i] <= b["max"][i] + tol for i in range(3)),
       "bounds min %s max %s inside %s..%s" % (fmt(lo), fmt(hi), b["min"], b["max"]))
    size = [hi[i] - lo[i] for i in range(3)]
    ok(all(size[i] >= spec["minSize"][i] - tol for i in range(3)), "size %s >= %s" % (fmt(size), spec["minSize"]))
    if spec.get("symmetricX"):
        ok(abs(lo[0] + hi[0]) < 0.01, "symmetric in X (%.3f / %.3f)" % (lo[0], hi[0]))
    # connected parts -> signed volume (OBJ is right-handed CCW, so outward = positive)
    parent = list(range(len(v)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for _, c in tris:
        r0 = find(c[0][0])
        for k in (1, 2):
            rk = find(c[k][0])
            if rk != r0:
                parent[rk] = r0
    vol = {}
    for _, c in tris:
        a, bb, d = (v[c[0][0]], v[c[1][0]], v[c[2][0]])
        vol[find(c[0][0])] = vol.get(find(c[0][0]), 0.0) + dot(a, cross(bb, d)) / 6.0
    inside_out = [x for x in vol.values() if x < -1e-7]
    ok(not inside_out, "%d parts, %d inside out" % (len(vol), len(inside_out)))
    anc_path = os.path.join(OUT, name + ".anchors.json")
    if ok(os.path.exists(anc_path), "%s.anchors.json exists" % name):
        with open(anc_path, encoding="utf-8") as fh:
            anc = json.load(fh)
        want = spec["anchors"]
        ok(set(anc.keys()) == set(want.keys()), "anchor keys %s" % sorted(anc.keys()))
        ok(all(k in anc and len(anc[k]) == n for k, n in want.items()), "anchor value counts")
        box = spec["anchorBox"]
        outside = [k for k, val in anc.items() if not all(box["min"][i] - tol <= val[i] <= box["max"][i] + tol for i in range(3))]
        ok(not outside, "anchors inside %s..%s%s" % (box["min"], box["max"], (" (outside: %s)" % outside) if outside else ""))
    res.append(("INFO", "tris=%d verts=%d normals=%d parts=%d materials=%s bbox=%s..%s" % (len(tris), len(v), len(vn), len(vol), mats, fmt(lo), fmt(hi))))
    return res


def fmt(p):
    return "(" + ", ".join("%.3f" % x for x in p) + ")"


def main():
    specs = load(os.path.join(TOOLS, "specs.json"))
    palette = load(os.path.join(TOOLS, "palette.json"))
    names = sys.argv[1:] or list(specs.keys())
    failed = 0
    for name in names:
        print("== " + name)
        for status, what in check(name, specs[name], palette):
            print("%s %s" % (status, what))
            failed += status == "FAIL"
    print("VALIDATE %s (%d failures)" % ("OK" if failed == 0 else "FAILED", failed))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
