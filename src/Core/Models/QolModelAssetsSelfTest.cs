using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core.Settings;
using UnityEngine;

namespace PlateUpQoL.Core.Models;

/// <summary>
/// In-game check of the WP04 model assets (models/out/*.obj + *.anchors.json), inert unless the game is started with
/// <c>--qol-models-selftest</c> (<c>--qol-models-selftest-dir=&lt;repo&gt;/models</c> where the OBJ files are read from,
/// <c>--qol-models-selftest-out=DIR</c> result folder, <c>--qol-models-selftest-quit</c> quits afterwards).
/// Runs in the main menu, needs no save. It
/// (1) resolves every whitelisted vanilla material name (palette.json) to a game material and exports the game colours
///     (palette-game.json, for the Blender previews);
/// (2) measures the vanilla reference prefabs the models attach to (corner / smart conveyor, ordering terminal, counter,
///     customer view) -> refs.json;
/// (3) builds every model with a test-only OBJ reader that uses the loader contract (X negated, winding flipped, one
///     submesh per usemtl, vanilla materials), checks triangle budget / bounds / materials, and renders it with the game's
///     own <see cref="Snapshot" /> camera, alone and mounted on its vanilla host (stripe on the corner conveyor, topper on
///     the ordering terminal, rider next to a vanilla customer, shelf with its four riders) -> PNG files;
/// (4) checks the fit against the vanilla hosts (stripe on the base sides, topper on the terminal top, rider vs customer
///     height) and the axis convention with an asymmetric probe (Unity +X must show on the viewer's left in a front view).
/// This is test tooling only: the shipped loader is QolObjLoader (WP03).
/// </summary>
internal sealed class QolModelAssetsSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-models-selftest";

	private const string QuitArgument = "--qol-models-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-models-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-models/result";

	private static readonly string ModelsDir = ArgValue("--qol-models-selftest-dir") ?? FindModelsDir();

	private const int GrabberRotatable = -331651461;

	private const int GrabberSmart = -1238047163;

	private const int OrderingTerminal = -1610332021;

	private static readonly Color Background = new Color(0.78f, 0.82f, 0.86f, 1f);

	private static bool _armed;

	private static bool _finished;

	private static float _nextTick;

	private static QolModelAssetsSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

	private readonly Dictionary<string, Bounds> _refBounds = new Dictionary<string, Bounds>();

	private readonly Dictionary<string, Dictionary<string, Bounds>> _refParts = new Dictionary<string, Dictionary<string, Bounds>>();

	private readonly List<UnityEngine.Object> _trash = new List<UnityEngine.Object>();

	private Material _fallback;

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any(a => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	/// <summary>Default models folder when no -dir argument is given: first candidate that has tools/specs.json.</summary>
	private static string FindModelsDir()
	{
		string[] candidates =
		{
			Environment.GetEnvironmentVariable("QOL_MODELS_DIR"),
			"D:/Proj/PlateUp/_wt/qol-b3-merge/models",
			"D:/Proj/PlateUp/PlateUp-QoL/models"
		};
		foreach (string dir in candidates)
		{
			try
			{
				if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "tools", "specs.json")))
				{
					return dir;
				}
			}
			catch (Exception)
			{
			}
		}
		return "D:/Proj/PlateUp/PlateUp-QoL/models";
	}

	private static string ArgValue(string prefix)
	{
		try
		{
			string arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
			return arg?.Substring(prefix.Length + 1);
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		Application.onBeforeRender += EnsureRunner;
		Debug.Log("[QoL/Models] model asset self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null || GameData.Main == null)
		{
			return;
		}
		GameObject go = new GameObject("QoL model asset self-test");
		DontDestroyOnLoad(go);
		_runner = go.AddComponent<QolModelAssetsSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Log(string line)
	{
		Debug.Log("[QoL/Models] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception)
		{
		}
	}

	private void Info(string text) => Log("INFO " + text);

	private void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_passed++;
		}
		else
		{
			_failed++;
		}
		Log((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail));
	}

	private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

	private static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

	private static string J(Vector3 v) => "[" + F(v.x) + "," + F(v.y) + "," + F(v.z) + "]";

	// ---------------------------------------------------------------- flow

	private IEnumerator Start()
	{
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START models " + DateTime.Now.ToString("s") + " dir=" + ModelsDir);
		float deadline = Time.realtimeSinceStartup + 60f;
		while (Time.realtimeSinceStartup < deadline && Resources.FindObjectsOfTypeAll<AssetDirectory>().Length == 0)
		{
			yield return null;
		}
		for (int i = 0; i < 30; i++)
		{
			yield return null;
		}
		float fade = Shader.GetGlobalFloat("_NightFade");
		Shader.SetGlobalFloat("_NightFade", 0f);
		try
		{
			Step("materials", Materials);
			Step("refs", References);
			Step("axis", AxisProbe);
			Step("models", Models);
		}
		finally
		{
			Shader.SetGlobalFloat("_NightFade", fade);
			foreach (UnityEngine.Object o in _trash)
			{
				if (o != null)
				{
					Destroy(o);
				}
			}
		}
		Log("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private void Step(string name, Action step)
	{
		try
		{
			step();
		}
		catch (Exception ex)
		{
			Check("step." + name, false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
		}
	}

	// ---------------------------------------------------------------- (1) materials

	private void Materials()
	{
		string text = File.ReadAllText(Path.Combine(ModelsDir, "tools", "palette.json"));
		Dictionary<string, object> palette = (Dictionary<string, object>)MiniJson.Parse(text);
		List<string> names = palette.Keys.Where(k => !k.StartsWith("_")).ToList();
		Dictionary<string, Material> all = new Dictionary<string, Material>();
		foreach (Material m in Resources.FindObjectsOfTypeAll<Material>())
		{
			if (m != null && !all.ContainsKey(m.name))
			{
				all[m.name] = m;
			}
		}
		StringBuilder json = new StringBuilder("{\n  \"_comment\": \"Exported in game by QolModelAssetsSelfTest: vanilla material -> colour (sRGB hex of _Color0 / _Color), shader in palette-game-shaders.txt\"");
		StringBuilder shaders = new StringBuilder();
		List<string> missing = new List<string>();
		foreach (string name in names)
		{
			if (!all.TryGetValue(name, out Material m))
			{
				missing.Add(name);
				continue;
			}
			_materials[name] = m;
			string prop = m.HasProperty("_Color0") ? "_Color0" : m.HasProperty("_Color") ? "_Color" : null;
			Color c = prop != null ? m.GetColor(prop) : Color.magenta;
			json.Append(",\n  \"" + name + "\": \"#" + ColorUtility.ToHtmlStringRGB(c) + "\"");
			shaders.Append(name + "\t" + (m.shader != null ? m.shader.name : "?") + "\t" + (prop ?? "-") + "\r\n");
		}
		json.Append("\n}\n");
		File.WriteAllText(Path.Combine(OutDir, "palette-game.json"), json.ToString());
		File.WriteAllText(Path.Combine(OutDir, "all-materials.txt"), string.Join("\r\n", all.Values.Select(m => m.name + "\t" + (m.shader != null ? m.shader.name : "?")).OrderBy(x => x)) + "\r\n");
		File.WriteAllText(Path.Combine(OutDir, "palette-game-shaders.txt"), shaders.ToString());
		Check("materials.whitelist-resolves", missing.Count == 0, (names.Count - missing.Count) + "/" + names.Count + " found" + (missing.Count > 0 ? ", missing: " + string.Join(", ", missing) : ""));
		_fallback = new Material(_materials.Values.FirstOrDefault() ?? new Material(Shader.Find("Standard")));
		_fallback.name = "QoL missing material";
		if (_fallback.HasProperty("_Color0"))
		{
			_fallback.SetColor("_Color0", Color.magenta);
		}
		else if (_fallback.HasProperty("_Color"))
		{
			_fallback.color = Color.magenta;
		}
		_trash.Add(_fallback);
	}

	// ---------------------------------------------------------------- (2) vanilla references

	private void References()
	{
		StringBuilder json = new StringBuilder("{");
		bool first = true;
		void Add(string key, GameObject prefab)
		{
			if (prefab == null)
			{
				Check("refs." + key, false, "prefab not found");
				return;
			}
			List<(string path, Bounds b, string mats, bool active)> parts = MeasureParts(prefab);
			List<(string path, Bounds b, string mats, bool active)> live = parts.Where(p => p.active).ToList();
			Bounds total = live.Count > 0 ? live[0].b : new Bounds();
			foreach ((string path, Bounds b, string mats, bool active) p in live)
			{
				total.Encapsulate(p.b);
			}
			_refBounds[key] = total;
			_refParts[key] = live.GroupBy(p => p.path).ToDictionary(g => g.Key, g => g.First().b);
			Check("refs." + key, live.Count > 0, live.Count + " renderers, bounds " + V(total.min) + ".." + V(total.max));
			json.Append(first ? "\n" : ",\n");
			first = false;
			json.Append("  \"" + key + "\": {\"min\": " + J(total.min) + ", \"max\": " + J(total.max) + ", \"parts\": [");
			for (int i = 0; i < parts.Count; i++)
			{
				(string path, Bounds b, string mats, bool active) p = parts[i];
				json.Append((i == 0 ? "\n" : ",\n") + "    {\"path\": \"" + p.path.Replace("\"", "'") + "\", \"active\": " + (p.active ? "true" : "false") + ", \"min\": " + J(p.b.min) + ", \"max\": " + J(p.b.max) + ", \"materials\": \"" + p.mats.Replace("\"", "'") + "\"}");
			}
			json.Append("]}");
		}
		Add("GrabberRotatable", ApplianceGo(GrabberRotatable));
		Add("GrabberSmart", ApplianceGo(GrabberSmart));
		Add("OrderingTerminal", ApplianceGo(OrderingTerminal));
		List<Appliance> counters = GameData.Main.Get<Appliance>().Where(a => a != null && a.Prefab != null && a.name != null && a.name.StartsWith("Counter")).OrderBy(a => a.name.Length).ToList();
		Info("counter candidates: " + string.Join(", ", counters.Select(a => a.name + "=" + a.ID)));
		Add("Counter", counters.FirstOrDefault()?.Prefab);
		Add("Customer", CustomerPrefab());
		json.Append("\n}\n");
		File.WriteAllText(Path.Combine(OutDir, "refs.json"), json.ToString());
	}

	private static GameObject ApplianceGo(int id)
	{
		return GameData.Main.TryGet<Appliance>(id, out Appliance a) && a != null ? a.Prefab : null;
	}

	private static GameObject CustomerPrefab()
	{
		foreach (AssetDirectory dir in Resources.FindObjectsOfTypeAll<AssetDirectory>())
		{
			if (dir?.ViewPrefabs != null && dir.ViewPrefabs.TryGetValue(ViewType.Customer, out GameObject go) && go != null)
			{
				return go;
			}
		}
		return null;
	}

	/// <summary>Bounds of every mesh renderer in the root's local space, without instantiating (works on prefab assets).</summary>
	private static List<(string path, Bounds b, string mats, bool active)> MeasureParts(GameObject root)
	{
		List<(string, Bounds, string, bool)> list = new List<(string, Bounds, string, bool)>();
		Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
		foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
		{
			Mesh mesh = null;
			if (r is MeshRenderer)
			{
				mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
			}
			else if (r is SkinnedMeshRenderer sk)
			{
				mesh = sk.sharedMesh;
			}
			if (mesh == null)
			{
				continue;
			}
			Matrix4x4 m = toRoot * r.transform.localToWorldMatrix;
			Bounds lb = mesh.bounds;
			Bounds b = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
			for (int i = 0; i < 8; i++)
			{
				Vector3 c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
				b.Encapsulate(m.MultiplyPoint3x4(c));
			}
			bool active = r.enabled;
			for (Transform t = r.transform; t != null && active; t = t.parent)
			{
				active &= t.gameObject.activeSelf || t == root.transform;
			}
			string path = r.name;
			for (Transform t = r.transform.parent; t != null && t != root.transform; t = t.parent)
			{
				path = t.name + "/" + path;
			}
			string mats = string.Join(", ", r.sharedMaterials.Where(x => x != null).Select(x => x.name));
			list.Add((path, b, mats, active));
		}
		return list;
	}

	// ---------------------------------------------------------------- (3) OBJ -> mesh (loader contract, test-only)

	private sealed class Model
	{
		public Mesh Mesh;

		public List<string> MaterialNames = new List<string>();

		public int Triangles;

		public Dictionary<string, float[]> Anchors = new Dictionary<string, float[]>();
	}

	private Model Read(string objPath)
	{
		List<Vector3> v = new List<Vector3>();
		List<Vector3> vn = new List<Vector3>();
		List<Vector3> pos = new List<Vector3>();
		List<Vector3> nrm = new List<Vector3>();
		Dictionary<long, int> index = new Dictionary<long, int>();
		Dictionary<string, List<int>> sub = new Dictionary<string, List<int>>();
		Model model = new Model();
		List<int> cur = null;
		foreach (string raw in File.ReadAllLines(objPath))
		{
			string line = raw.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}
			int sp = line.IndexOf(' ');
			string tag = sp < 0 ? line : line.Substring(0, sp);
			string rest = sp < 0 ? "" : line.Substring(sp + 1).Trim();
			string[] p = rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			switch (tag)
			{
			case "v":
				v.Add(new Vector3(-Fl(p[0]), Fl(p[1]), Fl(p[2])));
				break;
			case "vn":
				vn.Add(new Vector3(-Fl(p[0]), Fl(p[1]), Fl(p[2])));
				break;
			case "usemtl":
				if (!sub.TryGetValue(rest, out cur))
				{
					cur = new List<int>();
					sub[rest] = cur;
					model.MaterialNames.Add(rest);
				}
				break;
			case "f":
			{
				if (cur == null)
				{
					cur = new List<int>();
					sub[""] = cur;
					model.MaterialNames.Add("");
				}
				int[] tri = new int[3];
				for (int k = 0; k < 3; k++)
				{
					string[] q = p[k].Split('/');
					int vi = int.Parse(q[0], CultureInfo.InvariantCulture) - 1;
					int ni = q.Length >= 3 && q[2].Length > 0 ? int.Parse(q[2], CultureInfo.InvariantCulture) - 1 : -1;
					long key = ((long)vi << 32) | (uint)(ni + 1);
					if (!index.TryGetValue(key, out int at))
					{
						at = pos.Count;
						pos.Add(v[vi]);
						nrm.Add(ni >= 0 ? vn[ni] : Vector3.up);
						index[key] = at;
					}
					tri[k] = at;
				}
				// right-handed CCW -> Unity (X mirrored) needs the opposite order
				cur.Add(tri[0]);
				cur.Add(tri[2]);
				cur.Add(tri[1]);
				model.Triangles++;
				break;
			}
			}
		}
		Mesh mesh = new Mesh { name = Path.GetFileNameWithoutExtension(objPath) };
		if (pos.Count > 65000)
		{
			mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
		}
		mesh.SetVertices(pos);
		mesh.SetNormals(nrm);
		mesh.subMeshCount = model.MaterialNames.Count;
		for (int i = 0; i < model.MaterialNames.Count; i++)
		{
			mesh.SetTriangles(sub[model.MaterialNames[i]], i);
		}
		mesh.RecalculateBounds();
		model.Mesh = mesh;
		_trash.Add(mesh);
		string anchors = Path.ChangeExtension(objPath, null) + ".anchors.json";
		if (File.Exists(anchors) && MiniJson.Parse(File.ReadAllText(anchors)) is Dictionary<string, object> a)
		{
			foreach (KeyValuePair<string, object> kv in a)
			{
				if (kv.Value is List<object> list)
				{
					model.Anchors[kv.Key] = list.Select(x => Convert.ToSingle(x, CultureInfo.InvariantCulture)).ToArray();
				}
			}
		}
		return model;
	}

	private static float Fl(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

	private GameObject Build(Model model, string name, out List<string> missing)
	{
		GameObject go = new GameObject(name);
		go.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
		MeshRenderer r = go.AddComponent<MeshRenderer>();
		missing = new List<string>();
		Material[] mats = new Material[model.MaterialNames.Count];
		for (int i = 0; i < mats.Length; i++)
		{
			if (!_materials.TryGetValue(model.MaterialNames[i], out mats[i]))
			{
				missing.Add(model.MaterialNames[i]);
				mats[i] = _fallback;
			}
		}
		r.sharedMaterials = mats;
		return go;
	}

	private static Vector3 Anchor(Model m, string key) => m.Anchors.TryGetValue(key, out float[] a) && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;

	private static float Yaw(Model m, string key) => m.Anchors.TryGetValue(key, out float[] a) && a.Length >= 4 ? a[3] : 0f;

	// ---------------------------------------------------------------- snapshots

	/// <summary>Renders <paramref name="content" /> (built around the origin) with the game's snapshot camera from a view direction.
	/// view = direction from the subject towards the camera in the subject's own space, e.g. +Z = front view.</summary>
	private Texture2D Shoot(GameObject content, Vector3 view, float halfHeight, string file)
	{
		Bounds b = WorldBounds(content);
		GameObject pivot = new GameObject("qol-snap-pivot");
		_trash.Add(pivot);
		pivot.transform.position = new Vector3(0f, -500f, 0f);
		content.transform.SetParent(pivot.transform, false);
		content.transform.localPosition = -b.center;
		Quaternion cam = Quaternion.LookRotation(-view.normalized, Mathf.Abs(view.normalized.y) > 0.99f ? Vector3.forward : Vector3.up);
		Quaternion snapCam = Quaternion.LookRotation(-Vector3.up, Vector3.forward);
		pivot.transform.rotation = snapCam * Quaternion.Inverse(cam);
		SnapshotTexture snap = Snapshot.RenderToTexture(512, 512, pivot, halfHeight, halfHeight, -20f, 20f);
		Texture2D tex = snap.Snapshot;
		Color[] px = tex.GetPixels();
		for (int i = 0; i < px.Length; i++)
		{
			float a = Mathf.Clamp01(px[i].a);
			px[i] = new Color(Mathf.Lerp(Background.r, px[i].r, a), Mathf.Lerp(Background.g, px[i].g, a), Mathf.Lerp(Background.b, px[i].b, a), 1f);
		}
		tex.SetPixels(px);
		tex.Apply();
		File.WriteAllBytes(Path.Combine(OutDir, file + ".png"), tex.EncodeToPNG());
		content.transform.SetParent(null, false);
		_trash.Add(tex);
		return tex;
	}

	private static Bounds WorldBounds(GameObject go)
	{
		Renderer[] rs = go.GetComponentsInChildren<Renderer>();
		if (rs.Length == 0)
		{
			return new Bounds(go.transform.position, Vector3.zero);
		}
		Bounds b = rs[0].bounds;
		foreach (Renderer r in rs)
		{
			b.Encapsulate(r.bounds);
		}
		return b;
	}

	/// <summary>Share of pixels that differ from the background (the subject really rendered).</summary>
	private static float Coverage(Texture2D tex)
	{
		Color[] px = tex.GetPixels();
		int n = px.Count(c => Mathf.Abs(c.r - Background.r) + Mathf.Abs(c.g - Background.g) + Mathf.Abs(c.b - Background.b) > 0.06f);
		return (float)n / px.Length;
	}

	/// <summary>Mean x (0..1, image left..right) of pixels close to a colour.</summary>
	private static float MeanX(Texture2D tex, Color target, out int count)
	{
		Color[] px = tex.GetPixels();
		double sum = 0;
		count = 0;
		for (int i = 0; i < px.Length; i++)
		{
			Color c = px[i];
			if (Mathf.Abs(c.r - target.r) + Mathf.Abs(c.g - target.g) + Mathf.Abs(c.b - target.b) < 0.35f)
			{
				sum += (i % tex.width) / (double)tex.width;
				count++;
			}
		}
		return count > 0 ? (float)(sum / count) : -1f;
	}

	private GameObject Spawn(GameObject prefab, string name)
	{
		GameObject go = Instantiate(prefab);
		go.name = name;
		go.transform.position = Vector3.zero;
		go.transform.rotation = Quaternion.identity;
		_trash.Add(go);
		return go;
	}

	// ---------------------------------------------------------------- (4) axis probe

	private void AxisProbe()
	{
		string path = Path.Combine(ModelsDir, "tools", "fixtures", "axis_probe.obj");
		Model m = Read(path);
		GameObject go = Build(m, "axis_probe", out List<string> missing);
		_trash.Add(go);
		Texture2D front = Shoot(go, Vector3.forward, 0.7f, "axis_probe_front");
		Color red = _materials.TryGetValue("Plastic - Red", out Material mr) && mr.HasProperty("_Color0") ? mr.GetColor("_Color0") : new Color(0.84f, 0.25f, 0.25f);
		Color blue = _materials.TryGetValue("Plastic - Blue", out Material mb) && mb.HasProperty("_Color0") ? mb.GetColor("_Color0") : new Color(0.25f, 0.5f, 0.84f);
		float redX = MeanX(front, red, out int nRed);
		Check("axis.front-view-unity-plus-x-on-left", nRed > 50 && redX < 0.45f, "red post (Unity +X) mean x " + F(redX) + " over " + nRed + " px, materials missing " + missing.Count);
		Texture2D top = Shoot(go, Vector3.up, 0.7f, "axis_probe_top");
		Color[] px = top.GetPixels();
		double sumY = 0;
		int nBlue = 0;
		for (int i = 0; i < px.Length; i++)
		{
			Color c = px[i];
			if (Mathf.Abs(c.r - blue.r) + Mathf.Abs(c.g - blue.g) + Mathf.Abs(c.b - blue.b) < 0.35f)
			{
				sumY += (i / top.width) / (double)top.height;
				nBlue++;
			}
		}
		float blueY = nBlue > 0 ? (float)(sumY / nBlue) : -1f;
		// top view: camera up = the model's +Z (as the game's own snapshot camera); GetPixels rows start at the bottom, so the +Z nose is in the upper part
		Check("axis.top-view-front-nose-up", nBlue > 30 && blueY > 0.55f, "blue nose (Unity +Z) mean y " + F(blueY) + " over " + nBlue + " px");
		Bounds mb2 = m.Mesh.bounds;
		Check("axis.mesh-bounds", mb2.max.x > 0.35f && mb2.max.z > 0.45f && mb2.min.y > -0.01f, "bounds " + V(mb2.min) + ".." + V(mb2.max));
	}

	// ---------------------------------------------------------------- models

	private void Models()
	{
		Dictionary<string, object> specs = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Path.Combine(ModelsDir, "tools", "specs.json")));
		Dictionary<string, Model> loaded = new Dictionary<string, Model>();
		foreach (KeyValuePair<string, object> kv in specs)
		{
			if (kv.Key.StartsWith("_"))
			{
				continue;
			}
			string name = kv.Key;
			Dictionary<string, object> spec = (Dictionary<string, object>)kv.Value;
			string obj = Path.Combine(ModelsDir, "out", name + ".obj");
			if (!File.Exists(obj))
			{
				Check("model." + name + ".exists", false, obj);
				continue;
			}
			Model m = Read(obj);
			loaded[name] = m;
			GameObject go = Build(m, name, out List<string> missing);
			_trash.Add(go);
			int max = Convert.ToInt32(spec["maxTris"], CultureInfo.InvariantCulture);
			Check("model." + name + ".materials-vanilla", missing.Count == 0, m.MaterialNames.Count + " submeshes: " + string.Join(", ", m.MaterialNames) + (missing.Count > 0 ? " | MISSING " + string.Join(", ", missing) : ""));
			Check("model." + name + ".triangles", m.Triangles > 0 && m.Triangles <= max, m.Triangles + " <= " + max);
			Dictionary<string, object> bounds = (Dictionary<string, object>)spec["bounds"];
			Vector3 lo = Vec(bounds["min"]);
			Vector3 hi = Vec(bounds["max"]);
			Bounds mb = m.Mesh.bounds;
			bool inside = mb.min.x >= lo.x - 0.006f && mb.min.y >= lo.y - 0.006f && mb.min.z >= lo.z - 0.006f && mb.max.x <= hi.x + 0.006f && mb.max.y <= hi.y + 0.006f && mb.max.z <= hi.z + 0.006f;
			Check("model." + name + ".bounds", inside, V(mb.min) + ".." + V(mb.max) + " in " + V(lo) + ".." + V(hi));
			float half = Mathf.Max(mb.size.x, mb.size.y, mb.size.z) * 0.62f + 0.05f;
			Texture2D iso = Shoot(go, new Vector3(0.6f, 0.75f, 1f), half, name + "_game_iso");
			Shoot(go, Vector3.forward, half, name + "_game_front");
			Shoot(go, Vector3.back, half, name + "_game_back");
			Check("model." + name + ".renders", Coverage(iso) > 0.01f, "coverage " + F(Coverage(iso) * 100f) + " %");
		}
		Composites(loaded);
	}

	private static Vector3 Vec(object o)
	{
		List<object> l = (List<object>)o;
		return new Vector3(Convert.ToSingle(l[0], CultureInfo.InvariantCulture), Convert.ToSingle(l[1], CultureInfo.InvariantCulture), Convert.ToSingle(l[2], CultureInfo.InvariantCulture));
	}

	private void Composites(Dictionary<string, Model> models)
	{
		// stripe on the vanilla corner conveyor, plain corner conveyor beside it for comparison
		if (models.TryGetValue("smart_corner_stripe", out Model stripe) && ApplianceGo(GrabberRotatable) is GameObject corner)
		{
			GameObject scene = new GameObject("stripe-scene");
			_trash.Add(scene);
			GameObject host = Spawn(corner, "corner+stripe");
			host.transform.SetParent(scene.transform, false);
			GameObject deco = Build(stripe, "stripe", out _);
			deco.transform.SetParent(host.transform, false);
			deco.transform.localPosition = Anchor(stripe, "stripeRoot");
			GameObject plain = Spawn(corner, "corner");
			plain.transform.SetParent(scene.transform, false);
			plain.transform.localPosition = new Vector3(-1.15f, 0f, 0f);
			Shoot(scene, new Vector3(0.6f, 0.8f, 1f), 1.1f, "fit_stripe_on_corner_iso");
			Shoot(scene, Vector3.forward, 1.1f, "fit_stripe_on_corner_front");
			if (_refParts.TryGetValue("GrabberRotatable", out Dictionary<string, Bounds> parts) && _refBounds.TryGetValue("GrabberRotatable", out Bounds cb))
			{
				// the static input half (never rotates): its belt and rails; the stripes must hug the belt sides and stay off the rotating output half
				Bounds belt = parts.Where(p => p.Key.Contains("Input/") && p.Value.size.sqrMagnitude > 0.01f).Select(p => p.Value).FirstOrDefault();
				Bounds sb = stripe.Mesh.bounds;
				float proud = sb.max.x - belt.max.x;
				Check("fit.stripe-hugs-input-belt", belt.size.x > 0.1f && proud > -0.005f && proud < 0.1f && sb.max.y <= cb.max.y + 0.12f && sb.max.z <= belt.max.z + 0.01f, "stripe " + V(sb.min) + ".." + V(sb.max) + " vs input belt " + V(belt.min) + ".." + V(belt.max) + " (proud " + F(proud) + "), corner top " + F(cb.max.y));
			}
		}
		// topper on the ordering terminal
		if (models.TryGetValue("sushi_console_topper", out Model topper) && ApplianceGo(OrderingTerminal) is GameObject terminal)
		{
			GameObject host = Spawn(terminal, "terminal+topper");
			GameObject deco = Build(topper, "topper", out _);
			deco.transform.SetParent(host.transform, false);
			Vector3 root = Anchor(topper, "topperRoot");
			deco.transform.localPosition = root;
			Shoot(host, new Vector3(0.6f, 0.8f, 1f), 1.2f, "fit_topper_on_terminal_iso");
			Shoot(host, Vector3.forward, 1.2f, "fit_topper_on_terminal_front");
			if (_refParts.TryGetValue("OrderingTerminal", out Dictionary<string, Bounds> parts))
			{
				// it stands on the screen box: root on its top face, footprint inside it
				Bounds box = parts.Where(p => p.Key.EndsWith("/Cube")).Select(p => p.Value).FirstOrDefault();
				Bounds fb = topper.Mesh.bounds;
				bool fits = root.x + fb.min.x >= box.min.x - 0.01f && root.x + fb.max.x <= box.max.x + 0.01f && root.z + fb.min.z >= box.min.z - 0.01f && root.z + fb.max.z <= box.max.z + 0.01f;
				Check("fit.topper-sits-on-terminal", box.size.y > 0.1f && Mathf.Abs(root.y - box.max.y) < 0.01f && fits, "topperRoot " + V(root) + ", topper " + V(fb.min) + ".." + V(fb.max) + " on screen box " + V(box.min) + ".." + V(box.max));
			}
		}
		// rider next to a vanilla customer
		if (models.TryGetValue("takeout_rider", out Model rider))
		{
			GameObject scene = new GameObject("rider-scene");
			_trash.Add(scene);
			GameObject r = Build(rider, "rider", out _);
			r.transform.SetParent(scene.transform, false);
			r.transform.localPosition = new Vector3(-0.35f, 0f, 0f);
			GameObject customer = CustomerPrefab();
			if (customer != null)
			{
				try
				{
					GameObject c = Spawn(customer, "customer");
					c.transform.SetParent(scene.transform, false);
					c.transform.localPosition = new Vector3(0.35f, 0f, 0f);
					c.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
				}
				catch (Exception ex)
				{
					Info("customer view could not be instantiated: " + ex.Message);
				}
			}
			Shoot(scene, new Vector3(0.6f, 0.4f, -1f), 0.9f, "fit_rider_vs_customer_iso");
			Shoot(scene, Vector3.back, 0.9f, "fit_rider_vs_customer_face");
			Shoot(scene, Vector3.right, 0.9f, "fit_rider_vs_customer_side");
			if (_refBounds.TryGetValue("Customer", out Bounds cb))
			{
				float ratio = rider.Mesh.bounds.size.y / Mathf.Max(0.01f, cb.size.y);
				Check("fit.rider-height-vs-customer", ratio > 0.8f && ratio < 1.35f, "rider height " + F(rider.Mesh.bounds.size.y) + " / customer " + F(cb.size.y) + " = " + F(ratio) + " (customer width " + F(cb.size.x) + ")");
			}
		}
		// shelf with its four riders and a dish stand-in on every slot
		if (models.TryGetValue("takeout_shelf", out Model shelf))
		{
			GameObject scene = new GameObject("shelf-scene");
			_trash.Add(scene);
			GameObject s = Build(shelf, "shelf", out _);
			s.transform.SetParent(scene.transform, false);
			int riders = 0;
			for (int i = 0; i < 4 && rider != null; i++)
			{
				string key = "rider" + i;
				if (!shelf.Anchors.ContainsKey(key))
				{
					continue;
				}
				GameObject r = Build(rider, key, out _);
				r.transform.SetParent(scene.transform, false);
				r.transform.localPosition = Anchor(shelf, key);
				r.transform.localRotation = Quaternion.Euler(0f, Yaw(shelf, key), 0f);
				riders++;
			}
			for (int i = 0; i < 4; i++)
			{
				string key = "slot" + i;
				if (!shelf.Anchors.ContainsKey(key))
				{
					continue;
				}
				GameObject dish = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
				Destroy(dish.GetComponent<Collider>());
				dish.name = "dish" + i;
				dish.transform.SetParent(scene.transform, false);
				dish.transform.localScale = new Vector3(0.28f, 0.02f, 0.28f);
				dish.transform.localPosition = Anchor(shelf, key) + new Vector3(0f, 0.02f, 0f);
				if (_materials.TryGetValue("Plastic - White", out Material w))
				{
					dish.GetComponent<MeshRenderer>().sharedMaterial = w;
				}
			}
			Shoot(scene, new Vector3(0.6f, 0.8f, 1f), 1.3f, "fit_shelf_street_iso");
			Shoot(scene, new Vector3(-0.6f, 0.8f, -1f), 1.3f, "fit_shelf_kitchen_iso");
			Shoot(scene, Vector3.up, 1.3f, "fit_shelf_top");
			Check("fit.shelf-riders", riders == 4, riders + " riders placed at the rider anchors");
			Bounds sb = shelf.Mesh.bounds;
			float rz = shelf.Anchors.ContainsKey("rider0") ? Anchor(shelf, "rider0").z : 0f;
			float riderBack = rider != null ? rider.Mesh.bounds.min.z : 0f;
			Check("fit.shelf-riders-clear-of-shelf", rz + riderBack > sb.max.z, "rider nose z " + F(rz + riderBack) + " > shelf street face " + F(sb.max.z));
			if (_refBounds.TryGetValue("Counter", out Bounds counter))
			{
				Info("counter top " + F(counter.max.y) + ", shelf slot heights " + string.Join(", ", Enumerable.Range(0, 4).Select(i => F(Anchor(shelf, "slot" + i).y))));
			}
		}
	}
}
