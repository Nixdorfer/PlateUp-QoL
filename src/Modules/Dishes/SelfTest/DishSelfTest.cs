using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.ShopBuilder;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Dishes.Ecs;
using PlateUpQoL.Dishes.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Dishes.SelfTest;

/// <summary>
/// In-game self-test of the Dish Cabinet (WP19), inert unless the game is started with <c>--qol-dishes-selftest</c>
/// (<c>--qol-dishes-selftest-quit</c> quits afterwards, <c>--qol-dishes-selftest-out=DIR</c> sets the result folder).
/// <list type="bullet">
/// <item>mono.*: the pure rule checks (<see cref="DishCabinetRuleChecks"/>) on the game's Mono runtime;</item>
/// <item>export.*: design §6 data export (vanilla washers / plate stacks / dirty plates, INFO lines) and the asset values the
/// cabinet relies on (Dish Washer total, maximum, dirty / clean ids);</item>
/// <item>gdo.* / prefab.* / shop.* / text.*: the cabinet GDO (properties, shop flags, upgrade link, save-swap rule), its prefab
/// (model, 8 plate slots), the 4 info-card languages;</item>
/// <item>Title → HQ → random restaurant night 0: a cabinet and a Plate Stack in front of its door are spawned, a day is started
/// (vanilla STriggerStartDay), then day.*: wash duration = vanilla ÷ speed, 7 plates no start, autoStart off no start, 8 shown in
/// the view, auto start + transfer lock + progress bar, 8 clean at once, auto unload into the stack, gate off (no start, no
/// upgrade link, shop option removed), save swap simulated (saved as Dish Washer, nothing of QoL left, restored);</item>
/// <item>cleanup.*: the test appliances are removed, settings / gate / side-file override restored.</item>
/// </list>
/// Offscreen shots: dish_cabinet_prefab_iso.png, dish_cabinet_full_dirty.png, dish_cabinet_washing.png, dish_cabinet_unloaded.png.
/// Writes PASS / FAIL / SKIP / INFO lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class DishSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-dishes-selftest";

	internal const string QuitArgument = "--qol-dishes-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-dishes-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp19/result";

	private const int PlateStackId = 1313469794;

	/// <summary>Design §6 export list: washers, sinks, magic stack, dirty rack, plate stacks.</summary>
	private static readonly int[] ExportAppliances = { -823922901, -214126192, 1083874952, 1467371088, 1860904347, 540526865, 434150763, 1313469794, 380220741 };

	private static readonly int[] ExportItems = { 1517992271, -1527669626, 348289471, 1882569246 };

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static DishSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private Entity _player;

	private readonly List<Entity> _spawned = new List<Entity>();

	private Dictionary<(int x, int z), CLayoutRoomTile> _layout;

	private Vector3 _door;

	private int _appliancesBefore;

	private Entity _cabinet;

	private Entity _stack;

	/// <summary>Second plate stack behind the cabinet (north), Entity.Null when that tile is not free: checks door side first.</summary>
	private Entity _backStack;

	private Vector2Int _cabinetTile;

	private Vector2Int _stackTile;

	private Vector2Int? _backTile;

	private static void Log(object m) => Debug.Log(DishesModule.LogPrefix + m);

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any((string a) => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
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
			string arg = Environment.GetCommandLineArgs().FirstOrDefault((string a) => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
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
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
		Log("dishes self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		if (_runnerStarted)
		{
			Log("self-test runner was destroyed, restarting it");
		}
		GameObject go = new GameObject("QoL dishes self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<DishSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Write(string line)
	{
		Log("[selftest] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception ex)
		{
			Log("self-test log failed: " + ex.Message);
		}
	}

	private void Info(string text) => Write("INFO " + text);

	private void Skip(string name, string why) => Write("SKIP " + name + " - " + why);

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
		Write((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" - " + detail)));
	}

	private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL dishes self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		float speed = DishesSettings.Speed?.Value ?? DishesSettings.SpeedDefault;
		bool autoStart = DishesSettings.AutoStart?.Value ?? true;
		bool autoUnload = DishesSettings.AutoUnload?.Value ?? true;
		bool gate = QolGate.Dishes;
		string sidecar = QolGdoSaveSwap.SidecarOverride;
		bool diagnostics = QolGdoSaveSwap.Diagnostics;
		// The start of the day writes a real autosave: keep the swap side file in the result folder.
		QolGdoSaveSwap.SidecarOverride = Path.Combine(OutDir, "gdo-swap.json");
		IEnumerator body = Core.QolSelfTestDay.Flatten(Body());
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
				Check("selftest.exception", ok: false, ex.ToString());
				break;
			}
			yield return current;
		}
		QolGate.Dishes = gate;
		DishesSettings.Speed?.Set(speed);
		DishesSettings.AutoStart?.Set(autoStart);
		DishesSettings.AutoUnload?.Set(autoUnload);
		yield return CleanupChecks();
		QolGdoSaveSwap.SidecarOverride = sidecar;
		QolGdoSaveSwap.Diagnostics = diagnostics;
		Check("cleanup.settings-restored", QolGate.Dishes == gate && Math.Abs((DishesSettings.Speed?.Value ?? speed) - speed) < 0.0001f && (DishesSettings.AutoStart?.Value ?? autoStart) == autoStart && (DishesSettings.AutoUnload?.Value ?? autoUnload) == autoUnload && QolGdoSaveSwap.SidecarOverride == sidecar, "gate " + QolGate.Dishes + " speed " + DishesSettings.Speed?.Value + " start " + DishesSettings.AutoStart?.Value + " unload " + DishesSettings.AutoUnload?.Value);
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	/// <summary>
	/// The self-test starts before the game has built its data with every mod (batch test: the GDO checks ran at line 712,
	/// QoL's game data hooks at 907), so the GDO checks wait for the first run of the hooks.
	/// </summary>
	private IEnumerator WaitGameDataHooks()
	{
		float until = Time.realtimeSinceStartup + 180f;
		while (Core.Modules.ModuleRegistry.GameDataBuilds == 0 && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
		Info("game data hooks ran " + Core.Modules.ModuleRegistry.GameDataBuilds + " time(s)");
	}

	private IEnumerator Body()
	{
		MonoChecks();
		ExportChecks();
		// The module's game data hook runs once the game world exists, not on the title (round 3: 0 runs after 180 s):
		// the GDO and prefab checks come after the run started.
		yield return StartRun();
		yield return WaitGameDataHooks();
		GdoChecks();
		yield return PrefabChecks();
		yield return Run();
	}

	// ---------------------------------------------------------------- title-screen checks

	private void MonoChecks()
	{
		int pass = 0;
		int fail = 0;
		try
		{
			DishCabinetRuleChecks.Run(delegate(string name, bool ok, string detail)
			{
				if (ok)
				{
					pass++;
				}
				else
				{
					fail++;
					Check("mono." + name, ok: false, detail);
				}
			});
		}
		catch (Exception ex)
		{
			Check("mono.exception", ok: false, ex.ToString());
		}
		Check("mono.offline-checks", fail == 0 && pass >= 50, pass + " passed, " + fail + " failed on " + Environment.Version);
		Check("mono.settings-match-rules", DishesSettings.SpeedMin == DishCabinetRules.SpeedMin && DishesSettings.SpeedMax == DishCabinetRules.SpeedMax && DishesSettings.SpeedStep == DishCabinetRules.SpeedStep && DishesSettings.SpeedDefault == DishCabinetRules.SpeedDefault
			&& DishesSettings.Speed != null && Math.Abs((float)DishesSettings.Speed.D.Min - DishCabinetRules.SpeedMin) < 1e-6 && Math.Abs((float)DishesSettings.Speed.D.Max - DishCabinetRules.SpeedMax) < 1e-6, "F1 range = rules range (K-U4 0.5 .. 5, default 1)");
	}

	private static string Props(Appliance a)
	{
		if (a?.Properties == null)
		{
			return "-";
		}
		return string.Join(" ", a.Properties.Where(p => p != null).Select(p =>
		{
			Type t = p.GetType();
			string fields = string.Join(",", t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(f => f.Name + "=" + Convert.ToString(f.GetValue(p), CultureInfo.InvariantCulture)));
			return t.Name + (fields.Length > 0 ? "{" + fields + "}" : "");
		}));
	}

	private void ExportChecks()
	{
		foreach (int id in ExportAppliances)
		{
			if (!GameData.Main.TryGet<Appliance>(id, out Appliance a, warn_if_fail: false))
			{
				Info("export.appliance " + id + " missing");
				continue;
			}
			string procs = a.Processes == null ? "-" : string.Join(",", a.Processes.Select(p => (p.Process?.ID ?? 0) + ":speed=" + F(p.Speed) + ":auto=" + p.IsAutomatic));
			Info("export.appliance " + a.name + " " + id + " price=" + a.PriceTier + " rarity=" + a.RarityTier + " tags=" + a.ShoppingTags + " purchasable=" + a.IsPurchasable + " asUpgrade=" + a.IsPurchasableAsUpgrade + " platesNeeded=" + a.SellOnlyIfPlatesNeeded
				+ " upgrades=[" + string.Join(",", (a.Upgrades ?? new List<Appliance>()).Select(u => u?.ID ?? 0)) + "] processes=[" + procs + "] props: " + Props(a));
		}
		foreach (int id in ExportItems)
		{
			if (!GameData.Main.TryGet<Item>(id, out Item item, warn_if_fail: false))
			{
				Info("export.item " + id + " missing");
				continue;
			}
			string derived = item.DerivedProcesses == null ? "-" : string.Join(",", item.DerivedProcesses.Select(d => (d.Process?.ID ?? 0) + "->" + (d.Result?.ID ?? 0) + "@" + F(d.Duration)));
			Info("export.item " + item.name + " " + id + " derived=[" + derived + "] auto=" + (item.AutomaticItemProcess.Process?.ID ?? 0));
		}
		Appliance washer = DishCabinetGdo.Washer;
		bool ok = washer != null && washer.GetProperty(out CTakesDuration d) && d.Total > 0f && washer.GetProperty(out CItemProvider p) && p.DefaultProvidedItem == DishCabinetGdo.PlateDirtyId;
		CTakesDuration total = default(CTakesDuration);
		washer?.GetProperty(out total);
		Check("export.dish-washer-values", ok && Math.Abs(DishCabinetGdo.VanillaTotal - total.Total) < 0.0001f && !DishCabinetGdo.UsedFallback, "vanilla total " + F(total.Total) + " read at build " + F(DishCabinetGdo.VanillaTotal) + " fallback " + DishCabinetGdo.UsedFallback);
		Check("export.ids", GameData.Main.TryGet<Item>(DishCabinetGdo.PlateId, out Item plate, warn_if_fail: false) && GameData.Main.TryGet<Item>(DishCabinetGdo.PlateDirtyId, out Item dirty, warn_if_fail: false) && GameData.Main.TryGet<Process>(DishCabinetGdo.CleanProcessId, out _, warn_if_fail: false), "plate / dirty plate / clean");
	}

	private Appliance Cabinet => DishCabinetGdo.Id != 0 && GameData.Main.TryGet<Appliance>(DishCabinetGdo.Id, out Appliance a, warn_if_fail: false) ? a : null;

	private void GdoChecks()
	{
		Appliance c = Cabinet;
		Appliance w = DishCabinetGdo.Washer;
		Check("gdo.registered", c != null && DishCabinetGdo.Registered == c, "id " + DishCabinetGdo.Id);
		if (c == null || w == null)
		{
			return;
		}
		Info("gdo.cabinet props: " + Props(c));
		c.GetProperty(out CItemProvider provider);
		Check("gdo.provider-eight", provider.Maximum == DishCabinetRules.Capacity && provider.Available == 0 && provider.DefaultProvidedItem == DishCabinetGdo.PlateDirtyId, "max " + provider.Maximum + " available " + provider.Available + " item " + provider.DefaultProvidedItem);
		Check("gdo.display-duration", c.GetProperty(out CDisplayDuration display) && display.Process == DishCabinetGdo.CleanProcessId && !display.IsBad && !display.ShowWhenEmpty, "");
		Check("gdo.sink-bin", c.GetProperty(out CApplianceSinkBin _), "");
		Check("gdo.no-spills", !c.Properties.Any(p => p != null && p.GetType().Name == "CCausesSpills"), "");
		c.GetProperty(out CTakesDuration ct);
		w.GetProperty(out CTakesDuration wt);
		Check("gdo.duration-copied", Math.Abs(ct.Total - wt.Total) < 0.0001f && !ct.Manual, "cabinet " + F(ct.Total) + " washer " + F(wt.Total) + " (the speed is applied per entity)");
		HashSet<string> washerTypes = new HashSet<string>(w.Properties.Where(p => p != null).Select(p => p.GetType().Name));
		HashSet<string> cabinetTypes = new HashSet<string>(c.Properties.Where(p => p != null).Select(p => p.GetType().Name));
		HashSet<string> expected = new HashSet<string>(washerTypes.Except(DishCabinetRules.DroppedProperties).Concat(DishCabinetRules.AddedProperties));
		Check("gdo.property-set", cabinetTypes.SetEquals(expected), "cabinet [" + string.Join(",", cabinetTypes.OrderBy(x => x)) + "] expected [" + string.Join(",", expected.OrderBy(x => x)) + "]");
		Check("gdo.washer-untouched", w.GetProperty(out CItemProvider wp) && wp.Maximum == 4 && !w.GetProperty(out CDisplayDuration _), "washer max " + wp.Maximum);
		Check("shop.flags-like-washer", c.IsPurchasable == w.IsPurchasable && c.IsPurchasableAsUpgrade == w.IsPurchasableAsUpgrade && c.SellOnlyIfPlatesNeeded == w.SellOnlyIfPlatesNeeded && c.ShoppingTags == w.ShoppingTags && c.RarityTier == w.RarityTier && c.ShopRequirementFilter == w.ShopRequirementFilter,
			"purchasable " + c.IsPurchasable + " platesNeeded " + c.SellOnlyIfPlatesNeeded + " tags " + c.ShoppingTags + " rarity " + c.RarityTier);
		Check("shop.price-one-tier-up", c.PriceTier.ToString() == DishCabinetRules.NextPriceTier(w.PriceTier.ToString()) && c.PurchaseCost >= w.PurchaseCost, w.PriceTier + " " + w.PurchaseCost + " -> " + c.PriceTier + " " + c.PurchaseCost);
		Check("shop.upgrade-link", QolGate.Dishes == DishCabinetGdo.UpgradeLinked && c.IsAnUpgrade, "linked " + DishCabinetGdo.UpgradeLinked + " isAnUpgrade " + c.IsAnUpgrade);
		Check("gdo.swap-rule", QolGdoSaveSwap.TryGet(DishCabinetGdo.Id, out QolGdoSwapEntry entry) && entry.VanillaId == DishCabinetGdo.DishWasherId && entry.SidecarKey == DishesModule.SidecarKey, entry == null ? "not registered" : entry.Rule.ToString());
		foreach ((Locale locale, QolLang lang) in new[] { (Locale.English, QolLang.En), (Locale.ChineseSimplified, QolLang.ZhHans), (Locale.ChineseTraditional, QolLang.ZhHant), (Locale.German, QolLang.De) })
		{
			ApplianceInfo info = null;
			try
			{
				info = c.Info?.Get(locale);
			}
			catch (Exception)
			{
				info = null;
			}
			Check("text.info." + locale, info != null && info.Name == QolText.T("dishes.cabinet.name", lang) && info.Sections != null && info.Sections.Count == 2, info == null ? "no info" : info.Name + " / " + info.Description);
		}
		Check("text.names", QolText.T("dishes.cabinet.name", QolLang.ZhHans) == "立式洗碗柜" && QolText.T("dishes.cabinet.name", QolLang.ZhHant) == "立式洗碗櫃" && QolText.T("dishes.cabinet.name", QolLang.De) == "Geschirrspülschrank" && QolText.T("dishes.cabinet.name", QolLang.En) == "Dish Cabinet", QolText.T("dishes.cabinet.name", QolLang.ZhHant));
	}

	private IEnumerator PrefabChecks()
	{
		Appliance c = Cabinet;
		GameObject prefab = c?.Prefab;
		// A GDO prefab has no ApplianceView of its own: vanilla's generic appliance view instantiates it into its Container.
		GameObject washerPrefab = DishCabinetGdo.Washer?.Prefab;
		Check("prefab.built", prefab != null && ReferenceEquals(prefab, DishCabinetPrefab.Get()) && !ReferenceEquals(prefab, washerPrefab) && prefab.GetComponentInChildren<LimitedItemSourceView>(true) != null,
			DishCabinetPrefab.Problem + " gdo prefab " + (prefab != null ? prefab.name + " same-as-built " + ReferenceEquals(prefab, DishCabinetPrefab.Get()) + " washer prefab " + ReferenceEquals(prefab, washerPrefab) + " item views " + prefab.GetComponentsInChildren<LimitedItemSourceView>(true).Length : "null"));
		if (prefab == null)
		{
			yield break;
		}
		Transform model = prefab.transform.Find(DishCabinetPrefab.Model);
		Check("prefab.model", DishCabinetPrefab.ModelAttached && model != null && Mathf.Abs(model.localEulerAngles.y - DishCabinetPrefab.ModelYaw) < 0.5f, "attached " + DishCabinetPrefab.ModelAttached + " hidden vanilla renderers " + DishCabinetPrefab.HiddenRenderers);
		QolModel m = QolObjLoader.Load(DishCabinetPrefab.Model);
		Check("prefab.model-budget", m != null && m.Triangles <= 1500 && m.Bounds.size.y <= 1.46f && m.Bounds.size.x <= 0.91f && m.Bounds.size.z <= 0.91f && !QolMaterials.Missing.Any(), m == null ? "no model" : m.Triangles + " tris, bounds " + m.Bounds.size + ", missing materials " + string.Join(",", QolMaterials.Missing));
		LimitedItemSourceView view = prefab.GetComponentInChildren<LimitedItemSourceView>(true);
		List<GameObject> items = null;
		bool read = view != null && QolPrefabKit.TryGetPrivate(view, "Items", out items) && items != null;
		Check("prefab.eight-slots", read && items.Count == DishCabinetRules.Capacity && items.All(i => i != null && i.transform.IsChildOf(prefab.transform)), read ? items.Count + " slots" : "Items not readable");
		if (read && items.Count == DishCabinetRules.Capacity && model != null)
		{
			bool anchored = true;
			for (int i = 0; i < items.Count; i++)
			{
				Transform anchor = model.Find("plate" + i);
				anchored &= anchor != null && items[i].transform.parent == anchor;
			}
			Check("prefab.slots-at-anchors", anchored, "");
		}
		yield return CapturePrefab(prefab, "dish_cabinet_prefab_iso");
	}

	// ---------------------------------------------------------------- the restaurant

	private IEnumerator Run()
	{
		float until = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < until && FindWorld() == null)
		{
			yield return null;
		}
		_world = FindWorld();
		Check("setup.restaurant", _world != null, "scene=" + GameInfo.CurrentScene);
		if (_world == null)
		{
			yield break;
		}
		_em = _world.EntityManager;
		_tiles = _world.GetExistingSystem<TileManager>();
		until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && Count(typeof(SIsNightTime)) == 0)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2f);
		_player = First(typeof(CPlayer));
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && _tiles != null && _player != Entity.Null, "tiles=" + (_tiles != null) + " player=" + _player);
		if (_tiles == null || DishCabinetGdo.Id == 0)
		{
			yield break;
		}
		_appliancesBefore = Count(typeof(CAppliance));
		ReadLayout();
		if (!FindSpot(out Vector2Int cabinetTile, out Vector2Int stackTile, out Vector2Int? backTile))
		{
			Check("setup.spot", ok: false, "no free tile with a free tile south of it in the same room");
			yield break;
		}
		_cabinetTile = cabinetTile;
		_stackTile = stackTile;
		_backTile = backTile;
		Info("cabinet " + cabinetTile + " stack (door side) " + stackTile + " back stack " + (backTile.HasValue ? backTile.Value.ToString() : "none") + " door " + _door);
		yield return Spawn(DishCabinetGdo.Id, cabinetTile, e => _cabinet = e);
		yield return Spawn(PlateStackId, stackTile, e => _stack = e);
		_backStack = Entity.Null;
		if (backTile.HasValue)
		{
			yield return Spawn(PlateStackId, backTile.Value, e => _backStack = e);
		}
		yield return Frames(4);
		bool spawned = Exists(_cabinet) && Exists(_stack) && _em.GetComponentData<CAppliance>(_cabinet).ID == DishCabinetGdo.Id;
		Check("setup.spawned", spawned, "cabinet " + _cabinet + " stack " + _stack);
		if (!spawned)
		{
			yield break;
		}
		Check("spawn.components", _em.GetComponentData<CItemProvider>(_cabinet).Maximum == DishCabinetRules.Capacity && _em.HasComponent<CDisplayDuration>(_cabinet) && _em.HasComponent<CApplianceSinkBin>(_cabinet) && _em.HasComponent<CIsInactive>(_cabinet) && _em.HasComponent<CRequiresActivation>(_cabinet), "");
		yield return StartDay();
		Check("setup.day", Count(typeof(SIsDayTime)) > 0 && Exists(_cabinet) && Exists(_stack), "day=" + Count(typeof(SIsDayTime)) + " blockers: " + Core.QolSelfTestDay.Blockers(_em));
		if (HasArgument(Argument + "-diag"))
		{
			yield return DiagCustomers();
		}
		if (Count(typeof(SIsDayTime)) == 0 || !Exists(_cabinet) || !Exists(_stack))
		{
			yield break;
		}
		yield return DayChecks();
	}

	private CItemProvider Provider(Entity e) => _em.GetComponentData<CItemProvider>(e);

	private CTakesDuration Duration(Entity e) => _em.GetComponentData<CTakesDuration>(e);

	private void Fill(Entity e, int item, int amount)
	{
		CItemProvider p = Provider(e);
		p.SetAsItem(item);
		p.Available = amount;
		_em.SetComponentData(e, p);
	}

	/// <summary>Door-side stack to <paramref name="available"/>; the back stack (if any) to 0, or to its own maximum when <paramref name="backFull"/>.</summary>
	private void SetStack(int available, bool backFull = false)
	{
		CItemProvider p = Provider(_stack);
		p.Available = available;
		_em.SetComponentData(_stack, p);
		if (Exists(_backStack))
		{
			CItemProvider b = Provider(_backStack);
			b.Available = backFull ? b.Maximum : 0;
			_em.SetComponentData(_backStack, b);
		}
	}

	private int BackAvailable() => Exists(_backStack) ? Provider(_backStack).Available : 0;

	private void MakeIdle()
	{
		if (!_em.HasComponent<CIsInactive>(_cabinet))
		{
			_em.AddComponent<CIsInactive>(_cabinet);
		}
	}

	private IEnumerator DayChecks()
	{
		QolGate.Dishes = true;
		DishesSettings.AutoUnload?.Set(false);
		DishesSettings.AutoStart?.Set(true);
		yield return Frames(3);
		MakeIdle();
		Fill(_cabinet, DishCabinetGdo.PlateDirtyId, 0);
		yield return Frames(3);

		// duration = vanilla ÷ speed (K-U4)
		DishesSettings.Speed?.Set(1f);
		yield return Frames(3);
		Check("day.duration-default-vanilla", Math.Abs(Duration(_cabinet).Total - DishCabinetGdo.VanillaTotal) < 0.001f, F(Duration(_cabinet).Total) + " vs vanilla " + F(DishCabinetGdo.VanillaTotal));
		DishesSettings.Speed?.Set(5f);
		yield return Frames(3);
		float fast = DishCabinetRules.WashTotal(DishCabinetGdo.VanillaTotal, 5f);
		Check("day.duration-speed5", Math.Abs(Duration(_cabinet).Total - fast) < 0.001f, F(Duration(_cabinet).Total) + " want " + F(fast));

		// 7 plates: no start
		Fill(_cabinet, DishCabinetGdo.PlateDirtyId, 7);
		yield return new WaitForSecondsRealtime(0.6f);
		Check("day.seven-no-start", _em.HasComponent<CIsInactive>(_cabinet) && !Duration(_cabinet).Active, "");

		// 8 plates, autoStart off: no start; the view shows 8
		DishesSettings.AutoStart?.Set(false);
		Fill(_cabinet, DishCabinetGdo.PlateDirtyId, 8);
		yield return new WaitForSecondsRealtime(0.8f);
		Check("day.autostart-off-no-start", _em.HasComponent<CIsInactive>(_cabinet) && !Duration(_cabinet).Active, "");
		ViewSlots(out int slots, out int shown, out int rendered);
		Check("day.view-shows-eight", slots == DishCabinetRules.Capacity && shown == 8 && rendered == 8, slots + " slots, " + shown + " shown, " + rendered + " with an enabled renderer");
		yield return CaptureWorld("dish_cabinet_full_dirty");

		// auto start
		int indicatorsBefore = Count(typeof(CProgressIndicator));
		int startedBefore = DishCabinetAutoStartSystem.Started;
		SetStack(0);
		DishesSettings.AutoStart?.Set(true);
		float until = Time.realtimeSinceStartup + 2f;
		while (Time.realtimeSinceStartup < until && _em.HasComponent<CIsInactive>(_cabinet))
		{
			yield return null;
		}
		yield return Frames(3);
		Check("day.autostart-full", !_em.HasComponent<CIsInactive>(_cabinet) && Duration(_cabinet).Active && DishCabinetAutoStartSystem.Started > startedBefore, "active " + Duration(_cabinet).Active + " remaining " + F(Duration(_cabinet).Remaining) + "/" + F(Duration(_cabinet).Total));
		Check("day.locked-while-washing", _em.HasComponent<CPreventItemTransfer>(_cabinet), "vanilla ManageRestrictedTransfers (AllowWhenActive=false)");
		yield return new WaitForSecondsRealtime(0.5f);
		Check("day.progress-bar", Count(typeof(CProgressIndicator)) > indicatorsBefore, indicatorsBefore + " -> " + Count(typeof(CProgressIndicator)) + " progress indicators");
		yield return CaptureWorld("dish_cabinet_washing");

		// 8 clean at once (unload still off)
		until = Time.realtimeSinceStartup + fast + 6f;
		while (Time.realtimeSinceStartup < until && !Provider(_cabinet).Matches(DishCabinetGdo.PlateId))
		{
			yield return null;
		}
		yield return Frames(3);
		Check("day.eight-clean", Provider(_cabinet).Matches(DishCabinetGdo.PlateId) && Provider(_cabinet).Available == 8 && _em.HasComponent<CIsInactive>(_cabinet) && !_em.HasComponent<CPreventItemTransfer>(_cabinet), "item " + Provider(_cabinet).ProvidedItem + " available " + Provider(_cabinet).Available);
		yield return new WaitForSecondsRealtime(0.6f);
		Check("day.unload-off-stays", Provider(_cabinet).Available == 8 && Provider(_stack).Available == 0 && BackAvailable() == 0, "cabinet " + Provider(_cabinet).Available + " stack " + Provider(_stack).Available + " back " + BackAvailable());

		// auto unload into the stack in front of the door
		int stackMax = Provider(_stack).Maximum;
		bool hasBack = Exists(_backStack);
		int backMax = hasBack ? Provider(_backStack).Maximum : 0;
		int expectDoor = Math.Min(8, stackMax);
		int expectBack = Math.Min(8 - expectDoor, backMax);
		int expectMoved = expectDoor + expectBack;
		int movedBefore = DishCabinetAutoUnloadSystem.Moved;
		bool backBeforeDoorFull = false;
		DishesSettings.AutoUnload?.Set(true);
		until = Time.realtimeSinceStartup + 8 * DishCabinetRules.UnloadInterval + 3f;
		while (Time.realtimeSinceStartup < until && Provider(_stack).Available + BackAvailable() < expectMoved)
		{
			backBeforeDoorFull |= BackAvailable() > 0 && Provider(_stack).Available < stackMax;
			yield return null;
		}
		yield return new WaitForSecondsRealtime(0.5f);
		backBeforeDoorFull |= BackAvailable() > 0 && Provider(_stack).Available < stackMax;
		int moved = DishCabinetAutoUnloadSystem.Moved - movedBefore;
		CItemProvider after = Provider(_cabinet);
		bool emptied = expectMoved == 8;
		Check("day.unload-into-stack", Provider(_stack).Available == expectDoor && BackAvailable() == expectBack && moved == expectMoved && (emptied ? after.Available == 0 && after.Matches(DishCabinetGdo.PlateDirtyId) : after.Available == 8 - expectMoved),
			"stack " + Provider(_stack).Available + "/" + stackMax + ", back " + BackAvailable() + "/" + backMax + ", moved " + moved + ", cabinet " + after.Available + " item " + after.ProvidedItem + (emptied ? " (empty -> dirty again)" : ""));
		if (hasBack)
		{
			// Door side = −CPosition.Forward (DoorStep): the cabinet spawns facing north, so south (door stack) must fill before north.
			Check("day.unload-door-side-first", !backBeforeDoorFull && Provider(_stack).Available == expectDoor, "back stack got plates while the door stack had " + Provider(_stack).Available + "/" + stackMax + ": " + backBeforeDoorFull);
		}
		else
		{
			Skip("day.unload-door-side-first", "no free tile behind the cabinet on this map");
		}
		yield return CaptureWorld("dish_cabinet_unloaded");

		// stack full: nothing moves
		MakeIdle();
		Fill(_cabinet, DishCabinetGdo.PlateId, 3);
		SetStack(stackMax, backFull: true);
		movedBefore = DishCabinetAutoUnloadSystem.Moved;
		yield return new WaitForSecondsRealtime(1f);
		Check("day.unload-stack-full", Provider(_cabinet).Available == 3 && DishCabinetAutoUnloadSystem.Moved == movedBefore, "cabinet " + Provider(_cabinet).Available);

		// module off: no start, duration back to vanilla Dish Washer, no upgrade link, shop option removed
		QolGate.Dishes = false;
		SetStack(0);
		Fill(_cabinet, DishCabinetGdo.PlateDirtyId, 8);
		float totalBefore = Duration(_cabinet).Total;
		DishesSettings.Speed?.Set(2f);
		Entity option = Entity.Null;
		try
		{
			option = _em.CreateEntity(typeof(CShopBuilderOption));
			_em.SetComponentData(option, new CShopBuilderOption(Cabinet));
		}
		catch (Exception ex)
		{
			Info("shop option create failed: " + ex.Message);
		}
		yield return new WaitForSecondsRealtime(1f);
		// The shop filters run only in the end-of-day ShopOptionGroup: run this one by hand (its OnUpdate needs SKitchenMarker only).
		try
		{
			_world.GetExistingSystem<DishCabinetShopFilter>()?.Update();
		}
		catch (Exception ex)
		{
			Info("shop filter update failed: " + ex.Message);
		}
		Check("day.gate-off-no-start", _em.HasComponent<CIsInactive>(_cabinet) && !Duration(_cabinet).Active, "");
		Check("day.gate-off-duration-vanilla", Math.Abs(Duration(_cabinet).Total - DishCabinetGdo.VanillaTotal) < 0.0001f, F(totalBefore) + " -> " + F(Duration(_cabinet).Total) + " want vanilla " + F(DishCabinetGdo.VanillaTotal));
		Check("day.gate-off-no-unload", Provider(_stack).Available == 0 && BackAvailable() == 0, "");
		Check("day.gate-off-no-upgrade-link", !DishCabinetGdo.UpgradeLinked, "");
		bool removed = option != Entity.Null && _em.Exists(option) && _em.GetComponentData<CShopBuilderOption>(option).IsRemoved;
		Check("day.gate-off-shop-removed", removed && DishCabinetShopFilter.Removed > 0, "removed " + removed + " filter count " + DishCabinetShopFilter.Removed);
		if (option != Entity.Null && _em.Exists(option))
		{
			_em.DestroyEntity(option);
		}
		DishesSettings.AutoStart?.Set(false);
		QolGate.Dishes = true;
		yield return Frames(3);
		Check("day.gate-on-again", DishCabinetGdo.UpgradeLinked && Math.Abs(Duration(_cabinet).Total - DishCabinetRules.WashTotal(DishCabinetGdo.VanillaTotal, 2f)) < 0.001f, "link " + DishCabinetGdo.UpgradeLinked + " total " + F(Duration(_cabinet).Total));
		MakeIdle();
		Fill(_cabinet, DishCabinetGdo.PlateDirtyId, 2);
		yield return Frames(3);

		SaveSwapChecks();
	}

	private void SaveSwapChecks()
	{
		QolGdoSaveSwapSystem system = _world.GetExistingSystem<QolGdoSaveSwapSystem>();
		if (system == null)
		{
			Check("save.swap-system", ok: false, "no QolGdoSaveSwapSystem");
			return;
		}
		QolGdoSaveSwap.Diagnostics = true;
		int idBefore = _em.GetComponentData<CAppliance>(_cabinet).ID;
		try
		{
			system.BeforeSaving(SaveSystemType.FullWorld);
			// Hook order between the swap and the dish system is not fixed: run the dish system after the swap (the harder case).
			DishCabinetAutoStartSystem dishes = _world.GetExistingSystem<DishCabinetAutoStartSystem>();
			dishes?.BeforeSaving(SaveSystemType.FullWorld);
			Check("save.vanilla-duration", dishes != null && Math.Abs(Duration(_cabinet).Total - DishCabinetGdo.VanillaTotal) < 0.0001f, "total " + F(Duration(_cabinet).Total) + " want vanilla " + F(DishCabinetGdo.VanillaTotal));
			int saved = _em.GetComponentData<CAppliance>(_cabinet).ID;
			CItemProvider p = Provider(_cabinet);
			Check("save.as-dish-washer", saved == DishCabinetGdo.DishWasherId && p.Maximum == DishCabinetRules.Capacity && p.Available == 2, "id " + saved + " max " + p.Maximum + " available " + p.Available);
			Check("save.nothing-of-qol", QolGdoSaveSwap.Stats.LastCustomLeft == 0 && QolGdoSaveSwap.Stats.LastQolTypesSaved.Count == 0, "custom left " + QolGdoSaveSwap.Stats.LastCustomLeft + " " + string.Join(",", QolGdoSaveSwap.Stats.LastCustomLeftWhere) + " QoL types " + string.Join(",", QolGdoSaveSwap.Stats.LastQolTypesSaved));
		}
		finally
		{
			system.AfterSaving(SaveSystemType.FullWorld);
		}
		Check("save.restored", _em.GetComponentData<CAppliance>(_cabinet).ID == idBefore && idBefore == DishCabinetGdo.Id && Provider(_cabinet).Available == 2, "id " + _em.GetComponentData<CAppliance>(_cabinet).ID);
		QolGdoSaveSwap.Diagnostics = false;
	}

	private void ViewSlots(out int slots, out int shown, out int rendered)
	{
		slots = 0;
		shown = 0;
		rendered = 0;
		foreach (ApplianceView v in UnityEngine.Object.FindObjectsOfType<ApplianceView>())
		{
			Vector3 p = v.transform.position;
			if (Mathf.Abs(p.x - _cabinetTile.x) > 0.2f || Mathf.Abs(p.z - _cabinetTile.y) > 0.2f)
			{
				continue;
			}
			LimitedItemSourceView view = v.GetComponentInChildren<LimitedItemSourceView>(true);
			if (view != null && QolPrefabKit.TryGetPrivate(view, "Items", out List<GameObject> items) && items != null)
			{
				slots = items.Count;
				shown = items.Count(i => i != null && i.activeSelf);
				// An active slot is only a plate once SetPrefab put the plate prefab (with its renderers) under it.
				rendered = items.Count(i => i != null && i.activeInHierarchy && i.GetComponentsInChildren<Renderer>().Any(r => r.enabled));
				return;
			}
		}
	}

	private IEnumerator CleanupChecks()
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		// Handles may be stale after a day start (full save): the test appliances are found again by tile and id. The whole
		// appliance count is no measure across a day start (vanilla removes the shop blueprints and opens the granted parcels).
		List<(Vector3 tile, int id)> placed = new List<(Vector3, int)>();
		if (_cabinetTile != default || _stackTile != default)
		{
			placed.Add((Tile(_cabinetTile), DishCabinetGdo.Id));
			placed.Add((Tile(_stackTile), PlateStackId));
			if (_backTile.HasValue)
			{
				placed.Add((Tile(_backTile.Value), PlateStackId));
			}
		}
		int removed = 0;
		foreach (Entity e in _spawned.ToList())
		{
			if (Remove(e))
			{
				removed++;
			}
		}
		foreach ((Vector3 tile, int id) in placed)
		{
			if (Remove(Core.QolSelfTestDay.ApplianceAt(_em, tile, id)))
			{
				removed++;
			}
		}
		_spawned.Clear();
		yield return Frames(6);
		int left = placed.Count(p => Core.QolSelfTestDay.ApplianceAt(_em, p.tile, p.id) != Entity.Null);
		Check("cleanup.no-test-appliance-left", left == 0 && removed >= placed.Count, "test appliances placed " + placed.Count + ", removed " + removed + ", left " + left + " (appliances " + _appliancesBefore + " before the test, " + Count(typeof(CAppliance)) + " now)");
	}

	// ---------------------------------------------------------------- spots and game actions

	private void ReadLayout()
	{
		_layout = new Dictionary<(int x, int z), CLayoutRoomTile>();
		using EntityQuery q = _em.CreateEntityQuery(typeof(SLayout));
		using NativeArray<Entity> layouts = q.ToEntityArray(Allocator.Temp);
		foreach (Entity l in layouts)
		{
			if (_em.HasComponent<CFrontDoorMarker>(l))
			{
				_door = _em.GetComponentData<CFrontDoorMarker>(l).Location;
			}
			if (!_em.HasComponent<CLayoutRoomTile>(l))
			{
				continue;
			}
			DynamicBuffer<CLayoutRoomTile> buf = _em.GetBuffer<CLayoutRoomTile>(l);
			for (int i = 0; i < buf.Length; i++)
			{
				_layout[(Mathf.RoundToInt(buf[i].Position.x), Mathf.RoundToInt(buf[i].Position.z))] = buf[i];
			}
		}
	}

	private int RoomAt(Vector2Int t) => _layout.TryGetValue((t.x, t.y), out CLayoutRoomTile tile) ? tile.RoomID : 0;

	private bool Free(Vector2Int t)
	{
		if (!_layout.TryGetValue((t.x, t.y), out CLayoutRoomTile tile) || tile.RoomID == 0 || !LayoutHelpers.IsInside(tile.Type))
		{
			return false;
		}
		if (Vector2.Distance(new Vector2(_door.x, _door.z), t) < 2.5f)
		{
			return false;
		}
		IntVector3 p = new IntVector3(t.x, 0, t.y);
		return _tiles.GetPrimaryOccupant(p) == Entity.Null && _tiles.GetOccupant(p) == Entity.Null;
	}

	/// <summary>A free tile whose door side (south, identity rotation) is free in the same room and whose other neighbours hold no plate provider.</summary>
	private bool FindSpot(out Vector2Int cabinet, out Vector2Int stack, out Vector2Int? back)
	{
		cabinet = stack = default;
		back = null;
		Vector2Int? fallbackCabinet = null;
		foreach (Vector2Int t in _layout.Keys.Select(k => new Vector2Int(k.x, k.z)).OrderBy(t => t.y).ThenBy(t => t.x))
		{
			Vector2Int s = t + Vector2Int.down;
			if (!Free(t) || !Free(s) || RoomAt(t) != RoomAt(s) || !Free(s + Vector2Int.down))
			{
				continue;
			}
			bool clean = true;
			foreach (Vector2Int n in new[] { t + Vector2Int.left, t + Vector2Int.right, t + Vector2Int.up })
			{
				Entity o = _tiles.GetOccupant(new IntVector3(n.x, 0, n.y));
				clean &= o == Entity.Null || !_em.HasComponent<CItemProvider>(o);
			}
			if (!clean)
			{
				continue;
			}
			Vector2Int b = t + Vector2Int.up;
			if (Free(b) && RoomAt(b) == RoomAt(t))
			{
				cabinet = t;
				stack = s;
				back = b;
				return true;
			}
			if (!fallbackCabinet.HasValue)
			{
				fallbackCabinet = t;
			}
		}
		if (fallbackCabinet.HasValue)
		{
			cabinet = fallbackCabinet.Value;
			stack = cabinet + Vector2Int.down;
			return true;
		}
		return false;
	}

	private IEnumerator Spawn(int applianceId, Vector2Int tile, Action<Entity> made)
	{
		Entity e = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(e, new CCreateAppliance { ID = applianceId });
		_em.SetComponentData(e, new CPosition(new Vector3(tile.x, 0f, tile.y)));
		_spawned.Add(e);
		float until = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < until && !(_em.Exists(e) && _em.HasComponent<CAppliance>(e)))
		{
			yield return null;
		}
		_tiles.SetOccupant(new IntVector3(tile.x, 0, tile.y), e);
		yield return null;
		made(e);
	}

	private bool Remove(Entity e)
	{
		if (e == Entity.Null || !_em.Exists(e))
		{
			return false;
		}
		if (_em.HasComponent<CPosition>(e))
		{
			IntVector3 at = _em.GetComponentData<CPosition>(e).Position;
			if (_tiles.GetOccupant(at) == e)
			{
				_tiles.SetOccupant(at, Entity.Null);
			}
		}
		_em.DestroyEntity(e);
		return true;
	}

	private bool Exists(Entity e) => e != Entity.Null && _em.Exists(e) && _em.HasComponent<CAppliance>(e);

	private IEnumerator StartDay()
	{
		DiagEntities("pre-day");
		Dictionary<int, int> before = ApplianceHistogram();
		// Night 0: the starting parcels (CPreventStartDayPost) block vanilla StartNewDay even with the trigger (batch test: day 0 -> 0).
		float until = Time.realtimeSinceStartup + 60f;
		while (Count(typeof(SIsDayTime)) == 0 && Time.realtimeSinceStartup < until)
		{
			Core.QolSelfTestDay.Nudge(_em);
			yield return null;
		}
		yield return new WaitForSecondsRealtime(3f);
		Info("start day: daytime=" + (Count(typeof(SIsDayTime)) > 0));
		// The day-start full save moved every entity to a temporary world and back: the held handles are stale (round 3:
		// "the cabinet vanished"; diagnostic run: same ids on the same tiles, new entities).
		Entity oldCabinet = _cabinet;
		_cabinet = Core.QolSelfTestDay.Refind(_em, _cabinet, Tile(_cabinetTile), DishCabinetGdo.Id);
		_stack = Core.QolSelfTestDay.Refind(_em, _stack, Tile(_stackTile), PlateStackId);
		if (_backTile.HasValue)
		{
			_backStack = Core.QolSelfTestDay.Refind(_em, _backStack, Tile(_backTile.Value), PlateStackId);
		}
		Info("after the day-start save: cabinet " + oldCabinet + " -> " + _cabinet + ", stack " + _stack + ", back " + _backStack);
		Dictionary<int, int> after = ApplianceHistogram();
		Info("appliance ids changed over the day start: " + string.Join("; ", before.Keys.Union(after.Keys).Where(k => (before.TryGetValue(k, out int b) ? b : 0) != (after.TryGetValue(k, out int a) ? a : 0))
			.Select(k => Name(k) + " " + (before.TryGetValue(k, out int b) ? b : 0) + "->" + (after.TryGetValue(k, out int a) ? a : 0))));
	}

	private static Vector3 Tile(Vector2Int t) => new Vector3(t.x, 0f, t.y);

	// ---------------------------------------------------------------- diagnostics (INFO lines only; round 3: the test appliances vanished at the day start)

	private static string Name(int id) => GameData.Main.TryGet<GameDataObject>(id, out GameDataObject g, warn_if_fail: false) ? g.name : "#" + id;

	private Dictionary<int, int> ApplianceHistogram()
	{
		Dictionary<int, int> h = new Dictionary<int, int>();
		using EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance));
		using NativeArray<CAppliance> all = q.ToComponentDataArray<CAppliance>(Allocator.Temp);
		foreach (CAppliance a in all)
		{
			h[a.ID] = (h.TryGetValue(a.ID, out int n) ? n : 0) + 1;
		}
		return h;
	}

	private string Components(Entity e)
	{
		if (e == Entity.Null || !_em.Exists(e))
		{
			return "gone";
		}
		using NativeArray<ComponentType> types = _em.GetComponentTypes(e, Allocator.Temp);
		return string.Join(",", types.Select(t => t.GetManagedType()?.Name ?? "?").OrderBy(n => n));
	}

	private string Flags() => "frame " + Time.frameCount + " night " + Count(typeof(SIsNightTime)) + " day " + Count(typeof(SIsDayTime)) + " dayFirst " + Count(typeof(SIsDayFirstUpdate)) + " appliances " + Count(typeof(CAppliance));

	private void DiagEntities(string when)
	{
		try
		{
			foreach (Entity e in new[] { _cabinet, _stack, _backStack })
			{
				if (e == Entity.Null || !_em.Exists(e))
				{
					continue;
				}
				IntVector3 p = _em.GetComponentData<CPosition>(e).Position;
				CLayoutRoomTile tile = _tiles.GetTile(p);
				Info("diag " + when + " " + e + " at " + p + " tile type " + tile.Type + " room " + tile.RoomID + " occupant " + _tiles.GetOccupant(p) + " components " + Components(e));
			}
			Info("diag " + when + " " + Flags() + " destroy-at-day " + Count(typeof(CDestroyApplianceAtDay)) + " letters " + Count(typeof(CLetter)) + " parcels " + Count(typeof(CLetterAppliance))
				+ " shop entities " + Count(typeof(CShopEntity)) + " tables " + Count(typeof(CApplianceTable)) + " table sets " + Count(typeof(CTableSet)));
		}
		catch (Exception ex)
		{
			Info("diag " + when + " failed: " + ex.Message);
		}
	}

	/// <summary>Diagnostic run only (--qol-dishes-selftest-diag): how far customers get on this map (order bar / buffet self-tests).</summary>
	private IEnumerator DiagCustomers()
	{
		float until = Time.realtimeSinceStartup + 75f;
		while (Time.realtimeSinceStartup < until)
		{
			using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<CGroupReadyToOrder>(), ComponentType.Exclude<CGroupPromptedForOrder>()))
			{
				_em.AddComponent<CGroupPromptedForOrder>(q);
			}
			Info("diag customers " + Flags() + " groups " + Count(typeof(CCustomerGroup)) + " assigned " + Count(typeof(CAssignedTable)) + " ready " + Count(typeof(CGroupReadyToOrder))
				+ " waiting " + Count(typeof(CWaitingForItem)) + " queued " + Count(typeof(CQueuePosition)) + " tables " + Count(typeof(CApplianceTable)) + " table sets " + Count(typeof(CTableSet)) + " letters " + Count(typeof(CLetter)));
			yield return new WaitForSecondsRealtime(5f);
		}
	}

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
	}

	private int Count(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		return q.CalculateEntityCount();
	}

	private Entity First(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		return all.Length > 0 ? all[0] : Entity.Null;
	}

	private World FindWorld()
	{
		for (int i = 0; i < World.All.Count; i++)
		{
			World w = World.All[i];
			if (w != null && w.IsCreated && w.GetExistingSystem<PlayerManager>() != null && w.GetExistingSystem<TileManager>() != null)
			{
				using EntityQuery q = w.EntityManager.CreateEntityQuery(typeof(SKitchenMarker));
				using EntityQuery l = w.EntityManager.CreateEntityQuery(typeof(SLayout));
				if (q.CalculateEntityCount() > 0 && l.CalculateEntityCount() > 0)
				{
					return w;
				}
			}
		}
		return null;
	}

	// ---------------------------------------------------------------- offscreen screenshots

	/// <summary>The prefab alone (an active copy far from the restaurant), iso view from the door side.</summary>
	private IEnumerator CapturePrefab(GameObject prefab, string name)
	{
		GameObject copy = null;
		try
		{
			copy = UnityEngine.Object.Instantiate(prefab);
			copy.transform.position = new Vector3(500f, 0f, 500f);
			copy.SetActive(true);
		}
		catch (Exception ex)
		{
			Check("prefab.screenshot", ok: false, ex.Message);
			yield break;
		}
		yield return null;
		yield return Shoot(name, copy.transform.position + new Vector3(0f, 0.7f, 0f), new Vector3(1.6f, 1.9f, -2.4f), 1.6f, inRestaurant: false);
		UnityEngine.Object.Destroy(copy);
	}

	private IEnumerator CaptureWorld(string name)
	{
		Vector3 focus = new Vector3(_cabinetTile.x, 0.6f, _cabinetTile.y - 0.5f);
		yield return Shoot(name, focus, new Vector3(2.2f, 3.2f, -3.6f), 3f, inRestaurant: true);
	}

	private IEnumerator Shoot(string name, Vector3 focus, Vector3 offset, float spread, bool inRestaurant)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		GameObject go = new GameObject("dishes self-test camera");
		RenderTexture rt = new RenderTexture(1280, 720, 24);
		Texture2D texture = null;
		GameObject light = null;
		try
		{
			Camera camera = go.AddComponent<Camera>();
			if (main != null)
			{
				camera.CopyFrom(main);
			}
			if (!inRestaurant)
			{
				camera.clearFlags = CameraClearFlags.SolidColor;
				camera.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
				camera.cullingMask = ~0;
				light = new GameObject("dishes self-test light");
				Light l = light.AddComponent<Light>();
				l.type = LightType.Directional;
				l.intensity = 1.1f;
				light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
			}
			camera.orthographic = false;
			camera.fieldOfView = 35f;
			camera.nearClipPlane = 0.1f;
			camera.farClipPlane = 300f;
			camera.transform.position = focus + offset.normalized * spread * 2.4f;
			camera.transform.LookAt(focus);
			camera.ResetWorldToCameraMatrix();
			camera.ResetProjectionMatrix();
			camera.ResetCullingMatrix();
			camera.rect = new Rect(0f, 0f, 1f, 1f);
			camera.aspect = (float)rt.width / rt.height;
			camera.targetTexture = rt;
			camera.Render();
			RenderTexture.active = rt;
			texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, mipChain: false);
			texture.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
			texture.Apply();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), texture.EncodeToPNG());
			// Something was drawn around the focus (not one flat colour).
			Vector3 sp = camera.WorldToScreenPoint(focus);
			HashSet<int> colours = new HashSet<int>();
			for (int dx = -60; dx <= 60; dx += 12)
			{
				for (int dy = -60; dy <= 60; dy += 12)
				{
					Color c = texture.GetPixel(Mathf.Clamp((int)sp.x + dx, 0, rt.width - 1), Mathf.Clamp((int)sp.y + dy, 0, rt.height - 1));
					colours.Add(Mathf.RoundToInt(c.r * 20f) * 10000 + Mathf.RoundToInt(c.g * 20f) * 100 + Mathf.RoundToInt(c.b * 20f));
				}
			}
			Check("shot." + name, colours.Count >= 4, name + ".png, " + colours.Count + " colours around the cabinet");
		}
		catch (Exception ex)
		{
			Check("shot." + name, ok: false, "capture failed: " + ex.Message);
		}
		finally
		{
			RenderTexture.active = null;
			rt.Release();
			UnityEngine.Object.Destroy(rt);
			UnityEngine.Object.Destroy(go);
			if (light != null)
			{
				UnityEngine.Object.Destroy(light);
			}
			if (texture != null)
			{
				UnityEngine.Object.Destroy(texture);
			}
		}
	}

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the tables self-test)

	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 90f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		Info("title screen reached, scene=" + GameInfo.CurrentScene);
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
				object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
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
			Session.RetainedPlayers.Add(new RetainedPlayer
			{
				PlayerProfile = profile,
				InputPlayerID = playerId
			});
			Session.CreateGame(allow_networking: false, retain_players: false);
			Info("create game: player=" + playerId + " existing profile=" + found);
		}
		catch (Exception ex2)
		{
			Info("create game failed: " + ex2);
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
