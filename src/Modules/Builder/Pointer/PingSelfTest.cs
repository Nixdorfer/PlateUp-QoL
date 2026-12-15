using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using PlateUpQoL.Builder.Options;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Interact;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// In-game self-test of WP10 (L key at the pointer + the ping route), sub-mode <c>--qol-ping-selftest</c> of the FreeBuild
/// self-test (results in SelfTest's result.txt, check names "ping.*", screenshots "ping-*.png"). Run with
/// <c>--freebuild-selftest-startrun --freebuild-selftest-quit</c>: restaurant at night, host / single player, chef (not build mode).
/// Real L presses (Input System state events) with the pointer placed by <see cref="LocalPointer.TestGround"/>; a test handler
/// (module builder) is registered in <see cref="QolPingRouter"/> for the route checks and removed afterwards.
/// Nothing in the save changes (pings only look; the F8 editor is opened and closed without edits).
/// </summary>
public sealed class PingSelfTest
{
	public const string Argument = "--qol-ping-selftest";

	private const string TestKind = "selftest-ping";

	private const string LowKind = "selftest-ping-low";

	private sealed class Probe
	{
		public int Matched;

		public int Opened;

		public Entity Player;

		public Entity Target;

		public IntVector3 Tile;

		public bool ViaPointer;

		public bool ViaGamepad;

		public bool MatchAll;

		public Entity Want;
	}

	private struct Press
	{
		public bool Decided;

		public PointerInteractionSystem.Decision Decision;

		public bool Released;

		public Vector3 ReleaseLocation;

		public bool InfoCard;

		public List<Vector3> Markers;
	}

	private readonly Probe High = new Probe();

	private readonly Probe Low = new Probe();

	private readonly List<QolPingOpen> Delivered = new List<QolPingOpen>();

	private Entity Appliance;

	private Vector2Int ApplianceTile;

	private Vector2Int ChefTile;

	private int PlayerId;

	/// <summary>Pure checks on the game's Mono runtime (same code as tests/Core/PingTests).</summary>
	public static void PureChecks()
	{
		QolPingOpen o = new QolPingOpen { Player = 4, X = -2, Z = 9, Kind = "conv", State = "{\"a\":1}" };
		SelfTest.Check("ping.mono.wire-roundtrip", QolPingRules.TryParse(QolPingRules.Format(o), out QolPingOpen r) && r.Player == 4 && r.X == -2 && r.Z == 9 && r.Kind == "conv" && r.State == o.State);
		List<int> prio = new List<int> { 1, 5, 5, 3 };
		SelfTest.Check("ping.mono.pick-priority-then-order", QolPingRules.Pick(prio, p => p, p => null, _ => true, p => true) == 1);
		SelfTest.Check("ping.mono.choose-ping", PointerMath.ChoosePing(true, true, true, false, true) == PingOverride.TargetAndLocation && PointerMath.ChoosePing(true, true, false, true, true) == PingOverride.LocationOnly && PointerMath.ChoosePing(true, true, false, true, false) == PingOverride.None && PointerMath.ChoosePing(false, true, true, true, true) == PingOverride.None);
		PointerState s = new PointerState { PlayerId = 1, Active = true, Arm = 1, PingAtPointer = true };
		SelfTest.Check("ping.mono.wire-flag", PointerWire.TryParse(PointerWire.Format(s), out PointerState w) && w.PingAtPointer);
	}

