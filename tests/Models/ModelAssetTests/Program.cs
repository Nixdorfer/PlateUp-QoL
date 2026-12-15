using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;

namespace ModelAssetTests;

/// <summary>
/// Offline checks of the shipped model assets (same rules as models/tools/validate.py, so CI catches a bad export):
/// <list type="bullet">
/// <item>every model in specs.json has models/out/&lt;name&gt;.obj + .anchors.json and its Blender source models/src/&lt;name&gt;.py;</item>
/// <item>OBJ is triangulated, only v / vn / f / usemtl / o / g / s lines, indices in range, every corner has a normal;</item>
/// <item>usemtl names are vanilla (palette.json whitelist) and in the model's spec list; triangle budget; no degenerate triangles;</item>
/// <item>Unity-space bounds (X negated, as the loader does) inside the spec box and at least minSize; X symmetry where asked;</item>
/// <item>winding agrees with the normals and every connected part is outward-facing (positive volume);</item>
/// <item>anchors: exact key set, value counts, inside anchorBox;</item>
/// <item>loader contract on the asymmetric probe: after X negation + winding flip, Unity-convention face normals
/// (cross(b - a, c - a)) agree with the converted vertex normals, the red post is at Unity +X and the blue nose at +Z.</item>
/// </list>
/// </summary>
public static class Program
{
	private static int _pass;

	private static int _fail;

