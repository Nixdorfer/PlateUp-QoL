using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenLib;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Models;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// In-game self-test of the WP03 foundations, inert unless the game is started with <c>--qol-gdo-selftest</c>
/// (<c>--qol-gdo-selftest-out=DIR</c> result folder, <c>--qol-gdo-selftest-quit</c> quits afterwards). Suite "gdo".
/// <list type="number">
/// <item>Title screen: <see cref="QolObjLoader" /> (embedded models, cache, anchors, missing model), <see cref="QolMaterials" />
/// (whitelist resolves, tint, magenta fallback), the asymmetric axis probe (Unity +X, winding, front view), every embedded model
/// (load, materials, budget, offscreen PNG), <see cref="QolPrefabKit" /> (store, clone appliance / item, graft the smart camera
/// onto the corner conveyor, private field write, attach + hide), and the probe custom appliance built while KitchenLib built
/// game data (<see cref="QolGdoProbeAppliance" />, registered only in this launch).</item>
/// <item>A new restaurant (night 0): the probe is spawned; <see cref="QolGdoSaveSwapSystem" />'s hooks are called directly (no
/// rule = no-op; before saving = vanilla ids, QoL component held back, no QoL custom id left in any persisted int field (a probe
/// shop option proves the scan is not limited to the swap's slot kinds); after saving = custom again, side file written); then a
/// real <c>FullWorld.Save</c> of the run's slot and a real reload (CRestartDayEvent -> LoadFullAutosave): exact side-file match,
/// custom id, component and owner state back, the linked view is the custom prefab (axis probe child), the probe shop option is
/// dropped by vanilla's rebuild.</item>
/// </list>
/// Side effects: the side file is redirected to <c>&lt;out&gt;/gdo-swap.json</c> for this launch
/// (<see cref="QolGdoSaveSwap.SidecarOverride" />), so the simulated and the real save never write the player's
/// <c>PlateUpQoL/gdo-swap.json</c>; the real save overwrites the new run's slot (run.sh restores the saves).
/// Writes PASS / FAIL / SKIP / INFO lines and "SELFTEST DONE" to result.txt; PNGs next to it.
/// </summary>
internal sealed class QolModelPreviewSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-gdo-selftest";

	private const string QuitArgument = "--qol-gdo-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-gdo-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp03/result";

	private const int GrabberRotatable = -331651461;

	private const int GrabberSmart = -1238047163;

	private const int Plate = 793377380;

	private const int ProbeMarker = 4242;

	/// <summary>The WP04 deliverables (models/out) the DLL must embed.</summary>
	private static readonly string[] ExpectedModels = { "smart_corner_stripe", "sushi_console_topper", "takeout_rider", "takeout_shelf" };

	/// <summary>Triangle budgets (design §4.4); unknown models get 2500.</summary>
	private static readonly Dictionary<string, int> Budgets = new Dictionary<string, int>
	{
		["smart_corner_stripe"] = 300,
		["takeout_shelf"] = 2000,
		["takeout_rider"] = 2500,
		["sushi_console_topper"] = 800,
		["dish_cabinet"] = 1500,
		["sushi_plate"] = 200
	};

	private static readonly Color Background = new Color(0.78f, 0.82f, 0.86f, 1f);

	private static bool _armed;

	private static bool _finished;

	private static float _nextTick;

	private static QolModelPreviewSelfTest _runner;

	private static int _probeId;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private int _skipped;

	private readonly List<UnityEngine.Object> _trash = new List<UnityEngine.Object>();

	private World _world;

	private EntityManager _em;

	// ---------------------------------------------------------------- arming (Main.OnPostActivate)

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

	/// <summary>Called from Main.OnPostActivate: with the flag, registers the probe custom appliance and its save swap, and arms the runner.</summary>
	internal static void StartIfRequested(BaseMod owner)
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		try
		{
			QolGdoProbeAppliance probe = owner.AddGameDataObject<QolGdoProbeAppliance>();
			_probeId = probe.ID;
			RegisterProbeSwap();
			QolGdoSaveSwap.Diagnostics = true;
			QolGdoSaveSwap.SidecarOverride = Path.Combine(OutDir, "gdo-swap.json");
			Debug.Log("[QoL/Gdo] self-test probe appliance registered, id " + _probeId);
		}
		catch (Exception ex)
		{
			Debug.LogError("[QoL/Gdo] self-test probe registration failed: " + ex);
		}
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
	}

	private static QolGdoSwapEntry RegisterProbeSwap()
	{
		QolGdoSwapEntry entry = QolGdoSaveSwap.Register(_probeId, QolGdoProbeAppliance.Countertop, "selftest.probe");
		entry.SaveExtra = (em, e) => em.HasComponent<CQolGdoProbe>(e) ? em.GetComponentData<CQolGdoProbe>(e).Marker.ToString(CultureInfo.InvariantCulture) : null;
		entry.LoadExtra = (em, e, extra) =>
		{
			if (extra != null && em.HasComponent<CQolGdoProbe>(e))
			{
				em.SetComponentData(e, new CQolGdoProbe { Marker = int.Parse(extra, CultureInfo.InvariantCulture) });
			}
		};
		return entry;
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (FindObjectOfType<MainMenuView>() == null || GameData.Main == null)
		{
			return;
		}
		GameObject go = new GameObject("QoL GDO self-test");
		DontDestroyOnLoad(go);
		_runner = go.AddComponent<QolModelPreviewSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Write(string line)
	{
		Debug.Log("[QoL/Gdo] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception)
		{
		}
	}

	private void Info(string text) => Write("INFO " + text);

	private void Skip(string name, string why)
	{
		_skipped++;
		Write("SKIP " + name + " - " + why);
	}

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
		Write((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " - " + detail));
	}

	/// <summary>Runs a check body; an exception is a FAIL of that check.</summary>
	private void Guard(string name, Action body)
	{
		try
		{
			body();
		}
		catch (Exception ex)
		{
			Check(name, false, "exception: " + ex.Message);
		}
	}

	private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

	private static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

	// ---------------------------------------------------------------- flow

	private IEnumerator Start()
	{
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Debug.Log("[QoL/Gdo] SELFTEST START");
		Write("QoL WP03 (models / prefab kit / GDO save swap) self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ", probe id " + _probeId);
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
			Guard("loader", Loader);
			Guard("materials", Materials);
			Guard("probe", AxisProbe);
			Guard("models", Models);
			Guard("kit", Kit);
			Guard("gdo.probe", ProbeGdo);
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
			_trash.Clear();
		}
		yield return Body(Run());
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed + " skip=" + _skipped);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	/// <summary>Runs a coroutine; an exception ends it as one FAIL.</summary>
	private IEnumerator Body(IEnumerator body)
	{
		while (true)
		{
			object current;
			try
			{
				if (!body.MoveNext())
				{
					break;
				}
				current = body.Current;
			}
			catch (Exception ex)
			{
				Check("selftest.exception", false, ex.ToString());
				break;
			}
			yield return current;
		}
	}

	// ---------------------------------------------------------------- (1) loader

	private void Loader()
	{
		List<string> names = QolObjLoader.Names.ToList();
		Info("embedded models: " + string.Join(", ", names));
		Check("loader.embedded", ExpectedModels.All(names.Contains), names.Count + " embedded, expected " + string.Join(", ", ExpectedModels));
		Dictionary<string, QolAnchor> anchors = QolAnchors.Parse(QolObjLoader.ReadText("takeout_shelf.anchors.json"));
		string[] want = { "slot0", "slot1", "slot2", "slot3", "rider0", "rider1", "rider2", "rider3", "orderBubble" };
		Check("loader.anchors-embedded", want.All(anchors.ContainsKey), anchors.Count + " anchors: " + string.Join(", ", anchors.Keys));
		QolModel a = QolObjLoader.Load("takeout_shelf");
		QolModel b = QolObjLoader.Load("takeout_shelf");
		Check("loader.cache", a != null && ReferenceEquals(a, b) && a.Mesh != null && (a.Mesh.hideFlags & HideFlags.DontUnloadUnusedAsset) != 0 && a.Mesh.subMeshCount == a.MaterialNames.Length, a == null ? "null" : "submeshes " + a.Mesh.subMeshCount + ", flags " + a.Mesh.hideFlags);
		Check("loader.missing", QolObjLoader.Load("no_such_model") == null && !QolObjLoader.Exists("no_such_model"));
		GameObject go = a?.Instantiate();
		if (go != null)
		{
			_trash.Add(go);
		}
		Transform rider3 = go?.transform.Find("rider3");
		Transform bubble = go?.transform.Find("orderBubble");
		MeshRenderer r = go?.GetComponent<MeshRenderer>();
		bool ok = rider3 != null && bubble != null && (rider3.localPosition - new Vector3(0.6f, 0f, 0.9f)).magnitude < 1e-3f && Mathf.Abs(Mathf.DeltaAngle(rider3.localEulerAngles.y, 0f)) < 0.01f && r != null && r.sharedMaterials.Length == a.MaterialNames.Length;
		Check("loader.instantiate-anchors", ok, rider3 == null ? "no rider3 child" : "rider3 " + V(rider3.localPosition) + ", bubble " + (bubble == null ? "-" : V(bubble.localPosition)) + ", materials " + (r == null ? 0 : r.sharedMaterials.Length));
	}

	// ---------------------------------------------------------------- (2) materials

	private void Materials()
	{
		HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
		foreach (string n in QolObjLoader.Names.Concat(new[] { QolModelPreviewNames.AxisProbe }))
		{
			QolModel m = QolObjLoader.Load(n);
			if (m != null)
			{
				used.UnionWith(m.MaterialNames);
			}
		}
		List<string> missing = used.Where(n => !QolMaterials.TryGet(n, out Material _)).ToList();
		List<string> shaders = used.Where(n => QolMaterials.TryGet(n, out Material _)).Select(n => n + "=" + QolMaterials.Get(n).shader?.name + (QolMaterials.Get(n).HasProperty(QolMaterials.ColorProperty) ? "" : " (no _Color0)")).ToList();
		Info("materials used: " + string.Join("; ", shaders));
		Check("materials.resolve", used.Count > 5 && missing.Count == 0, used.Count + " names, missing: " + string.Join(", ", missing));
		Material white = QolMaterials.Get("Plastic - White");
		Color before = QolMaterials.ColourOf(white);
		Material tint = QolMaterials.Tinted("Plastic - White", new Color(0.9f, 0.1f, 0.1f));
		Color got = QolMaterials.ColourOf(tint);
		Check("materials.tint", tint != white && Mathf.Abs(got.r - 0.9f) < 0.01f && Mathf.Abs(got.g - 0.1f) < 0.01f && QolMaterials.ColourOf(white) == before && ReferenceEquals(tint, QolMaterials.Tinted("Plastic - White", new Color(0.9f, 0.1f, 0.1f))), "tint " + got + ", white " + before);
		Material bad = QolMaterials.Get("QoL selftest no such material");
		Check("materials.fallback", bad == QolMaterials.Fallback && QolMaterials.Missing.Contains("QoL selftest no such material") && QolMaterials.ColourOf(bad) == Color.magenta);
	}

	// ---------------------------------------------------------------- (3) axis probe through the shipped loader

	private void AxisProbe()
	{
		QolModel m = QolObjLoader.Load(QolModelPreviewNames.AxisProbe);
		if (m == null)
		{
			Check("probe.data-axes", false, "fixture not embedded");
			return;
		}
		Vector3 red = Centroid(m.Data, "Plastic - Red");
		Vector3 blue = Centroid(m.Data, "Plastic - Blue");
		Check("probe.data-axes", red.x > 0.2f && blue.z > 0.3f, "red post (Unity +X) " + V(red) + ", blue nose (Unity +Z) " + V(blue));
		int agree = 0;
		for (int s = 0; s < m.Data.Submeshes.Count; s++)
		{
			List<int> idx = m.Data.Submeshes[s].Indices;
			for (int t = 0; t < idx.Count / 3; t++)
			{
				QolVec3 n = m.Data.Normals[idx[t * 3]] + m.Data.Normals[idx[t * 3 + 1]] + m.Data.Normals[idx[t * 3 + 2]];
				if (QolVec3.Dot(m.Data.FaceNormal(s, t), n) > 0f)
				{
					agree++;
				}
			}
		}
		Check("probe.winding", agree == m.Triangles, agree + "/" + m.Triangles + " triangles face along their normals");
		GameObject go = m.Instantiate();
		_trash.Add(go);
		Texture2D front = Shoot(go, Vector3.forward, 0.7f, "axis_probe_front");
		float redX = MeanX(front, QolMaterials.ColourOf(QolMaterials.Get("Plastic - Red")), out int nRed);
		Check("probe.render-front-left", nRed > 50 && redX < 0.45f && Coverage(front) > 0.05f, "red mean x " + F(redX) + " over " + nRed + " px, coverage " + F(Coverage(front)));
	}

	private static Vector3 Centroid(QolObjData data, string material)
	{
		QolObjSubmesh sub = data.Submeshes.FirstOrDefault(s => s.Material == material);
		if (sub == null || sub.Indices.Count == 0)
		{
			return new Vector3(float.NaN, float.NaN, float.NaN);
		}
		Vector3 sum = Vector3.zero;
		foreach (int i in sub.Indices)
		{
			sum += new Vector3(data.Positions[i].X, data.Positions[i].Y, data.Positions[i].Z);
		}
		return sum / sub.Indices.Count;
	}

	// ---------------------------------------------------------------- (4) every embedded model

	private void Models()
	{
		foreach (string name in ExpectedModels)
		{
			QolModel m = QolObjLoader.Load(name);
			int budget = Budgets.TryGetValue(name, out int b) ? b : 2500;
			Bounds bb = m != null ? m.Bounds : default(Bounds);
			bool sane = m != null && bb.min.y > -0.02f && bb.max.y < 2f && Mathf.Abs(bb.min.x) <= 1f && Mathf.Abs(bb.max.x) <= 1f && Mathf.Abs(bb.min.z) <= 1f && Mathf.Abs(bb.max.z) <= 1f;
			Check("model." + name + ".load", sane && m.Triangles > 0 && m.Triangles <= budget, m == null ? "missing" : m.Triangles + "/" + budget + " tris, bounds " + V(bb.min) + ".." + V(bb.max) + ", " + m.MaterialNames.Length + " materials, " + m.Anchors.Count + " anchors");
			if (m == null)
			{
				Check("model." + name + ".materials", false, "missing");
				Check("model." + name + ".render", false, "missing");
				continue;
			}
			List<string> missing = m.MaterialNames.Where(n => !QolMaterials.TryGet(n, out Material _)).ToList();
			Check("model." + name + ".materials", missing.Count == 0, string.Join(", ", m.MaterialNames) + (missing.Count > 0 ? " | missing " + string.Join(", ", missing) : ""));
			GameObject go = m.Instantiate();
			_trash.Add(go);
			float half = Mathf.Max(0.35f, Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z)) * 0.75f);
			Texture2D iso = Shoot(go, new Vector3(1f, 0.8f, 1f), half, name + "_iso");
			Shoot(go, Vector3.forward, half, name + "_front");
			Check("model." + name + ".render", Coverage(iso) > 0.005f, "coverage " + F(Coverage(iso)) + " -> " + name + "_iso.png");
		}
	}

	// ---------------------------------------------------------------- (5) prefab kit

	private void Kit()
	{
		Transform store = QolPrefabKit.Store;
		Check("kit.store", store != null && !store.gameObject.activeSelf && store.gameObject.scene.name == "DontDestroyOnLoad" && store.gameObject.hideFlags == HideFlags.HideAndDontSave, store == null ? "null" : "active " + store.gameObject.activeSelf + ", scene " + store.gameObject.scene.name + ", flags " + store.gameObject.hideFlags);
		GameObject vanilla = QolPrefabKit.VanillaPrefab(GrabberRotatable);
		GameObject corner = QolPrefabKit.CloneVanilla(GrabberRotatable, "QoL selftest corner");
		_trash.Add(corner);
		int vr = vanilla == null ? -1 : vanilla.GetComponentsInChildren<Renderer>(true).Length;
		int cr = corner == null ? -2 : corner.GetComponentsInChildren<Renderer>(true).Length;
		Check("kit.clone", corner != null && corner.transform.parent == store && !corner.activeInHierarchy && corner.activeSelf == vanilla.activeSelf && cr == vr && cr > 0, "renderers " + cr + " (vanilla " + vr + ")");
		GameObject plate = QolPrefabKit.CloneVanilla(Plate, "QoL selftest plate");
		_trash.Add(plate);
		Check("kit.clone-item", plate != null && plate.GetComponentsInChildren<Renderer>(true).Length > 0);
		Check("kit.clone-missing", QolPrefabKit.CloneVanilla(123456789) == null);
		// Graft the smart conveyor's "smart" display object onto the corner conveyor (WP12's B3 recipe).
		GameObject smart = QolPrefabKit.CloneVanilla(GrabberSmart, "QoL selftest smart");
		_trash.Add(smart);
		ConveyItemsView smartView = smart?.GetComponentInChildren<ConveyItemsView>(true);
		ConveyItemsView cornerView = corner?.GetComponentInChildren<ConveyItemsView>(true);
		GameObject source = null;
		bool haveSource = smartView != null && QolPrefabKit.TryGetPrivate(smartView, "SmartActive", out source) && source != null;
		string path = haveSource ? PathOf(smart.transform, source.transform) : null;
		GameObject copy = path != null && corner != null ? QolPrefabKit.Graft(smart, path, corner) : null;
		Vector3 want = haveSource ? smart.transform.InverseTransformPoint(source.transform.position) : Vector3.zero;
		Vector3 got = copy != null ? corner.transform.InverseTransformPoint(copy.transform.position) : Vector3.zero;
		Check("kit.graft", copy != null && copy.transform.IsChildOf(corner.transform) && (want - got).magnitude < 1e-3f, "SmartActive path '" + path + "', root-relative " + V(want) + " -> " + V(got));
		bool set = cornerView != null && copy != null && QolPrefabKit.SetPrivate(cornerView, "SmartActive", copy);
		Check("kit.set-private", set && QolPrefabKit.TryGetPrivate(cornerView, "SmartActive", out GameObject back) && back == copy, cornerView == null ? "corner has no ConveyItemsView" : "set " + set);
		Check("kit.set-private-missing", cornerView != null && !QolPrefabKit.SetPrivate(cornerView, "QolNoSuchField", 1));
		GameObject stripe = QolPrefabKit.Attach(corner, "smart_corner_stripe");
		if (corner != null)
		{
			Shoot(Instantiate(corner), new Vector3(1f, 0.9f, -1f), 0.6f, "kit_corner_smart_stripe_iso", activate: true);
		}
		int hidden = QolPrefabKit.HideRenderers(corner, "smart_corner_stripe");
		MeshRenderer sr = stripe?.GetComponent<MeshRenderer>();
		int enabled = corner == null ? -1 : corner.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled);
		Check("kit.attach-hide", stripe != null && sr != null && sr.enabled && hidden > 0 && enabled == 1, "hidden " + hidden + ", enabled left " + enabled);
	}

	private static string PathOf(Transform root, Transform t)
	{
		string path = t.name;
		for (Transform p = t.parent; p != null && p != root; p = p.parent)
		{
			path = p.name + "/" + path;
		}
		return path;
	}

	// ---------------------------------------------------------------- (6) probe GDO (built while KitchenLib built game data)

	private void ProbeGdo()
	{
		bool registered = _probeId != 0 && GameData.Main.TryGet<Appliance>(_probeId, out Appliance probe, warn_if_fail: false);
		probe = registered ? GameData.Main.Get<Appliance>(_probeId) : null;
		Check("gdo.probe-registered", registered && QolGdoSaveSwap.IsCustom(_probeId) && QolGdoSaveSwap.ToVanilla(_probeId) == QolGdoProbeAppliance.Countertop && probe.Properties.Any(p => p is CQolGdoProbe), "id " + _probeId + ", swap " + QolGdoSaveSwap.ToVanilla(_probeId));
		GameObject prefab = probe?.Prefab;
		Transform model = prefab == null ? null : QolPrefabKit.Find(prefab, "qol-axis-probe");
		int renderers = prefab == null ? 0 : prefab.GetComponentsInChildren<Renderer>(true).Length;
		Check("gdo.probe-prefab", prefab != null && model != null && model.GetComponent<MeshRenderer>() != null && renderers >= 2, prefab == null ? "no prefab" : "renderers " + renderers + ", model " + (model != null));
		if (prefab != null)
		{
			Shoot(Instantiate(prefab), new Vector3(1f, 0.9f, 1f), 0.8f, "gdo_probe_prefab_iso", activate: true);
		}
	}

	// ---------------------------------------------------------------- (7) save swap in a restaurant

	private QolGdoSaveSwapSystem System => _world?.GetExistingSystem<QolGdoSaveSwapSystem>();

	private IEnumerator Run()
	{
		yield return StartRun();
		_world = FindWorld();
		Check("run.kitchen", _world != null && System != null, _world == null ? "no kitchen world, scene " + GameInfo.CurrentScene : "swap system " + (System != null));
		if (_world == null || System == null || _probeId == 0)
		{
			yield break;
		}
		_em = _world.EntityManager;
		TileManager tiles = _world.GetExistingSystem<TileManager>();
		Vector2Int tile = FreeTile(tiles);
		Vector3 at = new Vector3(tile.x, 0f, tile.y);
		Info("probe tile " + tile);
		Entity create = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(create, new CCreateAppliance { ID = _probeId });
		_em.SetComponentData(create, new CPosition(at));
		Entity probe = Entity.Null;
		float until = Time.realtimeSinceStartup + 15f;
		while (Time.realtimeSinceStartup < until)
		{
			probe = ProbeEntity();
			if (probe != Entity.Null && _em.HasComponent<CQolGdoProbe>(probe) && _em.HasComponent<CLinkedView>(probe))
			{
				break;
			}
			yield return null;
		}
		bool spawned = probe != Entity.Null && _em.HasComponent<CQolGdoProbe>(probe) && _em.HasComponent<CLinkedView>(probe);
		Check("gdo.spawned", spawned, probe == Entity.Null ? "no entity with the probe id" : "probe component " + _em.HasComponent<CQolGdoProbe>(probe) + ", view " + _em.HasComponent<CLinkedView>(probe) + ", marker " + (_em.HasComponent<CQolGdoProbe>(probe) ? _em.GetComponentData<CQolGdoProbe>(probe).Marker : -1));
		if (!spawned)
		{
			yield break;
		}
		_em.SetComponentData(probe, new CQolGdoProbe { Marker = ProbeMarker });
		Guard("norules.noop", () => NoRules(probe));
		Guard("sim", () => Simulated(probe, at));
		yield return null;
		yield return Body(RealSaveAndLoad(at));
		Cleanup();
	}

	private Entity ProbeEntity()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition));
		using NativeArray<Entity> es = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in es)
		{
			if (_em.GetComponentData<CAppliance>(e).ID == _probeId)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	private int Id(Entity e) => _em.Exists(e) && _em.HasComponent<CAppliance>(e) ? _em.GetComponentData<CAppliance>(e).ID : 0;

	private int Marker(Entity e) => _em.Exists(e) && _em.HasComponent<CQolGdoProbe>(e) ? _em.GetComponentData<CQolGdoProbe>(e).Marker : -1;

	/// <summary>No rule registered: the hooks leave the world alone (exact vanilla).</summary>
	private void NoRules(Entity probe)
	{
		QolGdoSaveSwap.Unregister(_probeId);
		try
		{
			System.BeforeSaving(SaveSystemType.FullWorld);
			bool during = Id(probe) == _probeId && Marker(probe) == ProbeMarker;
			System.AfterSaving(SaveSystemType.FullWorld);
			Check("norules.noop", during && Id(probe) == _probeId && Marker(probe) == ProbeMarker, "id " + Id(probe) + ", marker " + Marker(probe));
		}
		finally
		{
			RegisterProbeSwap();
		}
	}

	/// <summary>The hooks called directly on the live world (one frame, no other system in between).</summary>
	private void Simulated(Entity probe, Vector3 at)
	{
		Entity bp = _em.CreateEntity(typeof(CApplianceBlueprint), typeof(CPosition));
		_em.SetComponentData(bp, new CApplianceBlueprint { Appliance = _probeId });
		_em.SetComponentData(bp, new CPosition(at + new Vector3(0f, 0f, 0.25f)));
		Entity option = ProbeShopOption();
		try
		{
			System.BeforeSaving(SaveSystemType.FullWorld);
			int bpId = _em.GetComponentData<CApplianceBlueprint>(bp).Appliance;
			Check("sim.before.ids", Id(probe) == QolGdoProbeAppliance.Countertop && bpId == QolGdoProbeAppliance.Countertop && QolGdoSaveSwap.Stats.LastSwapped == 2, "appliance " + Id(probe) + ", blueprint " + bpId + ", swapped " + QolGdoSaveSwap.Stats.LastSwapped);
			Check("sim.before.stripped", !_em.HasComponent<CQolGdoProbe>(probe) && QolGdoSaveSwap.Stats.LastStripped == 1 && QolGdoSaveSwap.Stats.LastExtras == 1, "stripped " + QolGdoSaveSwap.Stats.LastStripped + ", extras " + QolGdoSaveSwap.Stats.LastExtras);
			Check("sim.before.vanilla-only", QolGdoSaveSwap.Stats.LastCustomLeft == 0 && QolGdoSaveSwap.Stats.LastQolTypesSaved.Count == 0, "custom left " + QolGdoSaveSwap.Stats.LastCustomLeft + " " + string.Join(", ", QolGdoSaveSwap.Stats.LastCustomLeftWhere) + ", QoL types " + string.Join(", ", QolGdoSaveSwap.Stats.LastQolTypesSaved));
			int otherOptions = CountOtherCustomShopOptions();
			Check("sim.before.scanner-independent", QolGdoSaveSwap.Stats.LastCustomRebuilt == 1 + otherOptions, "custom ids in rebuilt-after-load components " + QolGdoSaveSwap.Stats.LastCustomRebuilt + " (the probe shop option, outside the swap's slot kinds, + " + otherOptions + " shop options of purchasable QoL appliances)");
			System.AfterSaving(SaveSystemType.FullWorld);
			bpId = _em.GetComponentData<CApplianceBlueprint>(bp).Appliance;
			Check("sim.after.ids", Id(probe) == _probeId && bpId == _probeId && QolGdoSaveSwap.Stats.LastRestoredAfterSave == 2, "appliance " + Id(probe) + ", blueprint " + bpId);
			Check("sim.after.components", Marker(probe) == ProbeMarker, "marker " + Marker(probe));
			QolGdoSidecar file = QolGdoSidecar.FromJson(File.Exists(QolGdoSaveSwap.SidecarPath) ? File.ReadAllText(QolGdoSaveSwap.SidecarPath) : "");
			QolGdoSnapshot snap = file.FindExact(QolGdoSaveSwap.Stats.LastSaveSignature);
			Check("sim.after.sidecar", snap != null && snap.Records.Count == 2 && snap.Records.Any(r => r.Kind == "app" && r.Extra == ProbeMarker.ToString(CultureInfo.InvariantCulture) && r.CustomId == _probeId) && snap.Records.Any(r => r.Kind == "bp"), snap == null ? "no snapshot for " + QolGdoSaveSwap.Stats.LastSaveSignature.ToString("x16") + " in " + QolGdoSaveSwap.SidecarPath : snap.Records.Count + " records, seed '" + snap.Seed + "'");
		}
		finally
		{
			if (_em.Exists(bp))
			{
				_em.DestroyEntity(bp);
			}
			if (_em.Exists(option))
			{
				_em.DestroyEntity(option);
			}
		}
	}

	private IEnumerator RealSaveAndLoad(Vector3 at)
	{
		int slot = -1;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(SSelectedLocation)))
		{
			if (!q.IsEmptyIgnoreFilter && q.GetSingleton<SSelectedLocation>().Valid)
			{
				slot = q.GetSingleton<SSelectedLocation>().Selected.Slot;
			}
		}
		bool canSave;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(SPreventSaving)))
		{
			canSave = q.IsEmptyIgnoreFilter;
		}
		Info("run slot " + slot + ", may save " + canSave);
		string[] real = { "save.real.ok", "save.real.vanilla-only", "save.real.scanner-independent", "save.real.live-restored", "load.real.reloaded", "load.real.match-exact", "load.real.restored", "load.real.view", "load.real.shop-option-dropped" };
		if (slot < 0 || !canSave)
		{
			foreach (string n in real)
			{
				Skip(n, "the run has no save slot / may not save (slot " + slot + ")");
			}
			yield break;
		}
		// A probe shop option goes into the real save: vanilla's rebuild after loading must drop it (review #2).
		ProbeShopOption();
		int saves = QolGdoSaveSwap.Stats.Saves;
		bool saved = Persistence.FullWorld.Save(_em, slot);
		Check("save.real.ok", saved && QolGdoSaveSwap.Stats.Saves == saves + 1 && QolGdoSaveSwap.Stats.LastSwapped == 1, "saved " + saved + ", saves " + saves + " -> " + QolGdoSaveSwap.Stats.Saves + ", swapped " + QolGdoSaveSwap.Stats.LastSwapped + ", error '" + QolGdoSaveSwap.Stats.LastError + "'");
		Check("save.real.vanilla-only", QolGdoSaveSwap.Stats.LastCustomLeft == 0 && QolGdoSaveSwap.Stats.LastQolTypesSaved.Count == 0, "custom left " + QolGdoSaveSwap.Stats.LastCustomLeft + " " + string.Join(", ", QolGdoSaveSwap.Stats.LastCustomLeftWhere) + ", QoL types " + string.Join(", ", QolGdoSaveSwap.Stats.LastQolTypesSaved));
		Check("save.real.scanner-independent", QolGdoSaveSwap.Stats.LastCustomRebuilt >= 1, "custom ids in rebuilt-after-load components " + QolGdoSaveSwap.Stats.LastCustomRebuilt);
		Entity live = ProbeEntity();
		Check("save.real.live-restored", live != Entity.Null && Marker(live) == ProbeMarker && HasProbeView(live, out _), "entity " + live + ", marker " + Marker(live) + ", view " + (live == Entity.Null ? "-" : DescribeView(live)));
		ulong savedSig = QolGdoSaveSwap.Stats.LastSaveSignature;
		int loads = QolGdoSaveSwap.Stats.Loads;
		_em.CreateEntity(typeof(CRestartDayEvent));
		float until = Time.realtimeSinceStartup + 120f;
		while (Time.realtimeSinceStartup < until && !(QolGdoSaveSwap.Stats.Loads > loads && FindWorld() != null))
		{
			yield return null;
		}
		for (int i = 0; i < 60; i++)
		{
			yield return null;
		}
		_world = FindWorld();
		bool back = _world != null && QolGdoSaveSwap.Stats.Loads > loads;
		Check("load.real.reloaded", back, "loads " + loads + " -> " + QolGdoSaveSwap.Stats.Loads + ", scene " + GameInfo.CurrentScene);
		if (!back)
		{
			Skip("load.real.match-exact", "not reloaded");
			Skip("load.real.restored", "not reloaded");
			Skip("load.real.view", "not reloaded");
			Skip("load.real.shop-option-dropped", "not reloaded");
			yield break;
		}
		_em = _world.EntityManager;
		Check("load.real.match-exact", QolGdoSaveSwap.Stats.LastLoadMatch == "exact" && QolGdoSaveSwap.Stats.LastLoadRestored == 1, "match '" + QolGdoSaveSwap.Stats.LastLoadMatch + "', restored " + QolGdoSaveSwap.Stats.LastLoadRestored + ", signature " + QolGdoSaveSwap.Stats.LastLoadSignature.ToString("x16") + " (saved " + savedSig.ToString("x16") + ")");
		Entity loaded = ProbeEntity();
		Vector3 pos = loaded != Entity.Null ? _em.GetComponentData<CPosition>(loaded).Position : Vector3.zero;
		Check("load.real.restored", loaded != Entity.Null && (pos - at).magnitude < 0.01f && Marker(loaded) == ProbeMarker, loaded == Entity.Null ? "no probe entity after the load" : "at " + V(pos) + ", marker " + Marker(loaded));
		until = Time.realtimeSinceStartup + 10f;
		while (Time.realtimeSinceStartup < until && !(loaded != Entity.Null && _em.Exists(loaded) && HasProbeView(loaded, out _)))
		{
			yield return null;
		}
		// The view must be the custom prefab (Countertop clone + axis probe child), not a vanilla Countertop built from the stand-in id (review #3).
		Check("load.real.view", loaded != Entity.Null && _em.Exists(loaded) && HasProbeView(loaded, out _), loaded == Entity.Null ? "no probe entity" : DescribeView(loaded));
		until = Time.realtimeSinceStartup + 10f;
		while (Time.realtimeSinceStartup < until && CountProbeShopOptions() > 0 && !HasShopRebuildRequest())
		{
			yield return null;
		}
		int options = CountProbeShopOptions();
		Check("load.real.shop-option-dropped", options == 0 || HasShopRebuildRequest(), options + " probe shop options after the load, rebuild requested " + HasShopRebuildRequest());
	}

	/// <summary>A persisted shop option carrying the probe id (a component outside the swap's slot kinds).</summary>
	private Entity ProbeShopOption()
	{
		Entity e = _em.CreateEntity(typeof(CShopBuilderOption));
		_em.SetComponentData(e, new CShopBuilderOption(GameData.Main.Get<Appliance>(_probeId)));
		return e;
	}

	/// <summary>Shop options of other QoL appliances in the shop (WP12: the smart corner grabber is purchasable); they are
	/// rebuilt-after-load components too.</summary>
	private int CountOtherCustomShopOptions()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CShopBuilderOption));
		using NativeArray<CShopBuilderOption> options = q.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
		return options.Count(o => o.Appliance != _probeId && o.Appliance != 0 && QolGdoSaveSwap.IsCustom(o.Appliance));
	}

	private int CountProbeShopOptions()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CShopBuilderOption));
		using NativeArray<CShopBuilderOption> options = q.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
		return options.Count(o => o.Appliance == _probeId);
	}

	private bool HasShopRebuildRequest()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CreateShopOptions.SRequestRebuild));
		return !q.IsEmptyIgnoreFilter;
	}

	/// <summary>The entity's linked view GameObject (EntityViewManager of its world), or null.</summary>
	private GameObject ViewObject(Entity e)
	{
		if (e == Entity.Null || !_em.Exists(e) || !_em.HasComponent<CLinkedView>(e))
		{
			return null;
		}
		EntityViewManager views = _world?.GetExistingSystem<EntityViewManager>();
		if (views?.EntityViews == null)
		{
			return null;
		}
		return views.EntityViews.TryGetValue(_em.GetComponentData<CLinkedView>(e).Identifier, out IObjectView view) ? view?.GameObject : null;
	}

	/// <summary>The linked view is the custom prefab: it has the axis probe child with an enabled renderer.</summary>
	private bool HasProbeView(Entity e, out GameObject go)
	{
		go = ViewObject(e);
		if (go == null)
		{
			return false;
		}
		Transform probe = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "qol-axis-probe");
		MeshRenderer r = probe != null ? probe.GetComponentInChildren<MeshRenderer>(true) : null;
		return r != null && r.enabled;
	}

	private string DescribeView(Entity e)
	{
		GameObject go = ViewObject(e);
		if (go == null)
		{
			return "no linked view object (CLinkedView " + (_em.Exists(e) && _em.HasComponent<CLinkedView>(e)) + ")";
		}
		return "view '" + go.name + "', axis probe child " + HasProbeView(e, out _);
	}

	private void Cleanup()
	{
		if (_world == null)
		{
			return;
		}
		_em = _world.EntityManager;
		int removed = 0;
		for (Entity e = ProbeEntity(); e != Entity.Null && removed < 20; e = ProbeEntity())
		{
			_em.DestroyEntity(e);
			removed++;
		}
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CShopBuilderOption)))
		using (NativeArray<Entity> es = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in es)
			{
				if (_em.GetComponentData<CShopBuilderOption>(e).Appliance == _probeId)
				{
					_em.DestroyEntity(e);
				}
			}
		}
		Check("cleanup.no-probe-left", ProbeEntity() == Entity.Null && CountProbeShopOptions() == 0, removed + " probe entities removed");
	}

	// ---------------------------------------------------------------- helpers: world / tiles

	private Vector2Int FreeTile(TileManager tiles)
	{
		Vector2Int centre = Vector2Int.zero;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CPlayer), typeof(CPosition)))
		{
			using NativeArray<Entity> players = q.ToEntityArray(Allocator.Temp);
			if (players.Length > 0)
			{
				Vector3 p = _em.GetComponentData<CPosition>(players[0]).Position;
				centre = new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
			}
		}
		for (int r = 1; r <= 20; r++)
		{
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dz = -r; dz <= r; dz++)
				{
					if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r)
					{
						continue;
					}
					IntVector3 p = new IntVector3(centre.x + dx, 0, centre.y + dz);
					if (tiles != null && tiles.GetOccupant(p) == Entity.Null && tiles.IsSuitableEmptyTile(p, allow_oob: false, allow_outside: false, allow_features: false))
					{
						return new Vector2Int(p.x, p.z);
					}
				}
			}
		}
		return centre + new Vector2Int(1, 0);
	}

	private static World FindWorld()
	{
		for (int i = 0; i < World.All.Count; i++)
		{
			World w = World.All[i];
			if (w != null && w.IsCreated && w.GetExistingSystem<PlayerManager>() != null && w.GetExistingSystem<TileManager>() != null)
			{
				using EntityQuery q = w.EntityManager.CreateEntityQuery(typeof(SKitchenMarker));
				if (q.CalculateEntityCount() > 0)
				{
					return w;
				}
			}
		}
		return null;
	}

	// ---------------------------------------------------------------- snapshots (the game's own snapshot camera, as WP04)

	/// <summary>
	/// Renders <paramref name="content" /> with the game's snapshot camera from a view direction (+Z = front view) and writes
	/// a PNG. <paramref name="activate" />: the content is an instance of a store prefab (inactive parent) to show.
	/// </summary>
	private Texture2D Shoot(GameObject content, Vector3 view, float halfHeight, string file, bool activate = false)
	{
		if (activate)
		{
			_trash.Add(content);
			content.SetActive(true);
		}
		Bounds b = WorldBounds(content);
		GameObject pivot = new GameObject("qol-gdo-snap-pivot");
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
		try
		{
			File.WriteAllBytes(Path.Combine(OutDir, file + ".png"), tex.EncodeToPNG());
		}
		catch (Exception ex)
		{
			Info("png " + file + " not written: " + ex.Message);
		}
		content.transform.SetParent(null, false);
		_trash.Add(tex);
		return tex;
	}

	private static Bounds WorldBounds(GameObject go)
	{
		Renderer[] rs = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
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

	private static float Coverage(Texture2D tex)
	{
		Color[] px = tex.GetPixels();
		int n = px.Count(c => Mathf.Abs(c.r - Background.r) + Mathf.Abs(c.g - Background.g) + Mathf.Abs(c.b - Background.b) > 0.06f);
		return (float)n / px.Length;
	}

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

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the sushi / desks self-tests)

	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 90f;
		while (FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(3f);
		IDictionary players = null;
		try
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
			Controllers.InputSource source = Controllers.InputSourceIdentifier.Default;
			players = typeof(Controllers.BaseInputSource).GetField("Players", flags)?.GetValue(source) as IDictionary;
			if (players != null && players.Count == 0)
			{
				Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
				IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
				object keyboard = devices?.Cast<object>().FirstOrDefault(d => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
				typeof(Controllers.InputSource).GetMethod("AssignController", flags)?.Invoke(source, new object[1] { keyboard });
			}
		}
		catch (Exception ex)
		{
			Info("pair keyboard failed: " + ex.Message);
		}
		until = Time.realtimeSinceStartup + 15f;
		while (players != null && players.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		try
		{
			if (players == null || players.Count == 0)
			{
				Info("create game: no local input player");
				yield break;
			}
			int playerId = (int)players.Keys.Cast<object>().First();
			ProfileIdentifier profile = default(ProfileIdentifier);
			bool found = false;
			foreach (ProfileIdentifier candidate in ProfileStore.Main.AvailableProfiles())
			{
				if (ProfileStore.Main.TryGetProfile(candidate, out var data) && !data.RequiresTutorial)
				{
					profile = candidate;
					found = true;
					break;
				}
			}
			if (!found)
			{
				profile = ProfileAccessor.EnsureProfile(Controllers.InputSourceIdentifier.Default.GetPlatformUser(playerId)).Identifier;
			}
			Session.RetainedPlayers.Clear();
			Session.RetainedPlayers.Add(new RetainedPlayer { PlayerProfile = profile, InputPlayerID = playerId });
			Session.CreateGame(allow_networking: false, retain_players: false);
			Info("create game: player=" + playerId + " existing profile=" + found);
		}
		catch (Exception ex)
		{
			Info("create game failed: " + ex);
		}
	}

	private IEnumerator StartRun()
	{
		yield return StartGameFromMenu();
		float until = Time.realtimeSinceStartup + 180f;
		while (GameInfo.CurrentScene != SceneType.Franchise && GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			yield return new WaitForSecondsRealtime(5f);
			IEnumerator routine = null;
			try
			{
				Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
				object instance = type?.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
				routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
				Info("start run: scene=" + GameInfo.CurrentScene + " routine=" + (routine != null));
			}
			catch (Exception ex)
			{
				Info("start run failed: " + ex.Message);
			}
			if (routine != null)
			{
				StartCoroutine(routine);
			}
			until = Time.realtimeSinceStartup + 120f;
			while (GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		Info("after start run: scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(8f);
	}
}
