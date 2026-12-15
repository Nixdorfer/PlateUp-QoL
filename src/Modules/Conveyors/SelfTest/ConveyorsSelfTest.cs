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
using PlateUpQoL.Conveyors.Ecs;
using PlateUpQoL.Conveyors.Gdo;
using PlateUpQoL.Conveyors.Logic;
using PlateUpQoL.Conveyors.UI;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Interact;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace PlateUpQoL.Conveyors.SelfTest;

/// <summary>
/// In-game self-test of the conveyors module (WP12), inert unless the game is started with <c>--qol-conveyors-selftest</c>
/// (<c>--qol-conveyors-selftest-quit</c> quits afterwards, <c>--qol-conveyors-selftest-out=DIR</c> sets the result folder).
/// <list type="bullet">
/// <item>title: mono.* (the pure rules on Mono), gdo.* (the smart corner in game data: properties, shop, upgrades, names in four
/// languages, swap rule, grafted prefab + stripe, offscreen picture), gate.shop (module off = out of the shop / upgrade lists);</item>
/// <item>own start: title → HQ → random restaurant night 0 (a new run; run.sh restores the saves), then on test appliances
/// (smart grabber, corner grabber, smart corner, counters) on free indoor tiles: ping.* (the router picks "conv", not for other
/// appliances, not with the module off), state.*, apply.* (filter / clear / 12 directions / refusals, views without exceptions,
/// the clear view fix), func.* (with the night automation lock lifted for the test appliances only: a filter stops other items,
/// lets its item through, a cleared smart grabber takes anything, a corner pushes where the bubble said), ui.* (the real windows
/// opened through the ping listener path, clicks, OK through conv.set and the net channel, offscreen PNGs), save.* (the QoL save
/// swap hooks called directly: stored as a corner grabber, restored after; side file in the result folder), cleanup.*.</item>
/// </list>
/// Writes PASS / FAIL / SKIP / INFO lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class ConveyorsSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-conveyors-selftest";

	internal const string QuitArgument = "--qol-conveyors-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-conveyors-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp12/result";

	private const int Countertop = -1248669347;

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static ConveyorsSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private Dictionary<(int x, int z), CLayoutRoomTile> _layout;

	private Vector3 _door;

	private readonly List<Entity> _spawned = new List<Entity>();

	private readonly List<Entity> _items = new List<Entity>();

	private int _appliancesBefore;

	private int _exceptions;

	private readonly List<string> _exceptionTexts = new List<string>();

	private static void Log(object m) => Debug.Log("[QoL/Conveyors] " + m);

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
		Log("conveyors self-test armed");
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
		if (_runnerStarted)
		{
			Log("self-test runner was destroyed, restarting it");
		}
		GameObject go = new GameObject("QoL conveyors self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<ConveyorsSelfTest>();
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

	private void OnLog(string condition, string stackTrace, LogType type)
	{
		if (type == LogType.Exception || (type == LogType.Error && (condition.Contains("KeyNotFound") || condition.Contains("ConveyItemsView"))))
		{
			_exceptions++;
			if (_exceptionTexts.Count < 5)
			{
				_exceptionTexts.Add(condition.Length > 160 ? condition.Substring(0, 160) : condition);
			}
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

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL conveyors self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		Application.logMessageReceived += OnLog;
		bool gate = QolGate.Conveyors;
		bool relevant = Core.Settings.Registry.ConveyorsSettings.RelevantOnly?.Value ?? true;
		Core.Settings.Registry.ConveyorsSettings.RelevantOnly?.Set(true);
		string sidecar = QolGdoSaveSwap.SidecarOverride;
		QolGdoSaveSwap.SidecarOverride = Path.Combine(OutDir, "gdo-swap.json");
		QolPingRouter.TestForceKeyboard = true;
		yield return Guarded(TitleChecks());
		yield return StartRun();
		yield return Guarded(Run());
		QolGate.Conveyors = gate;
		Core.Settings.Registry.ConveyorsSettings.RelevantOnly?.Set(relevant);
		yield return CleanupChecks();
		QolGdoSaveSwap.SidecarOverride = sidecar;
		QolPingRouter.TestForceKeyboard = false;
		Application.logMessageReceived -= OnLog;
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private IEnumerator Guarded(IEnumerator body)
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
				Check("selftest.exception", ok: false, ex.ToString());
				break;
			}
			yield return current;
		}
	}

	// ---------------------------------------------------------------- title checks

	private IEnumerator TitleChecks()
	{
		int pass = 0;
		int fail = 0;
		try
		{
			ConveyorRuleChecks.Run(delegate(string name, bool ok, string detail)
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
		Check("mono.offline-checks", fail == 0 && pass >= 60, pass + " passed, " + fail + " failed on " + Environment.Version);
		GameData data = GameData.Main;
		bool have = data.TryGet<Appliance>(SmartCornerAppliance.FixedId, out Appliance mine, warn_if_fail: false);
		Check("gdo.registered", have && ConveyorsModule.SmartCornerId == SmartCornerAppliance.FixedId, "id " + ConveyorsModule.SmartCornerId);
		if (!have)
		{
			yield break;
		}
		CConveyPushItems push = mine.Properties.OfType<CConveyPushItems>().FirstOrDefault();
		bool rot = mine.Properties.OfType<CConveyPushRotatable>().Any();
		bool holder = mine.Properties.OfType<CItemHolder>().Any();
		bool cool = mine.Properties.OfType<CConveyCooldown>().Any();
		Check("gdo.properties", push.Push && push.Grab && push.GrabSpecificType && push.SpecificType == 0 && push.Delay > 0f && rot && holder && cool, "push " + push.Push + "/" + push.Grab + "/" + push.GrabSpecificType + " delay " + push.Delay + " rot " + rot + " holder " + holder + " cooldown " + cool);
		Appliance corner = data.Get<Appliance>(SmartCornerAppliance.GrabberRotatable);
		Appliance smart = data.Get<Appliance>(SmartCornerAppliance.GrabberSmart);
		CConveyPushItems vanillaPush = corner.Properties.OfType<CConveyPushItems>().FirstOrDefault();
		Check("gdo.vanilla-untouched", !vanillaPush.GrabSpecificType && smart.Properties.OfType<CConveyPushItems>().First().GrabSpecificType && !smart.Properties.OfType<CConveyPushRotatable>().Any(), "corner smart flag " + vanillaPush.GrabSpecificType);
		Check("gdo.shop", mine.IsPurchasable && (mine.ShoppingTags & ShoppingTags.Automation) != 0 && mine.PriceTier == smart.PriceTier && mine.RarityTier == smart.RarityTier, "purchasable " + mine.IsPurchasable + " tags " + mine.ShoppingTags + " price " + mine.PriceTier + "/" + smart.PriceTier + " rarity " + mine.RarityTier + "/" + smart.RarityTier);
		UpgradesCheck();
		Check("gdo.swap-rule", QolGdoSaveSwap.IsCustom(SmartCornerAppliance.FixedId) && QolGdoSaveSwap.ToVanilla(SmartCornerAppliance.FixedId) == SmartCornerAppliance.GrabberRotatable);
		bool names = true;
		string nameDetail = "";
		foreach ((Locale locale, QolLang lang) in new[] { (Locale.English, QolLang.En), (Locale.ChineseSimplified, QolLang.ZhHans), (Locale.ChineseTraditional, QolLang.ZhHant), (Locale.German, QolLang.De) })
		{
			ApplianceInfo info = mine.Info?.Get(locale);
			string want = QolText.T("conv.app.name", lang);
			names &= info != null && info.Name == want && !string.IsNullOrEmpty(want);
			nameDetail += locale + "=" + (info?.Name ?? "null") + " ";
		}
		Check("gdo.names-4-languages", names, nameDetail);
		Check("gdo.name-current", !string.IsNullOrEmpty(mine.Name) && mine.Name != "Appliance", mine.Name);
		GameObject prefab = mine.Prefab;
		ConveyItemsView view = prefab != null ? prefab.GetComponentInChildren<ConveyItemsView>(true) : null;
		int fields = 0;
		foreach (string f in SmartCornerAppliance.GraftFields)
		{
			if (view != null && QolPrefabKit.TryGetPrivate(view, f, out GameObject g) && g != null && g.transform.IsChildOf(prefab.transform))
			{
				fields++;
			}
		}
		Check("gdo.prefab-grafted", prefab != null && view != null && fields == 3, "fields " + fields + "/3; " + SmartCornerAppliance.PrefabReport);
		Transform stripe = prefab != null ? QolPrefabKit.Find(prefab, "qol-smart-stripe") : null;
		MeshRenderer sr = stripe != null ? stripe.GetComponentInChildren<MeshRenderer>(true) : null;
		Check("gdo.prefab-stripe", stripe != null && sr != null && sr.enabled, SmartCornerAppliance.PrefabReport);
		Animator anim = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
		Check("gdo.prefab-corner-animator", anim != null, "the corner's output half must still turn");
		if (prefab != null)
		{
			GameObject copy = Instantiate(prefab);
			copy.SetActive(true);
			float cov = ShootObject(copy, "smart_corner_prefab_iso");
			Destroy(copy);
			Check("gdo.prefab-picture", cov > 0.01f, "coverage " + cov.ToString("0.000", CultureInfo.InvariantCulture));
		}
		// Module off: out of the shop and the vanilla upgrade lists; on again: back.
		SmartCornerShop.Apply(false);
		bool off = !mine.IsPurchasable && !smart.Upgrades.Contains(mine) && !corner.Upgrades.Contains(mine);
		SmartCornerShop.Apply(true);
		bool on = mine.IsPurchasable && smart.Upgrades.Contains(mine) && corner.Upgrades.Contains(mine);
		Check("gate.shop-follows-module", off && on, "off " + off + " on " + on);
		yield return null;
	}

	// ---------------------------------------------------------------- restaurant

	private Entity _smart;

	private Entity _corner;

	private Entity _smartCorner;

	private Vector2Int _row;

	private Vector2Int _cross;

	private Vector2Int _cross2;

	/// <summary>
	/// The upgrade links are set by the module's game data hook, which runs once the game world exists (round 3: still 0 runs
	/// after 180 s on the title screen): checked on the title when the hook ran, else in the kitchen.
	/// </summary>
	private bool _upgradesChecked;

	private void UpgradesCheck(bool final = false)
	{
		if (_upgradesChecked)
		{
			return;
		}
		if (Core.Modules.ModuleRegistry.GameDataBuilds == 0)
		{
			if (final)
			{
				_upgradesChecked = true;
				Check("gdo.upgrades", ok: false, "game data hooks never ran");
				return;
			}
			Info("gdo.upgrades: game data hooks not run yet, checked in the kitchen");
			return;
		}
		_upgradesChecked = true;
		GameData data = GameData.Main;
		Appliance mine = data.Get<Appliance>(SmartCornerAppliance.FixedId);
		Appliance corner = data.Get<Appliance>(SmartCornerAppliance.GrabberRotatable);
		Appliance smart = data.Get<Appliance>(SmartCornerAppliance.GrabberSmart);
		Check("gdo.upgrades", smart.Upgrades.Contains(mine) && corner.Upgrades.Contains(mine) && mine.Upgrades.Contains(smart) && mine.Upgrades.Contains(corner), "smart→ " + smart.Upgrades.Contains(mine) + ", corner→ " + corner.Upgrades.Contains(mine) + ", mine→ " + string.Join(",", mine.Upgrades.Select(u => u.ID)));
	}

	private IEnumerator Run()
	{
		float until = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < until && FindWorld() == null)
		{
			yield return null;
		}
		UpgradesCheck(final: true);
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
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && ConveyorsHostSystem.Instance != null, "host system " + (ConveyorsHostSystem.Instance != null));
		QolGate.Conveyors = true;
		_appliancesBefore = Count(typeof(CAppliance));
		ReadLayout();
		if (!FindSpots())
		{
			Check("setup.spots", ok: false, "no free 3-tile row and two free 3x3 blocks indoors on this map (rerun)");
			yield break;
		}
		Info("row " + _row + " cross " + _cross + " cross2 " + _cross2);
		// Row: counter | smart grabber (facing +X, takes from the counter) | counter. Cross: corner in the middle, counters W and N.
		Entity src = Entity.Null, dst = Entity.Null, cw = Entity.Null, cn = Entity.Null, sw = Entity.Null, ss = Entity.Null;
		yield return Spawn(Countertop, _row, 0, e => src = e);
		yield return Spawn(SmartCornerAppliance.GrabberSmart, _row + Vector2Int.right, CornerMath.East, e => _smart = e);
		yield return Spawn(Countertop, _row + Vector2Int.right * 2, 0, e => dst = e);
		yield return Spawn(SmartCornerAppliance.GrabberRotatable, _cross, CornerMath.North, e => _corner = e);
		yield return Spawn(Countertop, _cross + Vector2Int.left, 0, e => cw = e);
		yield return Spawn(Countertop, _cross + Vector2Int.up, 0, e => cn = e);
		yield return Spawn(SmartCornerAppliance.FixedId, _cross2, CornerMath.North, e => _smartCorner = e);
		yield return Spawn(Countertop, _cross2 + Vector2Int.down, 0, e => ss = e);
		yield return Spawn(Countertop, _cross2 + Vector2Int.right, 0, e => sw = e);
		yield return Frames(10);
		bool spawned = new[] { src, _smart, dst, _corner, cw, cn, _smartCorner, ss, sw }.All(e => e != Entity.Null && _em.HasComponent<CAppliance>(e));
		Check("setup.spawned", spawned && Id(_smartCorner) == SmartCornerAppliance.FixedId && _em.HasComponent<CConveyPushRotatable>(_smartCorner) && _em.GetComponentData<CConveyPushItems>(_smartCorner).GrabSpecificType, "smart corner id " + Id(_smartCorner));
		if (!spawned)
		{
			yield break;
		}
		PingChecks(src);
		yield return ShopGateChecks();
		StateChecks();
		yield return ApplyChecks();
		yield return FunctionalChecks(src, dst, cw, cn, ss, sw);
		yield return UiChecks();
		SaveChecks();
		yield return WorldShot();
	}

	// ---------------------------------------------------------------- ping

	private void PingChecks(Entity counter)
	{
		EntityContext ctx = new EntityContext(_em);
		string Kind(Entity e) => QolPingRouter.Choose(ctx, e, TileOf(e))?.Kind ?? "-";
		Check("ping.smart", Kind(_smart) == ConveyorsHost.PingKind, Kind(_smart));
		Check("ping.corner", Kind(_corner) == ConveyorsHost.PingKind, Kind(_corner));
		Check("ping.smart-corner", Kind(_smartCorner) == ConveyorsHost.PingKind, Kind(_smartCorner));
		Check("ping.not-a-counter", Kind(counter) != ConveyorsHost.PingKind && Kind(Entity.Null) != ConveyorsHost.PingKind, Kind(counter));
		QolPingRouter.LastViaGamepad = true;
		bool pad = Kind(_smart) != ConveyorsHost.PingKind;
		QolPingRouter.LastViaGamepad = false;
		Check("ping.gamepad-keeps-vanilla", pad);
		// A remote player (another game instance): the host knows the input only through QolPingRouter.RemoteUsesGamepad, which the
		// Builder module answers from its keyboard heartbeat; an id without heartbeat plays with a gamepad (vanilla card for them).
		const int remote = 987654;
		bool? hooked = QolPingRouter.RemoteUsesGamepad(remote);
		bool hookOk = QolGate.Builder ? hooked == true : hooked == null;
		Func<int, bool?> realHook = QolPingRouter.RemoteUsesGamepad;
		QolPingRouter.RemoteUsesGamepad = id => id == remote ? true : (bool?)false;
		bool known = QolPingRouter.IsGamepad(remote) && !QolPingRouter.IsGamepad(remote + 1);
		QolPingRouter.RemoteUsesGamepad = realHook;
		QolPingRouter.LastViaGamepad = known;
		bool remotePad = Kind(_smart) != ConveyorsHost.PingKind;
		QolPingRouter.LastViaGamepad = false;
		Check("ping.remote-gamepad-keeps-vanilla", hookOk && known && remotePad, "builder " + QolGate.Builder + " hook " + (hooked?.ToString() ?? "null") + " known " + known + " vanilla " + remotePad);
		QolGate.Conveyors = false;
		bool off = Kind(_smart) != ConveyorsHost.PingKind;
		QolGate.Conveyors = true;
		Check("ping.module-off-vanilla", off);
	}

	/// <summary>
	/// The real hot path of "module off = out of the shop": the gate change is seen by ConveyorsHostSystem.OnUpdate, which asks the
	/// vanilla CreateShopOptions to rebuild; once rebuilt no CShopBuilderOption of the smart corner is left (on again: it comes back).
	/// </summary>
	private IEnumerator ShopGateChecks()
	{
		GameData.Main.TryGet<Appliance>(SmartCornerAppliance.FixedId, out Appliance mine, warn_if_fail: false);
		int r0 = ConveyorsHostSystem.ShopRebuilds;
		QolGate.Conveyors = false;
		yield return WaitFor(() => ConveyorsHostSystem.ShopRebuilds > r0, 5f);
		yield return Frames(5);
		bool offAsked = ConveyorsHostSystem.ShopRebuilds == r0 + 1;
		bool offFlag = mine != null && !mine.IsPurchasable;
		bool offPending = Count(typeof(Kitchen.ShopBuilder.CreateShopOptions.SRequestRebuild)) > 0;
		List<int> offIds = ShopOptionIds();
		bool offGone = offPending || !offIds.Contains(SmartCornerAppliance.FixedId);
		int r1 = ConveyorsHostSystem.ShopRebuilds;
		QolGate.Conveyors = true;
		yield return WaitFor(() => ConveyorsHostSystem.ShopRebuilds > r1, 5f);
		yield return Frames(5);
		bool onAsked = ConveyorsHostSystem.ShopRebuilds == r1 + 1;
		bool onFlag = mine != null && mine.IsPurchasable;
		bool onPending = Count(typeof(Kitchen.ShopBuilder.CreateShopOptions.SRequestRebuild)) > 0;
		List<int> onIds = ShopOptionIds();
		bool onBack = onPending || onIds.Contains(SmartCornerAppliance.FixedId);
		Check("gate.shop-rebuild-hot", offAsked && offFlag && offGone && onAsked && onFlag && onBack, "off: asked " + offAsked + " flag " + offFlag + " pending " + offPending + " options " + offIds.Count + " has " + offIds.Contains(SmartCornerAppliance.FixedId) + "; on: asked " + onAsked + " flag " + onFlag + " pending " + onPending + " options " + onIds.Count + " has " + onIds.Contains(SmartCornerAppliance.FixedId));
	}

	private List<int> ShopOptionIds()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(Kitchen.ShopBuilder.CShopBuilderOption));
		using NativeArray<Kitchen.ShopBuilder.CShopBuilderOption> options = q.ToComponentDataArray<Kitchen.ShopBuilder.CShopBuilderOption>(Allocator.Temp);
		List<int> ids = new List<int>(options.Length);
		foreach (Kitchen.ShopBuilder.CShopBuilderOption o in options)
		{
			ids.Add(o.Appliance);
		}
		return ids;
	}

	private void StateChecks()
	{
		EntityContext ctx = new EntityContext(_em);
		ConveyorState s = ConveyorsHost.StateOf(ctx, _em, _smart);
		string text = ConveyorWire.FormatState(s);
		bool parsed = ConveyorWire.TryParseState(text, out ConveyorState back);
		Info("relevant items " + s.Relevant.Count + " truncated " + s.Truncated + " state length " + text.Length);
		Check("state.smart", s.Smart && !s.Rotatable && s.Facing == CornerMath.East && s.Appliance == SmartCornerAppliance.GrabberSmart && parsed && back.Relevant.Count == s.Relevant.Count, "facing " + s.Facing);
		Check("state.relevant-items", s.Relevant.Count >= 3 && !s.Truncated && text.Length <= QolPingRules.MaxStateLength && s.Relevant.All(e => GameData.Main.TryGet<Item>(e.Id, out Item i, warn_if_fail: false) && i.Prefab != null), s.Relevant.Count + " items, " + text.Length + " chars");
		ConveyorState c = ConveyorsHost.StateOf(ctx, _em, _corner);
		CornerMath.ToInOut(c.Facing, c.Target, out int cin, out int cout);
		Check("state.corner", !c.Smart && c.Rotatable && c.Relevant.Count == 0 && cin == CornerMath.South && cout == CornerMath.North, "facing " + c.Facing + " target " + c.Target);
		ConveyorState sc = ConveyorsHost.StateOf(ctx, _em, _smartCorner);
		Check("state.smart-corner", sc.Smart && sc.Rotatable && sc.Appliance == SmartCornerAppliance.FixedId && sc.Relevant.Count > 0);
		List<FilterEntry> all = ConveyorCatalog.All();
		int named = all.Count(e => !string.IsNullOrEmpty(ConveyorCatalog.NameOf(e.Id).name));
		Check("state.catalog-all", all.Count > 100 && named == all.Count, all.Count + " items, " + named + " named");
		string sample = string.Join(" | ", s.Relevant.Take(6).Select(e => ConveyorCatalog.NameOf(e.Id).name + (e.IsPlain ? "" : "[" + e.Comps.Length + "]")));
		Info("relevant sample: " + sample);
	}

	// ---------------------------------------------------------------- apply

	private FilterEntry _a;

	private FilterEntry _b;

	private IEnumerator ApplyChecks()
	{
		PickTestItems(out _a, out _b);
		Info("test items A " + _a.Id + " " + ConveyorCatalog.NameOf(_a.Id).name + ", B " + _b.Id + " " + ConveyorCatalog.NameOf(_b.Id).name);
		int ex0 = _exceptions;
		string err = ConveyorsHost.Apply(_em, _tiles, FilterSet(_smart, _a));
		CConveyPushItems p = _em.GetComponentData<CConveyPushItems>(_smart);
		Check("apply.filter", err == null && p.SpecificType == _a.Id && p.SpecificComponents.IsEquivalent(new ItemList(new List<int>(_a.Comps))), err ?? "ok");
		yield return Frames(15);
		GameObject shown = TypeContainerOf(_smart);
		Check("apply.filter-view", shown != null && shown.name.Contains("(Clone)") && _exceptions == ex0, (shown?.name ?? "no view") + ", exceptions " + (_exceptions - ex0) + " " + string.Join(" / ", _exceptionTexts));
		int cleared0 = ConveyItemsViewClearPatch.Cleared;
		err = ConveyorsHost.Apply(_em, _tiles, FilterSet(_smart, null));
		p = _em.GetComponentData<CConveyPushItems>(_smart);
		Check("apply.clear", err == null && p.SpecificType == 0 && p.SpecificComponents.Count == 0, err ?? "ok");
		yield return Frames(15);
		shown = TypeContainerOf(_smart);
		Check("apply.clear-view-no-crash", ConveyItemsViewClearPatch.Cleared > cleared0 && _exceptions == ex0 && shown != null && shown.name == "TypeContainer", "cleared " + (ConveyItemsViewClearPatch.Cleared - cleared0) + ", exceptions " + (_exceptions - ex0) + ", container " + shown?.name);
		ConveyorsHost.Apply(_em, _tiles, FilterSet(_smart, _b));
		yield return Frames(15);
		shown = TypeContainerOf(_smart);
		Check("apply.refilter-after-clear", shown != null && shown.name.Contains("(Clone)") && _exceptions == ex0, shown?.name);
		// 12 directions on the corner grabber: components, and the vanilla maths read back.
		int ok = 0;
		string bad = "";
		for (int i = 0; i < 4; i++)
		{
			for (int o = 0; o < 4; o++)
			{
				if (i == o)
				{
					continue;
				}
				err = ConveyorsHost.Apply(_em, _tiles, DirSet(_corner, i, o));
				CPosition pos = _em.GetComponentData<CPosition>(_corner);
				Orientation target = _em.GetComponentData<CConveyPushRotatable>(_corner).Target;
				// vanilla: grab from Forward(-1), push to Rotation.RotateOrientation(Target).ToOffset()
				Vector3 from = pos.Forward(-1f);
				Vector3 to = pos.Rotation.RotateOrientation(target).ToOffset();
				(int fx, int fz) = CornerMath.Offset(i);
				(int tx, int tz) = CornerMath.Offset(o);
				bool good = err == null && Mathf.RoundToInt(from.x) == fx && Mathf.RoundToInt(from.z) == fz && Mathf.RoundToInt(to.x) == tx && Mathf.RoundToInt(to.z) == tz;
				if (good)
				{
					ok++;
				}
				else
				{
					bad += i + ">" + o + "(" + err + " from " + from + " to " + to + ") ";
				}
			}
		}
		Check("apply.directions-12-vanilla", ok == 12, ok + "/12 " + bad);
		ConveyorsHost.Apply(_em, _tiles, DirSet(_corner, CornerMath.West, CornerMath.North));
		yield return Frames(20);
		ApplianceView av = ViewOf(_corner);
		int viewFacing = av != null ? CornerMath.FacingFromForward(av.transform.forward.x, av.transform.forward.z) : -1;
		Check("apply.direction-view", av != null && viewFacing == CornerMath.East && _exceptions == ex0, "view facing " + viewFacing);
		Check("apply.refuse-direction-on-smart", ConveyorsHost.Apply(_em, _tiles, DirSet(_smart, 0, 2)) == "not-corner");
		Check("apply.refuse-filter-on-corner", ConveyorsHost.Apply(_em, _tiles, FilterSet(_corner, _a)) == "not-smart");
		ConveyorSet badItem = FilterSet(_smart, _a);
		badItem.Filter = 123456789;
		Check("apply.refuse-unknown-item", ConveyorsHost.Apply(_em, _tiles, badItem) == "bad-item");
		ConveyorSet gone = FilterSet(_smart, _a);
		gone.X += 1000;
		Check("apply.refuse-empty-tile", ConveyorsHost.Apply(_em, _tiles, gone) == "gone");
		ConveyorSet both = DirSet(_smartCorner, CornerMath.South, CornerMath.East);
		both.HasFilter = true;
		both.Filter = _a.Id;
		both.FilterComps = _a.Comps;
		err = ConveyorsHost.Apply(_em, _tiles, both);
		ConveyorState sc = ConveyorsHost.StateOf(new EntityContext(_em), null, _smartCorner);
		CornerMath.ToInOut(sc.Facing, sc.Target, out int si, out int so);
		Check("apply.smart-corner-both", err == null && sc.Filter == _a.Id && si == CornerMath.South && so == CornerMath.East, err ?? (si + ">" + so + " filter " + sc.Filter));
		ConveyorsHost.Apply(_em, _tiles, FilterSet(_smart, _a));
	}

	// ---------------------------------------------------------------- functional (vanilla systems move real items)

	private IEnumerator FunctionalChecks(Entity src, Entity dst, Entity cw, Entity cn, Entity ss, Entity sw)
	{
		DisableAutomaticAppliancesAtNight night = _world.GetExistingSystem<DisableAutomaticAppliancesAtNight>();
		if (night == null)
		{
			Skip("func", "no night automation system");
			yield break;
		}
		night.Enabled = false;
		// Vanilla DestroyItemsOvernight runs every night frame and deletes any item on a holder (batch test: the test items
		// vanished at once, "empty | empty | empty"): paused for the functional checks too.
		DestroyItemsOvernight overnight = _world.GetExistingSystem<DestroyItemsOvernight>();
		bool overnightWas = overnight != null && overnight.Enabled;
		if (overnight != null)
		{
			overnight.Enabled = false;
		}
		// Vanilla ResetConveyorsAtNight zeroes every grabber's push progress each night frame (round 2: the grabbers took the
		// item but never pushed it on): paused as well.
		ResetConveyorsAtNight reset = _world.GetExistingSystem<ResetConveyorsAtNight>();
		bool resetWas = reset != null && reset.Enabled;
		if (reset != null)
		{
			reset.Enabled = false;
		}
		try
		{
			foreach (Entity e in new[] { _smart, _corner, _smartCorner })
			{
				if (_em.HasComponent<CDisableAutomation>(e))
				{
					_em.RemoveComponent<CDisableAutomation>(e);
				}
			}
			// smart grabber filtered to A: B stays, A goes through to the far counter
			Entity b = PutItem(_b, src);
			yield return WaitFor(() => Held(_smart) != Entity.Null || Held(dst) != Entity.Null, 3.5f);
			Check("func.filter-blocks-other-item", Held(src) == b && Held(_smart) == Entity.Null && Held(dst) == Entity.Null, Describe(src, _smart, dst));
			DropItem(b);
			Entity a = PutItem(_a, src);
			yield return WaitFor(() => Held(dst) == a, 8f);
			Check("func.filter-passes-its-item", Held(dst) == a && Held(src) == Entity.Null, Describe(src, _smart, dst));
			DropItem(a);
			ConveyorsHost.Apply(_em, _tiles, FilterSet(_smart, null));
			yield return Frames(2);
			b = PutItem(_b, src);
			yield return WaitFor(() => Held(dst) == b, 8f);
			Check("func.cleared-takes-anything", Held(dst) == b, Describe(src, _smart, dst));
			DropItem(b);
			// corner: in = west counter, out = north counter (set above by apply.direction-view)
			ConveyorsHost.Apply(_em, _tiles, DirSet(_corner, CornerMath.West, CornerMath.North));
			Entity c = PutItem(_b, cw);
			yield return WaitFor(() => Held(cn) == c, 8f);
			Check("func.corner-pushes-to-blue", Held(cn) == c && Held(cw) == Entity.Null, Describe(cw, _corner, cn));
			DropItem(c);
			// smart corner (S → E, filter A): B stays, A turns east
			ConveyorsHost.Apply(_em, _tiles, DirSet(_smartCorner, CornerMath.South, CornerMath.East));
			Entity d = PutItem(_b, ss);
			yield return WaitFor(() => Held(_smartCorner) != Entity.Null || Held(sw) != Entity.Null, 3.5f);
			Check("func.smart-corner-blocks-other", Held(ss) == d && Held(sw) == Entity.Null, Describe(ss, _smartCorner, sw));
			DropItem(d);
			Entity f = PutItem(_a, ss);
			yield return WaitFor(() => Held(sw) == f, 8f);
			Check("func.smart-corner-turns-its-item", Held(sw) == f, Describe(ss, _smartCorner, sw));
			DropItem(f);
		}
		finally
		{
			if (overnight != null)
			{
				overnight.Enabled = overnightWas;
			}
			if (reset != null)
			{
				reset.Enabled = resetWas;
			}
			night.Enabled = true;
		}
		yield return Frames(3);
		Check("func.night-lock-back", _em.HasComponent<CDisableAutomation>(_smart) && _em.HasComponent<CDisableAutomation>(_corner));
		ConveyorsHost.Apply(_em, _tiles, FilterSet(_smart, _a));
	}

	// ---------------------------------------------------------------- windows

	private IEnumerator UiChecks()
	{
		// The listener path: a ping.open payload as the host pushes it, delivered to the local player's listener.
		int playerId = LocalPlayerId();
		EntityContext ctx = new EntityContext(_em);
		QolPingOpen open = new QolPingOpen { Player = playerId, X = _row.x + 1, Z = _row.y, Kind = ConveyorsHost.PingKind, State = ConveyorWire.FormatState(ConveyorsHost.StateOf(ctx, _em, _smart)) };
		int opened = ConveyorUi.Opened;
		QolPingRouter.Listeners.Deliver(QolPingRules.Format(open));
		yield return Frames(3);
		Check("ui.listener-opens-grid", ConveyorUi.Opened == opened + 1 && ConveyorUi.Grid.IsOpen && !ConveyorUi.Bubble.IsOpen && QolWindowStack.Top == ConveyorUi.Grid, "player " + playerId + " opened " + (ConveyorUi.Opened - opened));
		FilterGridWindow grid = ConveyorUi.Grid;
		int relevantCells = grid.CellCount;
		Check("ui.grid-relevant-cells", relevantCells == ConveyorUi.LastState.Relevant.Count && relevantCells > 0 && !grid.ShowingAll, relevantCells + " cells");
		int current = FilterCatalogRules.IndexOfFilter(grid.Entries.ToList(), _a.Id, _a.Comps);
		Info("current filter cell " + current + " of " + relevantCells);
		float until = Time.realtimeSinceStartup + 10f;
		while (Time.realtimeSinceStartup < until && ConveyorUi.PendingIcons > 0)
		{
			yield return null;
		}
		Check("ui.grid-pictures", ConveyorUi.IconsRendered > 0 && ConveyorUi.PendingIcons == 0 && ConveyorUi.IconFailures * 4 < ConveyorUi.IconsRendered + 1, "rendered " + ConveyorUi.IconsRendered + ", failed " + ConveyorUi.IconFailures + ", pending " + ConveyorUi.PendingIcons);
		float cov = RenderCanvas(grid.WindowCanvas, "conveyors_grid.png");
		Check("ui.grid-png", cov > 0.2f, "changed " + cov.ToString("0.000", CultureInfo.InvariantCulture));
		string first = grid.NameOfCell(0);
		SetSearch(grid, first != null && first.Length > 2 ? first.Substring(0, 3) : "");
		int visible = grid.VisibleCount;
		SetSearch(grid, "zzqqxxnothing");
		int none = grid.VisibleCount;
		SetSearch(grid, "");
		Check("ui.grid-search", visible >= 1 && visible <= relevantCells && none == 0 && grid.VisibleCount == relevantCells && grid.StatusText == "", "'" + first + "' → " + visible + ", nonsense → " + none);
		Core.Settings.Registry.ConveyorsSettings.RelevantOnly?.Set(false);
		ConveyorUi.OpenFor(open.X, open.Z, ConveyorUi.LastState);
		yield return Frames(2);
		Check("ui.grid-show-all-setting", grid.ShowingAll && grid.CellCount > relevantCells, grid.CellCount + " cells");
		Core.Settings.Registry.ConveyorsSettings.RelevantOnly?.Set(true);
		// choose B in the grid: the real conv.set request through QolNet → host → reply → window closes
		ConveyorUi.OpenFor(open.X, open.Z, ConveyorUi.LastState);
		yield return Frames(2);
		grid.Choose(_b);
		yield return WaitFor(() => !grid.IsOpen, 5f);
		CConveyPushItems p = _em.GetComponentData<CConveyPushItems>(_smart);
		Check("ui.grid-choose-sends", !grid.IsOpen && p.SpecificType == _b.Id, "open " + grid.IsOpen + ", filter " + p.SpecificType + ", last " + ConveyorsHost.LastApply);
		ConveyorUi.OpenFor(open.X, open.Z, ConveyorUi.LastState);
		yield return Frames(2);
		grid.Choose(null);
		yield return WaitFor(() => !grid.IsOpen, 5f);
		Check("ui.grid-clear-sends", !grid.IsOpen && _em.GetComponentData<CConveyPushItems>(_smart).SpecificType == 0, ConveyorsHost.LastApply);
		// module off: the request is refused, the window stays open with the reason
		ConveyorUi.OpenFor(open.X, open.Z, ConveyorUi.LastState);
		yield return Frames(2);
		QolGate.Conveyors = false;
		grid.Choose(_a);
		yield return WaitFor(() => grid.StatusText.Length > 1, 5f);
		QolGate.Conveyors = true;
		Check("ui.module-off-refused", grid.IsOpen && _em.GetComponentData<CConveyPushItems>(_smart).SpecificType == 0 && ConveyorWire.ModuleOffCode == QolNet.ModuleOffError && grid.StatusText == QolText.T("conv.err.moduleOff") && !grid.StatusText.Contains(QolNet.ModuleOffError), grid.StatusText);
		grid.Close();
		// corner bubble
		ConveyorsHost.Apply(_em, _tiles, DirSet(_corner, CornerMath.South, CornerMath.North));
		ConveyorUi.OpenFor(_cross.x, _cross.y, ConveyorsHost.StateOf(ctx, _em, _corner));
		yield return Frames(3);
		CornerBubbleWindow bubble = ConveyorUi.Bubble;
		Check("ui.bubble-opens", bubble.IsOpen && !grid.IsOpen && bubble.State.ToString() == "B.R." && bubble.OkInteractable, bubble.State?.ToString());
		Vector3 screen = Camera.main != null ? Camera.main.WorldToScreenPoint(new Vector3(_cross.x, 0.8f, _cross.y)) : Vector3.zero;
		Info("bubble panel " + bubble.PanelPosition + " conveyor on screen " + screen);
		cov = RenderCanvas(bubble.WindowCanvas, "conveyors_bubble.png");
		Check("ui.bubble-png", cov > 0.01f, "changed " + cov.ToString("0.000", CultureInfo.InvariantCulture));
		bubble.TestClick(CornerMath.East, right: false);
		bool moved = bubble.State.ToString() == ".BR.";
		bubble.TestClick(CornerMath.East, right: false);
		bool grayOk = !bubble.OkInteractable;
		bubble.TestClick(CornerMath.West, right: true);
		bubble.TestClick(CornerMath.North, right: false);
		Check("ui.bubble-clicks", moved && grayOk && bubble.State.ToString() == "B..R" && bubble.OkInteractable, bubble.State.ToString());
		bubble.Confirm();
		yield return WaitFor(() => !bubble.IsOpen, 5f);
		ConveyorState after = ConveyorsHost.StateOf(ctx, null, _corner);
		CornerMath.ToInOut(after.Facing, after.Target, out int ai, out int ao);
		Check("ui.bubble-ok-sends", !bubble.IsOpen && ai == CornerMath.West && ao == CornerMath.North, ai + ">" + ao + " " + ConveyorsHost.LastApply);
		// smart corner: bubble + filter square → grid in pick mode (cancel / cell / clear / right click) → OK sends both
		ConveyorsHost.Apply(_em, _tiles, FilterSet(_smartCorner, null));
		ConveyorUi.OpenFor(_cross2.x, _cross2.y, ConveyorsHost.StateOf(ctx, _em, _smartCorner));
		yield return Frames(3);
		Check("ui.smart-bubble-filter-square", bubble.IsOpen && !bubble.PendingFilter.HasValue, "pending " + bubble.PendingFilter);
		cov = RenderCanvas(bubble.WindowCanvas, "conveyors_bubble_smart.png");
		Check("ui.smart-bubble-png", cov > 0.01f, "changed " + cov.ToString("0.000", CultureInfo.InvariantCulture));
		// filter square → grid in pick mode (over the bubble); Cancel keeps the pending filter
		bubble.TestFilterClick(right: false);
		yield return Frames(2);
		Check("ui.smart-bubble-grid-pick", grid.IsOpen && grid.Picking && bubble.IsOpen && QolWindowStack.Top == grid, "grid " + grid.IsOpen + " picking " + grid.Picking + " top " + QolWindowStack.Top?.Id);
		bool pressed = grid.PressButton("Cancel");
		yield return Frames(2);
		Check("ui.smart-bubble-grid-cancel", pressed && !grid.IsOpen && !grid.Picking && bubble.IsOpen && QolWindowStack.Top == bubble && !bubble.FilterChanged && !bubble.PendingFilter.HasValue, "pressed " + pressed + " grid " + grid.IsOpen + " changed " + bubble.FilterChanged);
		// a cell hands the item back (nothing is sent yet)
		int applied0 = ConveyorsHost.Applied;
		bubble.TestFilterClick(right: false);
		yield return Frames(2);
		grid.Choose(_b);
		yield return Frames(2);
		Check("ui.smart-bubble-grid-choose", !grid.IsOpen && bubble.IsOpen && QolWindowStack.Top == bubble && bubble.FilterChanged && bubble.PendingFilter.HasValue && bubble.PendingFilter.Value.Equals(_b) && ConveyorsHost.Applied == applied0 && _em.GetComponentData<CConveyPushItems>(_smartCorner).SpecificType == 0, "pending " + bubble.PendingFilter + " applied " + (ConveyorsHost.Applied - applied0));
		// the grid's own Clear button in pick mode = pending "no filter", still marked as a change
		bubble.TestFilterClick(right: false);
		yield return Frames(2);
		pressed = grid.PressButton("Clear");
		yield return Frames(2);
		Check("ui.smart-bubble-grid-clear", pressed && !grid.IsOpen && bubble.IsOpen && bubble.FilterChanged && !bubble.PendingFilter.HasValue && ConveyorsHost.Applied == applied0, "pressed " + pressed + " pending " + bubble.PendingFilter);
		// right click on the square clears; then pick A again: its picture shows in the square once the grid is gone
		bubble.TestFilterClick(right: false);
		yield return Frames(2);
		grid.Choose(_b);
		yield return Frames(1);
		bubble.TestFilterClick(right: true);
		bool rightCleared = !bubble.PendingFilter.HasValue && bubble.FilterChanged && !grid.IsOpen;
		bubble.TestFilterClick(right: false);
		yield return Frames(2);
		grid.Choose(_a);
		yield return WaitFor(() => bubble.FilterPictureShown, 5f);
		Check("ui.smart-bubble-right-clears-picture-back", rightCleared && bubble.PendingFilter.HasValue && bubble.PendingFilter.Value.Equals(_a) && bubble.FilterPictureShown && ConveyorUi.PendingIcons == 0, "right cleared " + rightCleared + " picture " + bubble.FilterPictureShown + " pending icons " + ConveyorUi.PendingIcons);
		cov = RenderCanvas(bubble.WindowCanvas, "conveyors_bubble_smart_picked.png");
		Info("smart bubble with picked filter: changed " + cov.ToString("0.000", CultureInfo.InvariantCulture));
		bubble.TestClick(CornerMath.West, right: true);
		bubble.TestClick(CornerMath.South, right: false);
		bubble.Confirm();
		yield return WaitFor(() => !bubble.IsOpen, 5f);
		ConveyorState sc = ConveyorsHost.StateOf(ctx, null, _smartCorner);
		CornerMath.ToInOut(sc.Facing, sc.Target, out int si, out int so);
		Check("ui.smart-bubble-sends-both", !bubble.IsOpen && sc.Filter == _a.Id && si == CornerMath.West && so == CornerMath.South, si + ">" + so + " filter " + sc.Filter + " " + ConveyorsHost.LastApply);
		Check("ui.windows-closed", !QolWindowStack.Windows.Contains(grid) && !QolWindowStack.Windows.Contains(bubble));
	}

	private static void SetSearch(FilterGridWindow grid, string text)
	{
		UnityEngine.UI.InputField field = grid.RootObject != null ? grid.RootObject.GetComponentInChildren<UnityEngine.UI.InputField>(true) : null;
		if (field != null)
		{
			field.text = text;
		}
	}

	private int LocalPlayerId()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CPlayer));
		using NativeArray<CPlayer> players = q.ToComponentDataArray<CPlayer>(Allocator.Temp);
		foreach (CPlayer p in players)
		{
			if (QolPingRouter.IsLocalPlayer(p.ID))
			{
				return p.ID;
			}
		}
		return players.Length > 0 ? players[0].ID : 0;
	}

	// ---------------------------------------------------------------- save swap

	private void SaveChecks()
	{
		QolGdoSaveSwapSystem swap = _world.GetExistingSystem<QolGdoSaveSwapSystem>();
		if (swap == null)
		{
			Skip("save", "no save swap system");
			return;
		}
		int filter = _em.GetComponentData<CConveyPushItems>(_smartCorner).SpecificType;
		quaternion rot = _em.GetComponentData<CPosition>(_smartCorner).Rotation;
		swap.BeforeSaving(SaveSystemType.FullWorld);
		int during = Id(_smartCorner);
		CConveyPushItems p = _em.GetComponentData<CConveyPushItems>(_smartCorner);
		swap.AfterSaving(SaveSystemType.FullWorld);
		Check("save.stored-as-corner-grabber", during == SmartCornerAppliance.GrabberRotatable && p.GrabSpecificType && p.SpecificType == filter, "id while saving " + during + ", filter " + p.SpecificType);
		Check("save.restored-after", Id(_smartCorner) == SmartCornerAppliance.FixedId && _em.GetComponentData<CPosition>(_smartCorner).Rotation.Equals(rot), "id " + Id(_smartCorner));
		Check("save.side-file-in-result", File.Exists(Path.Combine(OutDir, "gdo-swap.json")), QolGdoSaveSwap.SidecarPath);
	}

	// ---------------------------------------------------------------- cleanup

	private IEnumerator CleanupChecks()
	{
		ConveyorUi.Grid.Close();
		ConveyorUi.Bubble.Close();
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		foreach (Entity i in _items.ToList())
		{
			DropItem(i);
		}
		int removed = 0;
		foreach (Entity e in _spawned.ToList())
		{
			if (Remove(e))
			{
				removed++;
			}
		}
		_spawned.Clear();
		yield return Frames(6);
		int after = Count(typeof(CAppliance));
		Check("cleanup.no-test-appliance-left", after == _appliancesBefore, "appliances " + _appliancesBefore + " -> " + after + ", removed " + removed);
		Check("cleanup.module-on", QolGate.Conveyors && _world.GetExistingSystem<DisableAutomaticAppliancesAtNight>()?.Enabled != false);
	}

	// ---------------------------------------------------------------- helpers

	private static ConveyorSet FilterSet(int x, int z, FilterEntry? entry) => new ConveyorSet
	{
		X = x,
		Z = z,
		HasFilter = true,
		Filter = entry?.Id ?? 0,
		FilterComps = entry.HasValue ? entry.Value.Comps : new int[0]
	};

	private ConveyorSet FilterSet(Entity e, FilterEntry? entry)
	{
		IntVector3 t = TileOf(e);
		return FilterSet(t.x, t.z, entry);
	}

	private ConveyorSet DirSet(Entity e, int input, int output)
	{
		IntVector3 t = TileOf(e);
		return new ConveyorSet { X = t.x, Z = t.z, HasDirection = true, Input = input, Output = output };
	}

	private IntVector3 TileOf(Entity e)
	{
		if (e == Entity.Null || !_em.Exists(e) || !_em.HasComponent<CPosition>(e))
		{
			return new IntVector3(0, 0, 0);
		}
		Vector3 p = _em.GetComponentData<CPosition>(e).Position;
		return new IntVector3(Mathf.RoundToInt(p.x), 0, Mathf.RoundToInt(p.z));
	}

	/// <summary>Two plain raw items with a picture (A = the filter, B = another).</summary>
	private void PickTestItems(out FilterEntry a, out FilterEntry b)
	{
		string[] preferred = { "Tomato", "Onion", "Lettuce", "Potato", "Cheese", "Meat", "Carrot", "Egg" };
		List<Item> items = GameData.Main.Get<Item>().Where(i => i != null && i.Prefab != null && !(i is ItemGroup)).ToList();
		List<Item> chosen = new List<Item>();
		foreach (string name in preferred)
		{
			Item hit = items.FirstOrDefault(i => i.name == name);
			if (hit != null)
			{
				chosen.Add(hit);
			}
			if (chosen.Count == 2)
			{
				break;
			}
		}
		foreach (Item i in items)
		{
			if (chosen.Count >= 2)
			{
				break;
			}
			if (!chosen.Contains(i))
			{
				chosen.Add(i);
			}
		}
		a = FilterEntry.Plain(chosen[0].ID);
		b = FilterEntry.Plain(chosen[1].ID);
	}

	private Entity PutItem(FilterEntry entry, Entity holder)
	{
		EntityContext ctx = new EntityContext(_em);
		Entity item = ctx.CreateItem(entry.Id);
		ctx.UpdateHolder(item, holder);
		_items.Add(item);
		return item;
	}

	private void DropItem(Entity item)
	{
		if (item == Entity.Null || !_em.Exists(item))
		{
			_items.Remove(item);
			return;
		}
		EntityContext ctx = new EntityContext(_em);
		ctx.UpdateHolder(item, Entity.Null);
		_em.DestroyEntity(item);
		_items.Remove(item);
	}

	private Entity Held(Entity holder) => holder != Entity.Null && _em.Exists(holder) && _em.HasComponent<CItemHolder>(holder) ? _em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;

	private string Describe(params Entity[] holders) => string.Join(" | ", holders.Select(h => Held(h) == Entity.Null ? "empty" : (_em.HasComponent<CItem>(Held(h)) ? _em.GetComponentData<CItem>(Held(h)).ID.ToString(CultureInfo.InvariantCulture) : "?")));

	private int Id(Entity e) => _em.Exists(e) && _em.HasComponent<CAppliance>(e) ? _em.GetComponentData<CAppliance>(e).ID : 0;

	private static IEnumerator WaitFor(Func<bool> done, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < until)
		{
			bool ok;
			try
			{
				ok = done();
			}
			catch (Exception)
			{
				ok = false;
			}
			if (ok)
			{
				yield break;
			}
			yield return null;
		}
	}

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
	}

	private IEnumerator Spawn(int applianceId, Vector2Int tile, int facing, Action<Entity> made)
	{
		Entity e = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(e, new CCreateAppliance { ID = applianceId });
		_em.SetComponentData(e, new CPosition(new Vector3(tile.x, 0f, tile.y), quaternion.RotateY(CornerMath.YawRadians(facing))));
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
		Entity held = Held(e);
		if (held != Entity.Null)
		{
			DropItem(held);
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

	private int RoomAt(int x, int z) => _layout.TryGetValue((x, z), out CLayoutRoomTile t) ? t.RoomID : 0;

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

	/// <summary>Free tiles of one room around <paramref name="c"/> (radius 1 = a 3x3 block).</summary>
	private bool FreeBlock(Vector2Int c, HashSet<Vector2Int> used)
	{
		int room = RoomAt(c.x, c.y);
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				Vector2Int t = c + new Vector2Int(dx, dz);
				if (!Free(t) || RoomAt(t.x, t.y) != room || used.Contains(t))
				{
					return false;
				}
			}
		}
		return true;
	}

	private void Use(HashSet<Vector2Int> used, Vector2Int c)
	{
		for (int dx = -2; dx <= 2; dx++)
		{
			for (int dz = -2; dz <= 2; dz++)
			{
				used.Add(c + new Vector2Int(dx, dz));
			}
		}
	}

	private bool FindSpots()
	{
		HashSet<Vector2Int> used = new HashSet<Vector2Int>();
		List<Vector2Int> all = _layout.Keys.Select(k => new Vector2Int(k.x, k.z)).OrderBy(t => t.y).ThenBy(t => t.x).ToList();
		int found = 0;
		foreach (Vector2Int t in all)
		{
			// a 3x3 block whose middle row hosts the grabber row (counter / smart grabber / counter)
			Vector2Int mid = t + Vector2Int.right;
			if (found == 0 && FreeBlock(mid, used))
			{
				_row = t;
				Use(used, mid);
				found++;
				continue;
			}
			if (found == 1 && FreeBlock(t, used))
			{
				_cross = t;
				Use(used, t);
				found++;
				continue;
			}
			if (found == 2 && FreeBlock(t, used))
			{
				_cross2 = t;
				Use(used, t);
				found++;
				break;
			}
		}
		return found == 3;
	}

	private int Count(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		return q.CalculateEntityCount();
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

	private ApplianceView ViewOf(Entity e)
	{
		IntVector3 t = TileOf(e);
		foreach (ApplianceView v in FindObjectsOfType<ApplianceView>())
		{
			Vector3 p = v.transform.position;
			if (Mathf.Abs(p.x - t.x) < 0.2f && Mathf.Abs(p.z - t.z) < 0.2f && v.GetComponentInChildren<ConveyItemsView>(true) != null)
			{
				return v;
			}
		}
		return null;
	}

	private static readonly AccessTools.FieldRef<ConveyItemsView, GameObject> TypeContainerRef = AccessTools.FieldRefAccess<ConveyItemsView, GameObject>("TypeContainer");

	private GameObject TypeContainerOf(Entity e)
	{
		ConveyItemsView v = ViewOf(e)?.GetComponentInChildren<ConveyItemsView>(true);
		return v != null ? TypeContainerRef(v) : null;
	}

	// ---------------------------------------------------------------- pictures

	private IEnumerator WorldShot()
	{
		yield return new WaitForEndOfFrame();
		Vector3 focus = new Vector3((_row.x + _cross.x + _cross2.x) / 3f + 0.5f, 0f, (_row.y + _cross.y + _cross2.y) / 3f);
		float spread = Mathf.Max(4f, Mathf.Max(Mathf.Abs(_row.x - _cross2.x), Mathf.Abs(_row.y - _cross2.y)) * 0.8f + 2f);
		float cov = ShootWorld(focus, spread, "conveyors_world", out int inView);
		Check("shot.world", cov > 0.3f && inView == 3, "lit " + cov.ToString("0.000", CultureInfo.InvariantCulture) + ", test grabbers in view " + inView + "/3, focus " + focus + " spread " + spread);
	}

	/// <summary>World picture: fraction of lit pixels (-1 = no camera / failed) and how many of the three test grabbers are in frame.</summary>
	private float ShootWorld(Vector3 focus, float spread, string name, out int inView)
	{
		inView = 0;
		Camera main = Camera.main;
		if (main == null)
		{
			return -1f;
		}
		GameObject go = new GameObject("conveyors self-test camera");
		try
		{
			Camera camera = go.AddComponent<Camera>();
			camera.CopyFrom(main);
			camera.orthographic = false;
			camera.fieldOfView = 45f;
			camera.transform.position = focus + new Vector3(0f, spread * 2.2f, -spread * 0.6f);
			camera.transform.LookAt(focus);
			camera.aspect = 1280f / 720f;
			foreach (Entity e in new[] { _smart, _corner, _smartCorner })
			{
				if (e == Entity.Null || !_em.HasComponent<CPosition>(e))
				{
					continue;
				}
				Vector3 v = camera.WorldToViewportPoint(_em.GetComponentData<CPosition>(e).Position);
				if (v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f)
				{
					inView++;
				}
			}
			return RenderTo(camera, name, Color.black);
		}
		finally
		{
			Destroy(go);
		}
	}

	/// <summary>Offscreen picture of an object on a black background: fraction of non-black pixels.</summary>
	private float ShootObject(GameObject obj, string name)
	{
		obj.transform.position = new Vector3(0f, -500f, 0f);
		GameObject go = new GameObject("conveyors prefab camera");
		try
		{
			Camera camera = go.AddComponent<Camera>();
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = Color.black;
			camera.orthographic = true;
			camera.orthographicSize = 0.7f;
			camera.nearClipPlane = 0.01f;
			camera.farClipPlane = 20f;
			camera.transform.position = obj.transform.position + new Vector3(1.6f, 1.8f, -1.6f);
			camera.transform.LookAt(obj.transform.position + new Vector3(0f, 0.3f, 0f));
			return RenderTo(camera, name, Color.black);
		}
		finally
		{
			Destroy(go);
		}
	}

	private float RenderTo(Camera camera, string name, Color? background)
	{
		RenderTexture rt = new RenderTexture(1280, 720, 24);
		Texture2D tex = null;
		try
		{
			camera.targetTexture = rt;
			camera.aspect = 1280f / 720f;
			camera.Render();
			RenderTexture.active = rt;
			tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, mipChain: false);
			tex.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
			tex.Apply();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
			Info("screenshot " + name + ".png");
			if (!background.HasValue)
			{
				return 0f;
			}
			Color32[] px = tex.GetPixels32();
			int lit = px.Count(c => c.r + c.g + c.b > 30);
			return (float)lit / px.Length;
		}
		catch (Exception ex)
		{
			Info("screenshot " + name + " failed: " + ex.Message);
			return -1f;
		}
		finally
		{
			camera.targetTexture = null;
			RenderTexture.active = null;
			rt.Release();
			Destroy(rt);
			if (tex != null)
			{
				Destroy(tex);
			}
		}
	}

	/// <summary>Renders the main camera with the window's canvas and without; fraction of pixels the window changed. Saves the PNG.</summary>
	private float RenderCanvas(Canvas canvas, string file)
	{
		Camera cam = Camera.main ?? Camera.allCameras.OrderByDescending(c => c.depth).FirstOrDefault();
		if (canvas == null || cam == null)
		{
			Info("no canvas / camera for " + file);
			return 0f;
		}
		int w = Mathf.Max(640, Screen.width);
		int h = Mathf.Max(360, Screen.height);
		RenderMode mode = canvas.renderMode;
		Color32[] with = null;
		Color32[] without = null;
		try
		{
			canvas.renderMode = RenderMode.ScreenSpaceCamera;
			canvas.worldCamera = cam;
			canvas.planeDistance = cam.nearClipPlane + 0.5f;
			Canvas.ForceUpdateCanvases();
			with = Grab(cam, w, h, Path.Combine(OutDir, file));
			canvas.enabled = false;
			without = Grab(cam, w, h, null);
		}
		catch (Exception ex)
		{
			Info("offscreen render failed: " + ex.Message);
		}
		finally
		{
			canvas.enabled = true;
			canvas.renderMode = mode;
			canvas.worldCamera = null;
		}
		if (with == null || without == null || with.Length != without.Length)
		{
			return 0f;
		}
		int diff = 0;
		for (int i = 0; i < with.Length; i++)
		{
			Color32 a = with[i];
			Color32 b = without[i];
			if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 24)
			{
				diff++;
			}
		}
		Info("screenshot " + file);
		return (float)diff / with.Length;
	}

	private static Color32[] Grab(Camera cam, int w, int h, string path)
	{
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		RenderTexture previous = cam.targetTexture;
		Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
		try
		{
			cam.targetTexture = rt;
			cam.Render();
			RenderTexture.active = rt;
			tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			tex.Apply();
			if (path != null)
			{
				File.WriteAllBytes(path, tex.EncodeToPNG());
			}
			return tex.GetPixels32();
		}
		finally
		{
			cam.targetTexture = previous;
			RenderTexture.active = null;
			RenderTexture.ReleaseTemporary(rt);
			Destroy(tex);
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
		while (FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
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
