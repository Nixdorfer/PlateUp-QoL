using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using PlateUpQoL.Builder;
using PlateUpQoL.Builder.Options;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Gdo;
using PlateUpQoL.Core.Interact;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Sushi.Ecs;
using PlateUpQoL.Sushi.Editor;
using PlateUpQoL.Sushi.Gdo;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Runtime;
using PlateUpQoL.Sushi.View;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Sushi.SelfTest;

/// <summary>
/// In-game self-test of WP14 (conveyor sushi, single player). Flags: <c>--qol-sushi-selftest</c>, <c>--qol-sushi-selftest-quit</c>,
/// <c>--qol-sushi-selftest-out=DIR</c>. Title screen: the pure runtime checks in the game's Mono, GDOs / swap / prefabs / wiring,
/// a console prefab shot. Restaurant (night 1): a 3 x 3 loop applied through the host apply (always charged; an upgrade to fast
/// and back refunds in full), proxies / plates / views, pointer + ping hooks, the editor document (and its Builder
/// requirement), the side file round trip (another run's coins get nothing), a belt blocked while the module was off is
/// dropped when it is switched on. Day 1: plates move, a smart grabber pushes onto and grabs from the belt, a player's Grab
/// runs through every interaction system of the group up to ours (places / takes), customers' grab points become vanilla
/// TakeForCustomerOrders proposals, module off removes the belt (vanilla) and on rebuilds it.
/// Everything is removed again. Expected: <see cref="ExpectedPass"/> PASS, 0 FAIL.
/// </summary>
public sealed class SushiSelfTest : MonoBehaviour
{
	public const string Argument = "--qol-sushi-selftest";

	public const string QuitArgument = "--qol-sushi-selftest-quit";

	/// <summary>Checks this test reports besides the pure runtime checks.</summary>
	public const int OwnChecks = 52;

	public static int ExpectedPass => OwnChecks + SushiRuntimeChecks.Count;

