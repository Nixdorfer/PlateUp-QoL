using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlateUpQoL.Core.Models;

/// <summary>A loaded model: one shared Mesh (one submesh per material), its vanilla material names and anchors.</summary>
public sealed class QolModel
{
	public string Name;

	public Mesh Mesh;

	public string[] MaterialNames;

	public Dictionary<string, QolAnchor> Anchors;

	public int Triangles;

	/// <summary>Bounds in the model's own (Unity) space.</summary>
	public Bounds Bounds;

	/// <summary>The parsed data (positions / normals / submeshes), for checks.</summary>
	public QolObjData Data;

	public bool HasAnchor(string key) => Anchors != null && Anchors.ContainsKey(key);

	/// <summary>Anchor position in model space (zero when missing).</summary>
	public Vector3 Anchor(string key) => Anchors != null && Anchors.TryGetValue(key, out QolAnchor a) ? new Vector3(a.Position.X, a.Position.Y, a.Position.Z) : Vector3.zero;

	/// <summary>Anchor yaw in degrees about +Y (0 when missing or not given).</summary>
	public float Yaw(string key) => Anchors != null && Anchors.TryGetValue(key, out QolAnchor a) ? a.Yaw : 0f;

	/// <summary>
	/// A new GameObject showing the model with vanilla materials (<see cref="QolMaterials.Get" />), plus one empty child per anchor
	/// (named as the anchor key, at its position and yaw). Parented to <paramref name="parent" /> (local identity) when given.
	/// </summary>
	public GameObject Instantiate(Transform parent = null, string name = null)
	{
		GameObject go = new GameObject(name ?? Name);
		if (parent != null)
		{
			go.transform.SetParent(parent, false);
		}
		go.AddComponent<MeshFilter>().sharedMesh = Mesh;
		MeshRenderer r = go.AddComponent<MeshRenderer>();
		r.sharedMaterials = QolMaterials.For(MaterialNames);
		if (Anchors != null)
		{
			foreach (KeyValuePair<string, QolAnchor> a in Anchors)
			{
				GameObject child = new GameObject(a.Key);
				child.transform.SetParent(go.transform, false);
				child.transform.localPosition = new Vector3(a.Value.Position.X, a.Value.Position.Y, a.Value.Position.Z);
				child.transform.localRotation = Quaternion.Euler(0f, a.Value.Yaw, 0f);
			}
		}
		return go;
	}
}

/// <summary>
/// Runtime OBJ loader (WP03, models-pipeline.md §6; contract in models/README.md). Models are embedded in the DLL
/// (<c>models/out/*.obj</c> + <c>*.anchors.json</c> → resources <c>PlateUpQoL.Models.&lt;file&gt;</c>, csproj). Parsing is
/// <see cref="QolObjParser" /> (X negated, triangles flipped, one submesh per <c>usemtl</c>, authored normals); meshes are cached
/// per name and use UInt32 indices above 65535 vertices. A developer may point <c>--qol-models-dir=DIR</c> at a folder with
/// newer <c>.obj</c> files: those win over the embedded copies (no rebuild needed while iterating).
/// </summary>
public static class QolObjLoader
{
	public const string ResourcePrefix = "PlateUpQoL.Models.";

	private static readonly Dictionary<string, QolModel> Cache = new Dictionary<string, QolModel>(StringComparer.Ordinal);

