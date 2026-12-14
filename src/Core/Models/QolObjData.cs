using System;
using System.Collections.Generic;
using System.Globalization;

namespace PlateUpQoL.Core.Models;

/// <summary>A plain 3-vector (the pure part of the loader has no Unity types: it is linked into the offline tests).</summary>
public struct QolVec3
{
	public float X;

	public float Y;

	public float Z;

	public QolVec3(float x, float y, float z)
	{
		X = x;
		Y = y;
		Z = z;
	}

	public static QolVec3 operator -(QolVec3 a, QolVec3 b) => new QolVec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

	public static QolVec3 operator +(QolVec3 a, QolVec3 b) => new QolVec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

	public static QolVec3 Cross(QolVec3 a, QolVec3 b) => new QolVec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

	public static float Dot(QolVec3 a, QolVec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

	public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);

	public QolVec3 Normalized
	{
		get
		{
			float l = Length;
			return l > 1e-12f ? new QolVec3(X / l, Y / l, Z / l) : new QolVec3(0f, 1f, 0f);
		}
	}

	public override string ToString() => "(" + X.ToString("0.###", CultureInfo.InvariantCulture) + ", " + Y.ToString("0.###", CultureInfo.InvariantCulture) + ", " + Z.ToString("0.###", CultureInfo.InvariantCulture) + ")";
}

/// <summary>Options of <see cref="QolObjParser" />.</summary>
public sealed class QolObjOptions
{
	/// <summary>
	/// The loader contract (models/README.md): OBJ is right-handed (Blender export forward -Z, up Y), Unity is left-handed, so every
	/// position / normal gets X negated and every triangle (a, b, c) becomes (a, c, b). Off only for tests of the contract itself.
	/// </summary>
	public bool ToUnity = true;

	/// <summary>One normal per triangle (faceted look). Default: the authored <c>vn</c> normals, or smooth normals when there are none.</summary>
	public bool Flat;

	public static readonly QolObjOptions Default = new QolObjOptions();
}

/// <summary>One submesh: every triangle that used one <c>usemtl</c> name (first-use order; "" = faces before any usemtl).</summary>
public sealed class QolObjSubmesh
{
	public string Material;

	/// <summary>Triangle vertex indices into <see cref="QolObjData.Positions" />, three per triangle, in Unity winding.</summary>
	public readonly List<int> Indices = new List<int>();

	public int Triangles => Indices.Count / 3;
}

/// <summary>
/// A parsed OBJ in Unity space, ready for a Mesh: one vertex per distinct (position, normal) corner, one submesh per material.
/// </summary>
public sealed class QolObjData
{
	public readonly List<QolVec3> Positions = new List<QolVec3>();

	public readonly List<QolVec3> Normals = new List<QolVec3>();

	public readonly List<QolObjSubmesh> Submeshes = new List<QolObjSubmesh>();

	/// <summary>Object names (<c>o</c>) in file order.</summary>
	public readonly List<string> Objects = new List<string>();

	public int Triangles;

	/// <summary>Number of authored normals referenced by faces (0 = the loader computed them).</summary>
	public int AuthoredNormals;

	public QolVec3 Min;

	public QolVec3 Max;

	/// <summary>More vertices than a 16-bit index buffer holds (the Mesh needs IndexFormat.UInt32).</summary>
	public bool NeedsUInt32 => Positions.Count > 65535;

	public IEnumerable<string> MaterialNames
	{
		get
		{
			foreach (QolObjSubmesh s in Submeshes)
			{
				yield return s.Material;
			}
		}
	}

	/// <summary>The geometric normal cross(b - a, c - a) of triangle <paramref name="t" /> of submesh <paramref name="s" /> (in Unity this points out of the front face).</summary>
	public QolVec3 FaceNormal(int s, int t)
	{
		List<int> idx = Submeshes[s].Indices;
		QolVec3 a = Positions[idx[t * 3]];
		QolVec3 b = Positions[idx[t * 3 + 1]];
		QolVec3 c = Positions[idx[t * 3 + 2]];
		return QolVec3.Cross(b - a, c - a);
	}
}

