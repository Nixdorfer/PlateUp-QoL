using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KitchenData;
using UnityEngine;

namespace PlateUpQoL.Core.Models;

/// <summary>
/// Building blocks for custom GDO prefabs (WP03, models-pipeline.md §6): clone a vanilla prefab, graft children of another,
/// attach an OBJ model, set private view fields. Clones live under one hidden store (inactive, DontDestroyOnLoad,
/// HideAndDontSave), so they never render or tick themselves; the game's own <c>Instantiate</c> of such a prefab gives an
/// active copy (the clone keeps the vanilla prefab's activeSelf). Usable while KitchenLib builds game data
/// (<see cref="GDOUtilsLookup" />: KitchenLib's GDO index first, then <c>GameData.Main</c>). Main thread only.
/// </summary>
public static class QolPrefabKit
{
	private static GameObject _store;

	/// <summary>The hidden parent of every QoL prefab.</summary>
	public static Transform Store
	{
		get
		{
			if (_store == null)
			{
				_store = new GameObject("QoL Prefab Store");
				_store.SetActive(false);
				_store.hideFlags = HideFlags.HideAndDontSave;
				UnityEngine.Object.DontDestroyOnLoad(_store);
			}
			return _store.transform;
		}
	}

	/// <summary>An empty prefab root under the store (for prefabs built from OBJ models only).</summary>
	public static GameObject NewPrefab(string name)
	{
		GameObject go = new GameObject(name);
		go.transform.SetParent(Store, false);
		return go;
	}

	/// <summary>The vanilla game data object <paramref name="id" /> (KitchenLib index during the build, else GameData.Main), or null.</summary>
	public static GameDataObject GDOUtilsLookup(int id)
	{
		GameDataObject gdo = null;
		try
		{
			gdo = KitchenLib.Utils.GDOUtils.GetExistingGDO(id);
		}
		catch (Exception)
		{
			gdo = null;
		}
		if (gdo == null)
		{
			try
			{
				if (GameData.Main != null && GameData.Main.TryGet<GameDataObject>(id, out GameDataObject found, warn_if_fail: false))
				{
					gdo = found;
				}
			}
			catch (Exception)
			{
				gdo = null;
			}
		}
		return gdo;
	}

	/// <summary>The prefab of a vanilla appliance / item / decor (any GDO with a <c>Prefab</c>), or null.</summary>
	public static GameObject VanillaPrefab(int id)
	{
		GameDataObject gdo = GDOUtilsLookup(id);
		switch (gdo)
		{
		case null:
			return null;
		case Appliance a:
			return a.Prefab;
		case Item i:
			return i.Prefab;
		}
		object v = AccessTools.Field(gdo.GetType(), "Prefab")?.GetValue(gdo) ?? AccessTools.Property(gdo.GetType(), "Prefab")?.GetValue(gdo, null);
		return v as GameObject;
	}

	/// <summary>
	/// A copy of the vanilla prefab of <paramref name="id" /> (appliance, item, ...) under the hidden store, named
	/// <paramref name="name" /> (default "&lt;vanilla name&gt; (QoL)"). Null (logged) when the id has no prefab.
	/// </summary>
	public static GameObject CloneVanilla(int id, string name = null)
	{
		GameObject prefab = VanillaPrefab(id);
		if (prefab == null)
		{
			Debug.LogWarning("[QoL/Models] CloneVanilla: no prefab for GDO " + id);
			return null;
		}
		GameObject clone = UnityEngine.Object.Instantiate(prefab, Store, false);
		clone.name = name ?? prefab.name + " (QoL)";
		return clone;
	}

	/// <summary>
	/// The child at <paramref name="path" /> ("a/b/c", relative to <paramref name="root" />; a bare name is also searched at any
	/// depth), or null. An empty path is the root itself.
	/// </summary>
	public static Transform Find(GameObject root, string path)
	{
		if (root == null)
		{
			return null;
		}
		if (string.IsNullOrEmpty(path))
		{
			return root.transform;
		}
		Transform t = root.transform.Find(path);
		if (t != null || path.IndexOf('/') >= 0)
		{
			return t;
		}
		foreach (Transform c in root.GetComponentsInChildren<Transform>(true))
		{
			if (c.name == path)
			{
				return c;
			}
		}
		return null;
	}