	private static void Check(bool ok, string name, string detail = "")
	{
		if (ok)
		{
			_pass++;
		}
		else
		{
			_fail++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " | " + detail : ""));
	}

	private sealed class Obj
	{
		public List<Vector3> V = new List<Vector3>();

		public List<Vector3> N = new List<Vector3>();

		public List<(string mat, int[] v, int[] n)> Tris = new List<(string, int[], int[])>();

		public List<string> Errors = new List<string>();
	}

	public static int Main(string[] args)
	{
		string root = args.Length > 0 ? args[0] : FindRoot();
		if (root == null)
		{
			Console.WriteLine("FAIL repo root with models/tools/specs.json not found");
			return 1;
		}
		string models = Path.Combine(root, "models");
		Dictionary<string, JsonElement> specs = Load(Path.Combine(models, "tools", "specs.json"));
		HashSet<string> palette = new HashSet<string>(Load(Path.Combine(models, "tools", "palette.json")).Keys);
		Check(palette.Count >= 40, "palette.whitelist", palette.Count + " vanilla material names");
		foreach (KeyValuePair<string, JsonElement> kv in specs)
		{
			Model(models, kv.Key, kv.Value, palette);
		}
		Probe(models);
		Console.WriteLine("RESULT pass=" + _pass + " fail=" + _fail);
		return _fail == 0 ? 0 : 1;
	}

	private static string FindRoot()
	{
		foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
		{
			for (DirectoryInfo d = new DirectoryInfo(start); d != null; d = d.Parent)
			{
				if (File.Exists(Path.Combine(d.FullName, "models", "tools", "specs.json")))
				{
					return d.FullName;
				}
			}
		}
		return null;
	}

	private static Dictionary<string, JsonElement> Load(string path)
	{
		using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
		return doc.RootElement.EnumerateObject().Where(p => !p.Name.StartsWith("_")).ToDictionary(p => p.Name, p => p.Value.Clone());
	}

	private static Vector3 Vec(JsonElement e) => new Vector3(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());

	private static string S(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", v.X, v.Y, v.Z);

	private static Obj Parse(string path)
	{
		Obj o = new Obj();
		string mat = null;
		int no = 0;
		foreach (string raw in File.ReadLines(path))
		{
			no++;
			string line = raw.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}
			string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			switch (p[0])
			{
			case "v":
				o.V.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
				break;
			case "vn":
				o.N.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
				break;
			case "usemtl":
				mat = line.Substring(7).Trim();
				break;
			case "f":
				if (p.Length != 4)
				{
					o.Errors.Add("line " + no + ": face with " + (p.Length - 1) + " corners");
					break;
				}
				int[] v = new int[3];
				int[] n = new int[3];
				for (int k = 0; k < 3; k++)
				{
					string[] q = p[k + 1].Split('/');
					v[k] = int.Parse(q[0], CultureInfo.InvariantCulture) - 1;
					n[k] = q.Length >= 3 && q[2].Length > 0 ? int.Parse(q[2], CultureInfo.InvariantCulture) - 1 : -1;
				}
				o.Tris.Add((mat, v, n));
				break;
			case "o":
			case "g":
			case "s":
				break;
			default:
				o.Errors.Add("line " + no + ": unexpected '" + p[0] + "'");
				break;
			}
		}
		return o;
	}

	private static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

	/// <summary>Loader contract: Unity position / normal = OBJ with X negated.</summary>
	private static Vector3 ToUnity(Vector3 v) => new Vector3(-v.X, v.Y, v.Z);

	private static void Model(string models, string name, JsonElement spec, HashSet<string> palette)
	{
		string obj = Path.Combine(models, "out", name + ".obj");
		string anchors = Path.Combine(models, "out", name + ".anchors.json");
		Check(File.Exists(Path.Combine(models, "src", name + ".py")), name + ".source", "models/src/" + name + ".py");
		if (!File.Exists(obj))
		{
			Check(false, name + ".obj", "missing " + obj);
			return;
		}
		Obj o = Parse(obj);
		Check(o.Errors.Count == 0, name + ".syntax", o.Errors.Count == 0 ? "ok" : string.Join("; ", o.Errors.Take(5)));
		bool indices = o.Tris.All(t => t.v.All(i => i >= 0 && i < o.V.Count) && t.n.All(i => i >= 0 && i < o.N.Count));
		Check(indices, name + ".indices", "every corner has a position and a normal in range");
		if (!indices)
		{
			return;
		}
		HashSet<string> allowed = new HashSet<string>(spec.GetProperty("materials").EnumerateArray().Select(e => e.GetString()));
		List<string> mats = o.Tris.Select(t => t.mat).Distinct().ToList();
		Check(mats.All(m => m != null && palette.Contains(m)), name + ".materials-vanilla", string.Join(", ", mats));
		Check(mats.All(m => m != null && allowed.Contains(m)), name + ".materials-in-spec");
		int max = spec.GetProperty("maxTris").GetInt32();
		Check(o.Tris.Count > 0 && o.Tris.Count <= max, name + ".triangles", o.Tris.Count + " <= " + max);
		int degenerate = 0;
		int agree = 0;
		foreach ((string mat, int[] v, int[] n) t in o.Tris)
		{
			Vector3 g = Vector3.Cross(o.V[t.v[1]] - o.V[t.v[0]], o.V[t.v[2]] - o.V[t.v[0]]);
			if (g.Length() < 1e-9f)
			{
				degenerate++;
				continue;
			}
			if (Vector3.Dot(g, o.N[t.n[0]] + o.N[t.n[1]] + o.N[t.n[2]]) > 0)
			{
				agree++;
			}
		}
		Check(degenerate == 0, name + ".no-degenerate", degenerate + " degenerate");
		float share = (float)agree / Math.Max(1, o.Tris.Count - degenerate);
		Check(share >= 0.97f, name + ".winding-vs-normals", (share * 100f).ToString("0.0", CultureInfo.InvariantCulture) + " % agree");
		Check(o.N.All(n => Math.Abs(n.Length() - 1f) < 2e-3f), name + ".unit-normals");
		List<Vector3> u = o.V.Select(ToUnity).ToList();
		Vector3 lo = new Vector3(u.Min(p => p.X), u.Min(p => p.Y), u.Min(p => p.Z));
		Vector3 hi = new Vector3(u.Max(p => p.X), u.Max(p => p.Y), u.Max(p => p.Z));
		JsonElement b = spec.GetProperty("bounds");
		Vector3 bmin = Vec(b.GetProperty("min"));
		Vector3 bmax = Vec(b.GetProperty("max"));
		const float tol = 0.005f;
		bool inside = lo.X >= bmin.X - tol && lo.Y >= bmin.Y - tol && lo.Z >= bmin.Z - tol && hi.X <= bmax.X + tol && hi.Y <= bmax.Y + tol && hi.Z <= bmax.Z + tol;
		Check(inside, name + ".bounds", S(lo) + ".." + S(hi) + " in " + S(bmin) + ".." + S(bmax));
		Vector3 size = hi - lo;
		Vector3 min = Vec(spec.GetProperty("minSize"));
		Check(size.X >= min.X - tol && size.Y >= min.Y - tol && size.Z >= min.Z - tol, name + ".min-size", S(size) + " >= " + S(min));
		if (spec.TryGetProperty("symmetricX", out JsonElement sym) && sym.GetBoolean())
		{
			Check(Math.Abs(lo.X + hi.X) < 0.01f, name + ".symmetric-x", S(lo) + ".." + S(hi));
		}
		// connected parts must enclose positive volume (outward normals) in the right-handed OBJ space
		int[] parent = Enumerable.Range(0, o.V.Count).ToArray();
		int Find(int i)
		{
			while (parent[i] != i)
			{
				parent[i] = parent[parent[i]];
				i = parent[i];
			}
			return i;
		}
		foreach ((string mat, int[] v, int[] n) t in o.Tris)
		{
			int r = Find(t.v[0]);
			for (int k = 1; k < 3; k++)
			{
				int rk = Find(t.v[k]);
				if (rk != r)
				{
					parent[rk] = r;
				}
			}
		}
		Dictionary<int, double> vol = new Dictionary<int, double>();
		foreach ((string mat, int[] v, int[] n) t in o.Tris)
		{
			int r = Find(t.v[0]);
			vol.TryGetValue(r, out double acc);
			vol[r] = acc + Vector3.Dot(o.V[t.v[0]], Vector3.Cross(o.V[t.v[1]], o.V[t.v[2]])) / 6.0;
		}
		int insideOut = vol.Values.Count(x => x < -1e-7);
		Check(insideOut == 0, name + ".outward-parts", vol.Count + " parts, " + insideOut + " inside out");
		if (!File.Exists(anchors))
		{
			Check(false, name + ".anchors", "missing " + anchors);
			return;
		}
		Dictionary<string, JsonElement> a = Load(anchors);
		Dictionary<string, int> want = spec.GetProperty("anchors").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32());
		Check(a.Keys.OrderBy(k => k).SequenceEqual(want.Keys.OrderBy(k => k)), name + ".anchor-keys", string.Join(", ", a.Keys));
		Check(want.All(w => a.ContainsKey(w.Key) && a[w.Key].GetArrayLength() == w.Value), name + ".anchor-values");
		JsonElement box = spec.GetProperty("anchorBox");
		Vector3 amin = Vec(box.GetProperty("min"));
		Vector3 amax = Vec(box.GetProperty("max"));
		List<string> outside = a.Where(p => p.Value.GetArrayLength() >= 3).Where(p =>
		{
			Vector3 v = Vec(p.Value);
			return v.X < amin.X - tol || v.Y < amin.Y - tol || v.Z < amin.Z - tol || v.X > amax.X + tol || v.Y > amax.Y + tol || v.Z > amax.Z + tol;
		}).Select(p => p.Key).ToList();
		Check(outside.Count == 0, name + ".anchors-in-box", outside.Count == 0 ? "ok" : string.Join(", ", outside));
	}

	/// <summary>The loader contract on the asymmetric probe: mirror X + flip winding keeps faces outward in Unity's convention.</summary>
	private static void Probe(string models)
	{
		string path = Path.Combine(models, "tools", "fixtures", "axis_probe.obj");
		if (!File.Exists(path))
		{
			Check(false, "probe.exists", path);
			return;
		}
		Obj o = Parse(path);
		int agree = 0;
		foreach ((string mat, int[] v, int[] n) t in o.Tris)
		{
			// loader: positions/normals X negated, triangle (a, b, c) -> (a, c, b); Unity's front face / RecalculateNormals use cross(b - a, c - a)
			Vector3 a = ToUnity(o.V[t.v[0]]);
			Vector3 b = ToUnity(o.V[t.v[2]]);
			Vector3 c = ToUnity(o.V[t.v[1]]);
			Vector3 n = ToUnity(o.N[t.n[0]]) + ToUnity(o.N[t.n[1]]) + ToUnity(o.N[t.n[2]]);
			// Unity is left-handed: for a clockwise (front) triangle, cross(b - a, c - a) points to the viewer
			if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0)
			{
				agree++;
			}
		}
		Check(agree == o.Tris.Count, "probe.flipped-winding-matches-normals", agree + "/" + o.Tris.Count);
		Vector3 red = Centre(o, "Plastic - Red");
		Vector3 blue = Centre(o, "Plastic - Blue");
		Check(red.X > 0.2f, "probe.red-post-at-unity-plus-x", S(red));
		Check(blue.Z > 0.3f, "probe.blue-nose-at-unity-plus-z", S(blue));
	}

	private static Vector3 Centre(Obj o, string mat)
	{
		List<Vector3> pts = o.Tris.Where(t => t.mat == mat).SelectMany(t => t.v).Select(i => ToUnity(o.V[i])).ToList();
		return pts.Count == 0 ? new Vector3(float.NaN) : pts.Aggregate(Vector3.Zero, (s, p) => s + p) / pts.Count;
	}
}