	public IEnumerator Run()
	{
		SelfTest.Line("PHASE ping (L at the pointer, ping route)");
		PureChecks();
		float deadline = Time.realtimeSinceStartup + 1800f;
		while (!PointerSelfTest.Ready() && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!PointerSelfTest.Ready() || Keyboard.current == null)
		{
			SelfTest.Check("ping.ready", ok: false, "no simulating world / local chef / keyboard");
			yield break;
		}
		yield return new WaitForSecondsRealtime(2f);
		SelfTest.Check("ping.ready", ok: true, "night=" + Crane.CraneHost.Preparation + " systems: QolPingSystem=" + (PointerNet.GameWorld.GetExistingSystem<QolPingSystem>() != null));
		SelfTest.Check("ping.system-created", PointerNet.GameWorld.GetExistingSystem<QolPingSystem>() != null);
		SelfTest.Check("ping.setting-registered", global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.PingAtPointer != null && global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.PingAtPointer.D.Scope == global::PlateUpQoL.Core.Settings.SettingScope.PerPlayer && global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.PingAtPointer.Value, "default on, per player");
		SelfTest.Check("ping.editor-blocker-registered", QolPingRouter.Listeners.HasBlocker(PointerFeature.PingBlockedByEditor) && !QolPingRouter.Listeners.Blocked() && !EditMode.IsActive, "registered=" + QolPingRouter.Listeners.HasBlocker(PointerFeature.PingBlockedByEditor) + " blocked=" + QolPingRouter.Listeners.Blocked());
		PointerOptions.TestFacing = true;
		PointerOptions.TestArm = 1;
		PointerOptions.TestObstacles = true;
		PointerOptions.TestWalkThrough = false;
		PointerOptions.TestPingAtPointer = true;
		LocalPointer.TestForceKeyboard = true;
		QolPingRouter.TestForceKeyboard = true;
		List<Entity> released = PointerSelfTest.ReleaseInputCaptures();
		IEnumerator body = Body();
		try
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
					SelfTest.Check("ping.exception", ok: false, ex.GetType().Name + ": " + ex.Message.Replace('\n', ' '));
					Debug.LogError("[QoL] ping self-test failed: " + ex);
					break;
				}
				yield return current;
			}
		}
		finally
		{
			QolPingRouter.Unregister(TestKind);
			QolPingRouter.Unregister(LowKind);
			QolPingRouter.Unlisten(TestKind, OnDelivered);
			QolPingRouter.Unlisten(LowKind, OnDelivered);
			QolGate.Builder = true;
			QolGate.Conveyors = true;
			QolPingRouter.TestForceKeyboard = false;
			PointerSelfTest.RestoreInputCaptures(released);
			PointerSelfTest.Restore();
		}
	}

	private void OnDelivered(QolPingOpen o)
	{
		Delivered.Add(o);
	}

	private IEnumerator Body()
	{
		World world = PointerNet.GameWorld;
		EntityManager em = world.EntityManager;
		TileManager tiles = world.GetExistingSystem<TileManager>();
		PlayerView view = LocalPlayers.Local()[0];
		PlayerId = LocalPlayers.PlayerId(view);
		if (!FindScenario(em, tiles, out bool walled))
		{
			SelfTest.Check("ping.scenario", ok: false, "no free interior tile with a named appliance 3..14 tiles away");
			yield break;
		}
		int distance = PointerMath.Chebyshev(ChefTile.x, ChefTile.y, ApplianceTile.x, ApplianceTile.y);
		string name = em.HasComponent<CAppliance>(Appliance) && GameData.Main.TryGet<Appliance>(em.GetComponentData<CAppliance>(Appliance).ID, out Appliance a) ? a.Name : "?";
		SelfTest.Check("ping.scenario", ok: true, "chef " + ChefTile + " appliance " + name + " at " + ApplianceTile + " distance " + distance + " walled=" + walled);
		yield return PointerSelfTest.Teleport(view, ChefTile);
		PointAt(ApplianceTile);
		yield return new WaitForSecondsRealtime(0.6f);
		Vector3 ground = new Vector3(ApplianceTile.x, 0f, ApplianceTile.y);

		// 1. Far appliance, no module handler: the vanilla info card opens on it, the marker appears under the pointer.
		yield return WaitNoCard(em);
		Press p1 = default(Press);
		yield return PressL(em, r => p1 = r);
		SelfTest.Check("ping.press-targets-far-appliance", p1.Decided && p1.Decision.Choice == InteractionChoice.PointerPing && p1.Decision.Target == Appliance, Describe(p1) + " want=" + Appliance + " distance=" + distance);
		SelfTest.Check("ping.press-location-at-pointer", p1.Decided && Flat(p1.Decision.Location, ground) < 0.05f, "location=" + p1.Decision.Location + " pointer=" + ground);
		SelfTest.Check("ping.release-location-at-pointer", p1.Released && Flat(p1.ReleaseLocation, ground) < 0.05f, "release=" + p1.Released + " " + p1.ReleaseLocation);
		SelfTest.Check("ping.marker-under-pointer", p1.Markers.Any(m => Flat(m, ground) < 0.35f), "markers=" + string.Join(" ", p1.Markers.Select(m => m.ToString())));
		SelfTest.Check("ping.vanilla-info-card-far", p1.InfoCard, "CShowApplianceInfo on the far appliance (night, appliance mode)");
		if (walled)
		{
			SelfTest.Check("ping.through-wall", p1.Decided && p1.Decision.Target == Appliance, "no clear 8-connected line chef -> appliance");
		}
		else
		{
			SelfTest.Line("SKIP ping.through-wall - no walled scenario on this map (far target covered above)");
		}
		yield return SelfTest.Shot("ping-far-info-card");

		// 2. The route: a handler matching the far appliance takes the ping, pushes ping.open, the local listener gets it, the
		//    vanilla card does not open (attempt Performed).
		QolPingRouter.Register(ModuleIds.Builder, TestKind, 1000, (ctx, target, tile) => Match(High, target, tile), (ctx, player, target, tile) => Open(High, player, target, tile, "state-high"));
		QolPingRouter.Listen(ModuleIds.Builder, TestKind, OnDelivered);
		QolPingRouter.Listen(ModuleIds.Builder, LowKind, OnDelivered);
		High.Want = Appliance;
		yield return WaitNoCard(em);
		Press p2 = default(Press);
		yield return PressL(em, r => p2 = r);
		SelfTest.Check("ping.route-handler-opened", High.Opened == 1 && High.Target == Appliance && High.Tile.x == ApplianceTile.x && High.Tile.z == ApplianceTile.y && High.Player == PlayerEntity(em), "opened=" + High.Opened + " matched=" + High.Matched + " target=" + High.Target + " tile=" + High.Tile.x + "," + High.Tile.z + " want " + ApplianceTile);
		SelfTest.Check("ping.route-via-pointer", High.ViaPointer && !High.ViaGamepad, "viaPointer=" + High.ViaPointer + " viaGamepad=" + High.ViaGamepad);
		QolPingOpen? last = QolPingRouter.LastOpened;
		SelfTest.Check("ping.route-push", last.HasValue && last.Value.Kind == TestKind && last.Value.Player == PlayerId && last.Value.State == "state-high", last?.ToString() ?? "none");
		SelfTest.Check("ping.route-local-listener", Delivered.Count == 1 && Delivered[0].Kind == TestKind && Delivered[0].X == ApplianceTile.x && Delivered[0].Z == ApplianceTile.y && Delivered[0].State == "state-high", "delivered=" + Delivered.Count + " drop=" + QolPingRouter.Listeners.LastDropReason);
		SelfTest.Check("ping.route-hides-vanilla-card", !p2.InfoCard, "a taken ping is Performed: no vanilla info card");
		SelfTest.Check("ping.route-marker-still-shown", p2.Markers.Any(m => Flat(m, ground) < 0.35f), "markers=" + p2.Markers.Count);

		// 3. Priority: a lower handler that also matches is not asked to open; without the high one it takes the ping.
		QolPingRouter.Register(ModuleIds.Builder, LowKind, 1, (ctx, target, tile) => Match(Low, target, tile), (ctx, player, target, tile) => Open(Low, player, target, tile, "state-low"));
		Low.Want = Appliance;
		yield return PressL(em, _ => { });
		SelfTest.Check("ping.route-priority-high-wins", High.Opened == 2 && Low.Opened == 0, "high=" + High.Opened + " low=" + Low.Opened);
		QolPingRouter.Unregister(TestKind);
		yield return PressL(em, _ => { });
		SelfTest.Check("ping.route-low-when-alone", Low.Opened == 1 && Delivered.Count == 3 && Delivered[2].Kind == LowKind && Delivered[2].State == "state-low", "low=" + Low.Opened + " delivered=" + Delivered.Count);

		// 4. Module gate: a handler of a switched-off module is skipped (vanilla card again).
		QolPingRouter.Unregister(LowKind);
		QolPingRouter.Register(ModuleIds.Conveyors, TestKind, 1000, (ctx, target, tile) => Match(High, target, tile), (ctx, player, target, tile) => Open(High, player, target, tile, "state-gated"));
		QolGate.Conveyors = false;
		int opened = High.Opened;
		yield return WaitNoCard(em);
		Press p4 = default(Press);
		yield return PressL(em, r => p4 = r);
		SelfTest.Check("ping.route-module-off-skipped", High.Opened == opened && p4.InfoCard, "opened " + opened + " -> " + High.Opened + " card=" + p4.InfoCard);
		QolGate.Conveyors = true;
		QolPingRouter.Unregister(TestKind);
		QolPingRouter.Register(ModuleIds.Builder, TestKind, 1000, (ctx, target, tile) => Match(High, target, tile), (ctx, player, target, tile) => Open(High, player, target, tile, "state-high"));

		// 5. Option off: vanilla ping (marker near the chef, target = what the chef faces, far handler not reached).
		PointerOptions.TestPingAtPointer = false;
		// Step 4 left a far marker (and info card) behind: wait it out, or it counts as one of this press's markers.
		yield return WaitNoCard(em);
		opened = High.Opened;
		Press p5 = default(Press);
		yield return PressL(em, r => p5 = r);
		Vector3 chef = new Vector3(ChefTile.x, 0f, ChefTile.y);
		SelfTest.Check("ping.option-off-vanilla", !p5.Decided && !p5.Released && High.Opened == opened && p5.Markers.Count > 0 && p5.Markers.All(m => Flat(m, chef) < 1.5f), Describe(p5) + " dist " + string.Join("/", p5.Markers.Select(m => Flat(m, chef).ToString("0.0")).ToArray()) + " opened " + opened + " -> " + High.Opened);
		PointerOptions.TestPingAtPointer = true;

		// 6. Builder module off: vanilla ping as well (the pointer postfix does nothing). The far-appliance handler now belongs to
		//    another (open) module, so only the missing pointer target can keep it from opening; the vanilla marker must appear.
		QolPingRouter.Unregister(TestKind);
		QolPingRouter.Register(ModuleIds.Conveyors, TestKind, 1000, (ctx, target, tile) => Match(High, target, tile), (ctx, player, target, tile) => Open(High, player, target, tile, "state-high"));
		QolGate.Builder = false;
		yield return new WaitForSecondsRealtime(0.4f);
		yield return WaitNoCard(em);
		opened = High.Opened;
		Press p6 = default(Press);
		yield return PressL(em, r => p6 = r);
		SelfTest.Check("ping.builder-off-vanilla", !p6.Decided && !p6.Released && High.Opened == opened && !p6.InfoCard && p6.Markers.Count > 0 && p6.Markers.All(m => Flat(m, chef) < 1.5f), Describe(p6) + " opened " + opened + " -> " + High.Opened);
		QolGate.Builder = true;
		yield return new WaitForSecondsRealtime(0.4f);

		// 7. F8 editor open on this machine: a ping.open for the local player opens no window.
		int deliveredBefore = Delivered.Count;
		EditMode.RequestEnter();
		yield return new WaitForSecondsRealtime(3f);
		bool editing = EditMode.IsActive;
		QolPingRouter.Listeners.Deliver(QolPingRules.Format(new QolPingOpen { Player = PlayerId, X = ApplianceTile.x, Z = ApplianceTile.y, Kind = TestKind, State = "edit" }));
		SelfTest.Check("ping.editor-blocks-window", editing && Delivered.Count == deliveredBefore && QolPingRouter.Listeners.LastDropReason == "blocked", "editing=" + editing + " drop=" + QolPingRouter.Listeners.LastDropReason);
		EditMode.Exit(null);
		yield return new WaitForSecondsRealtime(3f);
		QolPingRouter.Listeners.Deliver(QolPingRules.Format(new QolPingOpen { Player = PlayerId, X = 0, Z = 0, Kind = TestKind, State = "after-edit" }));
		SelfTest.Check("ping.editor-closed-window-again", !EditMode.IsActive && Delivered.Count == deliveredBefore + 1, "drop=" + QolPingRouter.Listeners.LastDropReason);
		Func<int, bool> usesGamepad = QolPingRouter.UsesGamepad;
		QolPingRouter.UsesGamepad = _ => true;
		int padRan;
		string padReason;
		try
		{
			padRan = QolPingRouter.Listeners.Deliver(QolPingRules.Format(new QolPingOpen { Player = PlayerId, Kind = TestKind, State = "pad" }));
			padReason = QolPingRouter.Listeners.LastDropReason;
		}
		finally
		{
			QolPingRouter.UsesGamepad = usesGamepad;
		}
		SelfTest.Check("ping.gamepad-no-window", padRan == 0 && padReason == "gamepad" && Delivered.Count == deliveredBefore + 1, "ran=" + padRan + " drop=" + padReason);
		SelfTest.Check("ping.remote-player-no-window", QolPingRouter.Listeners.Deliver(QolPingRules.Format(new QolPingOpen { Player = PlayerId + 7777, Kind = TestKind })) == 0 && QolPingRouter.Listeners.LastDropReason == "not a local player");

		// 8. Build (crane) mode: no window even when a handler matches everything.
		High.MatchAll = true;
		opened = High.Opened;
		yield return Crane.CraneSelfTest.ReturnToBuildMode();
		bool crane = Crane.CraneSelfTest.InBuildMode();
		if (crane)
		{
			int guarded = QolPingRouter.GuardedCount;
			int matched = High.Matched;
			yield return PressL(em, _ => { });
			if (QolPingRouter.GuardedCount > guarded)
			{
				// A Notify reached the router in build mode and the crane guard refused it before any handler was asked.
				SelfTest.Check("ping.crane-mode-no-window", High.Opened == opened && High.Matched == matched, "guarded " + guarded + " -> " + QolPingRouter.GuardedCount + " opened " + opened + " -> " + High.Opened + " matched " + matched + " -> " + High.Matched);
			}
			else
			{
				SelfTest.Line("SKIP ping.crane-mode-no-window - no Notify attempt reached the ping system in build mode (vanilla sends none; opened " + opened + " -> " + High.Opened + ")");
				if (High.Opened != opened)
				{
					SelfTest.Check("ping.crane-mode-no-window", ok: false, "a window opened in build mode without the guard");
				}
			}
			yield return Crane.CraneSelfTest.EnsureCharacter();
		}
		else
		{
			SelfTest.Line("SKIP ping.crane-mode-no-window - could not enter build mode (" + (Crane.CraneHost.Preparation ? "night" : "day") + ")");
		}
		High.MatchAll = false;
		PointAt(ApplianceTile);
		yield return new WaitForSecondsRealtime(0.5f);
		yield return SelfTest.Shot("ping-after");
	}

	private static bool Match(Probe p, Entity target, IntVector3 tile)
	{
		p.Matched++;
		return p.MatchAll || (target != Entity.Null && target == p.Want);
	}

	private static string Open(Probe p, Entity player, Entity target, IntVector3 tile, string state)
	{
		p.Opened++;
		p.Player = player;
		p.Target = target;
		p.Tile = tile;
		p.ViaPointer = QolPingRouter.LastViaPointer;
		p.ViaGamepad = QolPingRouter.LastViaGamepad;
		return state;
	}

	/// <summary>A free interior tile for the chef and a named, plain appliance 3..14 tiles away (behind a wall when possible).</summary>
	private bool FindScenario(EntityManager em, TileManager tiles, out bool walled)
	{
		walled = false;
		HashSet<Vector2Int> interior = PointerSelfTest.InteriorTiles();
		Dictionary<Vector2Int, Entity> appliances = new Dictionary<Vector2Int, Entity>();
		HashSet<Vector2Int> busy = new HashSet<Vector2Int>();
		using (EntityQuery q = em.CreateEntityQuery(typeof(CIsInteractive), typeof(CPosition)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in all)
			{
				Vector3 pos = em.GetComponentData<CPosition>(e).Position;
				Vector2Int t = PointerSelfTest.Tile(pos);
				busy.Add(t);
				if (!em.HasComponent<CAppliance>(e) || em.HasComponent<CHeldAppliance>(e) || em.HasComponent<CInteractionProxy>(e) || em.HasComponent<CConveyPushItems>(e))
				{
					continue;
				}
				CAppliance ca = em.GetComponentData<CAppliance>(e);
				if (ca.Layer != OccupancyLayer.Default || !GameData.Main.TryGet<Appliance>(ca.ID, out Appliance a) || string.IsNullOrEmpty(a.Name) || appliances.ContainsKey(t))
				{
					continue;
				}
				appliances[t] = e;
			}
		}
		List<Vector2Int> free = interior.Where(t => !busy.Contains(t) && PointerSelfTest.Free(tiles, t)).ToList();
		Func<int, int, int, int, bool> step = (ax, ay, bx, by) => PointerReach.VanillaCanReach(tiles, ax, ay, bx, by);
		// Best: behind a wall, then farther (at least 3 tiles: beyond arm length 1 and the vanilla reach).
		(Vector2Int chef, Vector2Int tile, Entity e, bool walled)? best = null;
		int bestScore = int.MinValue;
		foreach (Vector2Int p in free)
		{
			foreach (KeyValuePair<Vector2Int, Entity> kv in appliances)
			{
				int d = PointerMath.Chebyshev(p.x, p.y, kv.Key.x, kv.Key.y);
				if (d < 3 || d > 14)
				{
					continue;
				}
				bool w = !PointerMath.LineReach(p.x, p.y, kv.Key.x, kv.Key.y, step);
				int score = (w ? 100 : 0) + d;
				if (score > bestScore)
				{
					bestScore = score;
					best = (p, kv.Key, kv.Value, w);
				}
			}
		}
		if (!best.HasValue)
		{
			return false;
		}
		ChefTile = best.Value.chef;
		ApplianceTile = best.Value.tile;
		Appliance = best.Value.e;
		walled = best.Value.walled;
		SelfTest.Line("INFO ping scenario: free=" + free.Count + " named appliances=" + appliances.Count);
		return true;
	}

	/// <summary>Real L tap (two frames down) and what the host did in the next ~45 frames.</summary>
	private IEnumerator PressL(EntityManager em, Action<Press> done)
	{
		int start = Time.frameCount;
		Press r = new Press { Markers = new List<Vector3>() };
		HashSet<Entity> seen = new HashSet<Entity>();
		Keyboard keyboard = Keyboard.current;
		InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.L));
		for (int i = 0; i < 50; i++)
		{
			if (i == 3)
			{
				InputSystem.QueueStateEvent(keyboard, new KeyboardState());
			}
			yield return null;
			Observe(em, start, ref r, seen);
		}
		yield return new WaitForSecondsRealtime(0.2f);
		Observe(em, start, ref r, seen);
		done(r);
	}

	private void Observe(EntityManager em, int start, ref Press r, HashSet<Entity> seen)
	{
		PointerInteractionSystem.Decision d = PointerInteractionSystem.LastPingDecision;
		if (d.PlayerId == PlayerId && d.Frame > start)
		{
			r.Decided = true;
			r.Decision = d;
		}
		(int player, Vector3 location, int frame) rel = PointerInteractionSystem.LastPingRelease;
		if (rel.player == PlayerId && rel.frame > start)
		{
			r.Released = true;
			r.ReleaseLocation = rel.location;
		}
		if (Appliance != Entity.Null && em.Exists(Appliance) && em.HasComponent<CShowApplianceInfo>(Appliance))
		{
			r.InfoCard = true;
		}
		using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayerPing>(), ComponentType.ReadOnly<CPosition>());
		using NativeArray<Entity> pings = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in pings)
		{
			if (seen.Add(e))
			{
				r.Markers.Add(em.GetComponentData<CPosition>(e).Position);
			}
		}
	}

	/// <summary>Waits until the far appliance's info card from an earlier ping is gone (at most 3 s).</summary>
	private IEnumerator WaitNoCard(EntityManager em)
	{
		float end = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < end && Appliance != Entity.Null && em.Exists(Appliance) && em.HasComponent<CShowApplianceInfo>(Appliance))
		{
			yield return null;
		}
		// Old markers (lifetime 1 s) must not count for the next press.
		yield return new WaitForSecondsRealtime(1.2f);
	}

	private static void PointAt(Vector2Int t)
	{
		LocalPointer.TestGround = new Vector3(t.x, 0f, t.y);
		LocalPointer.TestTop = LocalPointer.TestGround;
	}

	private Entity PlayerEntity(EntityManager em)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(CPlayer));
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			if (em.GetComponentData<CPlayer>(e).ID == PlayerId)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	private static float Flat(Vector3 a, Vector3 b)
	{
		float dx = a.x - b.x;
		float dz = a.z - b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static string Describe(Press p)
	{
		return "decided=" + p.Decided + " choice=" + p.Decision.Choice + " target=" + p.Decision.Target + " location=" + p.Decision.Location + " released=" + p.Released + " markers=" + (p.Markers?.Count ?? 0) + " card=" + p.InfoCard;
	}
}
