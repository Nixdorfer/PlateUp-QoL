using System;
using System.Collections.Generic;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>Transparent unlit materials for overlays and ghosts, cached per colour.</summary>
public static class OverlayMaterials
{
	private static readonly Dictionary<Color32, Material> Cache = new Dictionary<Color32, Material>();

	private static Shader Shader;

	private static bool Searched;

	public static string ShaderName => Shader != null ? Shader.name : "none";

	public static Material Get(Color colour)
	{
		Color32 key = colour;
		if (Cache.TryGetValue(key, out Material m) && m != null)
		{
			return m;
		}
		if (!Searched)
		{
			Searched = true;
			foreach (string name in new string[5] { "Simple Transparent", "Ghost", "Sprites/Default", "Universal Render Pipeline/Unlit", "Unlit/Color" })
			{
				Shader = UnityEngine.Shader.Find(name);
				if (Shader != null)
				{
					break;
				}
			}
			Debug.Log("[FreeBuild] Overlay shader: " + ShaderName);
		}
		m = new Material(Shader != null ? Shader : UnityEngine.Shader.Find("Hidden/InternalErrorShader"));
		m.name = "FreeBuild overlay " + key;
		m.hideFlags = HideFlags.HideAndDontSave;
		foreach (string prop in new string[4] { "_Color", "_Colour", "_BaseColor", "_TintColor" })
		{
			if (m.HasProperty(prop))
			{
				m.SetColor(prop, colour);
			}
		}
		if (m.HasProperty("_Hatched"))
		{
			m.SetFloat("_Hatched", 0f);
		}
		m.renderQueue = 3100;
		Cache[key] = m;
		return m;
	}
}

/// <summary>A set of flat, axis-aligned quads in layout space, one mesh per colour.</summary>
public sealed class QuadLayer
{
	private readonly Dictionary<Color32, List<Vector4>> Quads = new Dictionary<Color32, List<Vector4>>();

	private readonly Dictionary<Color32, float> Heights = new Dictionary<Color32, float>();

	private readonly List<GameObject> Pieces = new List<GameObject>();

	public readonly GameObject Root;

	public int Count { get; private set; }

	public QuadLayer(string name, Transform parent)
	{
		Root = new GameObject(name);
		Root.transform.SetParent(parent, worldPositionStays: false);
	}

	public void Clear()
	{
		Quads.Clear();
		Heights.Clear();
		Count = 0;
	}

	/// <summary>Adds a quad centred at (x, z) of size (w, d) at height y.</summary>
	public void Add(float x, float z, float w, float d, float y, Color colour)
	{
		Color32 key = colour;
		if (!Quads.TryGetValue(key, out List<Vector4> list))
		{
			list = new List<Vector4>();
			Quads[key] = list;
			Heights[key] = y;
		}
		list.Add(new Vector4(x, z, w, d));
		Count++;
	}

	/// <summary>Adds the outline of a rectangle.</summary>
	public void Frame(float x, float z, float w, float d, float t, float y, Color colour)
	{
		Add(x, z - d / 2f + t / 2f, w, t, y, colour);
		Add(x, z + d / 2f - t / 2f, w, t, y, colour);
		Add(x - w / 2f + t / 2f, z, t, d - 2f * t, y, colour);
		Add(x + w / 2f - t / 2f, z, t, d - 2f * t, y, colour);
	}

	public void Commit()
	{
		foreach (GameObject p in Pieces)
		{
			if (p != null)
			{
				UnityEngine.Object.Destroy(p.GetComponent<MeshFilter>()?.sharedMesh);
				UnityEngine.Object.Destroy(p);
			}
		}
		Pieces.Clear();
		foreach (KeyValuePair<Color32, List<Vector4>> q in Quads)
		{
			float y = Heights[q.Key];
			List<Vector3> v = new List<Vector3>(q.Value.Count * 4);
			List<int> tri = new List<int>(q.Value.Count * 6);
			foreach (Vector4 r in q.Value)
			{
				int i = v.Count;
				float hx = r.z / 2f;
				float hz = r.w / 2f;
				v.Add(new Vector3(r.x - hx, y, r.y - hz));
				v.Add(new Vector3(r.x - hx, y, r.y + hz));
				v.Add(new Vector3(r.x + hx, y, r.y + hz));
				v.Add(new Vector3(r.x + hx, y, r.y - hz));
				tri.Add(i);
				tri.Add(i + 1);
				tri.Add(i + 2);
				tri.Add(i);
				tri.Add(i + 2);
				tri.Add(i + 3);
			}
			Mesh mesh = new Mesh();
			mesh.name = "FreeBuild overlay";
			mesh.indexFormat = (v.Count > 60000) ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
			mesh.SetVertices(v);
			mesh.SetTriangles(tri, 0);
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			GameObject go = new GameObject("Quads " + q.Key);
			go.transform.SetParent(Root.transform, worldPositionStays: false);
			go.layer = Root.layer;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer mr = go.AddComponent<MeshRenderer>();
			mr.sharedMaterial = OverlayMaterials.Get(q.Key);
			mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			mr.receiveShadows = false;
			Pieces.Add(go);
		}
	}

