using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using PlateUpQoL.Buffet.Ecs;
using PlateUpQoL.Buffet.Logic;
using PlateUpQoL.Buffet.View;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Buffet.SelfTest;

/// <summary>
/// In-game self-test of the buffet override (WP18), inert unless the game is started with <c>--qol-buffet-selftest</c>
/// (<c>--qol-buffet-selftest-quit</c> quits afterwards, <c>--qol-buffet-selftest-out=DIR</c> sets the result folder).
/// Title -> HQ -> random restaurant (night 0, a new run), then:
/// <list type="bullet">
/// <item>mono.* / setup.*: the pure rule checks on Mono, the systems, settings, texts;</item>
/// <item>place.* (night 0): a Plate Stack, a Buffet Counter and two Buffet Platters in the room of a dining table; R1/R2 refusals
/// on the real entities and through the prune system (gate off = vanilla);</item>
/// <item>platter.* / shop.*: platter size from F1, vanilla 3 before saving and with the gate off; the counter in the shop pool;</item>
/// <item>day 1: one seated customer's order is rewritten to Turkey - Plated + Cranberry Sauce; no food = no plate trip (K-U5); with
/// slices and sauce on the platters the plate is fetched first, the food taken away = back with the plate and no second plate (K-U6),
/// food back = slice, then sauce, then the order is complete with the plate restored and one dirty plate on the table (K-U2);
/// buffet.plates / the drawn plate (R7, offscreen shot); big.*: two more plated orders of that member served from whole dishes on the
/// Buffet Counter (a turkey by explicit split, a pizza by copy split: one portion each, the whole dish stays, one dirty plate each);
/// gate off gives a held plate back to its order; a leaving group leaves its held plate on the table (R5).</item>
/// </list>
/// Writes PASS / FAIL / SKIP / INFO lines and "SELFTEST DONE" to result.txt. Settings and the gate are restored.
/// </summary>
internal sealed class BuffetSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-buffet-selftest";

	internal const string QuitArgument = "--qol-buffet-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-buffet-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp18/result";

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static BuffetSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private readonly List<Entity> _spawned = new List<Entity>();

	private Dictionary<(int x, int z), CLayoutRoomTile> _layout;

	private Vector3 _door;

	private int _room;

	private Entity _stack;

	private Entity _counter;

	private Entity _platterSlice;

	private Entity _platterSauce;

	/// <summary>Tiles of the 4 test appliances (stack, counter, slice platter, sauce platter): the handles go stale at the day-start save.</summary>
	private readonly List<Vector2Int> _spots = new List<Vector2Int>();

	private Entity _group;

	private Entity _table;

	private Entity _customer;

	private int _order = -1;

	private static readonly int[] FullOrder = { BuffetRuleChecks.TurkeySlice, BuffetRules.Plate, BuffetRuleChecks.Cranberry };

	/// <summary>A plated cheese pizza order (Pizza - Plated sets: crust + tomato sauce, plate, cheese).</summary>
	private static readonly int[] PizzaOrder = { BuffetRuleChecks.PizzaCrust, BuffetRuleChecks.TomatoSauce, BuffetRules.Plate, BuffetRuleChecks.CheeseWrapped };

	/// <summary>The components of a whole cooked cheese pizza (its copy-split slice carries the same).</summary>
	private static readonly int[] PizzaWhole = { BuffetRuleChecks.PizzaCrust, BuffetRuleChecks.TomatoSauce, BuffetRuleChecks.CheeseWrapped };

	/// <summary>Two more plated orders of the same member (Buffet Counter walks); pizza while no pizza is out = never fetched early.</summary>
	private int _turkeyOrder = -1;

	private int _pizzaOrder = -1;

	private struct Saved
	{
		public bool Gate;

		public bool SelfCleaning;

		public int PlatterMax;

		public bool Shop;
	}

	private Saved _saved;

	private static void Log(object m) => Debug.Log(BuffetModule.LogPrefix + m);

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
		Application.onBeforeRender += EnsureRunner;
		Log("buffet self-test armed");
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
		GameObject go = new GameObject("QoL buffet self-test");
		DontDestroyOnLoad(go);
		_runner = go.AddComponent<BuffetSelfTest>();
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

	// ---------------------------------------------------------------- driver

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL buffet self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		MonoChecks();
		yield return StartRun();
		_saved = new Saved
		{
			Gate = QolGate.Buffet,
			SelfCleaning = BuffetSettings.SelfCleaningStacks?.Value ?? true,
			PlatterMax = BuffetSettings.PlatterMax?.Value ?? BuffetSettings.PlatterMaxDefault,
			Shop = BuffetSettings.AlwaysInShop?.Value ?? false
		};
		IEnumerator body = Core.QolSelfTestDay.Flatten(Run());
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
		Restore();
		yield return Frames(3);
		Check("cleanup.settings-restored", QolGate.Buffet == _saved.Gate && BuffetSettings.PlatterMaxNow == _saved.PlatterMax && BuffetSettings.AlwaysInShopOn == _saved.Shop
			&& BuffetShop.Applied == (_saved.Gate && _saved.Shop), "gate " + QolGate.Buffet + " platter " + BuffetSettings.PlatterMaxNow + " shop " + BuffetSettings.AlwaysInShopOn + " applied " + BuffetShop.Applied);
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
		QolGate.Buffet = _saved.Gate;
		BuffetSettings.SelfCleaningStacks?.Set(_saved.SelfCleaning);
		BuffetSettings.PlatterMax?.Set(_saved.PlatterMax);
		BuffetSettings.AlwaysInShop?.Set(_saved.Shop);
	}

	private void AllOn()
	{
		QolGate.Buffet = true;
		BuffetSettings.SelfCleaningStacks?.Set(true);
		BuffetSettings.PlatterMax?.Set(BuffetSettings.PlatterMaxDefault);
		BuffetSettings.AlwaysInShop?.Set(false);
	}

	private void MonoChecks()
	{
		int pass = 0;
		int fail = 0;
		try
		{
			BuffetRuleChecks.Run(delegate(string name, bool ok, string detail)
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
		// Night 0 of a fresh run has no dining table yet (vanilla grants it as a parcel once the starting card is picked):
		// the card is picked and the parcels opened as a player would, else a vanilla table is placed (round 3: no table).
		yield return Core.QolSelfTestDay.SettleNightZero(_world, _tiles, Info);
		ReadLayout();
		yield return PlaceNight();
		if (_counter == Entity.Null || _stack == Entity.Null || _platterSlice == Entity.Null || _platterSauce == Entity.Null)
		{
			yield return Cleanup();
			yield break;
		}
		PlacementChecks();
		yield return PlatterChecks();
		yield return ShopChecks();
		yield return StartDay();
		yield return CustomerWalk();
		yield return Cleanup();
	}

	private void SetupChecks()
	{
		Type[] systems = { typeof(QolBuffetPlacePrune), typeof(QolBuffetPlateProposals), typeof(QolBuffetPieceAccept), typeof(QolBuffetPlateDrop), typeof(QolBuffetCleanup), typeof(QolBuffetPlatterCapacity), typeof(QolBuffetShopPool), typeof(QolBuffetPlatesBroadcast) };
		List<string> missing = systems.Where(t => _world.GetExistingSystem(t) == null).Select(t => t.Name).ToList();
		Check("setup.systems", missing.Count == 0, missing.Count == 0 ? systems.Length + " systems" : "missing: " + string.Join(", ", missing));
		Check("setup.settings-registered", BuffetSettings.SelfCleaningStacks != null && BuffetSettings.PlatterMax != null && BuffetSettings.AlwaysInShop != null, "");
		Check("setup.texts", QolText.T("page.buffet/plates") != "page.buffet/plates" && QolText.T("set.buffet.platterMax") != "set.buffet.platterMax" && QolText.T("buffet.refuse.plate") != "buffet.refuse.plate", QolText.T("page.buffet/plates"));
		Check("setup.gate", QolGate.IsOpen(ModuleIds.Buffet) == QolGate.Buffet, "open " + QolGate.Buffet);
	}

	// ---------------------------------------------------------------- night 0: the appliances

	private IEnumerator PlaceNight()
	{
		Entity table = FirstTable(out Vector3 tablePos);
		_room = RoomAt(tablePos);
		Info("dining table " + table + " at " + tablePos + " room " + _room);
		List<Vector2Int> spots = SpotsInRoom(_room, 4, tablePos);
		Check("place.spots", table != Entity.Null && spots.Count == 4, spots.Count + " free spots with a free tile ahead in room " + _room);
		if (spots.Count < 4)
		{
			yield break;
		}
		_spots.Clear();
		_spots.AddRange(spots.Take(4));
		yield return Spawn(BuffetRules.PlateStack, spots[0], e => _stack = e);
		yield return Spawn(BuffetRules.BuffetCounter, spots[1], e => _counter = e);
		yield return Spawn(BuffetRules.BuffetPlatter, spots[2], e => _platterSlice = e);
		yield return Spawn(BuffetRules.BuffetPlatter, spots[3], e => _platterSauce = e);
		yield return new WaitForSecondsRealtime(1f);
		Check("place.spawned", Ok(_stack) && Ok(_counter) && Ok(_platterSlice) && Ok(_platterSauce) && _em.HasComponent<CProvidesBuffet>(_counter) && _em.HasComponent<CProvidesBuffet>(_platterSlice),
			"stack " + _stack + " counter " + _counter + " platters " + _platterSlice + " " + _platterSauce);
		Check("place.stack-recognised", BuffetEcs.IsStack(_em, _stack, selfCleaning: false) && !BuffetEcs.IsStack(_em, _platterSlice, selfCleaning: true), "");
	}

	private void PlacementChecks()
	{
		CItem plate = new CItem { ID = BuffetRules.Plate };
		CItem plated = new CItem { ID = BuffetRuleChecks.TurkeyPlated, IsGroup = true, Items = new ItemList(new List<int>(FullOrder)) };
		CItem slice = new CItem { ID = BuffetRuleChecks.TurkeySlice };
		CItem turkey = new CItem { ID = BuffetRuleChecks.TurkeyCooked };
		Check("place.plate-on-counter-refused", BuffetEcs.RefuseReason(_em, _counter, plate) == "buffet.refuse.plate" && BuffetEcs.RefuseReason(_em, _platterSlice, plate) == "buffet.refuse.plate", "R1");
		Check("place.plated-refused", BuffetEcs.RefuseReason(_em, _counter, plated) == "buffet.refuse.plate" && BuffetEcs.RefuseReason(_em, _platterSlice, plated) == "buffet.refuse.plate", "R1");
		Check("place.counter-takes-whole-dish", BuffetEcs.RefuseReason(_em, _counter, turkey) == null && BuffetEcs.RefuseReason(_em, _counter, slice) == "buffet.refuse.big", "R2: " + BuffetEcs.RefuseReason(_em, _counter, slice));
		Check("place.platter-takes-portions", BuffetEcs.RefuseReason(_em, _platterSlice, slice) == null && BuffetEcs.RefuseReason(_em, _platterSlice, turkey) == "buffet.refuse.multi", "R2: " + BuffetEcs.RefuseReason(_em, _platterSlice, turkey));
		Check("place.not-a-buffet", BuffetEcs.RefuseReason(_em, _stack, plate) == null, "the plate stack is no buffet");
		QolBuffetPlacePrune prune = _world.GetExistingSystem<QolBuffetPlacePrune>();
		bool on = PruneThroughSystem(prune, _counter, plate);
		QolGate.Buffet = false;
		bool off = PruneThroughSystem(prune, _counter, plate);
		QolGate.Buffet = true;
		bool allowed = PruneThroughSystem(prune, _counter, turkey);
		Check("place.prune-system", on && !off && !allowed, "plate pruned " + on + ", gate off pruned " + off + ", whole turkey pruned " + allowed + ", total " + QolBuffetPlacePrune.Pruned);
	}

	/// <summary>A one-frame proposal onto <paramref name="destination"/> run through the prune system alone; true when pruned.</summary>
	private bool PruneThroughSystem(QolBuffetPlacePrune prune, Entity destination, CItem item)
	{
		if (prune == null)
		{
			return false;
		}
		Entity p = _em.CreateEntity(typeof(CItemTransferProposal));
		try
		{
			_em.SetComponentData(p, new CItemTransferProposal { Status = ItemTransferStatus.Proposed, Destination = destination, Source = _stack, ItemData = item, ItemType = item.ID, ItemComponents = item.Items });
			prune.Update();
			return _em.GetComponentData<CItemTransferProposal>(p).Status == ItemTransferStatus.Pruned;
		}
		finally
		{
			_em.DestroyEntity(p);
		}
	}

	private IEnumerator PlatterChecks()
	{
		QolBuffetPlatterCapacity capacity = _world.GetExistingSystem<QolBuffetPlatterCapacity>();
		BuffetSettings.PlatterMax?.Set(6);
		yield return new WaitForSecondsRealtime(0.8f);
		Check("platter.setting-applied", Maximum(_platterSlice) == 6 && Maximum(_platterSauce) == 6, "max " + Maximum(_platterSlice));
		SetProvider(_platterSlice, BuffetRuleChecks.TurkeySlice, new ItemList(), 5);
		capacity?.BeforeSaving(SaveSystemType.FullWorld);
		Check("platter.vanilla-before-saving", Maximum(_platterSlice) == BuffetRules.VanillaPlatterMax, "max " + Maximum(_platterSlice));
		Check("platter.saved-not-overfull", Available(_platterSlice) == BuffetRules.VanillaPlatterMax, "5 portions saved as " + Available(_platterSlice));
		yield return new WaitForSecondsRealtime(0.8f);
		// At night vanilla ReplaceLimitedProvidersAtNight rewrites every limited provider each frame (EmptyAtNight → 0, else the
		// maximum), so the 5 portions cannot survive the night anyway (batch test: 0): there the check is size 6 + vanilla's value.
		bool night = Count(typeof(SIsNightTime)) > 0;
		// The platter is a dynamic provider: vanilla RemoveDynamicProvidersAtNight empties it every night frame (round 2: 0).
		bool emptyAtNight = Ok(_platterSlice) && (_em.GetComponentData<CItemProvider>(_platterSlice).EmptyAtNight || (_em.HasComponent<CDynamicItemProvider>(_platterSlice) && !_em.HasComponent<CPreservesContentsOvernight>(_platterSlice)));
		int wantPortions = night ? (emptyAtNight ? 0 : 6) : 5;
		Check("platter.reapplied-after-save", Maximum(_platterSlice) == 6 && Available(_platterSlice) == wantPortions, "max " + Maximum(_platterSlice) + " portions " + Available(_platterSlice) + " want " + wantPortions + (night ? " (night: vanilla refills/empties)" : " (5 given back)"));
		SetProvider(_platterSlice, BuffetRuleChecks.TurkeySlice, new ItemList(), 0);
		QolGate.Buffet = false;
		yield return new WaitForSecondsRealtime(0.8f);
		Check("platter.gate-off-vanilla", Maximum(_platterSlice) == BuffetRules.VanillaPlatterMax, "max " + Maximum(_platterSlice));
		QolGate.Buffet = true;
		BuffetSettings.PlatterMax?.Set(BuffetSettings.PlatterMaxDefault);
		yield return new WaitForSecondsRealtime(0.8f);
	}

	private IEnumerator ShopChecks()
	{
		GameData.Main.TryGet<Appliance>(BuffetRules.BuffetCounter, out Appliance buffet, warn_if_fail: false);
		bool origPurchasable = buffet != null && buffet.IsPurchasable;
		Season origSeason = buffet != null ? buffet.RestrictedToSeason : Season.Normal;
		Info("buffet counter purchasable " + origPurchasable + " season " + origSeason);
		BuffetSettings.AlwaysInShop?.Set(true);
		yield return Frames(4);
		Check("shop.always-in-pool", buffet != null && buffet.IsPurchasable && buffet.RestrictedToSeason == Season.Normal && BuffetShop.Applied, "purchasable " + buffet?.IsPurchasable + " season " + buffet?.RestrictedToSeason);
		BuffetSettings.AlwaysInShop?.Set(false);
		yield return Frames(4);
		Check("shop.restored", buffet != null && buffet.IsPurchasable == origPurchasable && buffet.RestrictedToSeason == origSeason && !BuffetShop.Applied, "purchasable " + buffet?.IsPurchasable + " season " + buffet?.RestrictedToSeason);
	}

	// ---------------------------------------------------------------- day 1

	private IEnumerator StartDay()
	{
		int day = Day();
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
		Check("setup.day-started", Count(typeof(SIsDayTime)) > 0, "day " + day + " -> " + Day());
		Refind();
	}

	/// <summary>
	/// Vanilla's day-start full save moves every entity to a temporary world and back, so the held handles are stale
	/// (round 3: "removed 0 test appliance(s)"): the test appliances are found again by tile and id.
	/// </summary>
	private void Refind()
	{
		if (_spots.Count < 4)
		{
			return;
		}
		Entity before = _counter;
		_stack = Core.QolSelfTestDay.Refind(_em, _stack, Tile(_spots[0]), BuffetRules.PlateStack);
		_counter = Core.QolSelfTestDay.Refind(_em, _counter, Tile(_spots[1]), BuffetRules.BuffetCounter);
		_platterSlice = Core.QolSelfTestDay.Refind(_em, _platterSlice, Tile(_spots[2]), BuffetRules.BuffetPlatter);
		_platterSauce = Core.QolSelfTestDay.Refind(_em, _platterSauce, Tile(_spots[3]), BuffetRules.BuffetPlatter);
		Info("test appliances after the day start: counter " + before + " -> " + _counter + ", ok " + (Ok(_stack) && Ok(_counter) && Ok(_platterSlice) && Ok(_platterSauce)));
	}

	private static Vector3 Tile(Vector2Int t) => new Vector3(t.x, 0f, t.y);

	private IEnumerator CustomerWalk()
	{
		yield return FindGroup();
		Check("day.group-seated", _group != Entity.Null, "group " + _group + " table " + _table + " member order " + _order);
		if (_group == Entity.Null)
		{
			yield break;
		}
		RewriteOrder();
		Check("day.order-plated", Phase() == PlatePhase.NeedsPlate, "phase " + Phase() + " items " + Items());

		// K-U5: nothing on the buffets, no plate trip.
		int plates0 = QolBuffetPieceAccept.PlatesTaken;
		yield return new WaitForSecondsRealtime(4f);
		Check("ku5.no-food-no-plate", QolBuffetPieceAccept.PlatesTaken == plates0 && Phase() == PlatePhase.NeedsPlate, "plates taken " + (QolBuffetPieceAccept.PlatesTaken - plates0) + " phase " + Phase());

		// K-U2: plate first.
		int stackBefore = Available(_stack);
		int proposals0 = QolBuffetPlateProposals.PlateProposals;
		Fill(true);
		yield return WaitFor(() => Phase() == PlatePhase.Holding, 45f);
		Check("ku2.plate-first", Phase() == PlatePhase.Holding && !Items().Contains(BuffetRules.Plate) && Items().Contains(BuffetRuleChecks.TurkeySlice) && QolBuffetPieceAccept.PlatesTaken == plates0 + 1,
			"items " + Items() + " plates taken " + (QolBuffetPieceAccept.PlatesTaken - plates0) + " stack " + stackBefore + " -> " + Available(_stack) + "; " + PlateDiag());
		Check("ku2.plate-proposals", QolBuffetPlateProposals.PlateProposals > proposals0, (QolBuffetPlateProposals.PlateProposals - proposals0) + " proposals");
		if (Phase() != PlatePhase.Holding)
		{
			yield break;
		}

		// K-U6: food gone, plate kept, no second plate.
		Fill(false);
		int pieces0 = QolBuffetPieceAccept.PiecesTaken;
		yield return new WaitForSecondsRealtime(1.5f);
		int view = ViewId(_customer);
		Check("r7.plates-pushed", view != 0 && BuffetRules.TryDecodePlates(QolBuffetPlatesBroadcast.LastPayload, out HashSet<int> ids) && ids.Contains(view), "view " + view + " payload " + QolBuffetPlatesBroadcast.LastPayload);
		BuffetPlateView.Tick();
		Check("r7.plate-drawn", BuffetPlateView.PlateOf(view) != null, "shown " + BuffetPlateView.ShownCount + " received " + BuffetPlateView.Received);
		yield return Capture("buffet-plate", CustomerPosition());
		yield return new WaitForSecondsRealtime(7f);
		Check("ku6.plate-kept-no-new-plate", Phase() == PlatePhase.Holding && QolBuffetPieceAccept.PlatesTaken == plates0 + 1 && QolBuffetPieceAccept.PiecesTaken == pieces0 && Items().Contains(BuffetRuleChecks.TurkeySlice),
			"phase " + Phase() + " items " + Items() + " going to buffet " + (_customer != Entity.Null && _em.Exists(_customer) && _em.HasComponent<CGoingToBuffet>(_customer)));

		// K-U2: food back = slice (main) first, then the sauce, then complete.
		int completed0 = QolBuffetPieceAccept.Completed;
		int dirt0 = DirtyPlates();
		Fill(true);
		yield return WaitFor(() => !Items().Contains(BuffetRuleChecks.TurkeySlice) || Satisfied(), 45f);
		Check("ku2.main-first", QolBuffetPieceAccept.PiecesTaken == pieces0 + 1 && !Items().Contains(BuffetRuleChecks.TurkeySlice) && Items().Contains(BuffetRuleChecks.Cranberry) && QolBuffetPieceAccept.PlatesTaken == plates0 + 1,
			"items " + Items() + " pieces " + (QolBuffetPieceAccept.PiecesTaken - pieces0) + " satisfied " + Satisfied());
		yield return WaitFor(Satisfied, 45f);
		Check("ku2.completed", Satisfied(), "satisfied " + Satisfied() + " completed by the override " + (QolBuffetPieceAccept.Completed - completed0) + " pieces " + (QolBuffetPieceAccept.PiecesTaken - pieces0));
		Check("ku2.order-restored", Satisfied() && BuffetRules.IsSubMultiset(FullOrder, Items().ToList()) && QolBuffetPieceAccept.PlatesTaken == plates0 + 1, "items " + Items() + " one plate in all");
		Check("ku2.dirty-plate", QolBuffetPieceAccept.Completed == completed0 + 1 && DirtyPlates() == dirt0 + 1, "completed by the override +" + (QolBuffetPieceAccept.Completed - completed0) + " dirty plates " + dirt0 + " -> " + DirtyPlates());
		Fill(false);

		yield return CounterWalks();

		// Gate off: a held plate goes back to its order (and onto the table, dirty).
		MakeHolding();
		int restored0 = QolBuffetCleanup.Restored;
		QolGate.Buffet = false;
		yield return Frames(4);
		BuffetPlateView.Tick();
		Check("off.order-given-back", QolBuffetCleanup.Restored == restored0 + 1 && Phase() == PlatePhase.NeedsPlate && !HasOriginal(), "phase " + Phase() + " items " + Items());
		Check("off.plates-cleared", QolBuffetPlatesBroadcast.LastPayload == BuffetRules.EncodePlates(null) && BuffetPlateView.ShownCount == 0, "payload " + QolBuffetPlatesBroadcast.LastPayload + " shown " + BuffetPlateView.ShownCount);
		QolGate.Buffet = true;
		yield return Frames(2);

		// R5: the group leaves holding a plate.
		MakeHolding();
		int dropped0 = QolBuffetPlateDrop.Dropped;
		if (_em.Exists(_group) && !_em.HasComponent<CGroupStartLeaving>(_group))
		{
			_em.AddComponent<CGroupStartLeaving>(_group);
		}
		yield return Frames(6);
		Check("r5.plate-left-on-table", QolBuffetPlateDrop.Dropped == dropped0 + 1, "dropped " + (QolBuffetPlateDrop.Dropped - dropped0));
	}

	/// <summary>
	/// Takes the order of every seated group that is ready to order, as a player pressing interact at its table does
	/// (vanilla GroupPromptForOrder adds CGroupPromptedForOrder). Without it nobody orders and the group's patience runs
	/// out (batch test: no group ordered, then a life was lost and the day restarted).
	/// </summary>
	private int TakeReadyOrders()
	{
		int n = 0;
		try
		{
			using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<CGroupReadyToOrder>(), ComponentType.Exclude<CGroupPromptedForOrder>()))
			using (NativeArray<Entity> ready = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity g in ready)
				{
					_em.AddComponent<CGroupPromptedForOrder>(g);
					n++;
				}
			}
		}
		catch (Exception)
		{
		}
		return n;
	}

	private IEnumerator FindGroup()
	{
		float until = Time.realtimeSinceStartup + 120f;
		while (Time.realtimeSinceStartup < until)
		{
			ClosePopups();
			TakeReadyOrders();
			using EntityQuery q = _em.CreateEntityQuery(typeof(CCustomerGroup), typeof(CWaitingForItem), typeof(CAssignedTable), typeof(CGroupMember));
			using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
			foreach (Entity g in groups)
			{
				Entity table = _em.GetComponentData<CAssignedTable>(g).Table;
				if (!BuffetEcs.TablePosition(_em, table, out Vector3 at) || RoomAt(at) != _room)
				{
					continue;
				}
				DynamicBuffer<CWaitingForItem> orders = _em.GetBuffer<CWaitingForItem>(g);
				for (int i = 0; i < orders.Length; i++)
				{
					CWaitingForItem o = orders[i];
					DynamicBuffer<CGroupMember> members = _em.GetBuffer<CGroupMember>(g);
					if (o.Satisfied || o.Item == Entity.Null || !_em.Exists(o.Item) || o.MemberIndex < 0 || o.MemberIndex >= members.Length)
					{
						continue;
					}
					_group = g;
					_table = table;
					_order = i;
					_customer = members[o.MemberIndex].Customer;
					yield break;
				}
			}
			yield return new WaitForSecondsRealtime(1f);
		}
	}

	private void RewriteOrder()
	{
		DynamicBuffer<CWaitingForItem> orders = _em.GetBuffer<CWaitingForItem>(_group);
		CWaitingForItem o = orders[_order];
		Info("rewriting order " + Name(o.ItemID) + " of member " + o.MemberIndex + " to Turkey - Plated + Cranberry Sauce");
		o.ItemID = BuffetRuleChecks.TurkeyPlated;
		o.DirtItem = BuffetRules.PlateDirty;
		o.Satisfied = false;
		orders[_order] = o;
		CItem item = _em.GetComponentData<CItem>(o.Item);
		item.ID = BuffetRuleChecks.TurkeyPlated;
		item.IsGroup = true;
		item.Items = new ItemList(new List<int>(FullOrder));
		_em.SetComponentData(o.Item, item);
		if (_em.HasComponent<COriginalOrderBeforePiecemeal>(o.Item))
		{
			_em.RemoveComponent<COriginalOrderBeforePiecemeal>(o.Item);
		}
		// Both start as pizza: nothing on the counter yet, so neither is fetched (K-U5) and the group keeps waiting after the first.
		_turkeyOrder = AppendOrder(BuffetRuleChecks.PizzaPlated, PizzaOrder, o.MemberIndex, o.Reward, o.SourceMenuItem);
		_pizzaOrder = AppendOrder(BuffetRuleChecks.PizzaPlated, PizzaOrder, o.MemberIndex, o.Reward, o.SourceMenuItem);
		Info("added 2 plated orders for member " + o.MemberIndex + " at " + _turkeyOrder + " / " + _pizzaOrder);
	}

	/// <summary>Appends an order for <paramref name="member"/> as vanilla AssignMenuRequests.OrderItem does; returns its index.</summary>
	private int AppendOrder(int itemId, int[] items, int member, int reward, int sourceMenuItem)
	{
		EntityContext ctx = new EntityContext(_em);
		Entity item = ctx.CreateItemGroup(itemId, new ItemList(new List<int>(items)));
		CItem made = _em.GetComponentData<CItem>(item);
		made.ID = itemId;
		made.IsGroup = true;
		made.Items = new ItemList(new List<int>(items));
		_em.SetComponentData(item, made);
		ctx.Set(item, new CRequestItemOf { Group = _group });
		DynamicBuffer<CWaitingForItem> orders = _em.GetBuffer<CWaitingForItem>(_group);
		orders.Add(new CWaitingForItem
		{
			ItemID = itemId,
			Item = item,
			Reward = reward,
			MemberIndex = member,
			IsSide = false,
			DirtItem = BuffetRules.PlateDirty,
			SourceMenuItem = sourceMenuItem,
			Satisfied = false
		});
		return orders.Length - 1;
	}

	/// <summary>Order <paramref name="index"/> becomes <paramref name="itemId"/> with <paramref name="items"/>, nothing taken yet.</summary>
	private void SetOrder(int index, int itemId, int[] items)
	{
		if (!_em.Exists(_group) || index < 0)
		{
			return;
		}
		DynamicBuffer<CWaitingForItem> orders = _em.GetBuffer<CWaitingForItem>(_group);
		CWaitingForItem o = orders[index];
		o.ItemID = itemId;
		o.Satisfied = false;
		orders[index] = o;
		CItem item = _em.GetComponentData<CItem>(o.Item);
		item.ID = itemId;
		item.IsGroup = true;
		item.Items = new ItemList(new List<int>(items));
		_em.SetComponentData(o.Item, item);
		if (_em.HasComponent<COriginalOrderBeforePiecemeal>(o.Item))
		{
			_em.RemoveComponent<COriginalOrderBeforePiecemeal>(o.Item);
		}
	}

	private void MarkSatisfied(int index)
	{
		if (!_em.Exists(_group) || index < 0)
		{
			return;
		}
		DynamicBuffer<CWaitingForItem> orders = _em.GetBuffer<CWaitingForItem>(_group);
		CWaitingForItem o = orders[index];
		o.Satisfied = true;
		orders[index] = o;
	}

	private void ResetPatience()
	{
		if (_em.Exists(_group) && _em.HasComponent<CPatience>(_group))
		{
			CPatience patience = _em.GetComponentData<CPatience>(_group);
			patience.ResetTime();
			_em.SetComponentData(_group, patience);
		}
	}

	/// <summary>Dirty plates waiting on the table set (vanilla AddDirtItems / QoL plate drop; SpawnTableDirt empties it after eating).</summary>
	private int DirtyPlates()
	{
		if (_table == Entity.Null || !_em.Exists(_table) || !_em.HasComponent<CDirtItem>(_table))
		{
			return -1;
		}
		DynamicBuffer<CDirtItem> dirt = _em.GetBuffer<CDirtItem>(_table);
		int n = 0;
		for (int i = 0; i < dirt.Length; i++)
		{
			if (dirt[i].ID == BuffetRules.PlateDirty)
			{
				n++;
			}
		}
		return n;
	}

	private Entity CounterHeld()
	{
		Entity held = Ok(_counter) && _em.HasComponent<CItemHolder>(_counter) ? _em.GetComponentData<CItemHolder>(_counter).HeldItem : Entity.Null;
		return held != Entity.Null && _em.Exists(held) ? held : Entity.Null;
	}

	private int CounterItemId()
	{
		Entity held = CounterHeld();
		return held != Entity.Null && _em.HasComponent<CItem>(held) ? _em.GetComponentData<CItem>(held).ID : 0;
	}

	private int CounterPortions()
	{
		Entity held = CounterHeld();
		return held != Entity.Null && _em.HasComponent<CSplittableItem>(held) ? _em.GetComponentData<CSplittableItem>(held).RemainingCount : -1;
	}

	/// <summary>A whole dish onto the Buffet Counter (as a player would put it down; R2 lets whole dishes on).</summary>
	private void PutOnCounter(int itemId, int[] components)
	{
		ClearCounter();
		if (!Ok(_counter))
		{
			return;
		}
		EntityContext ctx = new EntityContext(_em);
		Entity item = components == null ? ctx.CreateItem(itemId) : ctx.CreateItemGroup(itemId, new ItemList(new List<int>(components)));
		ctx.UpdateHolder(item, _counter);
	}

	private void ClearCounter()
	{
		Entity held = CounterHeld();
		if (held == Entity.Null)
		{
			return;
		}
		new EntityContext(_em).UpdateHolder(held, Entity.Null);
		_em.DestroyEntity(held);
	}

	/// <summary>
	/// Design self-test ①: whole dishes on the Buffet Counter served one portion per order. A whole turkey (vanilla explicit split)
	/// and then a whole pizza (split by copying: the QoL copy-split proposal; the vanilla whole-pizza proposal must never fill one
	/// order) — each order fetches its plate, takes one portion, completes and leaves one dirty plate.
	/// </summary>
	private IEnumerator CounterWalks()
	{
		int mainOrder = _order;
		if (_turkeyOrder < 0 || _pizzaOrder < 0 || !_em.Exists(_group))
		{
			Check("big.turkey-portion", ok: false, "no extra orders");
			Check("big.pizza-portion", ok: false, "no extra orders");
			Check("big.pizza-copy-split", ok: false, "no extra orders");
			yield break;
		}

		// Turkey: one slice from the counter, sauce from the platter.
		_order = _turkeyOrder;
		SetOrder(_order, BuffetRuleChecks.TurkeyPlated, FullOrder);
		SetProvider(_platterSlice, BuffetRuleChecks.TurkeySlice, new ItemList(), 0);
		SetProvider(_platterSauce, BuffetRuleChecks.Cranberry, new ItemList(new List<int> { 163163953, -849164789 }), 3);
		PutOnCounter(BuffetRuleChecks.TurkeyCooked, null);
		ResetPatience();
		yield return Frames(2);
		int portions0 = CounterPortions();
		int dirt0 = DirtyPlates();
		int plates0 = QolBuffetPieceAccept.PlatesTaken;
		yield return WaitFor(Satisfied, 90f);
		Check("big.turkey-portion", Satisfied() && CounterItemId() == BuffetRuleChecks.TurkeyCooked && CounterPortions() == portions0 - 1 && QolBuffetPieceAccept.PlatesTaken == plates0 + 1 && DirtyPlates() == dirt0 + 1,
			"satisfied " + Satisfied() + " counter " + Name(CounterItemId()) + " portions " + portions0 + " -> " + CounterPortions() + " plates +" + (QolBuffetPieceAccept.PlatesTaken - plates0) + " dirty " + dirt0 + " -> " + DirtyPlates() + " items " + Items());
		MarkSatisfied(_order);

		// Pizza: one copy-split slice, the whole pizza stays on the counter.
		SetProvider(_platterSauce, BuffetRuleChecks.Cranberry, new ItemList(), 0);
		_order = _pizzaOrder;
		SetOrder(_order, BuffetRuleChecks.PizzaPlated, PizzaOrder);
		PutOnCounter(BuffetRuleChecks.PizzaCooked, PizzaWhole);
		ResetPatience();
		yield return Frames(2);
		portions0 = CounterPortions();
		dirt0 = DirtyPlates();
		int copy0 = QolBuffetPlateProposals.CopyProposals;
		yield return WaitFor(Satisfied, 90f);
		Check("big.pizza-portion", Satisfied() && CounterItemId() == BuffetRuleChecks.PizzaCooked && CounterPortions() == portions0 - 1 && DirtyPlates() == dirt0 + 1,
			"satisfied " + Satisfied() + " counter " + Name(CounterItemId()) + " portions " + portions0 + " -> " + CounterPortions() + " dirty " + dirt0 + " -> " + DirtyPlates() + " items " + Items());
		Check("big.pizza-copy-split", QolBuffetPlateProposals.CopyProposals > copy0, (QolBuffetPlateProposals.CopyProposals - copy0) + " copy-split proposals");
		MarkSatisfied(_order);
		ClearCounter();
		_order = mainOrder;
		yield return Frames(2);
	}

	/// <summary>The order as if the plate and the slice were taken (sauce still to fetch).</summary>
	private void MakeHolding()
	{
		if (!_em.Exists(_group))
		{
			return;
		}
		DynamicBuffer<CWaitingForItem> orders = _em.GetBuffer<CWaitingForItem>(_group);
		CWaitingForItem o = orders[_order];
		o.Satisfied = false;
		orders[_order] = o;
		_em.SetComponentData(o.Item, new CItem { ID = BuffetRuleChecks.TurkeyPlated, IsGroup = true, Items = new ItemList(BuffetRuleChecks.Cranberry) });
		COriginalOrderBeforePiecemeal original = new COriginalOrderBeforePiecemeal { ItemID = BuffetRuleChecks.TurkeyPlated, OriginalItems = new ItemList(new List<int>(FullOrder)) };
		if (_em.HasComponent<COriginalOrderBeforePiecemeal>(o.Item))
		{
			_em.SetComponentData(o.Item, original);
		}
		else
		{
			_em.AddComponentData(o.Item, original);
		}
	}

	private void Fill(bool food)
	{
		SetProvider(_platterSlice, BuffetRuleChecks.TurkeySlice, new ItemList(), food ? 3 : 0);
		SetProvider(_platterSauce, BuffetRuleChecks.Cranberry, new ItemList(new List<int> { 163163953, -849164789 }), food ? 3 : 0);
	}

	private void SetProvider(Entity e, int item, ItemList components, int available)
	{
		if (!Ok(e))
		{
			return;
		}
		CItemProvider p = _em.GetComponentData<CItemProvider>(e);
		p.ProvidedItem = item;
		p.ProvidedComponents = components;
		p.Available = available;
		_em.SetComponentData(e, p);
	}

	private CWaitingForItem Order() => _em.Exists(_group) ? _em.GetBuffer<CWaitingForItem>(_group)[_order] : default(CWaitingForItem);

	private PlatePhase Phase() => _em.Exists(_group) ? BuffetEcs.Phase(_em, Order()) : PlatePhase.NotPlated;

	private bool Satisfied() => _em.Exists(_group) && Order().Satisfied;

	private bool HasOriginal() => _em.Exists(_group) && _em.HasComponent<COriginalOrderBeforePiecemeal>(Order().Item);

	private string ItemsText(int[] a) => string.Join("+", a.Select(Name));

	private int[] ItemsRaw()
	{
		CWaitingForItem o = Order();
		return o.Item != Entity.Null && _em.Exists(o.Item) && _em.HasComponent<CItem>(o.Item) ? BuffetEcs.Arr(_em.GetComponentData<CItem>(o.Item).Items) : new int[0];
	}

	private ItemsView Items() => new ItemsView(ItemsRaw(), this);

	private readonly struct ItemsView
	{
		private readonly int[] _ids;

		private readonly BuffetSelfTest _test;

		public ItemsView(int[] ids, BuffetSelfTest test)
		{
			_ids = ids;
			_test = test;
		}

		public bool Contains(int id) => Array.IndexOf(_ids, id) >= 0;

		public List<int> ToList() => new List<int>(_ids);

		public override string ToString() => _test.ItemsText(_ids);
	}

	private int ViewId(Entity e) => e != Entity.Null && _em.Exists(e) && _em.HasComponent<CLinkedView>(e) ? _em.GetComponentData<CLinkedView>(e).Identifier.Identifier : 0;

	private Vector3 CustomerPosition() => _customer != Entity.Null && _em.Exists(_customer) && _em.HasComponent<CPosition>(_customer) ? (Vector3)_em.GetComponentData<CPosition>(_customer).Position : Vector3.zero;

	private int Maximum(Entity e) => Ok(e) ? _em.GetComponentData<CItemProvider>(e).Maximum : -1;

	/// <summary>Why no plate trip happened (FAIL detail): the accept system's last plan, the buffets' vanilla path marks, the customer.</summary>
	private string PlateDiag()
	{
		string Marks(string name, Entity e) => name + (Ok(e) ? "[avail " + Available(e) + (_em.HasComponent<CProvidesBuffet>(e) ? " buffet" : " NO-buffet") + (_em.HasComponent<CPathable>(e) ? " pathable" : " NOT-pathable") + (_em.HasComponent<CEmptyAhead>(e) ? " empty-ahead" : " NOT-empty-ahead") + "]" : "[gone]");
		string customer = _customer == Entity.Null || !_em.Exists(_customer) ? "none" : "at " + CustomerPosition() + (_em.HasComponent<CGoingToBuffet>(_customer) ? " going to buffet " + _em.GetComponentData<CGoingToBuffet>(_customer).Buffet : " not going") + (_em.HasComponent<CMoveToLocation>(_customer) ? " moving to " + _em.GetComponentData<CMoveToLocation>(_customer).Location : "");
		return "accept: updates " + QolBuffetPieceAccept.DiagUpdates + " with proposals " + QolBuffetPieceAccept.DiagWithProposals + ", last buffet proposals " + QolBuffetPieceAccept.DiagBuffetProposals + " stack proposals " + QolBuffetPieceAccept.DiagStackProposals
			+ " candidates " + QolBuffetPieceAccept.DiagCandidates + " allowed " + QolBuffetPieceAccept.DiagAllowed + " plate accepts " + QolBuffetPieceAccept.DiagPlateAccepts + "; "
			+ Marks("stack", _stack) + " " + Marks("counter", _counter) + " " + Marks("slice platter", _platterSlice) + " " + Marks("sauce platter", _platterSauce) + "; customer " + customer;
	}

	private int Available(Entity e) => Ok(e) && _em.HasComponent<CItemProvider>(e) ? _em.GetComponentData<CItemProvider>(e).Available : -1;

	private bool Ok(Entity e) => e != Entity.Null && _em.Exists(e) && _em.HasComponent<CAppliance>(e);

	private static IEnumerator WaitFor(Func<bool> done, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < until && !done())
		{
			yield return new WaitForSecondsRealtime(0.25f);
		}
	}

	// ---------------------------------------------------------------- cleanup

	private IEnumerator Cleanup()
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		if (_em.Exists(_group))
		{
			MarkSatisfied(_turkeyOrder);
			MarkSatisfied(_pizzaOrder);
		}
		Refind();
		ClearCounter();
		int removed = 0;
		foreach (Entity e in _spawned.Concat(new[] { _stack, _counter, _platterSlice, _platterSauce }).Distinct())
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
		yield return Frames(4);
		Info("removed " + removed + " test appliance(s)");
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

	private int RoomAt(Vector3 p) => _layout != null && _layout.TryGetValue((Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z)), out CLayoutRoomTile t) ? t.RoomID : 0;

	private bool DiningAt(Vector3 p) => _layout != null && _layout.TryGetValue((Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z)), out CLayoutRoomTile t) && t.RoomID != 0 && t.Type == RoomType.Dining;

	/// <summary>
	/// A table in a dining room first (a table opened on the street in front of the door, where vanilla drops parcels, is no
	/// dining table for this test), else any table in a room; a table set first, else the table appliance itself.
	/// </summary>
	private Entity FirstTable(out Vector3 position)
	{
		foreach (bool diningOnly in new[] { true, false })
		{
			Func<Vector3, bool> ok = p => diningOnly ? DiningAt(p) : RoomAt(p) != 0;
			using (EntityQuery q = _em.CreateEntityQuery(typeof(CTableSet), typeof(CTableSetParts)))
			using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity t in all)
				{
					if (BuffetEcs.TablePosition(_em, t, out position) && ok(position))
					{
						return t;
					}
				}
			}
			// No table set yet (vanilla builds them in its table update): the table appliance itself.
			using (EntityQuery q = _em.CreateEntityQuery(typeof(CApplianceTable), typeof(CPosition)))
			using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity t in all)
				{
					if (!_em.HasComponent<CHeldBy>(t) && BuffetEcs.TablePosition(_em, t, out position) && ok(position))
					{
						return t;
					}
				}
			}
		}
		position = Vector3.zero;
		return Entity.Null;
	}

	private bool FreeTile(Vector2Int t)
	{
		IntVector3 p = new IntVector3(t.x, 0, t.y);
		return _tiles.GetPrimaryOccupant(p) == Entity.Null && _tiles.GetOccupant(p) == Entity.Null;
	}

	/// <summary>Free inside tiles of <paramref name="room"/> whose tile ahead (+z, the default facing) is free and in the room too; nearest the table first, apart from each other.</summary>
	private List<Vector2Int> SpotsInRoom(int room, int wanted, Vector3 near)
	{
		List<Vector2Int> found = new List<Vector2Int>();
		Vector2 door = new Vector2(_door.x, _door.z);
		foreach (KeyValuePair<(int x, int z), CLayoutRoomTile> kv in _layout.OrderBy(k => Vector2.Distance(new Vector2(k.Key.x, k.Key.z), new Vector2(near.x, near.z))))
		{
			if (found.Count >= wanted)
			{
				break;
			}
			Vector2Int t = new Vector2Int(kv.Key.x, kv.Key.z);
			Vector2Int ahead = new Vector2Int(t.x, t.y + 1);
			if (kv.Value.RoomID != room || room == 0 || !LayoutHelpers.IsInside(kv.Value.Type) || !FreeTile(t) || !FreeTile(ahead) || RoomAt(new Vector3(ahead.x, 0f, ahead.y)) != room
				|| Vector2.Distance(door, t) < 2.5f || Mathf.Abs(t.x - near.x) + Mathf.Abs(t.y - near.z) < 2f)
			{
				continue;
			}
			if (found.Any(f => Mathf.Abs(f.x - t.x) + Mathf.Abs(f.y - t.y) < 2 || (f.x == t.x && Mathf.Abs(f.y - t.y) <= 2)))
			{
				continue;
			}
			found.Add(t);
		}
		return found;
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

	// ---------------------------------------------------------------- small ECS helpers

	private static string Name(int id)
	{
		return GameData.Main.TryGet<GameDataObject>(id, out GameDataObject g, warn_if_fail: false) ? g.name : "#" + id;
	}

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

	private int Day() => Count(typeof(SDay)) == 1 ? GetSingleton<SDay>().Day : -1;

	private void RemoveAll(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		_em.RemoveComponent(q, component);
	}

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

	// ---------------------------------------------------------------- offscreen screenshot

	private IEnumerator Capture(string name, Vector3 focus)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		if (main == null)
		{
			Info("no main camera for " + name);
			yield break;
		}
		GameObject go = new GameObject("buffet self-test camera");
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
			camera.transform.position = focus + new Vector3(0f, 4.4f, -1.8f);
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
			Info("screenshot " + name + ".png focus " + focus);
		}
		catch (Exception ex)
		{
			Info("capture failed: " + ex.Message);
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

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the extras self-test)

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