/// <summary>
/// The pure OBJ reader of <see cref="QolObjLoader" /> (WP03, models-pipeline.md §6). Reads <c>v / vn / f / usemtl / o</c>
/// (<c>vt / s / g / mtllib</c> are ignored), faces in every index form (<c>v</c>, <c>v/vt</c>, <c>v//vn</c>, <c>v/vt/vn</c>,
/// negative = relative), polygons as fans; converts to Unity space per <see cref="QolObjOptions.ToUnity" />. Invariant culture.
/// Throws <see cref="FormatException" /> with the line number on a malformed line or an index out of range.
/// </summary>
public static class QolObjParser
{
	public static QolObjData Parse(string text, QolObjOptions options = null)
	{
		options = options ?? QolObjOptions.Default;
		float sx = options.ToUnity ? -1f : 1f;
		List<QolVec3> v = new List<QolVec3>();
		List<QolVec3> vn = new List<QolVec3>();
		// Corners per submesh before vertices are made: (position index, normal index or -1).
		List<(string mat, List<(int v, int n)> corners)> raw = new List<(string, List<(int, int)>)>();
		Dictionary<string, int> subOf = new Dictionary<string, int>(StringComparer.Ordinal);
		QolObjData data = new QolObjData();
		int current = -1;
		int lineNo = 0;
		string[] lines = (text ?? "").Split('\n');
		List<(int v, int n)> poly = new List<(int, int)>();
		foreach (string rawLine in lines)
		{
			lineNo++;
			string line = rawLine.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}
			int sp = IndexOfWs(line);
			string tag = sp < 0 ? line : line.Substring(0, sp);
			string rest = sp < 0 ? "" : line.Substring(sp + 1).Trim();
			switch (tag)
			{
			case "v":
			{
				float[] p = Floats(rest, 3, lineNo);
				v.Add(new QolVec3(sx * p[0], p[1], p[2]));
				break;
			}
			case "vn":
			{
				float[] p = Floats(rest, 3, lineNo);
				vn.Add(new QolVec3(sx * p[0], p[1], p[2]).Normalized);
				break;
			}
			case "usemtl":
				current = Sub(rest, raw, subOf);
				break;
			case "o":
				data.Objects.Add(rest);
				break;
			case "f":
			{
				if (current < 0)
				{
					current = Sub("", raw, subOf);
				}
				string[] parts = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				if (parts.Length < 3)
				{
					throw new FormatException("line " + lineNo + ": a face needs 3 corners");
				}
				poly.Clear();
				foreach (string part in parts)
				{
					string[] q = part.Split('/');
					int vi = Index(q[0], v.Count, lineNo, "position");
					int ni = q.Length >= 3 && q[2].Length > 0 ? Index(q[2], vn.Count, lineNo, "normal") : -1;
					poly.Add((vi, ni));
				}
				List<(int v, int n)> corners = raw[current].corners;
				for (int k = 1; k + 1 < poly.Count; k++)
				{
					corners.Add(poly[0]);
					if (options.ToUnity)
					{
						// right-handed counter-clockwise -> Unity (X mirrored) needs the opposite order
						corners.Add(poly[k + 1]);
						corners.Add(poly[k]);
					}
					else
					{
						corners.Add(poly[k]);
						corners.Add(poly[k + 1]);
					}
				}
				break;
			}
			}
		}
		Build(data, v, vn, raw, options);
		return data;
	}

	private static void Build(QolObjData data, List<QolVec3> v, List<QolVec3> vn, List<(string mat, List<(int v, int n)> corners)> raw, QolObjOptions options)
	{
		// Smooth normals for corners without an authored normal: area-weighted face normals summed per position.
		QolVec3[] smooth = null;
		bool anyMissing = false;
		foreach (var (_, corners) in raw)
		{
			foreach ((int vi, int n) c in corners)
			{
				if (c.n < 0)
				{
					anyMissing = true;
				}
				else
				{
					data.AuthoredNormals++;
				}
			}
		}
		if (anyMissing && !options.Flat)
		{
			smooth = new QolVec3[v.Count];
			foreach (var (_, corners) in raw)
			{
				for (int i = 0; i + 2 < corners.Count; i += 3)
				{
					QolVec3 fn = QolVec3.Cross(v[corners[i + 1].v] - v[corners[i].v], v[corners[i + 2].v] - v[corners[i].v]);
					smooth[corners[i].v] += fn;
					smooth[corners[i + 1].v] += fn;
					smooth[corners[i + 2].v] += fn;
				}
			}
		}
		Dictionary<long, int> index = new Dictionary<long, int>();
		foreach ((string mat, List<(int v, int n)> corners) in raw)
		{
			QolObjSubmesh sub = new QolObjSubmesh { Material = mat };
			data.Submeshes.Add(sub);
			for (int i = 0; i + 2 < corners.Count; i += 3)
			{
				data.Triangles++;
				if (options.Flat)
				{
					QolVec3 fn = QolVec3.Cross(v[corners[i + 1].v] - v[corners[i].v], v[corners[i + 2].v] - v[corners[i].v]).Normalized;
					for (int k = 0; k < 3; k++)
					{
						sub.Indices.Add(data.Positions.Count);
						data.Positions.Add(v[corners[i + k].v]);
						data.Normals.Add(fn);
					}
					continue;
				}
				for (int k = 0; k < 3; k++)
				{
					(int vi, int ni) = corners[i + k];
					long key = ((long)vi << 32) | (uint)(ni + 1);
					if (!index.TryGetValue(key, out int at))
					{
						at = data.Positions.Count;
						data.Positions.Add(v[vi]);
						data.Normals.Add(ni >= 0 ? vn[ni] : smooth[vi].Normalized);
						index[key] = at;
					}
					sub.Indices.Add(at);
				}
			}
		}
		// Drop materials that never got a triangle (a usemtl without faces).
		data.Submeshes.RemoveAll(s => s.Indices.Count == 0);
		if (data.Positions.Count > 0)
		{
			QolVec3 lo = data.Positions[0];
			QolVec3 hi = lo;
			foreach (QolVec3 p in data.Positions)
			{
				lo = new QolVec3(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z));
				hi = new QolVec3(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z));
			}
			data.Min = lo;
			data.Max = hi;
		}
	}

	private static int Sub(string name, List<(string mat, List<(int v, int n)> corners)> raw, Dictionary<string, int> subOf)
	{
		if (!subOf.TryGetValue(name, out int at))
		{
			at = raw.Count;
			raw.Add((name, new List<(int, int)>()));
			subOf[name] = at;
		}
		return at;
	}

	private static int IndexOfWs(string s)
	{
		for (int i = 0; i < s.Length; i++)
		{
			if (s[i] == ' ' || s[i] == '\t')
			{
				return i;
			}
		}
		return -1;
	}

	private static float[] Floats(string rest, int count, int lineNo)
	{
		string[] p = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		if (p.Length < count)
		{
			throw new FormatException("line " + lineNo + ": expected " + count + " numbers");
		}
		float[] r = new float[count];
		for (int i = 0; i < count; i++)
		{
			if (!float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out r[i]))
			{
				throw new FormatException("line " + lineNo + ": bad number '" + p[i] + "'");
			}
		}
		return r;
	}

	/// <summary>OBJ index (1-based, negative = from the end) → 0-based.</summary>
	private static int Index(string s, int count, int lineNo, string what)
	{
		if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) || i == 0)
		{
			throw new FormatException("line " + lineNo + ": bad " + what + " index '" + s + "'");
		}
		int at = i > 0 ? i - 1 : count + i;
		if (at < 0 || at >= count)
		{
			throw new FormatException("line " + lineNo + ": " + what + " index " + i + " out of range (" + count + ")");
		}
		return at;
	}
}