	public void SetActive(bool active)
	{
		if (Root != null && Root.activeSelf != active)
		{
			Root.SetActive(active);
		}
	}
}

/// <summary>
/// Hides renderers with forceRenderingOff (reference-counted, so layers can overlap) and restores
/// only what it hid. Never touches enabled/active, which game views manage themselves.
/// </summary>
public static class RendererHider
{
	private static readonly Dictionary<Renderer, int> Counts = new Dictionary<Renderer, int>();

	public static int HiddenCount => Counts.Count;

	public static void Hide(Renderer r, HashSet<Renderer> owner)
	{
		if (r == null || owner.Contains(r))
		{
			return;
		}
		if (!Counts.TryGetValue(r, out int n))
		{
			if (r.forceRenderingOff)
			{
				return;
			}
			r.forceRenderingOff = true;
		}
		Counts[r] = n + 1;
		owner.Add(r);
	}

	public static void Show(Renderer r, HashSet<Renderer> owner)
	{
		if (!owner.Remove(r) || !Counts.TryGetValue(r, out int n))
		{
			return;
		}
		if (n <= 1)
		{
			Counts.Remove(r);
			if (r != null)
			{
				r.forceRenderingOff = false;
			}
		}
		else
		{
			Counts[r] = n - 1;
		}
	}

	public static void ShowAll(HashSet<Renderer> owner)
	{
		foreach (Renderer r in new List<Renderer>(owner))
		{
			Show(r, owner);
		}
		owner.Clear();
		List<Renderer> dead = new List<Renderer>();
		foreach (Renderer r in Counts.Keys)
		{
			if (r == null)
			{
				dead.Add(r);
			}
		}
		foreach (Renderer r in dead)
		{
			Counts.Remove(r);
		}
	}
}

/// <summary>Renderer-only copies of objects (no colliders, scripts or physics).</summary>
public static class Ghosts
{
	/// <summary>
	/// Copies every visible MeshRenderer under <paramref name="source"/> into plain objects under
	/// <paramref name="parent"/> at the same world pose. With a material, all slots use it;
	/// without, the original shared materials are kept.
	/// </summary>
	public static int Copy(Transform source, Transform parent, Material material, bool requireActive)
	{
		int n = 0;
		foreach (MeshRenderer mr in source.GetComponentsInChildren<MeshRenderer>(includeInactive: true))
		{
			if (mr == null || !mr.enabled || (requireActive && !ActiveWithin(mr.transform, source)))
			{
				continue;
			}
			MeshFilter mf = mr.GetComponent<MeshFilter>();
			if (mf == null || mf.sharedMesh == null)
			{
				continue;
			}
			GameObject go = new GameObject(mr.name);
			go.layer = mr.gameObject.layer;
			go.transform.SetParent(parent, worldPositionStays: false);
			go.transform.position = mr.transform.position;
			go.transform.rotation = mr.transform.rotation;
			go.transform.localScale = Divide(mr.transform.lossyScale, parent.lossyScale);
			go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
			MeshRenderer copy = go.AddComponent<MeshRenderer>();
			if (material != null)
			{
				Material[] mats = new Material[Math.Max(1, mr.sharedMaterials.Length)];
				for (int i = 0; i < mats.Length; i++)
				{
					mats[i] = material;
				}
				copy.sharedMaterials = mats;
				copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			}
			else
			{
				copy.sharedMaterials = mr.sharedMaterials;
				copy.shadowCastingMode = mr.shadowCastingMode;
			}
			copy.receiveShadows = material == null && mr.receiveShadows;
			n++;
		}
		return n;
	}

	/// <summary>Instantiates a prefab inactive, copies it as a ghost at the pose and destroys the instance.</summary>
	public static int FromPrefab(GameObject prefab, Transform parent, Vector3 localPosition, Quaternion localRotation, Material material)
	{
		if (prefab == null)
		{
			return 0;
		}
		GameObject holder = new GameObject("FreeBuild ghost holder");
		holder.SetActive(value: false);
		holder.transform.SetParent(parent, worldPositionStays: false);
		try
		{
			GameObject inst = UnityEngine.Object.Instantiate(prefab, holder.transform);
			inst.transform.localPosition = localPosition;
			inst.transform.localRotation = localRotation;
			inst.transform.localScale = Vector3.one;
			return Copy(inst.transform, parent, material, requireActive: true);
		}
		finally
		{
			UnityEngine.Object.Destroy(holder);
		}
	}

	private static bool ActiveWithin(Transform t, Transform root)
	{
		while (t != null)
		{
			if (t == root)
			{
				return true;
			}
			if (!t.gameObject.activeSelf)
			{
				return false;
			}
			t = t.parent;
		}
		return true;
	}

	private static Vector3 Divide(Vector3 a, Vector3 b)
	{
		return new Vector3((b.x == 0f) ? a.x : (a.x / b.x), (b.y == 0f) ? a.y : (a.y / b.y), (b.z == 0f) ? a.z : (a.z / b.z));
	}
}