	private static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.Ordinal);

	private static string _overrideDir;

	private static bool _overrideRead;

	/// <summary>Folder from <c>--qol-models-dir=DIR</c>, or null.</summary>
	public static string OverrideDir
	{
		get
		{
			if (!_overrideRead)
			{
				_overrideRead = true;
				try
				{
					string arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--qol-models-dir=", StringComparison.OrdinalIgnoreCase));
					_overrideDir = arg?.Substring("--qol-models-dir=".Length);
				}
				catch (Exception)
				{
					_overrideDir = null;
				}
			}
			return _overrideDir;
		}
		set
		{
			_overrideRead = true;
			_overrideDir = value;
		}
	}

	private static Assembly Asm => typeof(QolObjLoader).Assembly;

	/// <summary>Names of the embedded models (resource <c>PlateUpQoL.Models.&lt;name&gt;.obj</c>, fixtures excluded), sorted.</summary>
	public static IEnumerable<string> Names
	{
		get
		{
			return Asm.GetManifestResourceNames()
				.Where(r => r.StartsWith(ResourcePrefix, StringComparison.Ordinal) && r.EndsWith(".obj", StringComparison.Ordinal))
				.Select(r => r.Substring(ResourcePrefix.Length, r.Length - ResourcePrefix.Length - 4))
				.Where(n => n.IndexOf('.') < 0)
				.OrderBy(n => n, StringComparer.Ordinal)
				.ToList();
		}
	}

	/// <summary>True when the model can be loaded (embedded or in the override folder).</summary>
	public static bool Exists(string name) => ReadText(name + ".obj") != null;

	/// <summary>
	/// The model <paramref name="name" /> (cached; <paramref name="flat" /> = one normal per triangle), or null when it does not
	/// exist or does not parse (logged once).
	/// </summary>
	public static QolModel Load(string name, bool flat = false)
	{
		string key = name + (flat ? "|flat" : "");
		if (Cache.TryGetValue(key, out QolModel cached) && cached != null && cached.Mesh != null)
		{
			return cached;
		}
		string obj = ReadText(name + ".obj");
		if (obj == null)
		{
			Warn(name, "model '" + name + "' not found (resource " + ResourcePrefix + name + ".obj)");
			return null;
		}
		try
		{
			QolModel model = FromText(name, obj, ReadText(name + ".anchors.json"), new QolObjOptions { Flat = flat });
			Cache[key] = model;
			return model;
		}
		catch (Exception ex)
		{
			Warn(name, "model '" + name + "' failed to load: " + ex.Message);
			return null;
		}
	}

	/// <summary>Convenience: <see cref="Load" /> + <see cref="QolModel.Instantiate" />; null when the model is missing.</summary>
	public static GameObject Instantiate(string name, Transform parent = null)
	{
		return Load(name)?.Instantiate(parent);
	}

	/// <summary>Builds a model from OBJ / anchors text (not cached).</summary>
	public static QolModel FromText(string name, string obj, string anchors, QolObjOptions options = null)
	{
		QolObjData data = QolObjParser.Parse(obj, options);
		Mesh mesh = new Mesh { name = "QoL " + name };
		mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
		if (data.NeedsUInt32)
		{
			mesh.indexFormat = IndexFormat.UInt32;
		}
		List<Vector3> pos = new List<Vector3>(data.Positions.Count);
		List<Vector3> nrm = new List<Vector3>(data.Normals.Count);
		foreach (QolVec3 p in data.Positions)
		{
			pos.Add(new Vector3(p.X, p.Y, p.Z));
		}
		foreach (QolVec3 n in data.Normals)
		{
			nrm.Add(new Vector3(n.X, n.Y, n.Z));
		}
		mesh.SetVertices(pos);
		mesh.SetNormals(nrm);
		mesh.subMeshCount = data.Submeshes.Count;
		for (int i = 0; i < data.Submeshes.Count; i++)
		{
			mesh.SetTriangles(data.Submeshes[i].Indices, i);
		}
		mesh.RecalculateBounds();
		return new QolModel
		{
			Name = name,
			Mesh = mesh,
			MaterialNames = data.Submeshes.Select(s => s.Material).ToArray(),
			Anchors = QolAnchors.Parse(anchors),
			Triangles = data.Triangles,
			Bounds = mesh.bounds,
			Data = data
		};
	}

	/// <summary>Text of a model file: override folder first, then the embedded resource; null when neither exists.</summary>
	public static string ReadText(string file)
	{
		string dir = OverrideDir;
		if (!string.IsNullOrEmpty(dir))
		{
			try
			{
				string path = Path.Combine(dir, file);
				if (File.Exists(path))
				{
					return File.ReadAllText(path);
				}
			}
			catch (Exception)
			{
			}
		}
		using Stream s = Asm.GetManifestResourceStream(ResourcePrefix + file);
		if (s == null)
		{
			return null;
		}
		using StreamReader reader = new StreamReader(s);
		return reader.ReadToEnd();
	}

	/// <summary>Drops the cache (the meshes are destroyed); used by the self-test only.</summary>
	internal static void ClearCache()
	{
		foreach (QolModel m in Cache.Values)
		{
			if (m?.Mesh != null)
			{
				UnityEngine.Object.Destroy(m.Mesh);
			}
		}
		Cache.Clear();
	}

	private static void Warn(string name, string message)
	{
		if (Warned.Add(name))
		{
			Debug.LogWarning("[QoL/Models] " + message);
		}
	}
}
