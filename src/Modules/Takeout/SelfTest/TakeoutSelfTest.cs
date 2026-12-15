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
using Kitchen.ShopBuilder;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.OrderHud;
using PlateUpQoL.Takeout.Ecs;
using PlateUpQoL.Takeout.Gdo;
using PlateUpQoL.Takeout.Logic;
using PlateUpQoL.Takeout.View;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Takeout.SelfTest;

/// <summary>
/// In-game self-test of the Edge Riders takeout module (WP15), inert unless the game is started with <c>--qol-takeout-selftest</c>
/// (<c>--qol-takeout-selftest-quit</c> quits afterwards, <c>--qol-takeout-selftest-out=DIR</c> sets the result folder).
/// Title -> HQ -> random restaurant (night 0), then:
/// <list type="bullet">
/// <item>mono.*: the pure rule / codec checks (<see cref="TakeoutRuleChecks"/>) on the game's Mono runtime;</item>
/// <item>gdo.* / prefab.*: the shelf GDO (properties, save-swap rule, price, 4-language card), the prefab (model, collider, view);</item>
/// <item>place.*: vanilla PerformPickUp / PerformDrop with the drop patch: refused in the middle of a room, placed at an outer wall facing
/// out, vanilla with the module off; wall.*: the wall segment behind the shelf hidden (screenshot);</item>
/// <item>rotate.* (corner only), validator.* (turned back to its wall, parcelled without one), shop.* (synthetic options through the
/// filter), save.* (saved as a vanilla Countertop, nothing of QoL left, restored);</item>
/// <item>day.*: the day is started; orders (≤ 4, one per dish), the takeout.state push, order bar cells, riders, bubbles, a delivery
/// (paid, plate back), a wrong dish refused, a timeout (one life, given back), module off (orders cancelled, shelf is a counter);</item>
/// <item>cleanup.*: no test appliance / item left, lives, gate and settings restored.</item>
/// </list>
/// Writes PASS / FAIL / SKIP lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class TakeoutSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-takeout-selftest";

	internal const string QuitArgument = "--qol-takeout-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-takeout-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp15/result";

	private const int PlateId = 793377380;

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static TakeoutSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private PickUpAndDropAppliance _dropSystem;

	private Entity _player;

	private Entity _shelf;

	private Vector2Int _wall;

	private TakeoutSide _wallSide;

	private Vector2Int _middle;

	private Vector2Int? _corner;

	private int _appliancesBefore;

	private int _shelvesBefore;

	private int _livesBefore = -1;

	private readonly List<Entity> _spawned = new List<Entity>();

	private Dictionary<(int x, int z), CLayoutRoomTile> _layout;

	private Vector3 _door;

	private static void Log(object m) => Debug.Log(TakeoutModule.LogPrefix + m);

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
		Application.onBeforeRender += EnsureRunner;
		Log("takeout self-test armed");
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
		GameObject go = new GameObject("QoL takeout self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<TakeoutSelfTest>();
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

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL takeout self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		MonoChecks();
		bool gate = QolGate.Takeout;
		float rate = TakeoutSettings.RateValue;
		int patience = (int)TakeoutSettings.PatienceValue;
		int price = TakeoutSettings.PriceValue;
		bool bubbles = TakeoutSettings.Bubbles?.Value ?? true;
		string sidecar = QolGdoSaveSwap.SidecarOverride;
		bool diagnostics = QolGdoSaveSwap.Diagnostics;
		QolGdoSaveSwap.SidecarOverride = Path.Combine(OutDir, "gdo-swap.json");
		yield return StartRun();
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
		QolGate.Takeout = gate;
		TakeoutSettings.Rate?.Set(rate);
		TakeoutSettings.PatienceSec?.Set(patience);
		TakeoutSettings.Price?.Set(price);
		TakeoutSettings.Bubbles?.Set(bubbles);
		yield return CleanupChecks(gate);
		QolGdoSaveSwap.SidecarOverride = sidecar;
		QolGdoSaveSwap.Diagnostics = diagnostics;
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private void MonoChecks()
	{
		int pass = 0;
		int fail = 0;
		try
		{
			TakeoutRuleChecks.Run(delegate(string name, bool ok, string detail)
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
		Check("mono.offline-checks", fail == 0 && pass == TakeoutRuleChecks.Count, pass + " passed, " + fail + " failed (expected " + TakeoutRuleChecks.Count + ") on " + Environment.Version);
	}

	// ---------------------------------------------------------------- the checks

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
		_dropSystem = _world.GetExistingSystem<PickUpAndDropAppliance>();
		until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && Count(typeof(SIsNightTime)) == 0)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2f);
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && GameInfo.IsPreparationTime, "prep=" + GameInfo.IsPreparationTime);
		_player = First(typeof(CPlayer));
		Check("setup.systems", _tiles != null && _dropSystem != null && _player != Entity.Null, "tiles=" + (_tiles != null) + " drop=" + (_dropSystem != null) + " player=" + _player);
		if (_tiles == null || _dropSystem == null || _player == Entity.Null)
		{
			yield break;
		}
		QolGate.Takeout = true;
		TakeoutSettings.Bubbles?.Set(true);
		_appliancesBefore = Count(typeof(CAppliance));
		_shelvesBefore = ShelfEntities().Count;
		GdoChecks();
		ReadLayout();
		if (!FindSpots())
		{
			Check("setup.spots", ok: false, "no free outer-wall tile / middle tile in this restaurant");
			yield break;
		}
		Info("wall " + _wall + " (" + _wallSide + ") middle " + _middle + " corner " + (_corner?.ToString() ?? "none") + " door " + _door);
		yield return PlaceChecks();
		if (_shelf == Entity.Null)
		{
			yield break;
		}
		yield return WallChecks();
		yield return RotateChecks();
		yield return ValidatorChecks();
		ShopChecks();
		SaveChecks();
		yield return DayChecks();
	}

	// ---------------------------------------------------------------- GDO / prefab

	private void GdoChecks()
	{
		Appliance gdo = TakeoutShelfGdo.Registered;
		Check("gdo.registered", TakeoutShelfGdo.Id != 0 && gdo != null && gdo.ID == TakeoutShelfGdo.Id && GameData.Main.TryGet<Appliance>(TakeoutShelfGdo.Id, out _, warn_if_fail: false), "id " + TakeoutShelfGdo.Id);
		if (gdo == null)
		{
			return;
		}
		List<string> props = gdo.Properties?.Select(p => p.GetType().Name).ToList() ?? new List<string>();
		Check("gdo.properties", props.Contains(nameof(CItemHolder)) && props.Contains(nameof(CTakeoutShelf)) && props.Contains(nameof(CFixedRotation)) && !props.Contains("CMustHaveWall"), string.Join(",", props));
		Check("gdo.swap-rule", QolGdoSaveSwap.TryGet(TakeoutShelfGdo.Id, out QolGdoSwapEntry entry) && entry.VanillaId == TakeoutGame.CountertopId && entry.SidecarKey == TakeoutModule.SidecarKey, entry == null ? "not registered" : entry.VanillaId + " " + entry.SidecarKey);
		TakeoutSettings.Price?.Set(90);
		int applied = TakeoutShelfGdo.ApplyPrice();
		Check("gdo.price-setting", applied == 90 && gdo.PurchaseCost == 90, "price " + gdo.PurchaseCost);
		TakeoutSettings.Price?.Set(TakeoutRules.PriceDefault);
		TakeoutShelfGdo.ApplyPrice();
		Check("gdo.shop-flags", gdo.IsPurchasable && (gdo.ShoppingTags & ShoppingTags.FrontOfHouse) != 0, "tags " + gdo.ShoppingTags + " purchasable " + gdo.IsPurchasable);
		Check("gdo.info-4-languages", gdo.Info != null && gdo.Info.Has(Locale.English) && gdo.Info.Has(Locale.ChineseSimplified) && gdo.Info.Has(Locale.ChineseTraditional) && gdo.Info.Has(Locale.German) && gdo.Info.Get(Locale.ChineseSimplified).Name != gdo.Info.Get(Locale.English).Name, "en " + gdo.Info?.Get(Locale.English)?.Name + " / zh " + gdo.Info?.Get(Locale.ChineseSimplified)?.Name);
		GameObject prefab = gdo.Prefab;
		Check("prefab.model", prefab != null && TakeoutShelfPrefab.ModelAttached && prefab.GetComponent<TakeoutShelfView>() != null && prefab.GetComponent<TakeoutShelfView>().Model != null, TakeoutShelfPrefab.Problem);
		BoxCollider box = prefab != null ? prefab.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(c => c.enabled && !c.isTrigger && c.gameObject.name == "takeout collider") : null;
		int otherSolid = prefab != null ? prefab.GetComponentsInChildren<Collider>(true).Count(c => c.enabled && !c.isTrigger && c != box) : -1;
		Check("prefab.half-tile-collider", box != null && Mathf.Abs(box.size.z - 0.5f) < 0.01f && Mathf.Abs(box.center.z - 0.5f) < 0.01f && otherSolid == 0, "box " + (box != null ? box.center + " " + box.size : "none") + " other solid " + otherSolid + " replaced " + TakeoutShelfPrefab.CollidersReplaced);
	}

	// ---------------------------------------------------------------- placement

	private IEnumerator PlaceChecks()
	{
		Entity shelf = Entity.Null;
		yield return Spawn(TakeoutShelfGdo.Id, _middle, TakeoutSide.Up, e => shelf = e);
		Check("place.spawned", shelf != Entity.Null && _em.HasComponent<CTakeoutShelf>(shelf) && _em.HasComponent<CItemHolder>(shelf) && _em.HasComponent<CFixedRotation>(shelf), "entity " + shelf);
		if (shelf == Entity.Null)
		{
			yield break;
		}
		if (!BeforeRun())
		{
			Check("place.drop-system", ok: false, "PickUpAndDropAppliance.BeforeRun failed");
			yield break;
		}
		Check("place.picked-up", PickUp(_middle) && Held(_player) == shelf, "held " + Held(_player));
		int refused = TakeoutDropPatch.Refused;
		bool middleDrop = Drop(_middle);
		Check("place.middle-refused", !middleDrop && Held(_player) == shelf && TakeoutDropPatch.Refused == refused + 1, "drop " + middleDrop + " refused " + refused + "->" + TakeoutDropPatch.Refused);
		bool wallDrop = Drop(_wall);
		yield return Frames(2);
		TakeoutSide side = SideOf(shelf);
		Vector3 at = _em.GetComponentData<CPosition>(shelf).Position;
		Check("place.wall-faces-outside", wallDrop && Held(_player) == Entity.Null && side == _wallSide && Mathf.RoundToInt(at.x) == _wall.x && Mathf.RoundToInt(at.z) == _wall.y, "drop " + wallDrop + " side " + side + " (want " + _wallSide + ") at " + at);
		// Module off = vanilla: the middle of the room is fine again.
		BeforeRun();
		bool picked = PickUp(_wall);
		QolGate.Takeout = false;
		bool offDrop = Drop(_middle);
		Check("place.module-off-vanilla", picked && offDrop && Held(_player) == Entity.Null, "pick " + picked + " drop " + offDrop);
		QolGate.Takeout = true;
		BeforeRun();
		bool back = PickUp(_middle) && Drop(_wall);
		yield return Frames(2);
		Check("place.back-at-wall", back && SideOf(shelf) == _wallSide && Held(_player) == Entity.Null, "side " + SideOf(shelf));
		_shelf = shelf;
	}

	private IEnumerator WallChecks()
	{
		yield return new WaitForSecondsRealtime(1.5f);
		TakeoutShelfView view = ViewAt(_wall);
		Check("wall.view", view != null && view.Standing && view.Outside == _wallSide, view == null ? "no shelf view at " + _wall : "standing " + view.Standing + " outside " + view.Outside);
		List<Vector2> hiddenAt = view != null ? view.HiddenWallPoints : new List<Vector2>();
		bool behind = hiddenAt.Count > 0 && hiddenAt.All(p => TakeoutRules.IsShelfWall(_wall.x, _wall.y, _wallSide, p.x, p.y));
		Check("wall.hidden-behind-shelf", view != null && view.HiddenWallRenderers > 0 && behind, "renderers hidden " + view?.HiddenWallRenderers + " segments " + string.Join(" ", hiddenAt.Select(p => "(" + p.x.ToString("0.0", CultureInfo.InvariantCulture) + "," + p.y.ToString("0.0", CultureInfo.InvariantCulture) + ")")) + " shelf " + _wall + " " + _wallSide);
		Check("wall.hidden-still-solid", view != null && hiddenAt.Count > 0 && view.HiddenWallsSolid, "segments " + hiddenAt.Count + " solid " + view?.HiddenWallsSolid);
		yield return Capture("takeout_shelf_wall", new Vector3(_wall.x, 0f, _wall.y), 3f);
	}

	private IEnumerator RotateChecks()
	{
		if (!_corner.HasValue)
		{
			Skip("rotate.corner", "no free corner tile with two outer walls");
			yield break;
		}
		List<TakeoutSide> valid = TakeoutGame.ValidSides(_tiles, new Vector3(_corner.Value.x, 0f, _corner.Value.y));
		Entity c = Entity.Null;
		yield return Spawn(TakeoutShelfGdo.Id, _corner.Value, valid[0], e => c = e);
		TakeoutRotateShelf system = _world.GetExistingSystem<TakeoutRotateShelf>();
		MethodInfo isPossible = AccessTools.Method(typeof(TakeoutRotateShelf), "IsPossible");
		MethodInfo perform = AccessTools.Method(typeof(TakeoutRotateShelf), "Perform");
		bool ok = false;
		string detail = "";
		try
		{
			InteractionData data = new InteractionData
			{
				Interactor = _player,
				Context = new EntityContext(_em),
				Attempt = new CAttemptingInteraction { Target = c, Location = new Vector3(_corner.Value.x, 0f, _corner.Value.y), Type = InteractionType.Act, Mode = InteractionMode.Appliances }
			};
			object[] args = { data };
			bool possible = (bool)isPossible.Invoke(system, args);
			perform.Invoke(system, args);
			TakeoutSide after = SideOf(c);
			ok = possible && after == valid[1];
			detail = "valid " + string.Join(",", valid) + " possible " + possible + " after " + after;
		}
		catch (Exception ex)
		{
			detail = (ex.InnerException ?? ex).Message;
		}
		Check("rotate.corner-other-wall", ok, detail);
		Remove(c);
	}

	private IEnumerator ValidatorChecks()
	{
		TakeoutNightValidator validator = _world.GetExistingSystem<TakeoutNightValidator>();
		if (validator == null)
		{
			Check("validator.system", ok: false, "no TakeoutNightValidator");
			yield break;
		}
		TakeoutSide inward = TakeoutRules.RotateCW(TakeoutRules.RotateCW(_wallSide));
		CPosition p = _em.GetComponentData<CPosition>(_shelf);
		_em.SetComponentData(_shelf, new CPosition(p.Position, TakeoutGame.RotationOf(inward)));
		validator.CheckAll(immediate: true);
		Check("validator.turns-back-to-wall", SideOf(_shelf) == _wallSide, "side " + SideOf(_shelf));
		Entity lost = Entity.Null;
		yield return Spawn(TakeoutShelfGdo.Id, _middle, TakeoutSide.Up, e => lost = e);
		HashSet<Entity> shelvesBefore = new HashSet<Entity>(ShelfEntities());
		int parcelled = TakeoutNightValidator.Parcelled;
		validator.CheckAll(immediate: true);
		yield return Frames(3);
		yield return new WaitForSecondsRealtime(1f);
		Entity letter = Entity.Null;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CLetterAppliance)))
		using (NativeArray<Entity> letters = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity l in letters)
			{
				if (_em.GetComponentData<CLetterAppliance>(l).ApplianceID == TakeoutShelfGdo.Id)
				{
					letter = l;
				}
			}
		}
		// A third-party "auto open envelopes" mod opens the parcel at once: then a new shelf appliance stands at the door.
		Entity unpacked = ShelfEntities().FirstOrDefault(e => !shelvesBefore.Contains(e) && e != _shelf && e != lost);
		Check("validator.no-wall-parcelled", !_em.Exists(lost) && (letter != Entity.Null || unpacked != Entity.Null) && TakeoutNightValidator.Parcelled == parcelled + 1, "shelf exists " + _em.Exists(lost) + " letter " + letter + " unpacked " + unpacked);
		// The letter goes at once too: an auto-open mod (or a player) would unpack it into a second shelf before the day checks.
		if (letter != Entity.Null && !Remove(letter))
		{
			_spawned.Add(letter);
		}
		// Taken away at once: the day checks count orders on one shelf (round 3: the unpacked shelf at the door got its own
		// order, "2 orders (main dishes 1)").
		if (unpacked != Entity.Null && !Remove(unpacked))
		{
			_spawned.Add(unpacked);
		}
	}

	private List<Entity> ShelfEntities()
	{
		List<Entity> list = new List<Entity>();
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in all)
			{
				if (_em.GetComponentData<CAppliance>(e).ID == TakeoutShelfGdo.Id)
				{
					list.Add(e);
				}
			}
		}
		return list;
	}

	private void ShopChecks()
	{
		TakeoutShopFilter filter = _world.GetExistingSystem<TakeoutShopFilter>();
		MethodInfo run = AccessTools.Method(typeof(TakeoutShopFilter), "Filter");
		if (filter == null || run == null || !GameData.Main.TryGet<Appliance>(TakeoutGame.LeftoversBagStationId, out Appliance bag, warn_if_fail: false))
		{
			Check("shop.filter", ok: false, "filter " + (filter != null) + " bag station " + GameData.Main.TryGet<Appliance>(TakeoutGame.LeftoversBagStationId, out _, warn_if_fail: false));
			return;
		}
		Entity a = _em.CreateEntity();
		_em.AddComponentData(a, new CShopBuilderOption(TakeoutShelfGdo.Registered));
		Entity b = _em.CreateEntity();
		_em.AddComponentData(b, new CShopBuilderOption(bag));
		try
		{
			run.Invoke(filter, null);
			bool onOk = !_em.GetComponentData<CShopBuilderOption>(a).IsRemoved && _em.GetComponentData<CShopBuilderOption>(b).IsRemoved;
			_em.SetComponentData(b, new CShopBuilderOption(bag));
			QolGate.Takeout = false;
			run.Invoke(filter, null);
			bool offOk = _em.GetComponentData<CShopBuilderOption>(a).IsRemoved && !_em.GetComponentData<CShopBuilderOption>(b).IsRemoved;
			Check("shop.on-no-bag-station", onOk, "shelf kept, bag station removed");
			Check("shop.off-no-shelf", offOk, "shelf removed, bag station kept");
		}
		catch (Exception ex)
		{
			Check("shop.filter", ok: false, (ex.InnerException ?? ex).Message);
		}
		finally
		{
			QolGate.Takeout = true;
			_em.DestroyEntity(a);
			_em.DestroyEntity(b);
		}
	}

	private void SaveChecks()
	{
		QolGdoSaveSwapSystem system = _world.GetExistingSystem<QolGdoSaveSwapSystem>();
		if (system == null)
		{
			Check("save.swap-system", ok: false, "no QolGdoSaveSwapSystem");
			return;
		}
		QolGdoSaveSwap.Diagnostics = true;
		try
		{
			system.BeforeSaving(SaveSystemType.FullWorld);
			int saved = _em.GetComponentData<CAppliance>(_shelf).ID;
			bool stripped = !_em.HasComponent<CTakeoutShelf>(_shelf);
			Check("save.as-countertop", saved == TakeoutGame.CountertopId && stripped && _em.HasComponent<CItemHolder>(_shelf), "id " + saved + " stripped " + stripped);
			Check("save.nothing-of-qol", QolGdoSaveSwap.Stats.LastCustomLeft == 0 && QolGdoSaveSwap.Stats.LastQolTypesSaved.Count == 0, "custom left " + QolGdoSaveSwap.Stats.LastCustomLeft + " " + string.Join(",", QolGdoSaveSwap.Stats.LastCustomLeftWhere) + " QoL types " + string.Join(",", QolGdoSaveSwap.Stats.LastQolTypesSaved));
		}
		finally
		{
			system.AfterSaving(SaveSystemType.FullWorld);
			QolGdoSaveSwap.Diagnostics = false;
		}
		Check("save.restored", _em.GetComponentData<CAppliance>(_shelf).ID == TakeoutShelfGdo.Id && _em.HasComponent<CTakeoutShelf>(_shelf) && SideOf(_shelf) == _wallSide, "id " + _em.GetComponentData<CAppliance>(_shelf).ID + " side " + SideOf(_shelf));
	}

	// ---------------------------------------------------------------- the day

	private IEnumerator DayChecks()
	{
		TakeoutSettings.Rate?.Set(0.25f);
		TakeoutSettings.PatienceSec?.Set(300);
		int day = Day();
		// Night 0: the starting parcels (CPreventStartDayPost) block vanilla StartNewDay even with the trigger (batch test: day 0 -> 0).
		float until = Time.realtimeSinceStartup + 45f;
		while (!(Count(typeof(SIsDayTime)) > 0 && Day() == day + 1) && Time.realtimeSinceStartup < until)
		{
			Core.QolSelfTestDay.Nudge(_em);
			yield return new WaitForSecondsRealtime(0.5f);
		}
		yield return new WaitForSecondsRealtime(1f);
		Check("day.started", Count(typeof(SIsDayTime)) > 0 && !GameInfo.IsPreparationTime, "day " + day + " -> " + Day() + " blockers: " + Core.QolSelfTestDay.Blockers(_em));
		if (Count(typeof(SIsDayTime)) == 0)
		{
			yield break;
		}
		// Vanilla's day-start full save moves every entity to a temporary world and back: the held shelf / player handles are
		// stale afterwards (round 3: "order.slots-distinct" compared the orders' shelf with the old handle).
		Entity oldShelf = _shelf;
		_shelf = Core.QolSelfTestDay.Refind(_em, _shelf, new Vector3(_wall.x, 0f, _wall.y), TakeoutShelfGdo.Id);
		// (round 3: GiveToPlayer threw on the stale player handle and the run hung until the runner's timeout)
		_player = First(typeof(CPlayer));
		Info("after the day-start save: shelf " + oldShelf + " -> " + _shelf + ", player " + _player + ", shelves " + ShelfEntities().Count);
		Check("day.planned", TakeoutHost.PlannedDay == Day() && TakeoutHost.PlannedGroups > 0 && TakeoutHost.PlannedOrders == TakeoutHost.Times.Count, "groups " + TakeoutHost.PlannedGroups + " orders " + TakeoutHost.PlannedOrders + " times " + TakeoutHost.Times.Count);
		TakeoutOrderSpawner spawner = _world.GetExistingSystem<TakeoutOrderSpawner>();
		// The day's menu items can appear a moment after the day start (batch test b4r1: 0 main dishes 1 s in, no order, no push).
		float menuUntil = Time.realtimeSinceStartup + 15f;
		while (DistinctMains() == 0 && Time.realtimeSinceStartup < menuUntil)
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		int mains = DistinctMains();
		Info("menu: " + Count(typeof(CMenuItem)) + " menu items, " + mains + " distinct main dishes, " + (15f - (menuUntil - Time.realtimeSinceStartup)).ToString("F1") + " s waited");
		for (int i = 0; i < 6 && spawner != null; i++)
		{
			spawner.TrySpawn();
		}
		List<CTakeoutOrder> orders = Orders();
		int want = Math.Min(mains, TakeoutRules.SlotsPerShelf);
		Check("order.spawned-one-per-dish", mains > 0 && orders.Count == want && orders.Select(o => o.Request.ID).Distinct().Count() == orders.Count, orders.Count + " orders (main dishes " + mains + ")");
		Check("order.slots-distinct", orders.Select(o => o.Slot).Distinct().Count() == orders.Count && orders.All(o => o.Slot >= 0 && o.Slot < 4 && o.Shelf == _shelf), string.Join(",", orders.Select(o => o.Slot)));
		Check("order.not-saved", AllOrdersHave<CDoNotPersist>(), "CDoNotPersist on every order");
		yield return new WaitForSecondsRealtime(1f);
		List<TakeoutOrderState> seen = TakeoutClient.State.For(_wall.x, _wall.y, Time.realtimeSinceStartup);
		Check("net.state-pushed", seen.Count == Orders().Count && TakeoutStatePublisher.Pushes > 0 && TakeoutClient.BadPushes == 0, seen.Count + " orders seen, pushes " + TakeoutStatePublisher.Pushes);
		int cells = OrderHudCollector.LastEntries.Count(e => e.Kind == OrderHudKind.Takeout);
		Check("hud.takeout-cells", cells == Orders().Count, cells + " takeout cells");
		yield return new WaitForSecondsRealtime(TakeoutRules.RiderTweenSeconds + 0.5f);
		TakeoutShelfView view = ViewAt(_wall);
		Check("view.riders", view != null && view.ShownRiders == Orders().Count, "riders " + view?.ShownRiders + " orders " + Orders().Count);
		yield return Capture("takeout_riders", new Vector3(_wall.x, 0f, _wall.y), 3.5f);
		if (TakeoutBubbles.Allowed())
		{
			// The bubbles are IMGUI: give the engine time for repaints, and tell a bubble fault from no IMGUI painting at all.
			Core.QolOnGuiProbe.Ensure();
			int probe = Core.QolOnGuiProbe.Repaints;
			float bubblesUntil = Time.realtimeSinceStartup + 3f;
			while (TakeoutBubbles.LastCells == 0 && Time.realtimeSinceStartup < bubblesUntil)
			{
				yield return new WaitForSecondsRealtime(0.25f);
			}
			int probeDelta = Core.QolOnGuiProbe.Repaints - probe;
			if (TakeoutBubbles.LastCells == 0 && probeDelta == 0)
			{
				Skip("view.bubbles", "the engine painted no IMGUI at all in 3 s (window not presented)");
			}
			else
			{
				Check("view.bubbles", TakeoutBubbles.LastCells > 0, "cells " + TakeoutBubbles.LastCells + ", engine repaints (probe) +" + probeDelta);
			}
		}
		else
		{
			Skip("view.bubbles", "bubbles not allowed now (takeout.bubbles off / QoL window open / not a kitchen day)");
		}
		yield return DeliveryChecks();
		yield return WrongDishChecks();
		yield return TimeoutChecks();
		yield return ModuleOffChecks();
	}

	private IEnumerator DeliveryChecks()
	{
		List<(Entity e, CTakeoutOrder o)> orders = OrderEntities();
		if (orders.Count == 0)
		{
			Skip("deliver.*", "no open order");
			yield break;
		}
		(Entity orderEntity, CTakeoutOrder order) = orders[0];
		Entity dish = MakeItem(order.Request);
		int money = GetSingleton<SMoney>().Amount;
		int delivered = TakeoutHost.Delivered;
		GiveToPlayer(dish);
		Propose(dish);
		yield return Frames(6);
		Entity held = Held(_player);
		bool plate = GameData.Main.TryGet<Item>(order.Request.ID, out Item item, warn_if_fail: false) && item.DisposesTo != null;
		int got = GetSingleton<SMoney>().Amount - money;
		Check("deliver.accepted", !_em.Exists(orderEntity) && !_em.Exists(dish) && TakeoutHost.Delivered == delivered + 1, "order exists " + _em.Exists(orderEntity) + " dish exists " + _em.Exists(dish));
		Check("deliver.paid", got > 0 && got <= order.BaseReward, "+" + got + " (base " + order.BaseReward + ")");
		Check("deliver.plate-back", plate ? (held != Entity.Null && _em.GetComponentData<CItem>(held).ID == item.DisposesTo.ID) : held == Entity.Null, "held " + (held != Entity.Null ? _em.GetComponentData<CItem>(held).ID.ToString() : "nothing") + " disposes to " + item?.DisposesTo?.ID);
		DropHeldItem();
	}

	private IEnumerator WrongDishChecks()
	{
		Entity wrong = new EntityContext(_em).CreateItem(PlateId);
		GiveToPlayer(wrong);
		int pruned = TakeoutPruneOthers.Pruned;
		Propose(wrong);
		yield return Frames(6);
		Entity onShelf = _em.GetComponentData<CItemHolder>(_shelf).HeldItem;
		Check("deliver.wrong-dish-refused", Held(_player) == wrong && onShelf == Entity.Null && TakeoutPruneOthers.Pruned > pruned, "held " + Held(_player) + " on shelf " + onShelf + " pruned " + pruned + "->" + TakeoutPruneOthers.Pruned);
		DropHeldItem();
	}

	private IEnumerator TimeoutChecks()
	{
		List<(Entity e, CTakeoutOrder o)> orders = OrderEntities();
		if (orders.Count == 0)
		{
			TakeoutOrderSpawner spawner = _world.GetExistingSystem<TakeoutOrderSpawner>();
			spawner?.TrySpawn();
			orders = OrderEntities();
		}
		if (orders.Count == 0)
		{
			Skip("timeout.*", "no open order");
			yield break;
		}
		SKitchenStatus status = GetSingleton<SKitchenStatus>();
		_livesBefore = status.RemainingLives;
		status.RemainingLives++;
		SetSingleton(status);
		int timedOut = TakeoutHost.TimedOut;
		int charged = TakeoutHost.CoinsCharged;
		int moneyBefore = GetSingleton<SMoney>().Amount;
		(Entity e, CTakeoutOrder o) = orders[0];
		o.Remaining = 0.2f;
		_em.SetComponentData(e, o);
		yield return new WaitForSecondsRealtime(1f);
		int lives = GetSingleton<SKitchenStatus>().RemainingLives;
		bool longRun = QolGate.Builder && PlateUpQoL.Builder.GameMode.GameModeRules.Current == PlateUpQoL.Builder.GameMode.GameModeKind.LongRun;
		Check("timeout.order-gone", !_em.Exists(e) && TakeoutHost.TimedOut == timedOut + 1, "timed out " + timedOut + "->" + TakeoutHost.TimedOut);
		if (longRun)
		{
			int coins = TakeoutHost.CoinsCharged - charged;
			int lost = moneyBefore - GetSingleton<SMoney>().Amount;
			int expected = PlateUpQoL.Builder.GameMode.GameModeRules.Penalty(o.BaseReward, PlateUpQoL.Builder.GameMode.GameModeRules.CurrentPenaltyFactor);
			Check("timeout.one-life", lives == _livesBefore + 1 && lost == coins && (coins > 0 || expected <= 0 || moneyBefore <= 0), "long run: lives " + (_livesBefore + 1) + " -> " + lives + ", charged " + coins + " (penalty " + expected + "), money -" + lost);
		}
		else
		{
			Check("timeout.one-life", lives == _livesBefore, "lives " + (_livesBefore + 1) + " -> " + lives);
		}
		status = GetSingleton<SKitchenStatus>();
		status.RemainingLives = _livesBefore;
		SetSingleton(status);
	}

	private IEnumerator ModuleOffChecks()
	{
		TakeoutOrderSpawner spawner = _world.GetExistingSystem<TakeoutOrderSpawner>();
		spawner?.TrySpawn();
		yield return new WaitForSecondsRealtime(TakeoutRules.RiderTweenSeconds + 0.5f);
		int cancelled = TakeoutHost.Cancelled;
		QolGate.Takeout = false;
		yield return new WaitForSecondsRealtime(0.5f);
		Check("off.orders-cancelled", Orders().Count == 0, "orders " + Orders().Count + " cancelled +" + (TakeoutHost.Cancelled - cancelled));
		yield return new WaitForSecondsRealtime(TakeoutRules.RiderTweenSeconds + 1f);
		TakeoutShelfView view = ViewAt(_wall);
		Check("off.riders-gone", view != null && view.ShownRiders == 0 && TakeoutClient.State.Total == 0, "riders " + view?.ShownRiders + " state " + TakeoutClient.State.Total);
		Entity item = new EntityContext(_em).CreateItem(PlateId);
		GiveToPlayer(item);
		Propose(item);
		yield return Frames(6);
		Entity onShelf = _em.GetComponentData<CItemHolder>(_shelf).HeldItem;
		Check("off.shelf-is-a-counter", onShelf == item && Held(_player) == Entity.Null, "on shelf " + onShelf + " held " + Held(_player));
		if (onShelf != Entity.Null)
		{
			_em.SetComponentData(_shelf, default(CItemHolder));
			_em.DestroyEntity(onShelf);
		}
		DropHeldItem();
		QolGate.Takeout = true;
	}

	private IEnumerator CleanupChecks(bool gate)
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		DropHeldItem();
		if (_livesBefore >= 0)
		{
			SKitchenStatus status = GetSingleton<SKitchenStatus>();
			status.RemainingLives = _livesBefore;
			SetSingleton(status);
		}
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CTakeoutOrder)))
		{
			_em.DestroyEntity(q);
		}
		int removed = 0;
		// _shelf is re-found after the day start; the other handles in _spawned may be stale then (full save) and are skipped.
		foreach (Entity e in _spawned.Concat(new[] { _shelf }).Distinct().ToList())
		{
			if (Remove(e))
			{
				removed++;
			}
		}
		_spawned.Clear();
		yield return Frames(6);
		// The whole appliance count is no measure across a day start (vanilla removes the shop blueprints, opens parcels).
		int after = Count(typeof(CAppliance));
		int shelvesAfter = ShelfEntities().Count;
		Check("cleanup.no-test-appliance-left", shelvesAfter == _shelvesBefore && (removed > 0 || _shelf == Entity.Null), "takeout shelves " + _shelvesBefore + " -> " + shelvesAfter + ", removed " + removed + " (appliances " + _appliancesBefore + " -> " + after + ")");
		Check("cleanup.settings-restored", QolGate.Takeout == gate && QolGdoSaveSwap.Diagnostics == false, "gate " + QolGate.Takeout + " rate " + TakeoutSettings.RateValue + " patience " + TakeoutSettings.PatienceValue + " price " + TakeoutSettings.PriceValue);
	}

	// ---------------------------------------------------------------- spots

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

	private bool FindSpots()
	{
		bool wall = false;
		bool middle = false;
		foreach (Vector2Int t in _layout.Keys.Select(k => new Vector2Int(k.x, k.z)).OrderBy(t => t.y).ThenBy(t => t.x))
		{
			if (!Free(t))
			{
				continue;
			}
			List<TakeoutSide> valid = TakeoutGame.ValidSides(_tiles, new Vector3(t.x, 0f, t.y));
			if (!wall && valid.Count == 1)
			{
				_wall = t;
				_wallSide = valid[0];
				wall = true;
			}
			else if (!_corner.HasValue && valid.Count >= 2)
			{
				_corner = t;
			}
			else if (!middle && valid.Count == 0)
			{
				_middle = t;
				middle = true;
			}
		}
		if (_corner.HasValue && (Mathf.Abs(_corner.Value.x - _wall.x) + Mathf.Abs(_corner.Value.y - _wall.y) < 2))
		{
			_corner = null;
		}
		return wall && middle;
	}

	// ---------------------------------------------------------------- game actions

	private IEnumerator Spawn(int applianceId, Vector2Int tile, TakeoutSide side, Action<Entity> made)
	{
		Entity e = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(e, new CCreateAppliance { ID = applianceId });
		_em.SetComponentData(e, new CPosition(new Vector3(tile.x, 0f, tile.y), TakeoutGame.RotationOf(side)));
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

	private Entity MakeItem(CItem request)
	{
		EntityContext ctx = new EntityContext(_em);
		return request.IsGroup ? ctx.CreateItemGroup(request.ID, request.Items) : ctx.CreateItem(request.ID);
	}

	private void GiveToPlayer(Entity item)
	{
		DropHeldItem();
		if (_em.HasComponent<CHeldBy>(item))
		{
			_em.SetComponentData(item, new CHeldBy { Holder = _player });
		}
		else
		{
			_em.AddComponentData(item, new CHeldBy { Holder = _player });
		}
		_em.SetComponentData(_player, new CItemHolder { HeldItem = item });
	}

	/// <summary>The player's item to the shelf, as vanilla TakeFromHolder proposes it (resolved by the game's transfer systems next frame).</summary>
	private void Propose(Entity item)
	{
		TransferProposalSystem.CreateProposal(new EntityContext(_em), typeof(TakeFromHolder), item, _player, _shelf, TransferFlags.Interaction);
	}

	private void DropHeldItem()
	{
		if (_player == Entity.Null || !_em.Exists(_player))
		{
			return;
		}
		Entity held = Held(_player);
		if (held != Entity.Null && !_em.HasComponent<CAppliance>(held))
		{
			_em.SetComponentData(_player, default(CItemHolder));
			_em.DestroyEntity(held);
		}
	}

	private static readonly MethodInfo BeforeRunMethod = AccessTools.Method(typeof(PickUpAndDropAppliance), "BeforeRun");

	private static readonly MethodInfo PickUpMethod = AccessTools.Method(typeof(PickUpAndDropAppliance), "PerformPickUp", new[] { typeof(EntityContext), typeof(Entity), typeof(CAttemptingInteraction).MakeByRefType(), typeof(CPosition).MakeByRefType(), typeof(bool), typeof(OccupancyLayer) });

	private static readonly MethodInfo DropMethod = AccessTools.Method(typeof(PickUpAndDropAppliance), "PerformDrop");

	private bool BeforeRun()
	{
		try
		{
			return BeforeRunMethod != null && PickUpMethod != null && DropMethod != null && (bool)BeforeRunMethod.Invoke(_dropSystem, null);
		}
		catch (Exception ex)
		{
			Info("BeforeRun failed: " + (ex.InnerException ?? ex).Message);
			return false;
		}
	}

	private bool PickUp(Vector2Int tile)
	{
		try
		{
			Vector3 at = new Vector3(tile.x, 0f, tile.y);
			CAttemptingInteraction interact = new CAttemptingInteraction { Type = InteractionType.Grab, Location = at, Target = _tiles.GetPrimaryOccupant(at), Mode = InteractionMode.Appliances };
			object[] args = { new EntityContext(_em), _player, interact, new CPosition(at), true, OccupancyLayer.Default };
			bool ok = (bool)PickUpMethod.Invoke(_dropSystem, args);
			return ok && Held(_player) != Entity.Null;
		}
		catch (Exception ex)
		{
			Info("pick up failed: " + (ex.InnerException ?? ex));
			return false;
		}
	}

	private bool Drop(Vector2Int tile)
	{
		try
		{
			Vector3 at = new Vector3(tile.x, 0f, tile.y);
			CAttemptingInteraction interact = new CAttemptingInteraction { Type = InteractionType.Grab, Location = at, Mode = InteractionMode.Appliances };
			CItemHolder holder = _em.GetComponentData<CItemHolder>(_player);
			object[] args = { new EntityContext(_em), _player, interact, holder, new CPosition(at), true };
			bool ok = (bool)DropMethod.Invoke(_dropSystem, args);
			return ok && Held(_player) == Entity.Null;
		}
		catch (Exception ex)
		{
			Info("drop failed: " + (ex.InnerException ?? ex));
			return false;
		}
	}

	// ---------------------------------------------------------------- queries

	private Entity Held(Entity e) => _em.Exists(e) && _em.HasComponent<CItemHolder>(e) ? _em.GetComponentData<CItemHolder>(e).HeldItem : Entity.Null;

	private TakeoutSide SideOf(Entity e) => TakeoutGame.SideOf(_em.GetComponentData<CPosition>(e).Rotation);

	private List<CTakeoutOrder> Orders() => OrderEntities().Select(x => x.o).ToList();

	private List<(Entity e, CTakeoutOrder o)> OrderEntities()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CTakeoutOrder));
		using NativeArray<Entity> es = q.ToEntityArray(Allocator.Temp);
		using NativeArray<CTakeoutOrder> os = q.ToComponentDataArray<CTakeoutOrder>(Allocator.Temp);
		List<(Entity, CTakeoutOrder)> list = new List<(Entity, CTakeoutOrder)>();
		for (int i = 0; i < es.Length; i++)
		{
			list.Add((es[i], os[i]));
		}
		return list.OrderBy(x => x.Item2.Remaining).ToList();
	}

	private bool AllOrdersHave<T>() where T : struct, IComponentData => OrderEntities().All(x => _em.HasComponent<T>(x.e));

	private int DistinctMains()
	{
		using EntityQuery q = _em.CreateEntityQuery(new EntityQueryDesc { All = new ComponentType[] { typeof(CMenuItem) }, None = new ComponentType[] { typeof(CDisabledMenuItem) } });
		using NativeArray<CMenuItem> menu = q.ToComponentDataArray<CMenuItem>(Allocator.Temp);
		return menu.Where(m => m.Phase == MenuPhase.Main && m.Weight > 0f && GameData.Main.TryGet<Item>(m.Item, out _, warn_if_fail: false)).Select(m => m.Item).Distinct().Count();
	}

	private T GetSingleton<T>() where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.GetSingleton<T>();
	}

	private void SetSingleton<T>(T value) where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadWrite<T>());
		q.SetSingleton(value);
	}

	private int Day()
	{
		try
		{
			return GetSingleton<SDay>().Day;
		}
		catch (Exception)
		{
			return -1;
		}
	}

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
	}

	private static TakeoutShelfView ViewAt(Vector2Int t) => TakeoutShelfView.All.FirstOrDefault(v => v != null && v.Standing && v.TileX == t.x && v.TileZ == t.y);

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

	// ---------------------------------------------------------------- offscreen screenshot

	private IEnumerator Capture(string name, Vector3 focus, float spread)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		if (main == null)
		{
			Skip("shot." + name, "no main camera");
			yield break;
		}
		GameObject go = new GameObject("takeout self-test camera");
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
			camera.transform.position = focus + new Vector3(0f, spread * 2.2f, -spread * 0.6f);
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
			Info("screenshot " + name + ".png focus " + focus);
		}
		catch (Exception ex)
		{
			Info("screenshot " + name + " failed: " + ex.Message);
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

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the tables / order bar self-tests)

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