	/// <summary>
	/// Copies the child <paramref name="childPath" /> of <paramref name="source" /> (with its sub-tree and components) under
	/// <paramref name="target" /> (or its child <paramref name="targetParentPath" />), keeping its pose relative to the
	/// source root. Returns the copy, or null (logged) when a path is missing.
	/// </summary>
	public static GameObject Graft(GameObject source, string childPath, GameObject target, string targetParentPath = null)
	{
		Transform from = Find(source, childPath);
		Transform parent = Find(target, targetParentPath);
		if (from == null || parent == null)
		{
			Debug.LogWarning("[QoL/Models] Graft: " + (from == null ? "no '" + childPath + "' in " + source?.name : "no '" + targetParentPath + "' in " + target?.name));
			return null;
		}
		Transform root = source.transform;
		Vector3 pos = root.InverseTransformPoint(from.position);
		Quaternion rot = Quaternion.Inverse(root.rotation) * from.rotation;
		Vector3 scale = from.localScale;
		for (Transform t = from.parent; t != null && t != root; t = t.parent)
		{
			scale = Vector3.Scale(scale, t.localScale);
		}
		GameObject copy = UnityEngine.Object.Instantiate(from.gameObject, parent, false);
		copy.name = from.name;
		// pose relative to the source root -> the same pose relative to the target root
		Transform troot = target.transform;
		copy.transform.position = troot.TransformPoint(pos);
		copy.transform.rotation = troot.rotation * rot;
		copy.transform.localScale = scale;
		return copy;
	}

	/// <summary>
	/// Attaches model <paramref name="model" /> (<see cref="QolObjLoader" />) as a child of <paramref name="parent" /> at a local
	/// position / yaw. Null (logged once by the loader) when the model is missing.
	/// </summary>
	public static GameObject Attach(GameObject parent, string model, Vector3 localPosition = default(Vector3), float yaw = 0f, string name = null)
	{
		QolModel m = QolObjLoader.Load(model);
		if (m == null || parent == null)
		{
			return null;
		}
		GameObject go = m.Instantiate(parent.transform, name ?? model);
		go.transform.localPosition = localPosition;
		go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
		return go;
	}

	/// <summary>
	/// Disables every Renderer under <paramref name="root" /> except those under one of <paramref name="keepPaths" /> (the
	/// GameObjects stay active, so views keep their references). Returns how many were disabled.
	/// </summary>
	public static int HideRenderers(GameObject root, params string[] keepPaths)
	{
		if (root == null)
		{
			return 0;
		}
		List<Transform> keep = new List<Transform>();
		foreach (string p in keepPaths ?? new string[0])
		{
			Transform t = Find(root, p);
			if (t != null)
			{
				keep.Add(t);
			}
		}
		int n = 0;
		foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
		{
			bool kept = false;
			foreach (Transform k in keep)
			{
				if (r.transform == k || r.transform.IsChildOf(k))
				{
					kept = true;
					break;
				}
			}
			if (!kept && r.enabled)
			{
				r.enabled = false;
				n++;
			}
		}
		return n;
	}

	/// <summary>Replaces every use of material <paramref name="from" /> (by name) with vanilla material <paramref name="to" />. Returns the slot count.</summary>
	public static int ReplaceMaterial(GameObject root, string from, string to)
	{
		if (root == null)
		{
			return 0;
		}
		Material target = QolMaterials.Get(to);
		int n = 0;
		foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
		{
			Material[] mats = r.sharedMaterials;
			bool changed = false;
			for (int i = 0; i < mats.Length; i++)
			{
				if (mats[i] != null && (mats[i].name == from || mats[i].name == from + " (Instance)"))
				{
					mats[i] = target;
					changed = true;
					n++;
				}
			}
			if (changed)
			{
				r.sharedMaterials = mats;
			}
		}
		return n;
	}

	/// <summary>
	/// Sets field <paramref name="field" /> (any visibility, declared on the type or a base) of <paramref name="target" />.
	/// False (logged) when the field does not exist or the value does not fit: callers fall back (models-pipeline.md §7).
	/// </summary>
	public static bool SetPrivate(object target, string field, object value)
	{
		if (target == null)
		{
			return false;
		}
		FieldInfo f = AccessTools.Field(target.GetType(), field);
		if (f == null)
		{
			Debug.LogWarning("[QoL/Models] SetPrivate: " + target.GetType().FullName + " has no field '" + field + "'");
			return false;
		}
		try
		{
			f.SetValue(target, value);
			return true;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Models] SetPrivate " + target.GetType().Name + "." + field + ": " + ex.Message);
			return false;
		}
	}

	/// <summary>Reads field <paramref name="field" /> of <paramref name="target" /> (any visibility); false when missing or of another type.</summary>
	public static bool TryGetPrivate<T>(object target, string field, out T value)
	{
		value = default(T);
		FieldInfo f = target == null ? null : AccessTools.Field(target.GetType(), field);
		if (f == null)
		{
			return false;
		}
		object v = f.GetValue(target);
		if (v is T t)
		{
			value = t;
			return true;
		}
		return v == null && !typeof(T).IsValueType;
	}

	/// <summary>Number of triangles of every MeshFilter / SkinnedMeshRenderer under <paramref name="root" /> (enabled renderers only).</summary>
	public static int CountTriangles(GameObject root)
	{
		int n = 0;
		if (root == null)
		{
			return 0;
		}
		foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
		{
			if (!r.enabled)
			{
				continue;
			}
			Mesh m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
			if (m == null)
			{
				continue;
			}
			for (int s = 0; s < m.subMeshCount; s++)
			{
				n += (int)(m.GetIndexCount(s) / 3);
			}
		}
		return n;
	}
}
