using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using PlateUpQoL.Builder.ItemSwap;
using PlateUpQoL.Builder.Options;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Extras.Ecs;
using PlateUpQoL.Extras.Logic;
using PlateUpQoL.Extras.View;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Extras.SelfTest;

/// <summary>
/// In-game self-test of the conveniences module (WP05), inert unless the game is started with <c>--qol-extras-selftest</c>
/// (<c>--qol-extras-selftest-quit</c> quits afterwards, <c>--qol-extras-selftest-out=DIR</c> sets the result folder).
/// Title -> HQ -> random restaurant (night 0, a new run), then:
/// <list type="bullet">
/// <item>mono.*: the pure rule checks (<see cref="ExtrasRuleChecks"/>) on the game's Mono runtime; setup.*: systems / patches;</item>
/// <item>yard.* (night 0): a Countertop, a Bin and a Dish Washer (with a fake cheaper blueprint tracked) outside, a Countertop inside;
/// vanilla marks the outside ones, the host table / client tags show the expected prices (offscreen shot + tag pixels), gate and F1
/// switch hide them; start of day 1: sold for the expected sum, money event on the Bin row, vanilla deleted them;</item>
/// <item>cu.* : bin space above the outside Bin and supply left on a Breadstick Box (night), portions on a splittable dish (day),
/// switches restore the vanilla texts, splittable coverage of the item data (INFO);</item>
/// <item>pb.* (day 1, real grab key P with the QoL pointer on the target): a portion goes back (+1, hand empty, no swap), refused
/// when full / other item / module off / F1 off;</item>
/// <item>row.* : the end-of-day popup of day 1 shows the localised "Yard sale" row (closing time forced, customers removed).</item>
/// </list>
/// Writes PASS / FAIL / SKIP lines and "SELFTEST DONE" to result.txt. Settings, gate and pointer test hooks are restored.
/// </summary>
internal sealed class ExtrasSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-extras-selftest";

	internal const string QuitArgument = "--qol-extras-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-extras-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp05/result";

	private const int Countertop = -1248669347;

	private const int Bin = 1551609169;

	private const int DishWasher = -823922901;

	private const int BreadstickBox = 639111696;

	/// <summary>Preferred splittable dish (Beef Wellington - Cooked); any covered one otherwise.</summary>
	private const int PreferredSplit = 308225594;

	/// <summary>Beans - Cooked: a pot vanilla merges portions back into (AllowSplitMerging).</summary>
	private const int MergingSplit = 1286433124;

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static ExtrasSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private readonly List<Entity> _spawned = new List<Entity>();

	private Dictionary<(int x, int z), CLayoutRoomTile> _layout;

	private Vector3 _door;

	private int _percent;

	private int _expectedSum;

	private readonly Dictionary<int, int> _expected = new Dictionary<int, int>();

	private readonly List<(Entity e, int kind, Vector2Int tile)> _outside = new List<(Entity, int, Vector2Int)>();

	private Entity _inside;

	private Entity _box;

	private Vector2Int _boxSpot;

	private LimitedItemSourceView _boxSource;

	private Entity _tracker;

	private static void Log(object m) => Debug.Log(ExtrasModule.LogPrefix + m);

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

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
		Log("extras self-test armed");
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
		GameObject go = new GameObject("QoL extras self-test");
		DontDestroyOnLoad(go);
		_runner = go.AddComponent<ExtrasSelfTest>();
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

	/// <summary>
	/// Standalone mods that do the same job as an Extras feature (the old Yard Sale, Count Up! and Put It Back! mods). When one
	/// is loaded next to QoL both act on the same appliances (batch test: the standalone Yard Sale sold one of the three test
	/// appliances itself and drew its own tags), so a failing check of that feature is reported as environment, not a fault.
	/// </summary>
	private static readonly (string prefix, string assembly)[] Standalone =
	{
		("yard.", "YardSale"),
		("shot.extras_yard_tags", "YardSale"),
		("row.yard", "YardSale"),
		("cu.", "CountUp"),
		("pb.", "PutItBack-Workshop")
	};

	private static string StandaloneFor(string check)
	{
		foreach ((string prefix, string assembly) in Standalone)
		{
			if (check.StartsWith(prefix, StringComparison.Ordinal) && AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == assembly))
			{
				return assembly;
			}
		}
		return null;
	}

	private void Check(string name, bool ok, string detail = "")
	{
		string standalone = ok ? null : StandaloneFor(name);
		if (standalone != null)
		{
			Write("SKIP " + name + " - standalone mod " + standalone + ".dll is loaded too (environment): " + detail);
			return;
		}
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

	// ---------------------------------------------------------------- driver

	private struct Saved
	{
		public bool Gate;

		public bool YardSale;

		public int Percent;

		public bool PutBack;

		public bool Splits;

		public bool Providers;

		public bool Bins;

		public bool HideInfinite;

		public bool Colourblind;
	}

	private Saved _saved;

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL extras self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		MonoChecks();
		yield return StartRun();
		_saved = new Saved
		{
			Gate = QolGate.Extras,
			YardSale = ExtrasSettings.YardSale?.Value ?? true,
			Percent = ExtrasSettings.YardSalePercent?.Value ?? ExtrasSettings.DefaultPercent,
			PutBack = ExtrasSettings.PutBack?.Value ?? true,
			Splits = ExtrasSettings.CountSplits?.Value ?? true,
			Providers = ExtrasSettings.CountProviders?.Value ?? true,
			Bins = ExtrasSettings.CountBins?.Value ?? true,
			HideInfinite = ExtrasSettings.HideInfinite?.Value ?? false,
			Colourblind = ExtrasSettings.ColorblindProviders?.Value ?? false
		};
		IEnumerator body = Run();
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
		RestorePointerHooks();
		Restore();
		ExtrasOverlay.Tick();
		Check("cleanup.settings-restored", QolGate.Extras == _saved.Gate && ExtrasSettings.YardSaleOn == _saved.YardSale && ExtrasSettings.Percent == _saved.Percent && ExtrasSettings.PutBackOn == _saved.PutBack,
			"gate " + QolGate.Extras + " yardSale " + ExtrasSettings.YardSaleOn + " percent " + ExtrasSettings.Percent + " putBack " + ExtrasSettings.PutBackOn);
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private void Restore()
	{
		QolGate.Extras = _saved.Gate;
		ExtrasSettings.YardSale?.Set(_saved.YardSale);
		ExtrasSettings.YardSalePercent?.Set(_saved.Percent);
		ExtrasSettings.PutBack?.Set(_saved.PutBack);
		ExtrasSettings.CountSplits?.Set(_saved.Splits);
		ExtrasSettings.CountProviders?.Set(_saved.Providers);
		ExtrasSettings.CountBins?.Set(_saved.Bins);
		ExtrasSettings.HideInfinite?.Set(_saved.HideInfinite);
		ExtrasSettings.ColorblindProviders?.Set(_saved.Colourblind);
	}

	private void AllOn()
	{
		QolGate.Extras = true;
		ExtrasSettings.YardSale?.Set(true);
		ExtrasSettings.YardSalePercent?.Set(ExtrasSettings.DefaultPercent);
		ExtrasSettings.PutBack?.Set(true);
		ExtrasSettings.CountSplits?.Set(true);
		ExtrasSettings.CountProviders?.Set(true);
		ExtrasSettings.CountBins?.Set(true);
		ExtrasSettings.HideInfinite?.Set(false);
		ExtrasSettings.ColorblindProviders?.Set(false);
		ExtrasOverlay.Tick();
	}

	private void MonoChecks()
	{
		int pass = 0;
		int fail = 0;
		try
		{
			ExtrasRuleChecks.Run(delegate(string name, bool ok, string detail)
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
	}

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
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && GameInfo.IsPreparationTime, "prep=" + GameInfo.IsPreparationTime);
		SetupChecks();
		AllOn();
		_percent = ExtrasSettings.Percent;
		ReadLayout();
		yield return YardNight();
		yield return CounterNight();
		yield return PreparePutBack();
		yield return StartDay();
		YardDay();
		yield return CounterDay();
		yield return PutBackDay();
		yield return EndOfDayRow();
		yield return Cleanup();
	}

	private void SetupChecks()
	{
		bool systems = _world.GetExistingSystem<PutBackInteraction>() != null && _world.GetExistingSystem<YardSaleSellSystem>() != null && _world.GetExistingSystem<YardSalePriceTracker>() != null && _world.GetExistingSystem<YardSalePriceBroadcast>() != null;
		Check("setup.systems", systems, "put back " + (_world.GetExistingSystem<PutBackInteraction>() != null) + " sell " + (_world.GetExistingSystem<YardSaleSellSystem>() != null) + " tracker " + (_world.GetExistingSystem<YardSalePriceTracker>() != null) + " broadcast " + (_world.GetExistingSystem<YardSalePriceBroadcast>() != null));
		string owner = Core.QolInfo.HarmonyPrefix + ModuleIds.Extras;
		(string name, MethodBase m)[] patched =
		{
			("ItemView.UpdateData", AccessTools.DeclaredMethod(typeof(ItemView), "UpdateData", new[] { typeof(ItemView.ViewData) })),
			("LimitedItemSourceView.UpdateData", AccessTools.DeclaredMethod(typeof(LimitedItemSourceView), "UpdateData", new[] { typeof(LimitedItemSourceView.ViewData) })),
			("BinView.UpdateData", AccessTools.DeclaredMethod(typeof(BinView), "UpdateData", new[] { typeof(BinView.ViewData) })),
			("ObjectsSplittableView.UpdateData", AccessTools.DeclaredMethod(typeof(ObjectsSplittableView), "UpdateData", new[] { typeof(SplittableItemView.ViewData) })),
			("EndOfDayPopupView.AddRow", AccessTools.DeclaredMethod(typeof(EndOfDayPopupView), "AddRow")),
			("EndOfDayPopupView.FirstUpdate", AccessTools.DeclaredMethod(typeof(EndOfDayPopupView), "FirstUpdate"))
		};
		List<string> missing = new List<string>();
		foreach ((string name, MethodBase m) in patched)
		{
			Patches info = m != null ? Harmony.GetPatchInfo(m) : null;
			if (info == null || !info.Owners.Contains(owner))
			{
				missing.Add(name);
			}
		}
		Check("setup.patches", missing.Count == 0, missing.Count == 0 ? patched.Length + " methods patched by " + owner : "missing: " + string.Join(", ", missing));
		Check("setup.settings-registered", ExtrasSettings.YardSale != null && ExtrasSettings.YardSalePercent != null && ExtrasSettings.PutBack != null && ExtrasSettings.CountSplits != null && ExtrasSettings.ColorblindProviders != null, "");
		Check("setup.texts", QolText.T("extras.yardSale.row") != "extras.yardSale.row" && QolText.T("page.extras/yardSale") != "page.extras/yardSale", QolText.T("extras.yardSale.row"));
	}

	// ---------------------------------------------------------------- yard sale, night

	private IEnumerator YardNight()
	{
		List<Vector2Int> outside = OutsideTiles(3);
		Vector2Int? inside = InsideTile(away: outside);
		Info("outside tiles " + string.Join(" ", outside) + " inside " + inside);
		if (outside.Count < 3 || inside == null)
		{
			Check("yard.setup.tiles", ok: false, "need 3 free outside tiles and 1 inside tile, found " + outside.Count + " / " + (inside != null));
			yield break;
		}
		int[] kinds = { Countertop, Bin, DishWasher };
		// The Dish Washer gets a fake blueprint far below its price: the tracker lowers its price for the whole kind.
		Appliance washer = GameData.Main.Get<Appliance>(DishWasher);
		int fakeBlueprint = Math.Max(2, washer.PurchaseCost / 4);
		yield return TrackFakeBlueprint(DishWasher, fakeBlueprint);
		for (int i = 0; i < 3; i++)
		{
			Entity made = Entity.Null;
			yield return Spawn(kinds[i], outside[i], e => made = e);
			_outside.Add((made, kinds[i], outside[i]));
		}
		yield return Spawn(Countertop, inside.Value, e => _inside = e);
		yield return Frames(6);
		bool allMarked = _outside.All(o => o.e != Entity.Null && _em.Exists(o.e) && _em.HasComponent<CDestroyApplianceAtDay>(o.e));
		Check("yard.vanilla-marks-outside", allMarked && _inside != Entity.Null && !_em.HasComponent<CDestroyApplianceAtDay>(_inside), string.Join(", ", _outside.Select(o => Name(o.kind) + "=" + (_em.Exists(o.e) && _em.HasComponent<CDestroyApplianceAtDay>(o.e)))) + " inside marked=" + (_inside != Entity.Null && _em.HasComponent<CDestroyApplianceAtDay>(_inside)));
		Dictionary<int, int> tracked = TrackedPrices();
		foreach (int kind in kinds)
		{
			int cost = GameData.Main.Get<Appliance>(kind).PurchaseCost;
			int? min = tracked.TryGetValue(kind, out int t) ? t : (int?)null;
			_expected[kind] = YardSaleRules.SellPrice(cost, min, _percent);
		}
		Info("expected prices (" + _percent + "%): " + string.Join(", ", kinds.Select(k => Name(k) + " cost " + GameData.Main.Get<Appliance>(k).PurchaseCost + (tracked.ContainsKey(k) ? " tracked " + tracked[k] : "") + " -> " + _expected[k])));
		Check("yard.tracker-lowers-kind", tracked.TryGetValue(DishWasher, out int tw) && tw <= fakeBlueprint && _expected[DishWasher] == YardSaleRules.SellPrice(washer.PurchaseCost, tw, _percent) && _expected[DishWasher] < YardSaleRules.SellPrice(washer.PurchaseCost, null, _percent),
			"tracked " + (tracked.TryGetValue(DishWasher, out int tw2) ? tw2.ToString() : "none") + " fake " + fakeBlueprint);
		_expectedSum = _outside.Sum(o => _expected[o.kind]);
		// Host table and the client listener (the host is a player too).
		int received = YardSaleTags.Received;
		yield return new WaitForSecondsRealtime(0.8f);
		bool parsed = YardSaleRules.TryParseTable(YardSalePriceBroadcast.LastTable, out int pct, out Dictionary<int, int> table);
		Check("yard.host-table", parsed && pct == _percent && kinds.All(k => table.TryGetValue(k, out int p) ? p == _expected[k] : _expected[k] == 0), YardSalePriceBroadcast.LastTable);
		Check("yard.client-table", YardSaleTags.Received > received || YardSaleTags.LastPayload == YardSalePriceBroadcast.LastTable, "received " + received + "->" + YardSaleTags.Received + " last " + YardSaleTags.LastPayload);
		ExtrasOverlay.Tick();
		yield return null;
		foreach ((Entity e, int kind, Vector2Int tile) in _outside)
		{
			ApplianceView view = ViewAt(tile);
			string shown = view != null ? ExtrasLabel.For(view.transform, create: false, ExtrasLabel.TagObjectName)?.Shown : null;
			Check("yard.tag." + Name(kind), view != null && shown == YardSaleRules.TagText(_expected[kind]) && shown != "", "view=" + (view != null) + " shown=" + (shown ?? "-") + " want " + YardSaleRules.TagText(_expected[kind]));
		}
		ApplianceView insideView = ViewAt(inside.Value);
		Check("yard.no-tag-inside", insideView != null && string.IsNullOrEmpty(ExtrasLabel.For(insideView.transform, create: false, ExtrasLabel.TagObjectName)?.Shown), "inside view=" + (insideView != null));
		Vector3 focus = new Vector3((float)_outside.Average(o => o.tile.x), 0f, (float)_outside.Average(o => o.tile.y));
		yield return Capture("extras_yard_tags", focus, 4f, _outside.Select(o => o.tile).ToArray(), YardSaleTags.TagOffset, IsTagColour);
		// Hot switches: the module gate, then F1 "yard sale".
		QolGate.Extras = false;
		ExtrasOverlay.Tick();
		yield return null;
		Check("yard.gate-off-hides-tags", YardSaleTags.TaggedViews.Count == 0 && _outside.All(o => string.IsNullOrEmpty(TagShown(o.tile))), YardSaleTags.TaggedViews.Count + " tagged");
		QolGate.Extras = true;
		ExtrasOverlay.Tick();
		yield return null;
		Check("yard.gate-on-shows-tags", _outside.All(o => TagShown(o.tile) == YardSaleRules.TagText(_expected[o.kind])), string.Join(",", _outside.Select(o => TagShown(o.tile) ?? "-")));
		ExtrasSettings.YardSale?.Set(false);
		yield return new WaitForSecondsRealtime(0.8f);
		ExtrasOverlay.Tick();
		yield return null;
		bool emptyTable = YardSaleRules.TryParseTable(YardSalePriceBroadcast.LastTable, out _, out Dictionary<int, int> offTable) && offTable.Count == 0;
		Check("yard.setting-off-empty-table-no-tags", emptyTable && _outside.All(o => string.IsNullOrEmpty(TagShown(o.tile))), YardSalePriceBroadcast.LastTable);
		ExtrasSettings.YardSale?.Set(true);
		yield return new WaitForSecondsRealtime(0.8f);
		ExtrasOverlay.Tick();
		yield return null;
		Check("yard.setting-on-tags-back", _outside.All(o => TagShown(o.tile) == YardSaleRules.TagText(_expected[o.kind])), string.Join(",", _outside.Select(o => TagShown(o.tile) ?? "-")));
	}

	private string TagShown(Vector2Int tile)
	{
		ApplianceView v = ViewAt(tile);
		return v != null ? ExtrasLabel.For(v.transform, create: false, ExtrasLabel.TagObjectName)?.Shown : null;
	}

	/// <summary>A blueprint of <paramref name="kind"/> at <paramref name="price"/> seen by the tracker (the real query, minus the view requirement), then removed.</summary>
	private IEnumerator TrackFakeBlueprint(int kind, int price)
	{
		Dictionary<int, int> before = TrackedPrices();
		Entity bp = _em.CreateEntity(typeof(CApplianceBlueprint), typeof(CForSale));
		_em.SetComponentData(bp, new CApplianceBlueprint { Appliance = kind });
		_em.SetComponentData(bp, new CForSale { Price = price });
		int changed;
		using (EntityQuery blueprints = _em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale)))
		using (EntityQuery trackers = _em.CreateEntityQuery(YardSaleGame.TrackerQuery))
		{
			changed = YardSalePriceTracker.Track(_em, blueprints, trackers);
		}
		_em.DestroyEntity(bp);
		yield return null;
		Dictionary<int, int> after = TrackedPrices();
		if (!before.ContainsKey(kind))
		{
			_tracker = FindTracker(kind);
		}
		Check("yard.tracker-records-blueprint", after.TryGetValue(kind, out int p) && p == YardSaleRules.Track(before.TryGetValue(kind, out int b) ? b : (int?)null, price) && changed >= 0,
			"before " + (before.TryGetValue(kind, out int b2) ? b2.ToString() : "none") + " after " + (after.TryGetValue(kind, out int a2) ? a2.ToString() : "none") + " changed " + changed);
		// A dearer blueprint later never raises it.
		Entity bp2 = _em.CreateEntity(typeof(CApplianceBlueprint), typeof(CForSale));
		_em.SetComponentData(bp2, new CApplianceBlueprint { Appliance = kind });
		_em.SetComponentData(bp2, new CForSale { Price = price * 10 + 50 });
		using (EntityQuery blueprints = _em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale)))
		using (EntityQuery trackers = _em.CreateEntityQuery(YardSaleGame.TrackerQuery))
		{
			YardSalePriceTracker.Track(_em, blueprints, trackers);
		}
		_em.DestroyEntity(bp2);
		Dictionary<int, int> later = TrackedPrices();
		Check("yard.tracker-never-raises", later.TryGetValue(kind, out int l) && after.TryGetValue(kind, out int a3) && l == a3, "after " + (after.TryGetValue(kind, out int a4) ? a4 : -1) + " later " + (later.TryGetValue(kind, out int l2) ? l2 : -1));
		string[] types = _tracker == Entity.Null ? new string[0] : _em.GetComponentTypes(_tracker, Allocator.Temp).ToArray().Select(t => t.GetManagedType()?.FullName ?? "?").ToArray();
		Check("yard.tracker-vanilla-components-only", _tracker == Entity.Null || (_em.HasComponent<CApplianceInfo>(_tracker) && _em.HasComponent<CImmovable>(_tracker) && !types.Any(t => t.StartsWith("PlateUpQoL", StringComparison.Ordinal))), _tracker == Entity.Null ? "existing tracker" : string.Join(",", types));
	}

	private Dictionary<int, int> TrackedPrices()
	{
		using EntityQuery q = _em.CreateEntityQuery(YardSaleGame.TrackerQuery);
		return YardSaleGame.ReadTracked(q);
	}

	private Entity FindTracker(int kind)
	{
		using EntityQuery q = _em.CreateEntityQuery(YardSaleGame.TrackerQuery);
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			if (_em.GetComponentData<CApplianceInfo>(e).ID == kind)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	// ---------------------------------------------------------------- counters at night (bin outside, supply box inside)

	private IEnumerator CounterNight()
	{
		(Entity e, int kind, Vector2Int tile) bin = _outside.FirstOrDefault(o => o.kind == Bin);
		BinView binView = bin.e != Entity.Null ? ViewAt(bin.tile)?.GetComponentInChildren<BinView>(includeInactive: true) : null;
		if (binView == null)
		{
			Check("cu.bin-label", ok: false, "no Bin view outside");
		}
		else
		{
			CApplianceBin b = _em.HasComponent<CApplianceBin>(bin.e) ? _em.GetComponentData<CApplianceBin>(bin.e) : default(CApplianceBin);
			string want = CountUpRules.BinSpace(b.CurrentAmount, b.Capacity).ToString(CultureInfo.InvariantCulture);
			ExtrasOverlay.Tick();
			yield return null;
			string shown = ExtrasLabel.For(LabelParentOf(binView), create: false)?.Shown;
			Check("cu.bin-label", CountUpViews.TracksBin(binView) && shown == want, "tracked " + CountUpViews.TracksBin(binView) + " shown " + (shown ?? "-") + " want " + want + " (capacity " + b.Capacity + ", current " + b.CurrentAmount + ")");
			ExtrasSettings.CountBins?.Set(false);
			ExtrasOverlay.Tick();
			yield return null;
			Check("cu.bin-off-hides", string.IsNullOrEmpty(ExtrasLabel.For(LabelParentOf(binView), create: false)?.Shown), "");
			ExtrasSettings.CountBins?.Set(true);
			ExtrasOverlay.Tick();
		}
		Vector2Int? spot = InsideTile(away: _outside.Select(o => o.tile).Concat(new[] { Tile(_inside) }).ToList());
		if (spot == null)
		{
			Skip("cu.provider-label", "no free inside tile for the supply box");
			yield break;
		}
		Entity box = Entity.Null;
		yield return Spawn(BreadstickBox, spot.Value, e => box = e);
		yield return Frames(6);
		ApplianceView boxView = ViewAt(spot.Value);
		LimitedItemSourceView source = boxView != null ? boxView.GetComponentInChildren<LimitedItemSourceView>(includeInactive: true) : null;
		if (source == null)
		{
			Skip("cu.provider-label", "the Breadstick Box view has no LimitedItemSourceView (box view " + (boxView != null) + ")");
			yield break;
		}
		// Vanilla sends Amount 0 at night (boxes drawn empty): no count at night, the real count by day (CounterDay).
		ExtrasOverlay.Tick();
		yield return null;
		string night = ExtrasLabel.For(LabelParentOf(source), create: false)?.Shown;
		Check("cu.provider-night-hidden", CountUpViews.TracksProvider(source) && string.IsNullOrEmpty(night), "tracked " + CountUpViews.TracksProvider(source) + " shown " + (night ?? "-"));
		_box = box;
		_boxSpot = spot.Value;
		_boxSource = source;
	}

	/// <summary>Day: the supply box placed at night shows its real count (and switches with the gate).</summary>
	private IEnumerator CounterDay()
	{
		if (_box == Entity.Null || _boxSource == null)
		{
			yield break; // skipped at night (no tile / no view)
		}
		LimitedItemSourceView source = _boxSource;
		ExtrasOverlay.Tick();
		yield return Frames(3);
		CItemProvider provider = _em.Exists(_box) && _em.HasComponent<CItemProvider>(_box) ? _em.GetComponentData<CItemProvider>(_box) : default(CItemProvider);
		string label = ExtrasLabel.For(LabelParentOf(source), create: false)?.Shown;
		string expect = CountUpRules.ShowProvider(provider.Available, provider.Maximum, CountUpViews.HasColourblindLabel(source), colourblindAllowed: false) ? provider.Available.ToString(CultureInfo.InvariantCulture) : null;
		Check("cu.provider-label", CountUpViews.TracksProvider(source) && label == expect && expect != null, "shown " + (label ?? "-") + " want " + (expect ?? "-") + " (available " + provider.Available + "/" + provider.Maximum + ", colour-blind label " + CountUpViews.HasColourblindLabel(source) + ", daytime " + (Count(typeof(SIsDayTime)) > 0) + ")");
		yield return Capture("extras_counts_day", new Vector3(_boxSpot.x, 0f, _boxSpot.y), 3f, new[] { _boxSpot }, CountUpViews.ApplianceOffset, null);
		QolGate.Extras = false;
		ExtrasOverlay.Tick();
		yield return null;
		Check("cu.provider-gate-off-hides", string.IsNullOrEmpty(ExtrasLabel.For(LabelParentOf(source), create: false)?.Shown), "");
		QolGate.Extras = true;
		ExtrasOverlay.Tick();
		yield return null;
		Check("cu.provider-gate-on-shows", ExtrasLabel.For(LabelParentOf(source), create: false)?.Shown == expect, "");
	}

	private static Transform LabelParentOf(Component view)
	{
		ApplianceView a = view.GetComponentInParent<ApplianceView>();
		return a != null ? a.transform : view.transform;
	}

	// ---------------------------------------------------------------- start of day: the sale

	private int _moneyBefore;

	private IEnumerator StartDay()
	{
		int day = Day();
		_moneyBefore = Money();
		Info("start day " + day + " money " + _moneyBefore + " expected sale " + _expectedSum);
		float until = Time.realtimeSinceStartup + 60f;
		while (Count(typeof(SIsDayTime)) == 0 && Time.realtimeSinceStartup < until)
		{
			RemoveAll(typeof(CPreventStartDayPost));
			if (Count(typeof(StartNewDay.STriggerStartDay)) == 0)
			{
				_em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
			}
			ClosePopups();
			yield return new WaitForSecondsRealtime(0.5f);
		}
		yield return new WaitForSecondsRealtime(2f);
		ClosePopups();
		Info("day " + day + " -> " + Day() + " daytime=" + (Count(typeof(SIsDayTime)) > 0) + " money " + Money());
	}

	private void YardDay()
	{
		Check("setup.day-started", Count(typeof(SIsDayTime)) > 0, "day " + Day());
		if (_outside.Count == 0)
		{
			Skip("yard.sold", "no outside appliances were placed");
			return;
		}
		YardSaleSellSystem.Sale s = YardSaleSellSystem.Last;
		Check("yard.sold", s.Count == _outside.Count(o => _expected[o.kind] > 0) && s.Sum == _expectedSum && s.Day == Day(), "sold " + s.Count + " of " + s.Marked + " for " + s.Sum + " (want " + _expectedSum + ") day " + s.Day + "/" + Day());
		int money = Money();
		Check("yard.money-paid", money - _moneyBefore >= _expectedSum && _expectedSum > 0, "money " + _moneyBefore + " -> " + money + " (+" + (money - _moneyBefore) + ", sale " + _expectedSum + ")");
		Check("yard.vanilla-deleted", _outside.All(o => !_em.Exists(o.e) || !_em.HasComponent<CAppliance>(o.e)) && _em.Exists(_inside), "inside kept " + _em.Exists(_inside));
		int recorded = 0;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CMoneyTrackRecord)))
		using (NativeArray<CMoneyTrackRecord> records = q.ToComponentDataArray<CMoneyTrackRecord>(Allocator.Temp))
		{
			foreach (CMoneyTrackRecord r in records)
			{
				if (r.Day != Day())
				{
					continue;
				}
				for (int i = 0; i < r.Identifiers.Count && i < r.Amounts.Count; i++)
				{
					if (r.Identifiers[i] == YardSaleRules.MoneyRowId)
					{
						recorded += r.Amounts[i];
					}
				}
			}
		}
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CMoneyTrackEvent)))
		using (NativeArray<CMoneyTrackEvent> events = q.ToComponentDataArray<CMoneyTrackEvent>(Allocator.Temp))
		{
			foreach (CMoneyTrackEvent ev in events)
			{
				if (ev.Identifier == YardSaleRules.MoneyRowId && recorded == 0)
				{
					recorded += ev.Amount;
				}
			}
		}
		Check("yard.money-row-recorded", recorded == _expectedSum, "bin row " + recorded + " want " + _expectedSum);
		Check("yard.row-rename-rule", YardSaleRowPatch.Rename(GameData.Main.Get<Appliance>(Bin).Name) == QolText.T("extras.yardSale.row") && YardSaleRowPatch.Rename("Other row") == "Other row",
			GameData.Main.Get<Appliance>(Bin).Name + " -> " + YardSaleRowPatch.Rename(GameData.Main.Get<Appliance>(Bin).Name));
	}

	// ---------------------------------------------------------------- put it back + portion counter, day

	private PlayerView _view;

	private Entity _chef;

	private bool _hooksSet;

	private (Vector2Int spot, Vector2Int stand)? _pbPlace;

	private Entity _pbCounter;

	/// <summary>Night: the countertop the day's put-back cases use, on a free tile next to the chef (appliances are placed at night).</summary>
	private IEnumerator PreparePutBack()
	{
		if (!QolGate.Builder)
		{
			yield break;
		}
		List<PlayerView> locals = LocalPlayers.Local();
		_view = locals.Count > 0 ? locals[0] : null;
		if (_view == null)
		{
			yield break;
		}
		_pbPlace = SpotNearChef();
		if (_pbPlace != null)
		{
			yield return Spawn(Countertop, _pbPlace.Value.spot, e => _pbCounter = e);
			yield return Frames(4);
			Info("put-back counter at " + _pbPlace.Value.spot + " stand " + _pbPlace.Value.stand);
		}
	}

	private IEnumerator PutBackDay()
	{
		if (!QolGate.Builder)
		{
			Skip("pb.*", "the Builder module (QoL pointer) is off: no grab presses aimed by the pointer");
			yield break;
		}
		List<PlayerView> locals = LocalPlayers.Local();
		_view = locals.Count > 0 ? locals[0] : null;
		_chef = _view != null ? PlayerEntity(LocalPlayers.PlayerId(_view)) : Entity.Null;
		Check("pb.setup.chef", _chef != Entity.Null && _em.Exists(_chef), "local players " + locals.Count);
		if (_chef == Entity.Null)
		{
			yield break;
		}
		Item dish = SplitDish(out string coverage);
		Info("splittable coverage: " + coverage);
		if (dish == null)
		{
			Check("pb.setup.dish", ok: false, "no splittable dish with a portion view");
			yield break;
		}
		int portion = dish.SplitSubItem.ID;
		Info("test dish " + dish.name + "#" + dish.ID + " portion " + Name(portion) + " split " + dish.SplitCount);
		Entity counter = _pbCounter;
		Check("pb.setup.counter", _pbPlace != null && counter != Entity.Null && _em.Exists(counter) && _em.HasComponent<CItemHolder>(counter), "spot " + (_pbPlace?.spot.ToString() ?? "none"));
		if (_pbPlace == null || counter == Entity.Null || !_em.Exists(counter))
		{
			yield break;
		}
		(Vector2Int spot, Vector2Int stand)? place = _pbPlace;
		SetPointerHooks();
		yield return PointerSelfTest.Teleport(_view, place.Value.stand);
		LocalPointer.TestGround = new Vector3(place.Value.spot.x, 0f, place.Value.spot.y);
		LocalPointer.TestTop = LocalPointer.TestGround;
		yield return new WaitForSecondsRealtime(0.6f);
		Entity source = PutInto(counter, dish.ID);
		int total = _em.GetComponentData<CSplittableItem>(source).TotalCount;
		SetRemaining(source, Math.Max(1, total - 2));
		// 1. Put back with the item swap on: the portion goes in, nothing is swapped.
		ItemSwapSettings.TestEnabled = true;
		yield return Case("pb.put-back", counter, source, portion, expectBack: true, null);
		yield return Frames(3);
		yield return PortionLabel(source, dish, place.Value.spot);
		// 2. Refused cases (swap off so the left-click swap cannot hide a wrong outcome).
		ItemSwapSettings.TestEnabled = false;
		SetRemaining(source, total);
		yield return Case("pb.refuse.full", counter, source, portion, expectBack: false, "full");
		SetRemaining(source, Math.Max(1, total - 2));
		int other = OtherItem(portion);
		yield return Case("pb.refuse.other-item", counter, source, other, expectBack: false, "other item");
		QolGate.Extras = false;
		yield return Case("pb.module-off", counter, source, portion, expectBack: false, null);
		QolGate.Extras = true;
		ExtrasSettings.PutBack?.Set(false);
		yield return Case("pb.setting-off", counter, source, portion, expectBack: false, null);
		ExtrasSettings.PutBack?.Set(true);
		// A portion being processed (vanilla CItemUndergoingProcess, cleared only at night) is refused.
		yield return Case("pb.refuse.processing", counter, source, portion, expectBack: false, "portion changed",
			hand => _em.AddComponentData(hand, new CItemUndergoingProcess { Process = 1, Progress = 0.5f }));
		yield return MergingCase(counter);
		ClearHand();
		ItemSwapSettings.TestEnabled = null;
		RestorePointerHooks();
	}

	/// <summary>One grab press with <paramref name="handItem"/> in the hand at the counter holding <paramref name="source"/>.</summary>
	private IEnumerator Case(string name, Entity counter, Entity source, int handItem, bool expectBack, string reason, Action<Entity> prepareHand = null)
	{
		ClearHand();
		EntityContext ctx = new EntityContext(_em);
		Entity hand = ctx.CreateItem(handItem);
		ctx.UpdateHolder(hand, _chef);
		prepareHand?.Invoke(hand);
		yield return Frames(3);
		int before = Remaining(source);
		int items = ItemCount();
		int count = PutBackInteraction.PutBackCount;
		int swaps = ItemSwapSystem.SwapCount;
		PutBackInteraction.LastRefusal = null;
		yield return PressGrab();
		int after = Remaining(source);
		Entity inHand = Held(_chef);
		Entity inSlot = Held(counter);
		string detail = "remaining " + before + "->" + after + " items " + items + "->" + ItemCount() + " hand " + ItemName(inHand) + " slot " + ItemName(inSlot) + " put backs +" + (PutBackInteraction.PutBackCount - count) + " swaps +" + (ItemSwapSystem.SwapCount - swaps) + " refusal " + (PutBackInteraction.LastRefusal ?? "-");
		if (expectBack)
		{
			Check(name, after == before + 1 && inHand == Entity.Null && !_em.Exists(hand) && inSlot == source && ItemCount() == items - 1 && PutBackInteraction.PutBackCount == count + 1 && ItemSwapSystem.SwapCount == swaps, detail);
		}
		else
		{
			Check(name, after == before && inHand == hand && inSlot == source && PutBackInteraction.PutBackCount == count && (reason == null || PutBackInteraction.LastRefusal == reason), detail);
		}
	}

	/// <summary>
	/// A pot that vanilla can merge portions back into (AllowSplitMerging, Beans preferred): with put back on, one grab with a portion
	/// must give exactly one outcome (+1, hand empty, one item fewer), whichever system takes it - never both.
	/// </summary>
	private IEnumerator MergingCase(Entity counter)
	{
		Item pot = GameData.Main.Get<Item>().Where(i => i != null && i.AllowSplitMerging && !i.SplitByComponents && i.SplitSubItem != null && i.SplitCount > 1 && i.SplitCount < PutBackRules.EndlessTotal)
			.OrderBy(i => i.ID == MergingSplit ? 0 : 1).FirstOrDefault();
		if (pot == null)
		{
			Check("pb.merging-dish-single", ok: false, "no item with AllowSplitMerging and a portion");
			yield break;
		}
		Entity source = PutInto(counter, pot.ID);
		int total = _em.GetComponentData<CSplittableItem>(source).TotalCount;
		SetRemaining(source, Math.Max(1, total - 2));
		ClearHand();
		EntityContext ctx = new EntityContext(_em);
		Entity hand = ctx.CreateItem(pot.SplitSubItem.ID);
		ctx.UpdateHolder(hand, _chef);
		yield return Frames(3);
		int before = Remaining(source);
		int items = ItemCount();
		int count = PutBackInteraction.PutBackCount;
		yield return PressGrab();
		yield return Frames(2);
		int after = Remaining(source);
		Entity inHand = Held(_chef);
		Entity inSlot = Held(counter);
		Check("pb.merging-dish-single", after == before + 1 && inHand == Entity.Null && !_em.Exists(hand) && inSlot == source && ItemCount() == items - 1,
			pot.name + ": remaining " + before + "->" + after + " items " + items + "->" + ItemCount() + " hand " + ItemName(inHand) + " slot " + ItemName(inSlot) + " put backs +" + (PutBackInteraction.PutBackCount - count) + " refusal " + (PutBackInteraction.LastRefusal ?? "-"));
	}

	private IEnumerator PortionLabel(Entity source, Item dish, Vector2Int spot)
	{
		ItemView view = ItemViewOf(dish.ID, spot);
		if (view == null)
		{
			Check("cu.split-label", ok: false, "no item view of " + dish.name);
			yield break;
		}
		CSplittableItem split = _em.GetComponentData<CSplittableItem>(source);
		bool lastStays = dish.SplitDepletedItems != null && dish.SplitDepletedItems.Any(x => x != null && x.ID == split.SubItem);
		string want = CountUpRules.SplitLabel(split.RemainingCount, split.TotalCount, lastStays, hideInfinite: false);
		string vanilla = CountUpViews.VanillaIcons(view) ?? "";
		string text = CountUpViews.IconText(view);
		Check("cu.split-label", CountUpViews.TracksSplit(view) && text == CountUpRules.ItemText(vanilla, want), "text '" + text + "' want '" + CountUpRules.ItemText(vanilla, want) + "' (remaining " + split.RemainingCount + "/" + split.TotalCount + ", last stays " + lastStays + ")");
		yield return Capture("extras_portions", new Vector3(spot.x, 0f, spot.y), 2.5f, new Vector2Int[0], Vector3.zero, null);
		ExtrasSettings.CountSplits?.Set(false);
		ExtrasOverlay.Tick();
		yield return null;
		Check("cu.split-off-vanilla-text", CountUpViews.IconText(view) == vanilla, "'" + CountUpViews.IconText(view) + "' vanilla '" + vanilla + "'");
		ExtrasSettings.CountSplits?.Set(true);
		QolGate.Extras = false;
		ExtrasOverlay.Tick();
		yield return null;
		Check("cu.split-gate-off-vanilla-text", CountUpViews.IconText(view) == vanilla, "'" + CountUpViews.IconText(view) + "'");
		QolGate.Extras = true;
		ExtrasOverlay.Tick();
		yield return null;
		Check("cu.split-gate-on-count-back", CountUpViews.IconText(view) == CountUpRules.ItemText(vanilla, want), "'" + CountUpViews.IconText(view) + "'");
	}

	private ItemView ItemViewOf(int itemId, Vector2Int near)
	{
		ItemView best = null;
		float bestD = 1.5f;
		foreach (ItemView v in UnityEngine.Object.FindObjectsOfType<ItemView>())
		{
			if (CountUpViews.ItemIdOf(v) != itemId)
			{
				continue;
			}
			Vector3 p = v.transform.position;
			float d = Vector2.Distance(new Vector2(p.x, p.z), near);
			if (d < bestD)
			{
				bestD = d;
				best = v;
			}
		}
		return best;
	}

	/// <summary>The preferred splittable dish if its prefab has a portion view, else the first covered explicit split.</summary>
	private static Item SplitDish(out string coverage)
	{
		List<Item> splittable = GameData.Main.Get<Item>().Where(i => i != null && i.SplitSubItem != null && i.SplitCount > 1 && i.SplitCount < PutBackRules.EndlessTotal).ToList();
		List<Item> covered = splittable.Where(i => i.Prefab != null && i.Prefab.GetComponentsInChildren<SplittableItemView>(includeInactive: true).Length > 0).ToList();
		coverage = covered.Count + " of " + splittable.Count + " splittable items have a portion view; without: " + string.Join(", ", splittable.Except(covered).Take(20).Select(i => i.name));
		Item preferred = covered.FirstOrDefault(i => i.ID == PreferredSplit);
		return preferred ?? covered.FirstOrDefault(i => !i.SplitByComponents && !i.AllowSplitMerging);
	}

	private static int OtherItem(int portion)
	{
		Item other = GameData.Main.Get<Item>().FirstOrDefault(i => i != null && i.ID != portion && i.name == "Tomato") ?? GameData.Main.Get<Item>().First(i => i != null && i.ID != portion && i.SplitSubItem == null && i.Prefab != null);
		return other.ID;
	}

	private Entity PutInto(Entity holder, int itemId)
	{
		Entity own = Held(holder);
		if (own != Entity.Null)
		{
			_em.SetComponentData(holder, default(CItemHolder));
			_em.DestroyEntity(own);
		}
		EntityContext ctx = new EntityContext(_em);
		Entity item = ctx.CreateItem(itemId);
		ctx.UpdateHolder(item, holder);
		return item;
	}

	private void SetRemaining(Entity item, int remaining)
	{
		CSplittableItem s = _em.GetComponentData<CSplittableItem>(item);
		s.RemainingCount = remaining;
		_em.SetComponentData(item, s);
	}

	private int Remaining(Entity item) => item != Entity.Null && _em.Exists(item) && _em.HasComponent<CSplittableItem>(item) ? _em.GetComponentData<CSplittableItem>(item).RemainingCount : -1;

	private void ClearHand()
	{
		Entity h = Held(_chef);
		if (h != Entity.Null)
		{
			_em.SetComponentData(_chef, default(CItemHolder));
			if (_em.Exists(h))
			{
				_em.DestroyEntity(h);
			}
		}
	}

	private (Vector2Int spot, Vector2Int stand)? SpotNearChef()
	{
		Vector2Int c = PointerSelfTest.Tile(LocalPlayers.Position(_view));
		List<Vector2Int> candidates = new List<Vector2Int>();
		for (int dx = -10; dx <= 10; dx++)
		{
			for (int dz = -10; dz <= 10; dz++)
			{
				candidates.Add(new Vector2Int(c.x + dx, c.y + dz));
			}
		}
		foreach (Vector2Int t in candidates.OrderBy(t => (t - c).sqrMagnitude))
		{
			if (!Floor(t))
			{
				continue;
			}
			foreach (Vector2Int d in new[] { Vector2Int.down, Vector2Int.up, Vector2Int.left, Vector2Int.right })
			{
				Vector2Int stand = t + d;
				if (Floor(stand) && PointerReach.VanillaCanReach(_tiles, stand.x, stand.y, t.x, t.y))
				{
					return (t, stand);
				}
			}
		}
		return null;
	}

	private bool Floor(Vector2Int t)
	{
		return PointerSelfTest.Free(_tiles, t) && _tiles.IsSuitableEmptyTile(new IntVector3(t.x, 0, t.y), allow_oob: false, allow_outside: false, allow_features: false) && Vector2.Distance(new Vector2(_door.x, _door.z), t) >= 2.5f;
	}

	private void SetPointerHooks()
	{
		_hooksSet = true;
		LocalPointer.TestForceKeyboard = true;
		PointerOptions.TestFacing = true;
		PointerOptions.TestArm = 1;
		PointerInteractionSystem.TestNoFeedback = true;
	}

	private void RestorePointerHooks()
	{
		if (!_hooksSet)
		{
			return;
		}
		_hooksSet = false;
		LocalPointer.TestForceKeyboard = false;
		LocalPointer.TestGround = null;
		LocalPointer.TestTop = null;
		PointerOptions.TestFacing = null;
		PointerOptions.TestArm = null;
		PointerInteractionSystem.TestNoFeedback = false;
		ItemSwapSettings.TestEnabled = null;
	}

	private static IEnumerator PressGrab()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
		{
			yield break;
		}
		InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.P));
		for (int i = 0; i < 4; i++)
		{
			yield return null;
		}
		InputSystem.QueueStateEvent(keyboard, new KeyboardState());
		yield return new WaitForSecondsRealtime(0.8f);
	}

	// ---------------------------------------------------------------- end of day 1: the popup row

	private IEnumerator EndOfDayRow()
	{
		if (_expectedSum <= 0)
		{
			Skip("row.yard-sale-in-popup", "nothing was sold");
			yield break;
		}
		int renamed = YardSaleRowPatch.Renamed;
		int removed = 0;
		for (int i = 0; i < 3; i++)
		{
			removed += DestroyAll(typeof(CScheduledCustomer));
			yield return null;
		}
		RemoveCustomers();
		if (Count(typeof(STime)) == 1)
		{
			STime time = GetSingleton<STime>();
			time.TimeOfDayUnbounded = 0.995f;
			time.TimeOfDay = 0.995f;
			time.SecondsSinceDayBegan = 0.995f * time.DayLength;
			SetSingleton(time);
		}
		Info("closing time forced, scheduled customers removed " + removed);
		EndOfDayPopupView popup = null;
		float until = Time.realtimeSinceStartup + 90f;
		while (popup == null && Time.realtimeSinceStartup < until)
		{
			RemoveCustomers();
			popup = UnityEngine.Object.FindObjectsOfType<EndOfDayPopupView>().FirstOrDefault(p => p.gameObject.activeInHierarchy);
			yield return new WaitForSecondsRealtime(0.5f);
		}
		if (popup == null)
		{
			Skip("row.yard-sale-in-popup", "no end-of-day popup within 90 s (day " + Day() + ", night " + (Count(typeof(SIsNightTime)) > 0) + ")");
			yield break;
		}
		yield return new WaitForSecondsRealtime(1.5f);
		string row = QolText.T("extras.yardSale.row");
		string bin = GameData.Main.Get<Appliance>(Bin).Name;
		List<string> texts = popup.GetComponentsInChildren<TMP_Text>(includeInactive: true).Select(t => t.text ?? "").ToList();
		bool hasRow = texts.Any(t => t.Contains(row));
		bool hasBin = texts.Any(t => t == bin);
		Check("row.yard-sale-in-popup", hasRow && !hasBin && YardSaleRowPatch.Renamed > renamed, "row '" + row + "' found " + hasRow + ", bin row '" + bin + "' found " + hasBin + ", renamed +" + (YardSaleRowPatch.Renamed - renamed));
		yield return CaptureScreen("extras_day_end_popup");
	}

	// ---------------------------------------------------------------- cleanup

	private IEnumerator Cleanup()
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		int removed = 0;
		foreach (Entity e in _spawned)
		{
			if (e != Entity.Null && _em.Exists(e) && _em.HasComponent<CAppliance>(e))
			{
				if (_em.HasComponent<CPosition>(e))
				{
					IntVector3 at = _em.GetComponentData<CPosition>(e).Position;
					if (_tiles.GetOccupant(at) == e)
					{
						_tiles.SetOccupant(at, Entity.Null);
					}
				}
				_em.DestroyEntity(e);
				removed++;
			}
		}
		_spawned.Clear();
		if (_tracker != Entity.Null && _em.Exists(_tracker))
		{
			_em.DestroyEntity(_tracker);
		}
		yield return Frames(4);
		Info("removed " + removed + " test appliance(s) and the test price tracker");
		Check("cleanup.pointer-hooks", !LocalPointer.TestForceKeyboard && LocalPointer.TestGround == null && ItemSwapSettings.TestEnabled == null, "");
	}

	// ---------------------------------------------------------------- tiles / spawning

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

	private bool FreeTile(Vector2Int t)
	{
		IntVector3 p = new IntVector3(t.x, 0, t.y);
		return _tiles.GetPrimaryOccupant(p) == Entity.Null && _tiles.GetOccupant(p) == Entity.Null;
	}

	/// <summary>Free outside tiles where vanilla deletes appliances (LayoutHelpers.IsOutsidePlayable), apart from each other and the door.</summary>
	private List<Vector2Int> OutsideTiles(int wanted)
	{
		List<Vector2Int> found = new List<Vector2Int>();
		if (_layout.Count == 0)
		{
			return found;
		}
		int minX = _layout.Keys.Min(k => k.x) - 8;
		int maxX = _layout.Keys.Max(k => k.x) + 8;
		int minZ = _layout.Keys.Min(k => k.z) - 8;
		int maxZ = _layout.Keys.Max(k => k.z) + 8;
		Vector2 door = new Vector2(_door.x, _door.z);
		List<Vector2Int> all = new List<Vector2Int>();
		for (int x = minX; x <= maxX; x++)
		{
			for (int z = minZ; z <= maxZ; z++)
			{
				all.Add(new Vector2Int(x, z));
			}
		}
		foreach (Vector2Int t in all.OrderBy(t => Vector2.Distance(door, t)))
		{
			if (found.Count >= wanted)
			{
				break;
			}
			IntVector3 p = new IntVector3(t.x, 0, t.y);
			if (Vector2.Distance(door, t) < 2.5f || !FreeTile(t) || !_tiles.IsSuitableEmptyTile(p, allow_oob: false, allow_outside: true, allow_features: false) || !LayoutHelpers.IsOutsidePlayable(_tiles.GetTile(p).Type))
			{
				continue;
			}
			if (found.Any(f => Mathf.Abs(f.x - t.x) + Mathf.Abs(f.y - t.y) < 2))
			{
				continue;
			}
			found.Add(t);
		}
		return found;
	}

	private Vector2Int? InsideTile(List<Vector2Int> away)
	{
		foreach (KeyValuePair<(int x, int z), CLayoutRoomTile> kv in _layout.OrderBy(k => k.Key.x * 1000 + k.Key.z))
		{
			Vector2Int t = new Vector2Int(kv.Key.x, kv.Key.z);
			if (kv.Value.RoomID == 0 || !LayoutHelpers.IsInside(kv.Value.Type) || !FreeTile(t) || Vector2.Distance(new Vector2(_door.x, _door.z), t) < 2.5f || away.Any(a => Mathf.Abs(a.x - t.x) + Mathf.Abs(a.y - t.y) < 2))
			{
				continue;
			}
			return t;
		}
		return null;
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

	private Vector2Int Tile(Entity e)
	{
		if (e == Entity.Null || !_em.Exists(e) || !_em.HasComponent<CPosition>(e))
		{
			return new Vector2Int(int.MinValue / 2, int.MinValue / 2);
		}
		Vector3 p = _em.GetComponentData<CPosition>(e).Position;
		return new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
	}

	private ApplianceView ViewAt(Vector2Int t)
	{
		foreach (ApplianceView v in UnityEngine.Object.FindObjectsOfType<ApplianceView>())
		{
			if (v.IsBeingDestroyed)
			{
				continue;
			}
			Vector3 p = v.transform.position;
			if (Mathf.Abs(p.x - t.x) < 0.2f && Mathf.Abs(p.z - t.y) < 0.2f)
			{
				return v;
			}
		}
		return null;
	}

	// ---------------------------------------------------------------- small ECS helpers

	private Entity Held(Entity holder) => holder != Entity.Null && _em.Exists(holder) && _em.HasComponent<CItemHolder>(holder) ? _em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;

	private string ItemName(Entity e) => e == Entity.Null ? "-" : _em.Exists(e) && _em.HasComponent<CItem>(e) ? Name(_em.GetComponentData<CItem>(e).ID) : e.ToString();

	private static string Name(int id)
	{
		return GameData.Main.TryGet<GameDataObject>(id, out GameDataObject g, warn_if_fail: false) ? g.name : "#" + id;
	}

	private int ItemCount() => Count(typeof(CItem));

	private int Count(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		return q.CalculateEntityCount();
	}

	private T GetSingleton<T>() where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(T));
		return q.GetSingleton<T>();
	}

	private void SetSingleton<T>(T value) where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(T));
		q.SetSingleton(value);
	}

	private int Money() => Count(typeof(SMoney)) == 1 ? GetSingleton<SMoney>().Amount : -1;

	private int Day() => Count(typeof(SDay)) == 1 ? GetSingleton<SDay>().Day : -1;

	private int DestroyAll(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		int n = q.CalculateEntityCount();
		_em.DestroyEntity(q);
		return n;
	}

	private void RemoveAll(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		_em.RemoveComponent(q, component);
	}

	private void RemoveCustomers()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CCustomerGroup));
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity g in all)
		{
			if (_em.HasComponent<CGroupMember>(g))
			{
				foreach (CGroupMember m in _em.GetBuffer<CGroupMember>(g).ToNativeArray(Allocator.Temp))
				{
					if (_em.Exists(m.Customer))
					{
						_em.DestroyEntity(m.Customer);
					}
				}
			}
			_em.DestroyEntity(g);
		}
	}

	/// <summary>Accepts generic choice popups and dismisses the others (not the end-of-day popup: that one is read by the row check).</summary>
	private void ClosePopups()
	{
		try
		{
			using EntityQuery q = _em.CreateEntityQuery(typeof(CPopup));
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				if (_em.HasComponent<CGenericChoicePopup>(e))
				{
					CGenericChoicePopup c = _em.GetComponentData<CGenericChoicePopup>(e);
					if (c.Decision == GenericChoiceDecision.None)
					{
						c.Decision = GenericChoiceDecision.Accept;
						_em.SetComponentData(e, c);
					}
				}
			}
			using EntityQuery cards = _em.CreateEntityQuery(typeof(CUnlockSelectPopup));
			using NativeArray<Entity> popups = cards.ToEntityArray(Allocator.Temp);
			foreach (Entity e in popups)
			{
				if (!_em.HasComponent<CUnlockSelectPopupResult>(e) && _em.HasComponent<CUnlockSelectPopupOption>(e))
				{
					DynamicBuffer<CUnlockSelectPopupOption> options = _em.GetBuffer<CUnlockSelectPopupOption>(e);
					if (options.Length > 0)
					{
						_em.AddComponentData(e, new CUnlockSelectPopupResult { Selection = options[0].Entity });
					}
				}
			}
		}
		catch (Exception ex)
		{
			Info("close popups failed: " + ex.Message);
		}
	}

	private Entity PlayerEntity(int playerId)
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CPlayer));
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			if (_em.GetComponentData<CPlayer>(e).ID == playerId)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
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

	private static bool IsTagColour(Color c) => c.r > 0.75f && c.g > 0.6f && c.b < 0.45f;

	/// <summary>
	/// Renders the scene from above <paramref name="focus"/> into result/<paramref name="name"/>.png; with <paramref name="colour"/>,
	/// checks that the label above each tile (+ <paramref name="offset"/>) shows that colour in the picture.
	/// </summary>
	private IEnumerator Capture(string name, Vector3 focus, float spread, Vector2Int[] tiles, Vector3 offset, Func<Color, bool> colour)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		if (main == null)
		{
			Skip("shot." + name, "no main camera");
			yield break;
		}
		GameObject go = new GameObject("extras self-test camera");
		RenderTexture rt = new RenderTexture(1280, 720, 24);
		Texture2D texture = null;
		try
		{
			Camera camera = go.AddComponent<Camera>();
			camera.CopyFrom(main);
			camera.orthographic = false;
			camera.fieldOfView = 45f;
			camera.nearClipPlane = 0.3f;
			camera.farClipPlane = 300f;
			camera.transform.position = focus + new Vector3(0f, spread * 2.2f, -spread * 0.9f);
			camera.transform.LookAt(focus);
			camera.rect = new Rect(0f, 0f, 1f, 1f);
			camera.aspect = (float)rt.width / rt.height;
			camera.targetTexture = rt;
			camera.Render();
			RenderTexture.active = rt;
			texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, mipChain: false);
			texture.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
			texture.Apply();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), texture.EncodeToPNG());
			Info("screenshot " + name + ".png focus " + focus + " spread " + spread);
			if (colour != null)
			{
				foreach (Vector2Int t in tiles)
				{
					Vector3 sp = camera.WorldToScreenPoint(new Vector3(t.x, 0f, t.y) + offset);
					int hits = 0;
					for (int dx = -40; dx <= 40; dx += 2)
					{
						for (int dy = -20; dy <= 20; dy += 2)
						{
							int x = (int)sp.x + dx;
							int y = (int)sp.y + dy;
							if (x >= 0 && y >= 0 && x < rt.width && y < rt.height && colour(texture.GetPixel(x, y)))
							{
								hits++;
							}
						}
					}
					Check("shot." + name + ".label-pixels." + t.x + "_" + t.y, sp.z > 0f && hits >= 3, hits + " label-coloured pixels around " + sp.ToString("F0"));
				}
			}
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
			if (texture != null)
			{
				UnityEngine.Object.Destroy(texture);
			}
		}
	}

	/// <summary>The whole screen as the player sees it (UI popups included).</summary>
	private IEnumerator CaptureScreen(string name)
	{
		yield return new WaitForEndOfFrame();
		Texture2D tex = null;
		try
		{
			tex = ScreenCapture.CaptureScreenshotAsTexture();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
			Info("screenshot " + name + ".png (screen)");
		}
		catch (Exception ex)
		{
			Info("screen capture failed: " + ex.Message);
		}
		finally
		{
			if (tex != null)
			{
				UnityEngine.Object.Destroy(tex);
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