	private static readonly string OutDir = ArgValue("--qol-sushi-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp14/result";

	private const int GrabberSmartId = -1238047163;

	private const int PlateId = 793377380;

	private const int CountertopId = -1248669347;

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static SushiSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private Entity _player;

	private readonly List<Entity> _spawned = new List<Entity>();

	private SushiTrack _track;

	private int _x0;

	private int _y0;

	private int _x1;

	private int _y1;

	/// <summary>A free indoor tile next to a straight belt tile (grabber, the fake table part, where the chef stands).</summary>
	private Vector2Int _outside;

	/// <summary>The belt tile next to <see cref="_outside"/>.</summary>
	private Vector2Int _beltNext;

	/// <summary>From <see cref="_outside"/> towards <see cref="_beltNext"/>.</summary>
	private Vector3 _towardBelt;

	private int _skipped;

	private bool _hooksSet;

	private int? _moneyBefore;

	private static void Log(object m) => Debug.Log(SushiModule.LogPrefix + m);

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
		// a MonoBehaviour created during mod activation is destroyed by the boot sequence
		Application.onBeforeRender += EnsureRunner;
		Log("sushi self-test armed");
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
		GameObject go = new GameObject("QoL sushi self-test");
		DontDestroyOnLoad(go);
		_runner = go.AddComponent<SushiSelfTest>();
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

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL sushi self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ", expected PASS " + ExpectedPass);
		bool gate = QolGate.Sushi;
		string swap = QolGdoSaveSwap.SidecarOverride;
		string dir = SushiPersist.DirectoryOverride;
		// the start of the day writes a real autosave: keep the side files in the result folder
		QolGdoSaveSwap.SidecarOverride = Path.Combine(OutDir, "gdo-swap.json");
		SushiPersist.DirectoryOverride = Path.Combine(OutDir, "sushi");
		IEnumerator body = Body();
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
		QolGate.Sushi = gate;
		RestorePointerHooks();
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
		}
		yield return Cleanup();
		QolGdoSaveSwap.SidecarOverride = swap;
		SushiPersist.DirectoryOverride = dir;
		Check("cleanup.settings-restored", QolGate.Sushi == gate && QolGdoSaveSwap.SidecarOverride == swap && SushiPersist.DirectoryOverride == dir && (_moneyBefore == null || _world == null || !_world.IsCreated || Money() == _moneyBefore), "gate " + QolGate.Sushi + " money " + _moneyBefore + " -> " + (_world != null && _world.IsCreated ? Money() : null));
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed + " skip=" + _skipped);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private IEnumerator Body()
	{
		SushiRuntimeChecks.Run((name, ok, detail) => Check("mono." + name, ok, detail));
		GdoChecks();
		if (SushiGdo.Console != null)
		{
			yield return CapturePrefab(SushiGdo.ConsolePrefab(), "sushi_console_prefab");
		}
		else
		{
			Check("shot.sushi_console_prefab", ok: false, "no console GDO");
		}
		yield return StartRun();
		yield return Night();
	}

	// ---------------------------------------------------------------- title screen

	private static bool HasProperty<T>(Appliance a) => a?.Properties != null && a.Properties.Any(p => p is T);

	private void GdoChecks()
	{
		Appliance console = Find(SushiGdo.ConsoleId);
		Appliance tile = Find(SushiGdo.TileId);
		Appliance plate = Find(SushiGdo.CarrierId);
		Check("gdo.ids", SushiGdo.ConsoleId != 0 && SushiGdo.TileId != 0 && SushiGdo.CarrierId != 0 && new HashSet<int> { SushiGdo.ConsoleId, SushiGdo.TileId, SushiGdo.CarrierId }.Count == 3 && console != null && tile != null && plate != null,
			"console " + SushiGdo.ConsoleId + " tile " + SushiGdo.TileId + " plate " + SushiGdo.CarrierId);
		Check("gdo.console", console != null && console.IsPurchasable && !HasProperty<CApplianceOrderMachine>(console) && QolGdoSaveSwap.TryGet(SushiGdo.ConsoleId, out QolGdoSwapEntry e) && QolGdoSaveSwap.ToVanilla(SushiGdo.ConsoleId) == SushiGdo.OrderingTerminalId,
			"purchasable " + console?.IsPurchasable + " swap " + QolGdoSaveSwap.ToVanilla(SushiGdo.ConsoleId));
		Check("gdo.tile", tile != null && !tile.IsPurchasable && HasProperty<CImmovable>(tile) && HasProperty<CFixedRotation>(tile) && !tile.IsNonInteractive, "");
		Check("gdo.plate", plate != null && !plate.IsPurchasable && plate.IsNonInteractive && HasProperty<CItemHolder>(plate), "");
		List<string> missing = new List<string>();
		foreach (SushiProblemCode code in Enum.GetValues(typeof(SushiProblemCode)))
		{
			string k = SushiProblem.KeyOf(code);
			if (QolText.TOrNull(k, QolLang.En) == null || QolText.T(k, QolLang.ZhHans) == k)
			{
				missing.Add(k);
			}
		}
		foreach (string k in new[] { SushiApplyRules.KeyDoor, SushiApplyRules.KeyCoins, SushiApplyRules.KeyNothing, SushiApplyRules.KeyBalance, SushiEditorDocument.KeyWait, "sushi.console.name" })
		{
			if (QolText.TOrNull(k, QolLang.En) == null)
			{
				missing.Add(k);
			}
		}
		Check("gdo.texts", missing.Count == 0, string.Join(", ", missing));
		GameObject tp = SushiGdo.TilePrefab();
		GameObject cp = SushiGdo.CarrierPrefab();
		HoldPointContainer hold = cp != null ? cp.GetComponent<HoldPointContainer>() : null;
		Check("prefab.parts", tp != null && tp.GetComponentInChildren<SushiTileView>(true) != null && cp != null && hold != null && hold.HoldPoint != null && cp.GetComponent<SushiCarrierMotion>()?.Moving != null && SushiGdo.ConsolePrefab() != null,
			"topper " + SushiGdo.TopperAttached + (SushiGdo.Problem.Length > 0 ? " (" + SushiGdo.Problem + ")" : ""));
		Check("wiring", QolPingRouter.IsRegistered(SushiModule.PingKind) && PointerInteractionSystem.TopTransparent != null && PointerInteractionSystem.TopSolidAt != null && PointerInteractionSystem.ReachOver != null && SushiSettings.SlowSpeed != null && SushiSettings.PriceFast != null, "");
	}

	private static Appliance Find(int id) => id != 0 && GameData.Main != null && GameData.Main.TryGet<Appliance>(id, out Appliance a, warn_if_fail: false) ? a : null;

	// ---------------------------------------------------------------- night 1

	private IEnumerator Night()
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
		bool systems = _world.GetExistingSystem<SushiBuildSystem>() != null && _world.GetExistingSystem<SushiMoveSystem>() != null && _world.GetExistingSystem<SushiPortSystem>() != null && _world.GetExistingSystem<SushiGrabPointSystem>() != null && _world.GetExistingSystem<SushiTakePlaceInteraction>() != null;
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && _tiles != null && _player != Entity.Null && systems, "systems " + systems);
		if (_tiles == null || !systems)
		{
			yield break;
		}
		SushiSite site = SushiSiteReader.ReadLive(_em, _tiles, e => SushiEcs.IsOwn(_em, e));
		bool spot = FindSpot(site);
		string how = "free";
		if (!spot)
		{
			string why = SushiTestSpots.Why(site);
			Info("no free ring (" + why + "): clearing one");
			yield return ClearSpot(site, (ok, text) =>
			{
				spot = ok;
				how = text + "; free search: " + why;
			});
		}
		Check("setup.spot", spot, how + "; " + (spot ? "loop " + _x0 + "," + _y0 + " .. " + _x1 + "," + _y1 + ", outside " + _outside + " next to " + _beltNext : "no free 2 x 4 / 4 x 2 / 3 x 3 indoor ring with a free reachable tile beside a straight belt tile"));
		if (!spot)
		{
			yield break;
		}
		// apply through the host request (always charged at the F1 sushi prices)
		bool charge = SushiHost.ChargeCosts;
		SushiQuote quote = SushiRules.Quote(SushiHost.Track, _track, SushiHost.Prices);
		_moneyBefore = Money();
		if (charge && _moneyBefore.HasValue && _moneyBefore.Value < quote.Net)
		{
			SetMoney(quote.Net + 50);
		}
		int? moneyAtApply = Money();
		int applies = SushiHost.Stats.Applies;
		SushiHost.ApplyRequest req = new SushiHost.ApplyRequest { Track = _track.Clone() };
		SushiHost.Pending = req;
		until = Time.realtimeSinceStartup + 5f;
		while (!req.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("apply.done", req.Done && req.Result == null && SushiHost.Track.SameAs(_track) && SushiHost.Stats.Applies == applies + 1, "result " + (req.Result ?? "ok") + ", " + SushiHost.Layout.Loops.Count + " loops");
		int expectMoney = (moneyAtApply ?? 0) - (charge ? quote.Net : 0);
		Check("apply.charged", charge && quote.Net > 0 && Money() == expectMoney, "charge " + charge + " net " + quote.Net + " money " + moneyAtApply + " -> " + Money());
		yield return UpgradeDowngrade();
		yield return Frames(8);
		bool proxies = SushiHost.Tiles.Count == 8 && SushiHost.Tiles.All(kv => _em.Exists(kv.Value) && _em.HasComponent<CAppliance>(kv.Value) && _em.GetComponentData<CAppliance>(kv.Value).ID == SushiGdo.TileId && _tiles.GetOccupant(new IntVector3(kv.Key.X, 0, kv.Key.Y)) == kv.Value);
		Check("build.proxies", proxies, SushiHost.Tiles.Count + " proxies");
		bool plates = SushiHost.Carriers.Count == 8 && SushiHost.Carriers.Values.All(c => _em.Exists(c) && _em.HasComponent<CItemHolder>(c) && _em.HasComponent<CDoesNotOccupy>(c));
		Check("build.plates", plates, SushiHost.Carriers.Count + " plates (one per tile lane)");
		Check("build.not-saved", SushiHost.Tiles.Values.Concat(SushiHost.Carriers.Values).All(c => _em.HasComponent<CDoNotPersist>(c)), "");
		yield return new WaitForSecondsRealtime(1f);
		Check("view.tiles", SushiTileView.Live.Count >= 8, SushiTileView.Live.Count + " tile views with lanes");
		Check("view.plates", SushiCarrierMotion.Identified.Count >= 8, SushiCarrierMotion.Identified.Count + " plate views found their slot");
		Entity proxy = SushiHost.Tiles.Values.First();
		Check("pointer.top-transparent (U9)", PointerInteractionSystem.TopTransparent(_em, proxy) && !PointerInteractionSystem.TopTransparent(_em, _player), "");
		SushiTile proxyTile = SushiEcs.TileOf(_em.GetComponentData<CPosition>(proxy).Position);
		Check("ping.matches", SushiModule.PingMatches(new EntityContext(_em), proxy, new IntVector3(proxyTile.X, 0, proxyTile.Y)) && !SushiModule.PingMatches(new EntityContext(_em), _player, default(IntVector3)), "");
		yield return EditorChecks();
		yield return SidecarChecks();
		yield return RevalidateChecks();
		yield return CaptureWorld("sushi_belt_night");
		yield return Day();
	}

	/// <summary>Applies <paramref name="track"/> through the host request; the request when done (null on time-out).</summary>
	private IEnumerator ApplyTrack(SushiTrack track, Action<SushiHost.ApplyRequest> done)
	{
		SushiHost.ApplyRequest req = new SushiHost.ApplyRequest { Track = track.Clone() };
		SushiHost.Pending = req;
		float until = Time.realtimeSinceStartup + 5f;
		while (!req.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		done(req.Done ? req : null);
	}

	/// <summary>U5: the whole loop up to fast pays the difference; back to slow refunds it in full.</summary>
	private IEnumerator UpgradeDowngrade()
	{
		SushiTrack fast = new SushiTrack(_track.Pieces.Select(p => p.WithSpeed(SushiSpeed.Fast)));
		SushiQuote up = SushiRules.Quote(SushiHost.Track, fast, SushiHost.Prices);
		if ((Money() ?? 0) < up.Net)
		{
			SetMoney(up.Net + 50);
		}
		int? m0 = Money();
		SushiHost.ApplyRequest r1 = null;
		yield return ApplyTrack(fast, r => r1 = r);
		int? m1 = Money();
		bool isFast = SushiHost.Track.SameAs(fast);
		SushiQuote down = SushiRules.Quote(SushiHost.Track, _track, SushiHost.Prices);
		SushiHost.ApplyRequest r2 = null;
		yield return ApplyTrack(_track, r => r2 = r);
		int? m2 = Money();
		Check("apply.upgrade-downgrade (U5)", r1 != null && r1.Result == null && r2 != null && r2.Result == null && isFast && up.Net > 0 && m1 == m0 - up.Net && down.Net == -up.Net && m2 == m0 && SushiHost.Track.SameAs(_track),
			"up " + up.Net + " (" + r1?.Result + ") down " + down.Net + " (" + r2?.Result + "), money " + m0 + " -> " + m1 + " -> " + m2);
	}

	private IEnumerator EditorChecks()
	{
		// the belt editor lives in the F8 editor: with the Builder module off it refuses to open (with its own message)
		bool builder = QolGate.Builder;
		QolGate.Builder = false;
		SushiEditorDocument.Open();
		yield return Frames(3);
		bool refused = !EditMode.IsActive && !SushiEditorDocument.Instance.IsOpen;
		QolGate.Builder = builder;
		Check("editor.needs-builder", refused && QolText.T("sushi.edit.needBuilder") != "sushi.edit.needBuilder", "active " + EditMode.IsActive);
		yield return Frames(2);
		SushiEditorDocument.Open();
		float until = Time.realtimeSinceStartup + 10f;
		while (!EditMode.IsActive && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		SushiEditorDocument doc = SushiEditorDocument.Instance;
		Check("editor.open", EditMode.IsActive && EditMode.Document == doc && SushiHost.EditorOpen && doc.IsOpen, "active " + EditMode.IsActive + " document " + EditMode.Document?.Id);
		until = Time.realtimeSinceStartup + 4f;
		while (EditMode.IsActive && (SushiHost.Site == null || doc.Validation == null) && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return Frames(3);
		Check("editor.validates", doc.Validation != null && doc.Validation.Ok && doc.Blocker == SushiApplyRules.KeyNothing, "blocker " + doc.Blocker + " validation " + doc.Validation);
		Check("editor.preview", doc.PreviewTriangles > 0, doc.PreviewTriangles + " triangles");
		yield return CaptureWorld("sushi_editor");
		EditMode.Exit(null);
		yield return Frames(2);
		Check("editor.closes", !EditMode.IsActive && !SushiHost.EditorOpen && !doc.IsOpen, "");
	}

	private IEnumerator SidecarChecks()
	{
		SushiBuildSystem build = _world.GetExistingSystem<SushiBuildSystem>();
		build.BeforeSaving(SaveSystemType.FullWorld);
		string fp = TryGetSingleton(out SFixedSeed seed) ? seed.Seed.StrValue ?? "" : "";
		int day = TryGetSingleton(out SDay d) ? d.Day : 0;
		int? money = Money();
		SushiTrack saved = SushiPersist.Load(fp, day, money);
		Check("sidecar.written", saved != null && saved.SameAs(_track) && File.Exists(SushiPersist.PathFor(fp)), SushiPersist.PathFor(fp));
		// another run on the same seed (other coins) or another day gets nothing
		Check("sidecar.other-run-ignored", money.HasValue && SushiPersist.Load(fp, day, money + 12345) == null && SushiPersist.Load(fp, day + 1, money) == null, "money " + money);
		// forget the belt, then "load": the side file brings it back and the entities are rebuilt
		SushiHost.Set(new SushiTrack());
		yield return Frames(4);
		int afterForget = SushiHost.Tiles.Count;
		build.AfterLoading(SaveSystemType.FullWorld);
		yield return Frames(3);
		yield return UntilSettled(6f);
		yield return Frames(4);
		Check("sidecar.restored", afterForget == 0 && SushiHost.Track.SameAs(_track) && SushiHost.Tiles.Count == 8 && SushiHost.Carriers.Count == 8, "after forget " + afterForget + ", restored " + SushiHost.Track.Count + " lanes, " + SushiHost.Tiles.Count + " proxies");
	}

	/// <summary>
	/// Module off removes the belt; a counter put on a belt tile meanwhile makes the track invalid, so switching on drops it
	/// instead of building a proxy on top of the counter. Then the belt is applied again for the day.
	/// </summary>
	private IEnumerator RevalidateChecks()
	{
		QolGate.Sushi = false;
		yield return Frames(4);
		bool gone = SushiHost.Tiles.Count == 0 && SushiHost.Carriers.Count == 0 && OwnCount() == 0;
		SushiTile tile = _track.Tiles.OrderBy(t => t).First();
		Entity blocker = Entity.Null;
		yield return Spawn(CountertopId, new Vector2Int(tile.X, tile.Y), Quaternion.identity, e => blocker = e);
		int dropped = SushiBuildSystem.Dropped;
		QolGate.Sushi = true;
		yield return Frames(3);
		yield return UntilSettled(8f);
		yield return Frames(4);
		bool blocked = blocker != Entity.Null && _em.Exists(blocker);
		Check("revalidate.blocked-dropped", gone && blocked && SushiBuildSystem.Dropped == dropped + 1 && SushiHost.Track.Count == 0 && SushiHost.Tiles.Count == 0 && OwnCount() == 0,
			"gone " + gone + " blocker " + blocked + " dropped +" + (SushiBuildSystem.Dropped - dropped) + " lanes " + SushiHost.Track.Count + " proxies " + SushiHost.Tiles.Count);
		Remove(blocker);
		_spawned.Remove(blocker);
		yield return Frames(4);
		SushiQuote quote = SushiRules.Quote(SushiHost.Track, _track, SushiHost.Prices);
		if ((Money() ?? 0) < quote.Net)
		{
			SetMoney(quote.Net + 50);
		}
		SushiHost.ApplyRequest req = null;
		yield return ApplyTrack(_track, r => req = r);
		yield return Frames(8);
		Check("revalidate.reapplied", req != null && req.Result == null && SushiHost.Track.SameAs(_track) && SushiHost.Tiles.Count == 8 && SushiHost.Carriers.Count == 8, "result " + (req == null ? "time-out" : req.Result ?? "ok") + ", " + SushiHost.Tiles.Count + " proxies");
	}

	private IEnumerator UntilSettled(float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while (!SushiBuildSystem.Settled && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
	}

	private int OwnCount()
	{
		int n = 0;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance), typeof(CDoNotPersist)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			n += all.Count(e => SushiEcs.IsOwn(_em, e));
		}
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CCreateAppliance), typeof(CDoNotPersist)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			n += all.Count(e => !_em.HasComponent<CAppliance>(e) && SushiEcs.IsOwn(_em, e));
		}
		return n;
	}

	/// <summary>
	/// A player's Grab at <paramref name="proxy"/> as the game dispatches it: the attempt goes through every interaction system
	/// of the InteractionGroup in its order up to the sushi one (a vanilla system that took the Grab first would mark it
	/// performed and the sushi one would skip it). True when the sushi system performed it.
	/// </summary>
	private bool DispatchGrab(Entity proxy, out string detail)
	{
		InteractionGroup group = _world.GetExistingSystem<InteractionGroup>();
		SushiTakePlaceInteraction own = _world.GetExistingSystem<SushiTakePlaceInteraction>();
		CAttemptingInteraction attempt = new CAttemptingInteraction
		{
			Target = proxy,
			Type = InteractionType.Grab,
			Mode = InteractionMode.Items,
			IsHeld = false,
			Location = _em.GetComponentData<CPosition>(proxy).Position
		};
		if (_em.HasComponent<CAttemptingInteraction>(_player))
		{
			_em.SetComponentData(_player, attempt);
		}
		else
		{
			_em.AddComponentData(_player, attempt);
		}
		int placed = SushiHost.Stats.Placed;
		int taken = SushiHost.Stats.Taken;
		List<string> before = new List<string>();
		string thief = null;
		if (group == null || own == null)
		{
			detail = "no interaction group / system";
			return false;
		}
		foreach (ComponentSystemBase s in group.Systems)
		{
			if (!(s is InteractionSystem))
			{
				continue;
			}
			bool performedBefore = _em.HasComponent<CAttemptingInteraction>(_player) && _em.GetComponentData<CAttemptingInteraction>(_player).Result == InteractionResult.Performed;
			if (performedBefore && thief == null)
			{
				thief = before.Count > 0 ? before[before.Count - 1] : "?";
			}
			try
			{
				s.Update();
			}
			catch (Exception ex)
			{
				Info("dispatch: " + s.GetType().Name + " threw " + (ex.InnerException ?? ex).Message);
			}
			before.Add(s.GetType().Name);
			if (s == own)
			{
				break;
			}
		}
		CAttemptingInteraction after = _em.HasComponent<CAttemptingInteraction>(_player) ? _em.GetComponentData<CAttemptingInteraction>(_player) : default(CAttemptingInteraction);
		bool ours = SushiHost.Stats.Placed + SushiHost.Stats.Taken == placed + taken + 1;
		int index = group.Systems.ToList().IndexOf(own);
		detail = "result " + after.Result + ", systems run " + before.Count + " (own at " + index + " of " + group.Systems.Count + ", enabled " + own.Enabled + ")" + (thief != null ? ", taken first by " + thief : "") + ", sushi performed " + ours;
		if (_em.HasComponent<CAttemptingInteraction>(_player))
		{
			_em.RemoveComponent<CAttemptingInteraction>(_player);
		}
		return ours && after.Result == InteractionResult.Performed && before.Contains(own.GetType().Name);
	}

	// ---------------------------------------------------------------- day 1

	private IEnumerator Day()
	{
		yield return StartDay();
		// the day start's full save moves every persisted entity to a temp world and back (new handles): find the chef again
		_player = First(typeof(CPlayer));
		bool day = Count(typeof(SIsDayTime)) > 0;
		Entity grabber = Entity.Null;
		if (day)
		{
			yield return Spawn(GrabberSmartId, _outside, Quaternion.LookRotation(_towardBelt), e => grabber = e);
		}
		bool spawned = grabber != Entity.Null && _em.Exists(grabber) && _em.HasComponent<CConveyPushItems>(grabber);
		int pushed = SushiHost.Stats.Pushed;
		if (spawned)
		{
			PutInto(grabber, PlateId);
		}
		Check("setup.day", day && spawned && SushiHost.IsDay, "day " + day + " grabber " + spawned + " blockers: " + Core.QolSelfTestDay.Blockers(_em));
		if (!day)
		{
			yield break;
		}
		float phase = SushiHost.Layout.Loops[0].Phase;
		SushiCarrierMotion motion = SushiCarrierMotion.Identified.FirstOrDefault(m => m != null && m.Moving != null);
		Vector3 at = motion != null ? motion.Moving.position : Vector3.zero;
		yield return new WaitForSecondsRealtime(1.2f);
		float moved = SushiHost.Layout.Loops[0].Loop.Wrap(SushiHost.Layout.Loops[0].Phase - phase);
		float viewMoved = motion != null ? Vector3.Distance(at, motion.Moving.position) : 0f;
		Check("day.plates-move", moved > 0.2f && viewMoved > 0.1f, "phase +" + moved.ToString("0.00", CultureInfo.InvariantCulture) + ", view moved " + viewMoved.ToString("0.00", CultureInfo.InvariantCulture));
		// the grabber faces the belt holding a plate: it puts it on an empty plate of the nearest lane
		float until = Time.realtimeSinceStartup + 8f;
		while (SushiHost.Stats.Pushed == pushed && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("day.grabber-pushes-onto-belt (U5)", SushiHost.Stats.Pushed > pushed && Held(grabber) == Entity.Null && FullPlates() == 1, "pushed +" + (SushiHost.Stats.Pushed - pushed) + ", full plates " + FullPlates());
		// turn it round: the belt is behind it now, it takes the plate back
		if (_em.Exists(grabber))
		{
			CPosition p = _em.GetComponentData<CPosition>(grabber);
			p.Rotation = Quaternion.LookRotation(-_towardBelt);
			_em.SetComponentData(grabber, p);
		}
		int grabbed = SushiHost.Stats.Grabbed;
		until = Time.realtimeSinceStartup + 25f;
		while (SushiHost.Stats.Grabbed == grabbed && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("day.grabber-takes-from-belt (U5)", SushiHost.Stats.Grabbed > grabbed && Held(grabber) != Entity.Null && FullPlates() == 0, "grabbed +" + (SushiHost.Stats.Grabbed - grabbed) + ", full plates " + FullPlates());
		Remove(grabber);
		yield return Frames(2);
		yield return PlayerChecks();
		yield return CustomerChecks();
		yield return CaptureWorld("sushi_belt_day");
		Entity proxy = SushiHost.Tiles.Values.FirstOrDefault();
		// module off: belts stop, no grab points, every proxy / plate (and its food) is gone: the tiles are free (vanilla)
		QolGate.Sushi = false;
		yield return Frames(3);
		float stopped = SushiHost.Layout.Loops[0].Phase;
		int offPoints = SushiHost.Stats.GrabPoints;
		yield return new WaitForSecondsRealtime(0.8f);
		bool still = Math.Abs(SushiHost.Layout.Loops[0].Phase - stopped) < 1e-4f && SushiHost.Stats.GrabPoints == offPoints && SushiGrabPointSystem.LastAdded == 0 && !PointerInteractionSystem.TopTransparent(_em, proxy);
		SushiTile freeTile = _track.Tiles.First();
		bool removed = SushiHost.Tiles.Count == 0 && SushiHost.Carriers.Count == 0 && OwnCount() == 0 && SushiTileView.Live.Count == 0 && _tiles.GetOccupant(new IntVector3(freeTile.X, 0, freeTile.Y)) == Entity.Null;
		Check("gate.off-is-vanilla", still, "phase " + stopped + " -> " + SushiHost.Layout.Loops[0].Phase + ", grab points +" + (SushiHost.Stats.GrabPoints - offPoints));
		Check("gate.off-removes-belt", removed, SushiHost.Tiles.Count + " proxies, " + SushiHost.Carriers.Count + " plates, " + OwnCount() + " entities, " + SushiTileView.Live.Count + " tile views, track kept " + SushiHost.Track.Count);
		// on again: the kept track is checked against the restaurant and built again
		QolGate.Sushi = true;
		yield return Frames(3);
		yield return UntilSettled(8f);
		yield return Frames(6);
		Check("gate.on-rebuilds", SushiHost.Track.SameAs(_track) && SushiHost.Tiles.Count == 8 && SushiHost.Carriers.Count == 8, SushiHost.Tiles.Count + " proxies, " + SushiHost.Carriers.Count + " plates");
	}

	private int FullPlates() => SushiHost.Carriers.Values.Count(c => Held(c) != Entity.Null);

	private Entity BeltProxy() => SushiHost.Tiles.TryGetValue(new SushiTile(_beltNext.x, _beltNext.y), out Entity e) ? e : SushiHost.Tiles.Values.FirstOrDefault();

	/// <summary>The take / place diagnostics of the sushi interaction system (self-test detail).</summary>
	private static string TakePlaceDiag()
	{
		return "system runs " + SushiTakePlaceInteraction.Runs + ", calls " + SushiTakePlaceInteraction.Calls + ", performed " + SushiTakePlaceInteraction.Performed + ", last " + SushiTakePlaceInteraction.LastWhy;
	}

	/// <summary>What the interaction would decide for <paramref name="who"/> at <paramref name="proxy"/> right now.</summary>
	private string DecideNow(Entity proxy, Entity who)
	{
		if (proxy == Entity.Null || !_em.Exists(proxy))
		{
			return "no proxy";
		}
		SushiTile tile = SushiEcs.TileOf(_em.GetComponentData<CPosition>(proxy).Position);
		SushiVec2 point = SushiTakePlaceInteraction.HandPoint(_em, who, tile);
		bool ok = SushiTakePlaceInteraction.Decide(_em, proxy, point, Held(who), out _, out _, out _, out string why);
		return (ok ? "ok " : "no ") + why + " (proxy " + SushiHost.IsProxy(proxy) + ", point " + point + ")";
	}

	private void ClearPlates()
	{
		foreach (Entity c in SushiHost.Carriers.Values)
		{
			ClearHolder(c);
		}
	}

	private void FillPlates()
	{
		foreach (Entity c in SushiHost.Carriers.Values)
		{
			PutInto(c, PlateId);
		}
	}

	/// <summary>
	/// Players place / take (U5 any belt, U9 target). (1) The sushi system itself: a Grab attempt at the belt tile dispatched
	/// through the interaction systems in their order. (2) The real thing: the local chef stands beside the belt and the grab
	/// key is pressed through the Input System, first with vanilla control (the chef faces the belt: nearest lane), then with
	/// the QoL pointer on the belt tile (pointer lane), then the pointer aims past the belt at a counter behind it (U9: belt
	/// lanes do not count against the arm length).
	/// </summary>
	private IEnumerator PlayerChecks()
	{
		Entity proxy = BeltProxy();
		ClearPlates();
		Entity hand = PutInto(_player, PlateId);
		yield return Frames(2);
		string decide = DecideNow(proxy, _player);
		bool place = DispatchGrab(proxy, out string placeDetail);
		yield return Frames(3);
		Entity carrier = SushiHost.Carriers.Values.FirstOrDefault(c => Held(c) == hand);
		Check("player.places", place && carrier != Entity.Null && Held(_player) == Entity.Null, placeDetail + ", on a plate " + (carrier != Entity.Null) + "; decide " + decide + "; " + TakePlaceDiag());
		FillPlates();
		ClearHolder(_player);
		yield return Frames(2);
		decide = DecideNow(proxy, _player);
		int full = FullPlates();
		bool took = DispatchGrab(proxy, out string takeDetail);
		yield return Frames(3);
		Check("player.takes", took && Held(_player) != Entity.Null && FullPlates() == full - 1, takeDetail + ", in hand " + (Held(_player) != Entity.Null) + "; decide " + decide + "; " + TakePlaceDiag());
		ClearHolder(_player);
		ClearPlates();
		yield return RealPresses();
	}

	private IEnumerator RealPresses()
	{
		List<PlayerView> locals = LocalPlayers.Local();
		PlayerView view = locals.Count > 0 ? locals[0] : null;
		int playerId = view != null ? LocalPlayers.PlayerId(view) : 0;
		Entity chef = view != null ? PlayerEntity(playerId) : Entity.Null;
		Entity proxy = BeltProxy();
		if (chef == Entity.Null || Keyboard.current == null || proxy == Entity.Null)
		{
			string why = "no local chef / keyboard / proxy (" + locals.Count + " local players)";
			foreach (string n in new[] { "press.vanilla-places (U5)", "press.vanilla-takes (U5)", "press.pointer-places (U9)", "press.pointer-takes (U9)", "pointer.reach-over-belts (U9)" })
			{
				Check(n, ok: false, why);
			}
			yield break;
		}
		// vanilla control: no pointer, the chef faces the belt tile
		SetPointerHooks(facingPointer: false);
		yield return PointerSelfTest.Teleport(view, _outside);
		yield return Face(view, _towardBelt);
		CAttemptingInteraction look = _em.HasComponent<CAttemptingInteraction>(chef) ? _em.GetComponentData<CAttemptingInteraction>(chef) : default(CAttemptingInteraction);
		string facing = "look target " + (look.Target == proxy ? "belt" : look.Target.ToString()) + " " + look.Result;
		ClearPlates();
		Entity hand = PutInto(chef, PlateId);
		int placed = SushiHost.Stats.Placed;
		yield return Frames(3);
		string decide = DecideNow(proxy, chef);
		yield return PressGrab();
		Check("press.vanilla-places (U5)", SushiHost.Stats.Placed == placed + 1 && Held(chef) == Entity.Null && SushiHost.Carriers.Values.Any(c => Held(c) == hand), facing + "; decide " + decide + "; " + TakePlaceDiag());
		FillPlates();
		ClearHolder(chef);
		int taken = SushiHost.Stats.Taken;
		yield return Frames(3);
		decide = DecideNow(proxy, chef);
		yield return PressGrab();
		Check("press.vanilla-takes (U5)", SushiHost.Stats.Taken == taken + 1 && Held(chef) != Entity.Null, facing + "; decide " + decide + "; " + TakePlaceDiag());
		ClearHolder(chef);
		ClearPlates();
		if (!QolGate.Builder)
		{
			RestorePointerHooks();
			Skip("press.pointer-places (U9)", "the Builder module (QoL pointer) is off");
			Skip("press.pointer-takes (U9)", "the Builder module (QoL pointer) is off");
			Skip("pointer.reach-over-belts (U9)", "the Builder module (QoL pointer) is off");
			yield break;
		}
		// QoL pointer: the lane under the pointer
		SetPointerHooks(facingPointer: true);
		PointAt(new Vector3(_beltNext.x, 0f, _beltNext.y));
		yield return new WaitForSecondsRealtime(0.6f);
		hand = PutInto(chef, PlateId);
		placed = SushiHost.Stats.Placed;
		yield return Frames(3);
		string pointer = Describe(playerId);
		decide = DecideNow(proxy, chef);
		yield return PressGrab();
		Check("press.pointer-places (U9)", SushiHost.Stats.Placed == placed + 1 && Held(chef) == Entity.Null && SushiHost.Carriers.Values.Any(c => Held(c) == hand), pointer + "; decide " + decide + "; " + TakePlaceDiag());
		FillPlates();
		ClearHolder(chef);
		taken = SushiHost.Stats.Taken;
		yield return Frames(3);
		pointer = Describe(playerId);
		decide = DecideNow(proxy, chef);
		yield return PressGrab();
		Check("press.pointer-takes (U9)", SushiHost.Stats.Taken == taken + 1 && Held(chef) != Entity.Null, pointer + "; decide " + decide + "; " + TakePlaceDiag());
		ClearHolder(chef);
		ClearPlates();
		yield return ReachOverBelts(playerId);
		RestorePointerHooks();
	}

	/// <summary>U9: with the pointer, a counter behind the belt (at most two lanes in between) is a target at arm length 1.</summary>
	private IEnumerator ReachOverBelts(int playerId)
	{
		Vector2Int step = new Vector2Int(Mathf.RoundToInt(_towardBelt.x), Mathf.RoundToInt(_towardBelt.z));
		Vector2Int t = _beltNext;
		int lanes = 0;
		while (SushiHost.Layout.Occupies(new SushiTile(t.x, t.y)))
		{
			lanes += SushiHost.Layout.LanesIn(new SushiTile(t.x, t.y)).Count;
			t += step;
		}
		SushiSite site = SushiSiteReader.ReadLive(_em, _tiles, e => SushiEcs.IsOwn(_em, e));
		SushiTile target = new SushiTile(t.x, t.y);
		SushiTile last = new SushiTile(t.x - step.x, t.y - step.y);
		if (lanes > SushiReach.MaxLanes || !site.Indoor(target) || site.Occupied(target) || site.Edge(last, target) != SushiEdgeKind.Open || site.StreetPath.Contains(target) || site.EntranceInside == target)
		{
			Skip("pointer.reach-over-belts (U9)", "no free indoor tile right behind the belt (" + target + ", " + lanes + " lanes)");
			yield break;
		}
		Entity counter = Entity.Null;
		yield return Spawn(CountertopId, t, Quaternion.LookRotation(-_towardBelt), e => counter = e);
		PointAt(new Vector3(t.x, 0f, t.y));
		yield return new WaitForSecondsRealtime(0.6f);
		bool ok = PointerInteractionSystem.LastDecisions.TryGetValue(playerId, out PointerInteractionSystem.Decision d) && d.Overridden && counter != Entity.Null && d.Target == counter;
		Check("pointer.reach-over-belts (U9)", ok, "counter at " + target + " behind " + lanes + " lanes, bonus " + SushiReach.Bonus(_outside.x, _outside.y, t.x, t.y) + "; " + Describe(playerId));
		Remove(counter);
		_spawned.Remove(counter);
		yield return Frames(3);
	}

	private static string Describe(int playerId)
	{
		if (!PointerInteractionSystem.LastDecisions.TryGetValue(playerId, out PointerInteractionSystem.Decision d))
		{
			return "no pointer decision";
		}
		return "pointer " + d.Choice + " overridden " + d.Overridden + " picked " + d.Picked + " target " + d.Target + " vanilla " + d.VanillaTarget + " (frame " + (Time.frameCount - d.Frame) + " ago)";
	}

	private static void PointAt(Vector3 p)
	{
		LocalPointer.TestGround = p;
		LocalPointer.TestTop = p;
	}

	private void SetPointerHooks(bool facingPointer)
	{
		_hooksSet = true;
		LocalPointer.TestForceKeyboard = true;
		PointerOptions.TestFacing = facingPointer;
		PointerOptions.TestArm = 1;
		PointerInteractionSystem.TestNoFeedback = true;
		LocalPointer.TestGround = null;
		LocalPointer.TestTop = null;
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
	}

	/// <summary>Turns the local chef (client-authoritative rotation) towards <paramref name="direction"/> for a few frames.</summary>
	private static IEnumerator Face(PlayerView view, Vector3 direction)
	{
		Quaternion q = Quaternion.LookRotation(direction, Vector3.up);
		for (int i = 0; i < 20; i++)
		{
			PlayerMovementComponent movement = LocalPlayers.Movement(view);
			Rigidbody body = FacingPatch.Body(movement);
			Transform root = FacingPatch.Root(movement);
			if (body != null)
			{
				body.angularVelocity = Vector3.zero;
				body.rotation = q;
			}
			if (root != null)
			{
				root.rotation = q;
			}
			yield return null;
		}
	}

	/// <summary>Real Input System press of the grab key on the paired keyboard (down for a few frames, then up).</summary>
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

	/// <summary>
	/// Customers (U5 any belt): full plates next to an occupied table set join its grab points, and vanilla
	/// TakeForCustomerOrders turns them into proposals plate -> table. The fake set is occupied by a fake group that carries
	/// CCustomerGroup (vanilla ClearOccupations drops an occupation whose group is no customer group).
	/// </summary>
	private IEnumerator CustomerChecks()
	{
		FillPlates();
		Entity group = _em.CreateEntity(typeof(CCustomerGroup), typeof(CDoNotPersist));
		_em.AddBuffer<CGroupMember>(group);
		Entity set = _em.CreateEntity(typeof(CTableSet), typeof(COccupiedByGroup), typeof(CDoNotPersist));
		_em.AddBuffer<CTableSetGrabPoints>(set);
		_em.SetComponentData(set, new COccupiedByGroup { Group = group });
		Entity part = _em.CreateEntity(typeof(CPartOfTableSet), typeof(CPosition), typeof(CDoNotPersist));
		_em.SetComponentData(part, new CPartOfTableSet { TableSet = set });
		_em.SetComponentData(part, new CPosition(new Vector3(_outside.x, 0f, _outside.y)));
		_spawned.Add(group);
		_spawned.Add(set);
		_spawned.Add(part);
		int points = SushiHost.Stats.GrabPoints;
		int runs = SushiGrabPointSystem.Runs, sets = SushiGrabPointSystem.OccupiedSets, near = SushiGrabPointSystem.BeltNeighbours, seen = SushiGrabPointSystem.FullSeen;
		SushiCustomerProbeSystem.Probing = true;
		SushiCustomerProbeSystem.Proposals = 0;
		yield return new WaitForSecondsRealtime(1.5f);
		SushiCustomerProbeSystem.Probing = false;
		string diag = "runs +" + (SushiGrabPointSystem.Runs - runs) + ", occupied sets +" + (SushiGrabPointSystem.OccupiedSets - sets) + ", belt neighbours +" + (SushiGrabPointSystem.BeltNeighbours - near) + ", full plates seen +" + (SushiGrabPointSystem.FullSeen - seen) + ", set still occupied " + (_em.Exists(set) && _em.HasComponent<COccupiedByGroup>(set));
		Check("customers.grab-points (U5)", SushiHost.Stats.GrabPoints > points, "+" + (SushiHost.Stats.GrabPoints - points) + "; " + diag);
		// vanilla TakeForCustomerOrders turns them into proposals from the plates to the table (order matching is vanilla's)
		Check("customers.vanilla-proposals", SushiCustomerProbeSystem.Proposals > 0, SushiCustomerProbeSystem.Proposals + " proposals plate -> table");
		Remove(part);
		Remove(set);
		Remove(group);
		ClearPlates();
	}

	// ---------------------------------------------------------------- spots and game actions

	/// <summary>
	/// An 8-tile loop the belt rules accept on this map: 2 x 4 / 4 x 2 rings first (a 3 x 3 ring encloses its middle tile, which
	/// the rules refuse unless that tile is blocked anyway), then 3 x 3; plus a free indoor tile beside a straight belt tile
	/// that stays reachable with the belt in place (grabber, fake table part, where the chef stands).
	/// </summary>
	private bool FindSpot(SushiSite site)
	{
		foreach ((SushiTrack track, int x0, int y0, int x1, int y1) in SushiTestSpots.Candidates(site))
		{
			if (TryRing(site, track, x0, y0, x1, y1))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>The ring passes the full belt rules and has a free reachable indoor tile beside one of its straight tiles.</summary>
	private bool TryRing(SushiSite site, SushiTrack track, int x0, int y0, int x1, int y1)
	{
		if (!SushiRules.Validate(track, site).Ok)
		{
			return false;
		}
		HashSet<SushiTile> reach = site.Reachable(track.Occupies, null);
		foreach (SushiTile belt in track.Tiles.OrderBy(b => b.Y).ThenBy(b => b.X))
		{
			if (!track.In(belt).Any(p => p.Kind == SushiPieceKind.Straight))
			{
				continue;
			}
			foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
			{
				SushiTile o = new SushiTile(belt.X + dx, belt.Y + dy);
				if (track.Occupies(o) || !site.Indoor(o) || site.Occupied(o) || site.Edge(belt, o) != SushiEdgeKind.Open || site.StreetPath.Contains(o) || site.EntranceInside == o || !reach.Contains(o))
				{
					continue;
				}
				_track = track;
				_x0 = x0;
				_y0 = y0;
				_x1 = x1;
				_y1 = y1;
				_outside = new Vector2Int(o.X, o.Y);
				_beltNext = new Vector2Int(belt.X, belt.Y);
				_towardBelt = new Vector3(-dx, 0f, -dy);
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// No free spot: clear the cheapest rings that pass the hard rules (appliances on and around the ring removed, the test's own
	/// run), re-read the restaurant and try the full rules again. <paramref name="done"/> gets the result.
	/// </summary>
	private IEnumerator ClearSpot(SushiSite site, Action<bool, string> done)
	{
		List<(SushiTrack track, int x0, int y0, int x1, int y1)> hard = SushiTestSpots.Candidates(site).Where(c => SushiTestSpots.HardOkIgnoringAppliances(c.track, site)).OrderBy(c => SushiTestSpots.Cost(c.track, site)).Take(SushiTestSpots.MaxClears).ToList();
		int cleared = 0;
		foreach ((SushiTrack track, int x0, int y0, int x1, int y1) c in hard)
		{
			cleared += SushiTestSpots.Clear(_em, _tiles, c.track, e => SushiEcs.IsOwn(_em, e));
			yield return Frames(6);
			SushiSite now = SushiSiteReader.ReadLive(_em, _tiles, e => SushiEcs.IsOwn(_em, e));
			if (TryRing(now, c.track, c.x0, c.y0, c.x1, c.y1))
			{
				done(true, "cleared " + cleared + " appliances");
				yield break;
			}
		}
		done(false, hard.Count + " rings pass the hard rules, " + cleared + " appliances cleared without a fit");
	}

	private int? Money()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SMoney));
		return q.CalculateEntityCount() == 1 ? q.GetSingleton<SMoney>().Amount : (int?)null;
	}

	private void SetMoney(int amount)
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SMoney));
		if (q.CalculateEntityCount() == 1)
		{
			SMoney m = q.GetSingleton<SMoney>();
			m.Amount = amount;
			q.SetSingleton(m);
		}
	}

	private bool TryGetSingleton<T>(out T value) where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(T));
		if (q.CalculateEntityCount() == 1)
		{
			value = q.GetSingleton<T>();
			return true;
		}
		value = default;
		return false;
	}

	private Entity Held(Entity holder) => holder != Entity.Null && _em.Exists(holder) && _em.HasComponent<CItemHolder>(holder) ? _em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;

	private void ClearHolder(Entity holder)
	{
		Entity own = Held(holder);
		if (own != Entity.Null)
		{
			_em.SetComponentData(holder, default(CItemHolder));
			if (_em.Exists(own))
			{
				_em.DestroyEntity(own);
			}
		}
	}

	private Entity PutInto(Entity holder, int itemId)
	{
		ClearHolder(holder);
		EntityContext ctx = new EntityContext(_em);
		Entity item = ctx.CreateItem(itemId);
		ctx.UpdateHolder(item, holder);
		return item;
	}

	private IEnumerator Spawn(int applianceId, Vector2Int tile, Quaternion rotation, Action<Entity> made)
	{
		Entity e = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(e, new CCreateAppliance { ID = applianceId });
		_em.SetComponentData(e, new CPosition(new Vector3(tile.x, 0f, tile.y), rotation));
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
		ClearHolder(e);
		if (_em.HasComponent<CPosition>(e) && _em.HasComponent<CAppliance>(e))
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

	private IEnumerator Cleanup()
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		ClearHolder(_player);
		foreach (Entity e in _spawned.ToList())
		{
			Remove(e);
		}
		_spawned.Clear();
		SushiHost.Set(new SushiTrack());
		yield return Frames(8);
		int own = 0;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance), typeof(CDoNotPersist)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			own = all.Count(e => SushiEcs.IsOwn(_em, e));
		}
		Check("cleanup.belt-removed", own == 0 && SushiHost.Tiles.Count == 0 && SushiHost.Carriers.Count == 0, own + " belt entities left");
		if (_moneyBefore.HasValue)
		{
			SetMoney(_moneyBefore.Value);
		}
	}

	private IEnumerator StartDay()
	{
		// Night 0: the starting parcels (CPreventStartDayPost) block vanilla StartNewDay even with the trigger (batch test: day 0 -> 0).
		float until = Time.realtimeSinceStartup + 60f;
		while (Count(typeof(SIsDayTime)) == 0 && Time.realtimeSinceStartup < until)
		{
			Core.QolSelfTestDay.Nudge(_em);
			yield return null;
		}
		yield return new WaitForSecondsRealtime(3f);
		Info("start day: daytime=" + (Count(typeof(SIsDayTime)) > 0));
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

	private IEnumerator CapturePrefab(GameObject prefab, string name)
	{
		GameObject copy = null;
		try
		{
			copy = Instantiate(prefab);
			copy.transform.position = new Vector3(500f, 0f, 500f);
			copy.SetActive(true);
		}
		catch (Exception ex)
		{
			Check("shot." + name, ok: false, ex.Message);
			yield break;
		}
		yield return null;
		yield return Shoot(name, copy.transform.position + new Vector3(0f, 0.8f, 0f), new Vector3(1.6f, 1.9f, -2.4f), 1.4f, inRestaurant: false);
		Destroy(copy);
	}

	private IEnumerator CaptureWorld(string name)
	{
		Vector3 focus = new Vector3((_x0 + _x1) * 0.5f, 0.6f, (_y0 + _y1) * 0.5f);
		yield return Shoot(name, focus, new Vector3(0.6f, 3.4f, -3.2f), 3.2f, inRestaurant: true);
	}

	private IEnumerator Shoot(string name, Vector3 focus, Vector3 offset, float spread, bool inRestaurant)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		GameObject go = new GameObject("sushi self-test camera");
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
				light = new GameObject("sushi self-test light");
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
			Check("shot." + name, colours.Count >= 4, name + ".png, " + colours.Count + " colours around the focus");
		}
		catch (Exception ex)
		{
			Check("shot." + name, ok: false, "capture failed: " + ex.Message);
		}
		finally
		{
			RenderTexture.active = null;
			rt.Release();
			Destroy(rt);
			Destroy(go);
			if (light != null)
			{
				Destroy(light);
			}
			if (texture != null)
			{
				Destroy(texture);
			}
		}
	}

	// ---------------------------------------------------------------- reaching a restaurant (as the tables / dishes self-tests)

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