/// <summary>One anchor of <c>models/out/&lt;name&gt;.anchors.json</c>: Unity position in the model's own space, optional yaw (degrees about +Y).</summary>
public struct QolAnchor
{
	public QolVec3 Position;

	public float Yaw;

	public bool HasYaw;
}

/// <summary>Reads <c>&lt;name&gt;.anchors.json</c>: <c>{"name": [x, y, z]}</c> or <c>[x, y, z, yawDeg]</c>, already in Unity coordinates (no conversion).</summary>
public static class QolAnchors
{
	public static Dictionary<string, QolAnchor> Parse(string json)
	{
		Dictionary<string, QolAnchor> result = new Dictionary<string, QolAnchor>(StringComparer.Ordinal);
		if (string.IsNullOrWhiteSpace(json))
		{
			return result;
		}
		if (!(Settings.MiniJson.Parse(json) is Dictionary<string, object> doc))
		{
			throw new FormatException("anchors: not a JSON object");
		}
		foreach (KeyValuePair<string, object> kv in doc)
		{
			if (kv.Key.StartsWith("_", StringComparison.Ordinal))
			{
				continue; // comments
			}
			if (!(kv.Value is List<object> list) || list.Count < 3)
			{
				throw new FormatException("anchors: '" + kv.Key + "' is not [x, y, z(, yaw)]");
			}
			float F(int i) => Convert.ToSingle(list[i], CultureInfo.InvariantCulture);
			result[kv.Key] = new QolAnchor
			{
				Position = new QolVec3(F(0), F(1), F(2)),
				Yaw = list.Count >= 4 ? F(3) : 0f,
				HasYaw = list.Count >= 4
			};
		}
		return result;
	}
}
