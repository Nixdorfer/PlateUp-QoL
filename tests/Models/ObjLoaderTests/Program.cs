using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Core.Settings;

namespace ObjLoaderTests;

/// <summary>Offline checks of <see cref="QolObjParser" /> / <see cref="QolAnchors" /> (WP03 loader core). Exit code 1 on any failure.</summary>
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

	private static bool Near(float a, float b, float eps = 1e-4f) => Math.Abs(a - b) <= eps;

	private static bool Near(QolVec3 a, QolVec3 b, float eps = 1e-4f) => Near(a.X, b.X, eps) && Near(a.Y, b.Y, eps) && Near(a.Z, b.Z, eps);

	private static bool Throws(Action a, string contains = null)
	{
		try
		{
			a();
			return false;
		}
		catch (FormatException ex)
		{
			return contains == null || ex.Message.Contains(contains);
		}
	}

	public static int Main(string[] args)
	{
		string root = args.Length > 0 ? args[0] : FindRoot();
		foreach (string culture in new[] { "en-US", "de-DE" })
		{
			CultureInfo.CurrentCulture = new CultureInfo(culture);
			Console.WriteLine("== culture " + culture);
			Synthetic(culture);
		}
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		Anchors();
		if (root == null)
		{
			Check(false, "repo.root", "repo root with models/ not found");
		}
		else
		{
			Probe(root);
			Shipped(root);
		}
		Console.WriteLine();
		Console.WriteLine(_fail == 0 ? "ALL " + _pass + " CHECKS PASSED" : _fail + " CHECK(S) FAILED, " + _pass + " passed");
		return _fail == 0 ? 0 : 1;
	}

	private static string FindRoot()
	{
		DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "PlateUpQoL.csproj")))
		{
			dir = dir.Parent;
		}
		return dir?.FullName;
	}

	// ---------------------------------------------------------------- synthetic OBJ

	private const string Tri = "v 0 0 0\nv 1 0 0\nv 0 1 0\nvn 0 0 1\nf 1//1 2//1 3//1\n";

	private static void Synthetic(string c)
	{
		QolObjData raw = QolObjParser.Parse(Tri, new QolObjOptions { ToUnity = false });
		QolObjData u = QolObjParser.Parse(Tri);
		Check(raw.Triangles == 1 && raw.Positions.Count == 3 && Near(raw.Positions[raw.Submeshes[0].Indices[1]], new QolVec3(1, 0, 0)), c + " tri.raw-keeps-order");
		List<int> ui = u.Submeshes[0].Indices;
		Check(Near(u.Positions[ui[0]], new QolVec3(0, 0, 0)) && Near(u.Positions[ui[1]], new QolVec3(0, 1, 0)) && Near(u.Positions[ui[2]], new QolVec3(-1, 0, 0)), c + " tri.unity-x-negated-and-flipped", string.Join(" ", ui.Select(i => u.Positions[i].ToString())));
		Check(Near(u.Normals[0], new QolVec3(0, 0, 1)) && QolVec3.Dot(u.FaceNormal(0, 0), u.Normals[ui[0]]) > 0f, c + " tri.face-normal-agrees", u.FaceNormal(0, 0).ToString());
		QolObjData xn = QolObjParser.Parse("v 0 0 0\nv 0 1 0\nv 0 0 1\nvn 1 0 0\nf 1//1 2//1 3//1\n");
		Check(Near(xn.Normals[0], new QolVec3(-1, 0, 0)) && QolVec3.Dot(xn.FaceNormal(0, 0), xn.Normals[0]) > 0f, c + " tri.normal-x-negated", xn.Normals[0] + " face " + xn.FaceNormal(0, 0));
		Check(Near(QolObjParser.Parse("v 0.5 1.25e-1 -2.5\nv 1 0 0\nv 0 1 0\nf 1 2 3\n").Min, new QolVec3(-1f, 0f, -2.5f)), c + " numbers.invariant", "decimal point and exponent parse under " + c);
		QolObjData quad = QolObjParser.Parse("v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nv 0.5 1.5 0\nf 1 2 3 4\nf 1 2 3 5 4\n");
		Check(quad.Triangles == 5, c + " faces.fan", quad.Triangles + " triangles from a quad + a pentagon");
		QolObjData neg = QolObjParser.Parse("v 0 0 0\nv 1 0 0\nv 0 1 0\nf -3 -2 -1\n");
		Check(neg.Triangles == 1 && Near(neg.Max, new QolVec3(0f, 1f, 0f)) && Near(neg.Min, new QolVec3(-1f, 0f, 0f)), c + " faces.negative-indices");
		QolObjData vt = QolObjParser.Parse("v 0 0 0\nv 1 0 0\nv 0 1 0\nvt 0 0\nvn 0 0 1\nf 1/1/1 2/1/1 3/1/1\nf 1/1 2/1 3/1\n");
		Check(vt.Triangles == 2 && vt.AuthoredNormals == 3, c + " faces.vt-forms", vt.AuthoredNormals + " authored normal corners");
		QolObjData mats = QolObjParser.Parse("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\nusemtl Plastic - Red\nf 1 2 3\nusemtl Metal Dark\nf 1 2 3\nusemtl Plastic - Red\nf 1 3 2\nusemtl Unused\n");
		Check(string.Join("|", mats.MaterialNames) == "|Plastic - Red|Metal Dark" && mats.Submeshes[1].Triangles == 2 && mats.Submeshes[2].Triangles == 1, c + " usemtl.submeshes", string.Join("|", mats.Submeshes.Select(s => s.Material + ":" + s.Triangles)));
		QolObjData shared = QolObjParser.Parse("v 0 0 0\nv 1 0 0\nv 0 1 0\nv 1 1 0\nvn 0 0 1\nf 1//1 2//1 3//1\nf 2//1 4//1 3//1\n");
		Check(shared.Positions.Count == 4 && shared.Triangles == 2, c + " vertices.shared-corners", shared.Positions.Count + " vertices");
		QolObjData flat = QolObjParser.Parse(Cube(withNormals: false), new QolObjOptions { Flat = true });
		bool flatOk = flat.Positions.Count == flat.Triangles * 3;
		for (int t = 0; t < flat.Triangles && flatOk; t++)
		{
			flatOk = Near(flat.Normals[t * 3], flat.FaceNormal(0, t).Normalized);
		}
		Check(flat.Triangles == 12 && flatOk, c + " normals.flat", flat.Positions.Count + " vertices");
		QolObjData smooth = QolObjParser.Parse(Cube(withNormals: false));
		float k = 1f / (float)Math.Sqrt(3);
		bool smoothOk = smooth.Positions.Count == 8 && smooth.AuthoredNormals == 0;
		for (int i = 0; i < smooth.Positions.Count && smoothOk; i++)
		{
			QolVec3 p = smooth.Positions[i];
			// area-weighted face normals of the fan triangles: every corner normal points out of its octant, unit length
			QolVec3 n = smooth.Normals[i];
			smoothOk = QolVec3.Dot(n, new QolVec3(Math.Sign(p.X) * k, Math.Sign(p.Y) * k, Math.Sign(p.Z) * k)) > 0.9f && Near(n.Length, 1f, 1e-3f) && Math.Sign(n.X) == Math.Sign(p.X) && Math.Sign(n.Y) == Math.Sign(p.Y) && Math.Sign(n.Z) == Math.Sign(p.Z);
		}
		Check(smoothOk && Agreement(smooth) == smooth.Triangles, c + " normals.smooth-outward", smooth.Positions.Count + " vertices, agreement " + Agreement(smooth) + "/" + smooth.Triangles);
		QolObjData authored = QolObjParser.Parse(Cube(withNormals: true));
		Check(authored.Triangles == 12 && authored.Positions.Count == 24 && Agreement(authored) == 12 && Near(authored.Min, new QolVec3(-0.5f, -0.5f, -0.5f)), c + " normals.authored-cube", authored.Positions.Count + " vertices, agreement " + Agreement(authored));
		Check(QolObjParser.Parse("# only a comment\r\n\r\nv 0 0 0\r\nv 1 0 0\r\nv 0 1 0\r\no thing\r\ns 1\r\ng grp\r\nmtllib x.mtl\r\nf 1 2 3\r\n").Objects.SequenceEqual(new[] { "thing" }), c + " lines.crlf-comments-ignored");
		Check(Throws(() => QolObjParser.Parse("v 0 0 0\nf 1 2 3\n"), "line 2"), c + " errors.index-out-of-range");
		Check(Throws(() => QolObjParser.Parse("v 0 0 x\n"), "line 1"), c + " errors.bad-number");
		Check(Throws(() => QolObjParser.Parse("v 0 0 0\nv 1 0 0\nf 1 2\n"), "3 corners"), c + " errors.two-corners");
		Check(Throws(() => QolObjParser.Parse("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 0 1 2\n"), "bad position index"), c + " errors.zero-index");
		Check(QolObjParser.Parse("").Triangles == 0 && QolObjParser.Parse(null).Positions.Count == 0, c + " empty");
		StringBuilder big = new StringBuilder();
		for (int t = 0; t < 23334; t++)
		{
			big.Append("v ").Append(t).Append(" 0 0\nv ").Append(t).Append(" 1 0\nv ").Append(t).Append(" 0 1\nf -3 -2 -1\n");
		}
		QolObjData large = QolObjParser.Parse(big.ToString());
		Check(large.NeedsUInt32 && large.Positions.Count == 70002 && !authored.NeedsUInt32, c + " index-format.uint32-above-65535", large.Positions.Count + " vertices");
	}

	/// <summary>Unit cube centred on the origin, counter-clockwise from outside (right-handed OBJ), optional per-face normals.</summary>
	private static string Cube(bool withNormals)
	{
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < 8; i++)
		{
			sb.Append("v ").Append((i & 1) == 0 ? "-0.5" : "0.5").Append(' ').Append((i & 2) == 0 ? "-0.5" : "0.5").Append(' ').Append((i & 4) == 0 ? "-0.5" : "0.5").Append('\n');
		}
		// faces as vertex index quads (1-based), CCW seen from outside, with their outward normal
		(int[] q, string n)[] faces =
		{
			(new[] { 1, 5, 7, 3 }, "-1 0 0"), (new[] { 2, 4, 8, 6 }, "1 0 0"),
			(new[] { 1, 2, 6, 5 }, "0 -1 0"), (new[] { 3, 7, 8, 4 }, "0 1 0"),
			(new[] { 1, 3, 4, 2 }, "0 0 -1"), (new[] { 5, 6, 8, 7 }, "0 0 1")
		};
		for (int f = 0; f < faces.Length; f++)
		{
			if (withNormals)
			{
				sb.Append("vn ").Append(faces[f].n).Append('\n');
			}
		}
		for (int f = 0; f < faces.Length; f++)
		{
			sb.Append('f');
			foreach (int v in faces[f].q)
			{
				sb.Append(' ').Append(v);
				if (withNormals)
				{
					sb.Append("//").Append(f + 1);
				}
			}
			sb.Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>Triangles whose geometric normal (Unity: out of the front face) agrees with the sum of their vertex normals.</summary>
	private static int Agreement(QolObjData d)
	{
		int agree = 0;
		for (int s = 0; s < d.Submeshes.Count; s++)
		{
			List<int> idx = d.Submeshes[s].Indices;
			for (int t = 0; t < idx.Count / 3; t++)
			{
				QolVec3 n = d.Normals[idx[t * 3]] + d.Normals[idx[t * 3 + 1]] + d.Normals[idx[t * 3 + 2]];
				if (QolVec3.Dot(d.FaceNormal(s, t), n) > 0f)
				{
					agree++;
				}
			}
		}
		return agree;
	}

	// ---------------------------------------------------------------- anchors

	private static void Anchors()
	{
		Dictionary<string, QolAnchor> a = QolAnchors.Parse("{\"_comment\": \"x\", \"slot0\": [-0.25, 0.15, 0.0], \"rider3\": [0.6, 0.0, 0.9, 90]}");
		Check(a.Count == 2 && Near(a["slot0"].Position, new QolVec3(-0.25f, 0.15f, 0f)) && !a["slot0"].HasYaw && a["rider3"].HasYaw && Near(a["rider3"].Yaw, 90f), "anchors.parse", string.Join(", ", a.Keys));
		Check(QolAnchors.Parse(null).Count == 0 && QolAnchors.Parse("  ").Count == 0, "anchors.empty");
		Check(Throws(() => QolAnchors.Parse("{\"a\": [1, 2]}")) && Throws(() => QolAnchors.Parse("[1, 2, 3]")), "anchors.malformed");
	}

	// ---------------------------------------------------------------- the asymmetric probe (+ mutation checks)

	private static void Probe(string root)
	{
		string path = Path.Combine(root, "models", "tools", "fixtures", "axis_probe.obj");
		if (!File.Exists(path))
		{
			Check(false, "probe.exists", path);
			return;
		}
		string text = File.ReadAllText(path);
		QolObjData u = QolObjParser.Parse(text);
		QolVec3 red = Centroid(u, "Plastic - Red");
		QolVec3 blue = Centroid(u, "Plastic - Blue");
		Check(red.X > 0.2f && blue.Z > 0.3f, "probe.axes", "red post (Unity +X) " + red + ", blue nose (Unity +Z) " + blue);
		Check(Agreement(u) == u.Triangles && u.Triangles > 0, "probe.winding-agrees", Agreement(u) + "/" + u.Triangles);
		// The check has teeth: a loader that does only part of the contract disagrees on the probe.
		QolObjData raw = QolObjParser.Parse(text, new QolObjOptions { ToUnity = false });
		int noFlip = Mutant(raw, mirrorPositions: true, mirrorNormals: true, flip: false);
		int noNormalMirror = Mutant(raw, mirrorPositions: true, mirrorNormals: false, flip: true);
		int noPositionMirror = Mutant(raw, mirrorPositions: false, mirrorNormals: true, flip: true);
		Check(noFlip < raw.Triangles && noNormalMirror < raw.Triangles && noPositionMirror < raw.Triangles, "probe.mutants-detected", "agreeing triangles of " + raw.Triangles + ": no flip " + noFlip + ", normals not mirrored " + noNormalMirror + ", positions not mirrored " + noPositionMirror);
		Check(Near(QolObjParser.Parse(text).Min.X, -raw.Max.X) && Near(QolObjParser.Parse(text).Max.X, -raw.Min.X), "probe.bounds-mirrored");
	}

	private static int Mutant(QolObjData raw, bool mirrorPositions, bool mirrorNormals, bool flip)
	{
		int agree = 0;
		QolVec3 M(QolVec3 v, bool m) => m ? new QolVec3(-v.X, v.Y, v.Z) : v;
		foreach (QolObjSubmesh s in raw.Submeshes)
		{
			for (int t = 0; t < s.Indices.Count / 3; t++)
			{
				int a = s.Indices[t * 3];
				int b = s.Indices[t * 3 + (flip ? 2 : 1)];
				int c = s.Indices[t * 3 + (flip ? 1 : 2)];
				QolVec3 pa = M(raw.Positions[a], mirrorPositions);
				QolVec3 face = QolVec3.Cross(M(raw.Positions[b], mirrorPositions) - pa, M(raw.Positions[c], mirrorPositions) - pa);
				QolVec3 n = M(raw.Normals[a], mirrorNormals) + M(raw.Normals[b], mirrorNormals) + M(raw.Normals[c], mirrorNormals);
				if (QolVec3.Dot(face, n) > 0f)
				{
					agree++;
				}
			}
		}
		return agree;
	}

	private static QolVec3 Centroid(QolObjData d, string material)
	{
		QolObjSubmesh s = d.Submeshes.FirstOrDefault(x => x.Material == material);
		if (s == null || s.Indices.Count == 0)
		{
			return new QolVec3(float.NaN, float.NaN, float.NaN);
		}
		QolVec3 sum = new QolVec3(0, 0, 0);
		foreach (int i in s.Indices)
		{
			sum += d.Positions[i];
		}
		return new QolVec3(sum.X / s.Indices.Count, sum.Y / s.Indices.Count, sum.Z / s.Indices.Count);
	}

	// ---------------------------------------------------------------- every shipped model through the real reader

	private static void Shipped(string root)
	{
		string outDir = Path.Combine(root, "models", "out");
		string specsPath = Path.Combine(root, "models", "tools", "specs.json");
		List<string> objs = Directory.Exists(outDir) ? Directory.GetFiles(outDir, "*.obj").OrderBy(x => x, StringComparer.Ordinal).ToList() : new List<string>();
		Check(objs.Count >= 4, "shipped.present", objs.Count + " models in models/out");
		Dictionary<string, object> specs = File.Exists(specsPath) && MiniJson.TryParseObject(File.ReadAllText(specsPath), out Dictionary<string, object> sp) ? sp : new Dictionary<string, object>();
		foreach (string obj in objs)
		{
			string name = Path.GetFileNameWithoutExtension(obj);
			string text = File.ReadAllText(obj);
			QolObjData d;
			try
			{
				d = QolObjParser.Parse(text);
			}
			catch (FormatException ex)
			{
				Check(false, name + ".parse", ex.Message);
				continue;
			}
			int faceLines = text.Split('\n').Count(l => l.StartsWith("f ", StringComparison.Ordinal));
			Check(d.Triangles == faceLines && d.Submeshes.All(s => s.Material.Length > 0), name + ".parse", d.Triangles + " triangles (" + faceLines + " f lines), " + d.Submeshes.Count + " submeshes, " + d.Positions.Count + " vertices");
			float share = d.Triangles == 0 ? 0f : (float)Agreement(d) / d.Triangles;
			Check(share >= 0.97f, name + ".winding-vs-normals", (share * 100f).ToString("0.0", CultureInfo.InvariantCulture) + " %");
			if (specs.TryGetValue(name, out object so) && so is Dictionary<string, object> spec)
			{
				long max = Convert.ToInt64(spec["maxTris"], CultureInfo.InvariantCulture);
				Dictionary<string, object> b = (Dictionary<string, object>)spec["bounds"];
				QolVec3 lo = Vec(b["min"]);
				QolVec3 hi = Vec(b["max"]);
				const float tol = 0.005f;
				bool inside = d.Min.X >= lo.X - tol && d.Min.Y >= lo.Y - tol && d.Min.Z >= lo.Z - tol && d.Max.X <= hi.X + tol && d.Max.Y <= hi.Y + tol && d.Max.Z <= hi.Z + tol;
				Check(d.Triangles <= max && inside, name + ".spec", d.Triangles + "/" + max + " tris, bounds " + d.Min + ".." + d.Max + " in " + lo + ".." + hi);
				HashSet<string> keys = spec.TryGetValue("anchors", out object ak) && ak is Dictionary<string, object> ad ? new HashSet<string>(ad.Keys) : new HashSet<string>();
				string anchorsPath = Path.ChangeExtension(obj, null) + ".anchors.json";
				Dictionary<string, QolAnchor> anchors = File.Exists(anchorsPath) ? QolAnchors.Parse(File.ReadAllText(anchorsPath)) : null;
				Check(anchors != null && keys.SetEquals(anchors.Keys), name + ".anchors", anchors == null ? "missing" : string.Join(", ", anchors.Keys));
			}
			else
			{
				Check(false, name + ".spec", "no entry in specs.json");
			}
		}
	}

	private static QolVec3 Vec(object o)
	{
		List<object> l = (List<object>)o;
		return new QolVec3(Convert.ToSingle(l[0], CultureInfo.InvariantCulture), Convert.ToSingle(l[1], CultureInfo.InvariantCulture), Convert.ToSingle(l[2], CultureInfo.InvariantCulture));
	}
}
