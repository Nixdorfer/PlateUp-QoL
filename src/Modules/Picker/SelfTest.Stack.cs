using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using HarmonyLib;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker;

/// <summary>
/// Self-test of the final placement fallback: more blueprints than the door area and the free floor inside can take
/// are stacked on the post rows in front of the door (lowest stack first), none is lost, and a player picks a stack
/// up one item at a time with the real keyboard. --apcn-selftest-stack-only runs just this part.
/// </summary>
public partial class SelfTest
{
	private static bool StackOnly => Environment.GetCommandLineArgs().Contains("--apcn-selftest-stack-only");

	private IEnumerator StackOnlyRun()
	{
		if (Environment.GetCommandLineArgs().Contains("--apcn-selftest-startrun"))
		{
			yield return StartRun();
		}
		float deadline = Time.realtimeSinceStartup + 600f;
		while (Time.realtimeSinceStartup < deadline && !InRestaurant(out _))
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(5f);
		ApplianceRegistry.Build();
		if (!NativeMenu.IsBuilt)
		{
			NativeMenu.Build();
		}
		yield return StackChecks();
	}

	/// <summary>Stack checks with the game's "letters spawn inside" option off (in memory), then a plan with it on.</summary>
	private IEnumerator StackChecks()
	{
		World world = World.DefaultGameObjectInjectionWorld;
		SpawnPlacer placer = SpawnPlacer.For(world);
		PickerEntry hob = Find("Hob");
		if (placer == null || hob == null || !InRestaurant(out _) || !placer.HasDoor)
		{
			Check("stack: restaurant with a front door, placer and Hob available", ok: false, "placer " + (placer != null) + ", hob " + (hob != null));
			yield break;
		}
		bool inside = Preferences.Get<bool>(Pref.LettersSpawnInside);
		bool overridden = inside && SetLettersInside(value: false);
		try
		{
			yield return StackChecksCore(placer, hob);
		}
		finally
		{
			if (overridden)
			{
				SetLettersInside(value: true);
			}
		}
		bool insideNow = Preferences.Get<bool>(Pref.LettersSpawnInside);
		bool on = !insideNow && SetLettersInside(value: true);
		if (insideNow || on)
		{
			try
			{
				Step("stack: plan with letters inside", delegate
				{
					List<SpawnPlacer.Spot> dry = placer.Plan(1000, PlayerUpdatePatch.LocalPlayerPosition);
					int capacity = dry.Count((SpawnPlacer.Spot s) => s.Kind != Placement.Stacked);
					List<SpawnPlacer.Spot> plan = placer.Plan(capacity + 40, PlayerUpdatePatch.LocalPlayerPosition);
					// The game's GetPostTiles shuffles the inside tiles when letters spawn inside (vanilla), and which
					// tiles stay usable depends on that order (never cut off a path), so each plan has its own capacity.
					int planCapacity = plan.Count((SpawnPlacer.Spot s) => s.Kind != Placement.Stacked);
					HashSet<(int x, int z)> rows = FrontRowSet(placer);
					List<SpawnPlacer.Spot> stacked = plan.Where((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked).ToList();
					Info("stack (letters inside): " + string.Join(", ", PlacementPlanner.Summarise(plan.Select((SpawnPlacer.Spot s) => s.Kind)).Select(((Placement kind, int count) p) => p.kind + " " + p.count).ToArray()) + " (dry run of 1000: " + capacity + " before stacking)");
					Check("stack (letters inside): dry run of 1000 hands out 1000, stacking only after every free tile", dry.Count == 1000 && dry.Skip(capacity).All((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked), string.Join(", ", PlacementPlanner.Summarise(dry.Select((SpawnPlacer.Spot s) => s.Kind)).Select(((Placement kind, int count) p) => p.kind + " " + p.count).ToArray()));
					Check("stack (letters inside): " + (capacity + 40) + " planned, none lost, free tiles first, then stacked", plan.Count == capacity + 40 && stacked.Count > 0 && plan.Skip(planCapacity).All((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked), plan.Count + " planned, " + planCapacity + " before stacking, " + stacked.Count + " stacked");
					Check("stack (letters inside): stacks still go to the post rows in front of the door", stacked.Count > 0 && stacked.All((SpawnPlacer.Spot s) => rows.Contains(TileOf(s.Position))), string.Join(" ", stacked.Select((SpawnPlacer.Spot s) => TileOf(s.Position).ToString()).Distinct().ToArray()));
				});
			}
			finally
			{
				if (on)
				{
					SetLettersInside(value: false);
				}
			}
		}
	}

	private static (int x, int z) TileOf(Vector3 v)
	{
		return PlacementPlanner.Key(v.x, v.z);
	}

	private static HashSet<(int x, int z)> FrontRowSet(SpawnPlacer placer)
	{
		Bounds b = placer.LotBounds;
		Vector3 outside = placer.FrontDoor - new Vector3(0f, 0f, 1f);
		return new HashSet<(int x, int z)>(PlacementPlanner.FrontRows(b.min.x, b.max.x, TileOf(outside), null));
	}

	private IEnumerator StackChecksCore(SpawnPlacer placer, PickerEntry hob)
	{
		World world = World.DefaultGameObjectInjectionWorld;
		InRestaurant(out var em);
		TileManager tm = placer.GameTiles;
		Vector3 door = placer.FrontDoor;
		Vector3 outsideDoor = door - new Vector3(0f, 0f, 1f);
		(int x, int z) entrance = TileOf(door);
		(int x, int z) outsideKey = TileOf(outsideDoor);
		HashSet<(int x, int z)> rows = FrontRowSet(placer);
		HashSet<(int x, int z)> before = placer.OccupiedTiles();
		HashSet<Entity> portableBefore = new HashSet<Entity>(PortableItems(em).Select((((int x, int z) tile, Entity e) p) => p.e));
		HashSet<(int x, int z)> reachBefore = GameReachable(tm, entrance);
		int freeDoor = placer.FreeDoorTiles();
		// Dry run: how many fit without stacking (door area + inside), and the stack tiles.
		List<SpawnPlacer.Spot> dry = placer.Plan(1000, PlayerUpdatePatch.LocalPlayerPosition);
		int capacity = dry.Count((SpawnPlacer.Spot s) => s.Kind != Placement.Stacked);
		int stackTiles = placer.CurrentStackTiles().Count;
		int total = Math.Max(60, capacity + 2 * Math.Max(rows.Count, 1) + 5);
		Info("stack: door " + door + ", " + freeDoor + " free door tiles, " + capacity + " items fit without stacking, " + rows.Count + " post-row tiles (" + stackTiles + " stackable now), requesting " + total);
		Check("stack: dry run of 1000 hands out 1000 (none lost)", dry.Count == 1000 && dry.Skip(capacity).All((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked), dry.Count.ToString());
		Check("stack: dry run: no 'outside' step between inside and stacking (stack tiles exist)", stackTiles == 0 || dry.All((SpawnPlacer.Spot s) => s.Kind != Placement.Outside), string.Join(", ", PlacementPlanner.Summarise(dry.Select((SpawnPlacer.Spot s) => s.Kind)).Select(((Placement kind, int count) p) => p.kind + " " + p.count).ToArray()));
		// Starting loadout / night shop path: SpawnService.Place with the Booking Desk tile kept free.
		Step("stack: loadout / night shop path (SpawnService.Place)", delegate
		{
			List<SpawnPlacer.Spot> loadout = SpawnService.Place(world, total, Vector3.zero, keepBookingDeskTile: true);
			int loadoutCapacity = loadout.Count((SpawnPlacer.Spot s) => s.Kind != Placement.Stacked);
			Check("stack: loadout path plans all " + total + " (none lost), the rest stacked", loadout.Count == total && loadout.Skip(loadoutCapacity).All((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked) && loadout.Any((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked), loadout.Count + " planned, " + loadoutCapacity + " unstacked");
			Check("stack: loadout path keeps the Booking Desk tile (one tile fewer before stacking)", freeDoor == 0 || loadoutCapacity == capacity - 1, loadoutCapacity + " vs " + capacity);
		});
		float clearUntil = Time.unscaledTime + ToastTiming.Lifetime + 1f;
		while ((SpawnToast.Active.Count > 0 || SpawnToast.Waiting > 0) && Time.unscaledTime < clearUntil)
		{
			yield return null;
		}
		int historyBefore = SpawnToast.History.Count;
		List<SpawnPlacer.Spot> spots = new List<SpawnPlacer.Spot>();
		List<Entity> created = new List<Entity>();
		List<(int x, int z)> playerTiles = PlayerTiles(em);
		Step("stack: spawn", delegate
		{
			// Picker sidebar path, batches of at most 100 (the request limit) in one frame.
			int left = total;
			while (left > 0)
			{
				int n = Math.Min(100, left);
				Check("stack: spawn batch ×" + n, SpawnService.Spawn(hob, originalPrice: false, n, out var error) == SpawnService.Outcome.Spawned, error);
				spots.AddRange(SpawnService.LastSpots);
				created.AddRange(SpawnService.LastEntities);
				left -= n;
			}
		});
		List<(int x, int z)> keys = spots.Select((SpawnPlacer.Spot s) => TileOf(s.Position)).ToList();
		Info("stack: placed " + string.Join(", ", PlacementPlanner.Summarise(spots.Select((SpawnPlacer.Spot s) => s.Kind)).Select(((Placement kind, int count) p) => p.kind + " " + p.count).ToArray()));
		Check("stack: " + total + " requested, " + total + " placed (none lost)", spots.Count == total && created.Count == total && created.All(em.Exists), spots.Count + " spots, " + created.Count + " entities");
		Func<Placement, int> stage = (Placement k) => k switch
		{
			Placement.Door => 0,
			Placement.Indoors => 0,
			Placement.Inside => 1,
			Placement.Stacked => 3,
			_ => 9
		};
		List<int> stages = spots.Select((SpawnPlacer.Spot s) => stage(s.Kind)).ToList();
		bool ordered = stages.Zip(stages.Skip(1), (int a, int b) => a <= b).All((bool ok) => ok);
		int doorCount = spots.Count((SpawnPlacer.Spot s) => s.Kind == Placement.Door);
		int insideCount = spots.Count((SpawnPlacer.Spot s) => s.Kind == Placement.Inside);
		List<SpawnPlacer.Spot> stacked = spots.Where((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked).ToList();
		Check("stack: order door -> inside -> stacked (nothing scattered outside)", ordered && (freeDoor == 0 || doorCount > 0) && insideCount > 0 && stacked.Count > 0, "door " + doorCount + ", inside " + insideCount + ", stacked " + stacked.Count);
		List<(int x, int z)> single = spots.Where((SpawnPlacer.Spot s) => s.Kind != Placement.Stacked).Select((SpawnPlacer.Spot s) => TileOf(s.Position)).ToList();
		Check("stack: before stacking one item per tile, never on a tile that had something", single.Distinct().Count() == single.Count && !single.Any(before.Contains), single.Count + " tiles");
		List<(int x, int z)> stackKeys = stacked.Select((SpawnPlacer.Spot s) => TileOf(s.Position)).Distinct().ToList();
		List<(int x, int z)> offRows = stackKeys.Where(((int x, int z) k) => !rows.Contains(k) || PlacementPlanner.InDoorLane(k, entrance) || placer.IsInsideTile(new Vector3(k.x, 0f, k.z)) || tm.GetTile(new Vector3(k.x, 0f, k.z)).HasFeature).ToList();
		Check("stack: only on the post rows in front of the door (no door lane, no wall, never inside)", stackKeys.Count > 0 && offRows.Count == 0, stackKeys.Count + " stack tiles; wrong: " + string.Join(" ", offRows.Select(((int x, int z) k) => k.ToString()).ToArray()));
		List<(int x, int z)> withFurniture = stackKeys.Where(((int x, int z) k) => AllItemsOn(em, k).Any((Entity e) => !SpawnPlacer.IsStackable(em, e))).ToList();
		Check("stack: never on furniture / parcels / markers (only blueprint letters, blueprints, decor rolls on a stack)", withFurniture.Count == 0, string.Join(" ", withFurniture.Select(((int x, int z) k) => k + ": " + string.Join("+", AllItemsOn(em, k).Select((Entity e) => OccupantName(em, e)).ToArray())).ToArray()));
		Check("stack: no item (stacked or not) on a tile a player stands on", !keys.Any(playerTiles.Contains), "players at " + string.Join(" ", playerTiles.Select(((int x, int z) k) => k.ToString()).ToArray()));
		// Heights over every stack tile (existing items included): even.
		Dictionary<(int x, int z), int> heights = new Dictionary<(int x, int z), int>();
		foreach (((int x, int z) tile, Entity e) item in PortableItems(em))
		{
			if (rows.Contains(item.tile))
			{
				heights.TryGetValue(item.tile, out int n);
				heights[item.tile] = n + 1;
			}
		}
		List<int> stackHeights = placer.CurrentStackTiles().Select((((int x, int z) tile, int height) t) => t.height).ToList();
		Info("stack: heights " + string.Join(" ", stackKeys.OrderBy(((int x, int z) k) => k.x).ThenBy(((int x, int z) k) => k.z).Select(((int x, int z) k) => k.x + "," + k.z + "=" + (heights.TryGetValue(k, out int h) ? h : 0)).ToArray()));
		Check("stack: heights even over the stack tiles (max - min <= 1)", stackHeights.Count > 0 && stackHeights.Max() - stackHeights.Min() <= 1, (stackHeights.Count > 0) ? (stackHeights.Min() + ".." + stackHeights.Max() + " over " + stackHeights.Count) : "none");
		// Walking up to every stack (letters / blueprints on the way may be carried off, furniture not).
		HashSet<(int x, int z)> outdoor = OutdoorWalkable(em, tm, outsideKey, placer.PlayerBounds);
		List<(int x, int z)> unreachable = stackKeys.Where(((int x, int z) k) => !Neighbours(k).Any(((int x, int z) n) => outdoor.Contains(n) && tm.CanReach(new Vector3(n.x, 0f, n.z), new Vector3(k.x, 0f, k.z)))).ToList();
		Check("stack: every stack can be walked up to from the front door", unreachable.Count == 0, outdoor.Count + " outdoor tiles walkable; not: " + string.Join(" ", unreachable.Select(((int x, int z) k) => k.ToString()).ToArray()));
		string name = ApplianceRegistry.GetDisplayName(hob);
		List<string> newToasts = SpawnToast.History.Skip(historyBefore).ToList();
		Check("stack: toast names the stacking", newToasts.Any((string t) => Enumerable.Range(1, 100).Any((int n) => t == SpawnToast.Compose(name, isDecor: false, n, Placement.Stacked))), string.Join(" | ", newToasts.Where((string t) => t.Contains(L10n.T("(stacked at the door, no free tile left)"))).Take(2).ToArray()));
		Check("stack: stacked toast text in the game's language", L10n.T("(stacked at the door, no free tile left)").Length > 0 && SpawnToast.Compose(name, isDecor: false, 3, Placement.Stacked) != SpawnToast.Compose(name, isDecor: false, 3, Placement.Outside));
		yield return CaptureWorld("stack_world");
		for (int f = 0; f < 30; f++)
		{
			yield return null;
		}
		if (!InRestaurant(out em))
		{
			Skip("stack: items after creation", "left the restaurant");
			yield break;
		}
		// Every item exists on its tile (a letter, or its blueprint once AutoOpenEnvelopes opened it).
		Dictionary<(int x, int z), int> expected = keys.GroupBy(((int x, int z) k) => k).ToDictionary((IGrouping<(int x, int z), (int x, int z)> g) => g.Key, (IGrouping<(int x, int z), (int x, int z)> g) => g.Count());
		Dictionary<(int x, int z), List<Entity>> found = NewItemsByTile(em, portableBefore);
		List<string> missing = expected.Where((KeyValuePair<(int x, int z), int> p) => !found.TryGetValue(p.Key, out var l) || l.Count != p.Value).Select((KeyValuePair<(int x, int z), int> p) => p.Key + " " + (found.TryGetValue(p.Key, out var l) ? l.Count : 0) + "/" + p.Value).ToList();
		int foundTotal = found.Where((KeyValuePair<(int x, int z), List<Entity>> p) => expected.ContainsKey(p.Key)).Sum((KeyValuePair<(int x, int z), List<Entity>> p) => p.Value.Count);
		Check("stack: all " + total + " letters / blueprints exist on their tiles after creation", missing.Count == 0 && foundTotal == total, foundTotal + " found; wrong: " + string.Join(" ", missing.Take(12).ToArray()));
		// Items sharing a tile never share a position (the game would switch its target between them every frame).
		List<string> samePlace = found.Where((KeyValuePair<(int x, int z), List<Entity>> p) => p.Value.Count > 1).Where((KeyValuePair<(int x, int z), List<Entity>> p) => p.Value.Select((Entity e) => em.GetComponentData<CPosition>(e).Position.z).Distinct().Count() < p.Value.Count).Select((KeyValuePair<(int x, int z), List<Entity>> p) => p.Key.ToString()).ToList();
		Check("stack: every item on a stack has its own slot (no two at the same position)", stackKeys.Count > 0 && samePlace.Count == 0, string.Join(" ", samePlace.Take(8).ToArray()));
		List<(int x, int z)> unregistered = expected.Keys.Where(((int x, int z) k) => tm.GetOccupant(new Vector3(k.x, 0f, k.z)) == default(Entity)).ToList();
		Check("stack: the game's TileManager sees every used tile as taken", unregistered.Count == 0, string.Join(" ", unregistered.Select(((int x, int z) k) => k.ToString()).ToArray()));
		// Walking by the game's own rules now that the TileManager has registered the new items.
		HashSet<(int x, int z)> reachAfter = GameReachable(tm, entrance);
		List<(int x, int z)> cutOff = reachBefore.Where(((int x, int z) t) => !keys.Contains(t) && !reachAfter.Contains(t)).ToList();
		Check("stack: no floor inside cut off (" + reachBefore.Count + " -> " + reachAfter.Count + " walkable)", cutOff.Count == 0, string.Join(" ", cutOff.Select(((int x, int z) k) => k.ToString()).ToArray()));
		HashSet<(int x, int z)> outdoorAfter = OutdoorWalkable(em, tm, outsideKey, placer.PlayerBounds);
		List<(int x, int z)> unreachableAfter = stackKeys.Where(((int x, int z) k) => !Neighbours(k).Any(((int x, int z) n) => outdoorAfter.Contains(n) && tm.CanReach(new Vector3(n.x, 0f, n.z), new Vector3(k.x, 0f, k.z)))).ToList();
		Check("stack: every stack can still be walked up to (TileManager after creation)", unreachableAfter.Count == 0, string.Join(" ", unreachableAfter.Select(((int x, int z) k) => k.ToString()).ToArray()));
		List<(int x, int z)> trapped = PlayerTiles(em).Where(((int x, int z) p) => !reachAfter.Contains(p) && !Neighbours(p).Any(reachAfter.Contains) && !outdoorAfter.Contains(p) && !Neighbours(p).Any(outdoorAfter.Contains)).ToList();
		Check("stack: every player can still walk to the door", trapped.Count == 0, playerTiles.Count + " players; trapped: " + string.Join(" ", trapped.Select(((int x, int z) k) => k.ToString()).ToArray()));
		Vector3 home = PlayerUpdatePatch.LocalPlayerPosition;
		try
		{
			yield return PickUpFromStack(em, tm, placer, stackKeys, portableBefore);
		}
		finally
		{
			RestoreCaptures();
			RestoreCrane();
		}
		Component chef = LocalPlayerView();
		if (chef != null)
		{
			yield return Teleport(chef, TileOf(home), Vector3.forward);
		}
		// Clean up: every new letter / blueprint (also the ones put down by the pick-up test), anything the chef still
		// holds, and again for anything a queued open / buy creates a frame later.
		int removed = 0;
		int left = 0;
		string leftover = "";
		for (int pass = 0; pass < 5; pass++)
		{
			if (!InRestaurant(out em))
			{
				break;
			}
			Entity chefEntity = LocalPlayerEntity(em);
			Entity inHands = Held(em, chefEntity);
			if (inHands != Entity.Null && !portableBefore.Contains(inHands))
			{
				ClearHands(em, chefEntity);
				if (em.Exists(inHands))
				{
					em.DestroyEntity(inHands);
					removed++;
				}
			}
			foreach (List<Entity> list in NewItemsByTile(em, portableBefore).Values)
			{
				foreach (Entity e in list)
				{
					// Only the test's Hobs: a letter of the game's (e.g. the Booking Desk) opened meanwhile is a new
					// entity too, and the game hands out a new Booking Desk when its blueprint is gone.
					if (em.Exists(e) && IsTestItem(em, e, hob.Id))
					{
						em.DestroyEntity(e);
						removed++;
					}
				}
			}
			foreach (Entity e in created)
			{
				if (em.Exists(e) && !em.HasComponent<CHeldBy>(e))
				{
					em.DestroyEntity(e);
					removed++;
				}
			}
			for (int f = 0; f < 20; f++)
			{
				yield return null;
			}
			if (!InRestaurant(out em))
			{
				break;
			}
			Dictionary<(int x, int z), List<Entity>> rest = NewItemsByTile(em, portableBefore).ToDictionary((KeyValuePair<(int x, int z), List<Entity>> p) => p.Key, (KeyValuePair<(int x, int z), List<Entity>> p) => p.Value.Where((Entity e) => IsTestItem(em, e, hob.Id)).ToList());
			left = rest.Values.Sum((List<Entity> l) => l.Count);
			if (left == 0)
			{
				break;
			}
			EntityManager m = em;
			leftover = string.Join(" ", rest.SelectMany((KeyValuePair<(int x, int z), List<Entity>> p) => p.Value.Select((Entity e) => OccupantName(m, e) + " " + e + "@" + p.Key)).Take(8).ToArray());
			Info("stack: cleanup pass " + (pass + 1) + ": " + left + " new item(s) appeared after removing: " + leftover);
		}
		Info("stack: removed the " + removed + " test letters / blueprints");
		Check("stack: test items cleaned up", left == 0, left + " left " + leftover);
	}

	/// <summary>
	/// A player picks items off a stack with the real keyboard (P = grab plus the direction key towards the stack; the
	/// mouse pointer is moved onto the stack too, for pointer-targeting mods): each press changes exactly one item, the
	/// rest stay, and the next one becomes the tile's occupant (interactable). The chef only ever stands inside the
	/// area the game lets players stand in (SpawnPlacer.PlayerBounds; beyond it vanilla EnforcePlayerBounds puts a
	/// player back at the front door), e.g. in the door lane next to a stack. Every item taken is put down again on a
	/// free tile (vanilla PerformDrop rules: in that area, not the door / reroll / practice / nameplate tiles).
	/// </summary>
	private IEnumerator PickUpFromStack(EntityManager em, TileManager tm, SpawnPlacer placer, List<(int x, int z)> stackKeys, HashSet<Entity> portableBefore)
	{
		Bounds play = placer.PlayerBounds;
		(int x, int z) outsideKey = TileOf(placer.FrontDoor - new Vector3(0f, 0f, 1f));
		Dictionary<(int x, int z), List<Entity>> items = NewItemsByTile(em, portableBefore);
		(int x, int z)? target = null;
		(int x, int z) stand = default((int x, int z));
		foreach ((int x, int z) k in stackKeys.OrderBy(((int x, int z) k) => Mathf.Abs(k.x - outsideKey.x) + Mathf.Abs(k.z - outsideKey.z)))
		{
			if (!items.TryGetValue(k, out var l) || l.Count < 3)
			{
				continue;
			}
			foreach ((int x, int z) s in Neighbours(k))
			{
				if (Standable(em, tm, play, s) && tm.CanReach(new Vector3(s.x, 0f, s.z), new Vector3(k.x, 0f, k.z)))
				{
					target = k;
					stand = s;
					break;
				}
			}
			if (target.HasValue)
			{
				break;
			}
		}
		if (!target.HasValue)
		{
			Check("stack: a stack of 3+ with a free tile next to it in the players' area", ok: false, stackKeys.Count + " stack tiles, players' area " + play.min + " .. " + play.max);
			yield break;
		}
		Entity player = LocalPlayerEntity(em);
		Component view = LocalPlayerView();
		if (player == Entity.Null || view == null)
		{
			Check("stack: local player found for the pick-up", ok: false, "entity " + player + ", view " + (view != null));
			yield break;
		}
		// FreeBuild puts every player into build mode (the game's crane, CIsCraneMode) each night; the crane follows
		// the mouse and the chef's position follows the crane. Switch to the chef like its Tab key does (the host
		// removes CIsCraneMode) and back afterwards (RestoreCrane).
		if (em.HasComponent<CIsCraneMode>(player))
		{
			em.RemoveComponent<CIsCraneMode>(player);
			_craneRestore = player;
			Info("stack: the player was in build mode (crane); switched to the chef for the pick-up test");
			yield return new WaitForSecondsRealtime(1.5f);
			InRestaurant(out em);
			view = LocalPlayerView();
			if (view == null)
			{
				Check("stack: local chef view found after leaving build mode", ok: false);
				yield break;
			}
		}
		(int x, int z) t0 = target.Value;
		Vector3 t0Position = new Vector3(t0.x, 0f, t0.z);
		string toward = KeyToward(stand, t0);
		Info("stack: pick-up test at " + t0 + " (" + items[t0].Count + " items), chef on " + stand + " pressing P+" + toward + ", players' area x " + play.min.x + ".." + play.max.x + " z " + play.min.z + ".." + play.max.z + ", app focused " + Application.isFocused);
		List<Entity> taken = new List<Entity>();
		int opens = 0;
		bool withDirection = false;
		for (int round = 1; round <= 2; round++)
		{
			List<Entity> on = ItemsOn(em, t0, portableBefore);
			Entity held = Entity.Null;
			// Vanilla: grabbing a blueprint LETTER opens it in place (OpenLetter: the letter becomes its blueprint on
			// the same tile, nothing is held); grabbing an opened blueprint picks it up. Each press must change exactly
			// one item. AutoOpenEnvelopes (test environment) usually has opened them already.
			for (int press = 1; press <= 4 && held == Entity.Null; press++)
			{
				List<Entity> was = ItemsOn(em, t0, portableBefore);
				int lettersWere = was.Count((Entity e) => em.HasComponent<CLetterBlueprint>(e));
				yield return TeleportChecked(em, player, view, stand, t0, "pick-up " + round + ", press " + press);
				// The grab key alone first (the teleport turned the chef towards the stack): a held direction key walks
				// the chef onto the stack (letters / blueprints do not block walking).
				yield return PressWatched(em, player, withDirection ? new string[2] { "P", toward } : new string[1] { "P" }, PointAtItem(t0));
				held = Held(em, player);
				List<Entity> now = ItemsOn(em, t0, portableBefore);
				int lettersNow = now.Count((Entity e) => em.HasComponent<CLetterBlueprint>(e));
				Info("stack: pick-up " + round + ", press " + press + ": " + DescribeAttempts() + "; held " + ((held == Entity.Null) ? "nothing" : OccupantName(em, held)) + ", " + was.Count + " -> " + now.Count + " on the stack");
				if (held != Entity.Null)
				{
					on = was;
					break;
				}
				if (!withDirection && now.Count == was.Count && lettersNow == lettersWere)
				{
					// Nothing happened: from now on press the direction key towards the stack with it.
					withDirection = true;
					press--;
					continue;
				}
				bool openedOne = now.Count == was.Count && lettersNow == lettersWere - 1;
				Check("stack: pick-up " + round + ", press " + press + ": grab on a stacked letter opens exactly one (it stays on the stack as a blueprint)", openedOne, was.Count + " -> " + now.Count + " items, letters " + lettersWere + " -> " + lettersNow + "; " + DescribeAttempts());
				if (!openedOne)
				{
					yield break;
				}
				opens++;
			}
			List<Entity> after = ItemsOn(em, t0, portableBefore);
			Entity occupant = tm.GetOccupant(t0Position);
			Check("stack: pick-up " + round + " takes exactly one item off the stack", held != Entity.Null && on.Contains(held) && after.Count == on.Count - 1 && !after.Contains(held) && after.All(on.Contains), "held " + held + " (from the stack " + on.Contains(held) + "), " + on.Count + " -> " + after.Count + " on the tile");
			Check("stack: pick-up " + round + ": the held item is an opened blueprint (individually purchasable / placeable)", held != Entity.Null && em.HasComponent<CApplianceBlueprint>(held), (held == Entity.Null) ? "nothing held" : OccupantName(em, held));
			Check("stack: pick-up " + round + ": the next item is the tile's occupant (can be picked up next)", after.Count == 0 || after.Contains(occupant), "occupant " + occupant);
			if (held == Entity.Null)
			{
				yield break;
			}
			taken.Add(held);
			yield return PutDown(em, tm, placer, player, view, held, t0, stand, "stack: pick-up " + round + ": put down again on a free tile");
			if (!_stackPutDown)
			{
				yield break;
			}
		}
		Check("stack: two pick-ups took two different items", taken.Count == 2 && taken[0] != taken[1], string.Join(" ", taken.Select((Entity e) => e.ToString()).ToArray()) + ", " + opens + " letter(s) opened by a grab first");
		yield return BuyFromStack(em, tm, placer, player, view, t0, stand, portableBefore);
	}

	/// <summary>
	/// Buys one blueprint off the stack by holding the act key (O; the spawns are free): vanilla PurchaseAfterDuration
	/// turns exactly that blueprint into the appliance in the chef's hands, the rest of the stack stays (a rebuyable
	/// copy may appear in its place). The bought appliance is put down and removed again.
	/// </summary>
	private IEnumerator BuyFromStack(EntityManager em, TileManager tm, SpawnPlacer placer, Entity player, Component view, (int x, int z) t0, (int x, int z) stand, HashSet<Entity> portableBefore)
	{
		List<Entity> was = ItemsOn(em, t0, portableBefore);
		if (Held(em, player) != Entity.Null || !was.Any((Entity e) => em.HasComponent<CApplianceBlueprint>(e)))
		{
			Check("stack: buy one blueprint off the stack (empty hands, an opened blueprint on the stack)", ok: false, "held " + Held(em, player) + ", " + was.Count + " items");
			yield break;
		}
		string toward = KeyToward(stand, t0);
		yield return TeleportChecked(em, player, view, stand, t0, "buy");
		_attempts.Clear();
		if (InRestaurant(out em))
		{
			ReleaseCaptures(em);
		}
		// The act key alone (the teleport turned the chef towards the stack); after 3 s without a purchase the
		// direction key is tapped with it.
		QueueMouse(PointAtItem(t0));
		yield return null;
		QueueKeys(new string[1] { "O" });
		Entity bought = Entity.Null;
		float start = Time.realtimeSinceStartup;
		bool tapped = false;
		while (Time.realtimeSinceStartup < start + 8f && (bought = Held(em, player)) == Entity.Null)
		{
			if (!tapped && Time.realtimeSinceStartup > start + 3f)
			{
				tapped = true;
				QueueKeys(new string[2] { "O", toward });
				for (int i = 0; i < 4; i++)
				{
					yield return null;
					WatchAttempt(em, player);
				}
				QueueKeys(new string[1] { "O" });
			}
			yield return null;
			WatchAttempt(em, player);
		}
		QueueKeys(new string[0]);
		RestoreCaptures();
		yield return new WaitForSecondsRealtime(0.8f);
		bought = Held(em, player);
		List<Entity> now = ItemsOn(em, t0, portableBefore);
		List<Entity> copies = now.Where((Entity e) => !was.Contains(e) && em.HasComponent<CApplianceBlueprint>(e) && em.GetComponentData<CApplianceBlueprint>(e).IsCopy).ToList();
		bool one = bought != Entity.Null && was.Contains(bought) && !now.Contains(bought) && now.Count == was.Count - 1 + copies.Count && now.All((Entity e) => was.Contains(e) || copies.Contains(e));
		EntityManager m = em;
		string durations = string.Join(" ", now.Where((Entity e) => m.HasComponent<CTakesDuration>(e)).Select((Entity e) => m.GetComponentData<CTakesDuration>(e)).Select((CTakesDuration d) => d.Remaining.ToString("0.00") + "/" + d.Total.ToString("0.00") + (d.Active ? "" : " inactive") + (d.IsLocked ? " locked" : "") + " " + d.Mode).ToArray());
		Check("stack: holding act on a stack buys exactly one blueprint (the appliance goes into the chef's hands)", one && !em.HasComponent<CApplianceBlueprint>(bought), "held " + bought + ", " + was.Count + " -> " + now.Count + " on the tile, " + copies.Count + " rebuyable copy; durations " + durations + "; " + DescribeAttempts());
		if (bought != Entity.Null)
		{
			yield return PutDown(em, tm, placer, player, view, bought, t0, stand, "stack: the bought appliance can be put down next to the stack (not on it)");
			InRestaurant(out em);
			if (em.Exists(bought) && !em.HasComponent<CHeldBy>(bought))
			{
				em.DestroyEntity(bought);
			}
		}
		foreach (Entity copy in copies)
		{
			if (em.Exists(copy))
			{
				em.DestroyEntity(copy);
			}
		}
	}

	/// <summary>A letter / blueprint of the test's appliance (the picker's Hob), not one of the game's own.</summary>
	private static bool IsTestItem(EntityManager em, Entity e, int applianceId)
	{
		if (em.HasComponent<CLetterBlueprint>(e))
		{
			return em.GetComponentData<CLetterBlueprint>(e).ApplianceID == applianceId;
		}
		if (em.HasComponent<CApplianceBlueprint>(e))
		{
			return em.GetComponentData<CApplianceBlueprint>(e).Appliance == applianceId;
		}
		return false;
	}

	private readonly List<(Entity entity, CCaptureInput capture, bool pause)> _releasedCaptures = new List<(Entity entity, CCaptureInput capture, bool pause)>();

	/// <summary>
	/// Input captures (CCaptureInput: vanilla popups such as the new run's dish choice, other mods' windows) make
	/// AttemptInteraction ignore the chef's keys, and their pause request (CGamePauseRequest) stops the game time, so
	/// a held act never completes. A player would close them first; the pick-up test takes both off for its key
	/// presses (logged with the capturing entity's components) and RestoreCaptures puts them back.
	/// </summary>
	private void ReleaseCaptures(EntityManager em)
	{
		// Captures with CCapturePassthrough (the start-day bar) do not stop interactions (vanilla AttemptInteraction).
		using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[1] { ComponentType.ReadOnly<CCaptureInput>() },
			None = new ComponentType[1] { ComponentType.ReadOnly<CCapturePassthrough>() }
		});
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			using NativeArray<ComponentType> types = em.GetComponentTypes(e, Allocator.Temp);
			if (_loggedCaptures.Add(e))
			{
				Info("stack: input captured by " + e + " (" + string.Join(", ", types.Select((ComponentType t) => t.GetManagedType()?.Name ?? t.ToString()).ToArray()) + "); released for the pick-up test");
			}
			bool pause = em.HasComponent<CGamePauseRequest>(e);
			_releasedCaptures.Add((e, em.GetComponentData<CCaptureInput>(e), pause));
			em.RemoveComponent<CCaptureInput>(e);
			if (pause)
			{
				em.RemoveComponent<CGamePauseRequest>(e);
			}
		}
	}

	private Entity _craneRestore = Entity.Null;

	private readonly HashSet<Entity> _loggedCaptures = new HashSet<Entity>();

	private void RestoreCrane()
	{
		if (_craneRestore != Entity.Null && InRestaurant(out var em) && em.Exists(_craneRestore) && !em.HasComponent<CIsCraneMode>(_craneRestore))
		{
			em.AddComponent<CIsCraneMode>(_craneRestore);
		}
		_craneRestore = Entity.Null;
	}

	private void RestoreCaptures()
	{
		if (_releasedCaptures.Count > 0 && InRestaurant(out var em))
		{
			foreach ((Entity entity, CCaptureInput capture, bool pause) in _releasedCaptures)
			{
				if (em.Exists(entity) && !em.HasComponent<CCaptureInput>(entity))
				{
					em.AddComponentData(entity, capture);
				}
				if (pause && em.Exists(entity) && !em.HasComponent<CGamePauseRequest>(entity))
				{
					em.AddComponent<CGamePauseRequest>(entity);
				}
			}
		}
		_releasedCaptures.Clear();
	}

	/// <summary>Result of the last PutDown: the item is no longer in the chef's hands.</summary>
	private bool _stackPutDown;

	/// <summary>
	/// Puts the held item down with the real grab key on a free tile (in the players' area, not a no-drop tile, not the
	/// stack or the pick-up tile), standing on a free neighbour, the pick-up tile first, then nearest to the door; a
	/// candidate the chef cannot be teleported to is skipped. If no such tile exists the test removes the item itself
	/// (logged, no check).
	/// </summary>
	private IEnumerator PutDown(EntityManager em, TileManager tm, SpawnPlacer placer, Entity player, Component view, Entity held, (int x, int z) stack, (int x, int z) stand, string checkName)
	{
		_stackPutDown = false;
		Bounds play = placer.PlayerBounds;
		HashSet<(int x, int z)> noDrop = placer.NoDropTiles();
		(int x, int z) outsideKey = TileOf(placer.FrontDoor - new Vector3(0f, 0f, 1f));
		(int x, int z) doorKey = TileOf(placer.FrontDoor);
		// Candidates: a free tile to put it on and a free tile to stand on next to it; standing where the pick-up
		// stood first (known to be reachable), then the tiles nearest to the door.
		List<((int x, int z) drop, (int x, int z) from)> candidates = new List<((int x, int z) drop, (int x, int z) from)>();
		foreach ((int x, int z) d in AreaTiles(play, outsideKey.z).OrderBy(((int x, int z) t) => Mathf.Abs(t.x - outsideKey.x) + Mathf.Abs(t.z - outsideKey.z)))
		{
			// Never into the door lane: the game keeps it for itself (its fallback tile two rows out held a hidden
			// "Plate Stack - Starting" in a full run, and putting the blueprint there swapped that into the chef's hands).
			if (d == stack || d == stand || noDrop.Contains(d) || PlacementPlanner.InDoorLane(d, doorKey) || !Standable(em, tm, play, d))
			{
				continue;
			}
			foreach ((int x, int z) f in Neighbours(d))
			{
				if (f != stack && Standable(em, tm, play, f) && tm.CanReach(new Vector3(f.x, 0f, f.z), new Vector3(d.x, 0f, d.z)))
				{
					candidates.Add((d, f));
				}
			}
		}
		(int x, int z) here = em.Exists(player) ? TileOf(em.GetComponentData<CPosition>(player).Position) : stand;
		foreach ((int x, int z) d in Neighbours(here))
		{
			if (d != stack && d != stand && !noDrop.Contains(d) && !PlacementPlanner.InDoorLane(d, doorKey) && Standable(em, tm, play, d) && !candidates.Contains((d, here)))
			{
				candidates.Add((d, here));
			}
		}
		candidates = candidates.OrderBy((((int x, int z) drop, (int x, int z) from) c) => (c.from == here) ? 0 : ((c.from == stand) ? 1 : 2)).ToList();
		if (candidates.Count == 0)
		{
			Info(checkName + ": no free tile in the players' area to put it down; the test removes it");
			ClearHands(em, player);
			if (em.Exists(held))
			{
				em.DestroyEntity(held);
			}
			_stackPutDown = true;
			yield break;
		}
		string detail = "";
		bool down = false;
		foreach (((int x, int z) drop, (int x, int z) from) c in candidates.Take(4))
		{
			// Also onto the tile the chef is already on: the teleport turns it towards the drop tile.
			yield return TeleportChecked(em, player, view, c.from, c.drop, "put down");
			if (!_teleported)
			{
				continue;
			}
			// Grab key plus the direction key: the game aims an interaction along the movement input (the chef may
			// still face the stack, and grabbing there would swap the held blueprint with the top of the stack).
			string before = OccupantsOf(em, tm, c.drop);
			yield return PressWatched(em, player, new string[2] { "P", KeyToward(c.from, c.drop) }, new Vector3(c.drop.x, 0f, c.drop.z));
			InRestaurant(out em);
			Entity still = Held(em, player);
			string at = (em.Exists(held) && em.HasComponent<CPosition>(held)) ? em.GetComponentData<CPosition>(held).Position.ToString() : "gone";
			down = still == Entity.Null && em.Exists(held) && !em.HasComponent<CHeldBy>(held) && em.HasComponent<CPosition>(held) && TileOf(em.GetComponentData<CPosition>(held).Position) == c.drop;
			detail = "from " + c.from + " onto " + c.drop + ": holding " + ((still == Entity.Null) ? "nothing" : (still + " " + Describe(em, still))) + ", item at " + at + "; on the tile before: " + before + "; " + DescribeAttempts();
			break;
		}
		if (detail.Length == 0)
		{
			detail = "the chef could not be moved next to any of " + candidates.Count + " free tiles";
		}
		Check(checkName, down, detail);
		_stackPutDown = down;
	}

	/// <summary>Self-test diagnostics: the game's occupant of every layer of a tile.</summary>
	private static string OccupantsOf(EntityManager em, TileManager tm, (int x, int z) t)
	{
		List<string> list = new List<string>();
		foreach (KitchenData.OccupancyLayer layer in new KitchenData.OccupancyLayer[4] { KitchenData.OccupancyLayer.Default, KitchenData.OccupancyLayer.Wall, KitchenData.OccupancyLayer.Floor, KitchenData.OccupancyLayer.Ceiling })
		{
			Entity occupant = tm.GetOccupant(new Vector3(t.x, 0f, t.z), layer);
			if (occupant != default(Entity))
			{
				list.Add(layer + " " + OccupantName(em, occupant) + " #" + occupant.Index);
			}
		}
		return (list.Count == 0) ? "none" : string.Join(", ", list.ToArray());
	}

	/// <summary>Self-test diagnostics: name, position and component types of an entity.</summary>
	private static string Describe(EntityManager em, Entity e)
	{
		if (!em.Exists(e))
		{
			return "(gone)";
		}
		using NativeArray<ComponentType> types = em.GetComponentTypes(e, Allocator.Temp);
		string at = em.HasComponent<CPosition>(e) ? (" at " + em.GetComponentData<CPosition>(e).Position) : "";
		return OccupantName(em, e) + at + " [" + string.Join(", ", types.Select((ComponentType t) => t.GetManagedType()?.Name ?? t.ToString()).ToArray()) + "]";
	}

	private static void ClearHands(EntityManager em, Entity player)
	{
		if (player != Entity.Null && em.Exists(player) && em.HasComponent<CItemHolder>(player))
		{
			CItemHolder holder = em.GetComponentData<CItemHolder>(player);
			holder.HeldItem = Entity.Null;
			em.SetComponentData(player, holder);
		}
	}

	/// <summary>A tile a chef can stand on / an item can lie on: outdoors in the players' area, no wall, nothing on it.</summary>
	private static bool Standable(EntityManager em, TileManager tm, Bounds play, (int x, int z) t)
	{
		return InPlayerArea(play, t) && FreeOutdoor(em, tm, t);
	}

	private static bool InPlayerArea(Bounds play, (int x, int z) t)
	{
		return t.x >= play.min.x && t.x <= play.max.x && t.z >= play.min.z && t.z <= play.max.z;
	}

	/// <summary>Outdoor-side tiles of the players' area up to row <paramref name="maxZ" /> (the outside door tile's row).</summary>
	private static IEnumerable<(int x, int z)> AreaTiles(Bounds play, int maxZ)
	{
		for (int x = Mathf.CeilToInt(play.min.x - 0.001f); x <= Mathf.FloorToInt(play.max.x + 0.001f); x++)
		{
			for (int z = Mathf.CeilToInt(play.min.z - 0.001f); z <= maxZ; z++)
			{
				yield return (x, z);
			}
		}
	}

	/// <summary>
	/// Where to put the mouse so that a pointer-targeting mod picks the item on the tile: FreeBuild looks at the
	/// counter-top plane (y 0.8) first, so the point above the tile at that height (on the floor point the ray would
	/// cross the top plane one tile closer to the camera).
	/// </summary>
	private static Vector3 PointAtItem((int x, int z) tile)
	{
		return new Vector3(tile.x, 0.8f, tile.z);
	}

	/// <summary>The WASD key that points from one tile to its neighbour.</summary>
	private static string KeyToward((int x, int z) from, (int x, int z) to)
	{
		int dx = to.x - from.x;
		int dz = to.z - from.z;
		if (dz > 0)
		{
			return "W";
		}
		if (dz < 0)
		{
			return "S";
		}
		return (dx < 0) ? "A" : "D";
	}

	/// <summary>Teleports the chef onto <paramref name="tile" /> facing <paramref name="faceTo" /> and waits until the game's CPosition is there (once more if not).</summary>
	private IEnumerator TeleportChecked(EntityManager em, Entity player, Component view, (int x, int z) tile, (int x, int z) faceTo, string what)
	{
		Vector3 facing = new Vector3(faceTo.x - tile.x, 0f, faceTo.z - tile.z);
		_teleported = false;
		for (int attempt = 0; attempt < 3; attempt++)
		{
			yield return Teleport(view, tile, facing);
			if (attempt > 0)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
			InRestaurant(out em);
			if (em.Exists(player) && TileOf(em.GetComponentData<CPosition>(player).Position) == tile)
			{
				_teleported = true;
				yield break;
			}
		}
		Component movement = AccessTools.Field(typeof(PlayerView), "PlayerMovementComp")?.GetValue(view) as Component;
		object body = (movement != null) ? AccessTools.Field(movement.GetType(), "Rigidbody")?.GetValue(movement) : null;
		Info("stack: " + what + ": the chef is at " + (em.Exists(player) ? em.GetComponentData<CPosition>(player).Position.ToString() : "?") + ", not on " + tile + " after teleporting (view at " + ((movement != null) ? movement.transform.position.ToString() : "?") + ", body " + ((body != null) ? (body.GetType().GetProperty("position")?.GetValue(body) + ((body.GetType().GetProperty("isKinematic")?.GetValue(body) is bool k && k) ? " kinematic" : "")) : "?") + (GamePaused(em) ? ", game PAUSED" : "") + ((em.Exists(player) && em.GetComponentData<CPosition>(player).ForceSnap) ? ", ForceSnap" : "") + ")");
	}

	private readonly List<string> _attempts = new List<string>();

	/// <summary>Result of the last TeleportChecked: the game sees the chef on the tile.</summary>
	private bool _teleported;

	/// <summary>
	/// Real key press (keys down for 4 frames, then up) while recording the chef's interaction attempts frame by frame.
	/// The mouse pointer is put on <paramref name="pointAt" /> (FreeBuild's pointer targeting; vanilla ignores it).
	/// </summary>
	private IEnumerator PressWatched(EntityManager em, Entity player, string[] keyNames, Vector3 pointAt)
	{
		_attempts.Clear();
		if (InRestaurant(out em))
		{
			ReleaseCaptures(em);
		}
		QueueMouse(pointAt);
		yield return null;
		if (!QueueKeys(keyNames))
		{
			_attempts.Add("keys not queued");
		}
		for (int i = 0; i < 4; i++)
		{
			yield return null;
			WatchAttempt(em, player);
		}
		QueueKeys(new string[0]);
		for (int i = 0; i < 3; i++)
		{
			yield return null;
			WatchAttempt(em, player);
		}
		RestoreCaptures();
		yield return new WaitForSecondsRealtime(0.8f);
	}

	private void WatchAttempt(EntityManager em, Entity player)
	{
		if (!InRestaurant(out em) || !em.Exists(player))
		{
			return;
		}
		string attempt = "no attempt";
		if (em.HasComponent<CAttemptingInteraction>(player))
		{
			CAttemptingInteraction a = em.GetComponentData<CAttemptingInteraction>(player);
			string target = (a.Target == Entity.Null || !em.Exists(a.Target)) ? "none" : (OccupantName(em, a.Target) + " #" + a.Target.Index);
			attempt = a.Type + (a.IsHeld ? " (held)" : "") + " " + a.Mode + " at " + TileOf(a.Location) + " target " + target + " -> " + a.Result;
		}
		string input = "no input";
		if (em.HasComponent<CInputData>(player))
		{
			CInputData d = em.GetComponentData<CInputData>(player);
			input = "grab " + d.State.GrabAction + " act " + d.State.InteractAction + " move " + d.State.Movement + (d.IsCaptured ? " CAPTURED" : "") + (d.IsDisconnected ? " DISCONNECTED" : "");
		}
		bool paused = GamePaused(em);
		int captures;
		using (EntityQuery q = em.CreateEntityQuery(typeof(CCaptureInput)))
		{
			captures = q.CalculateEntityCount();
		}
		string line = "chef " + TileOf(em.GetComponentData<CPosition>(player).Position) + " " + input + " | " + attempt + " | P key " + KeyDown("pKey") + (InputBlocker.IsBlocking ? " PICKER-BLOCKS" : "") + (paused ? " PAUSED" : "") + ((captures > 0) ? (" captures " + captures) : "");
		if (_attempts.Count == 0 || _attempts[_attempts.Count - 1] != line)
		{
			_attempts.Add(line);
		}
	}

	private static bool GamePaused(EntityManager em)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(SGameTime));
		return !q.IsEmptyIgnoreFilter && q.GetSingleton<SGameTime>().IsPaused;
	}

	/// <summary>Self-test diagnostics: whether the Input System keyboard reports the key as pressed right now.</summary>
	private static string KeyDown(string control)
	{
		try
		{
			Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
			IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
			object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
			object key = keyboard?.GetType().GetProperty(control)?.GetValue(keyboard);
			return (key?.GetType().GetProperty("isPressed")?.GetValue(key) is bool b) ? (b ? "down" : "up") : "?";
		}
		catch (Exception ex)
		{
			return "? " + ex.GetType().Name;
		}
	}

	private string DescribeAttempts()
	{
		return (_attempts.Count == 0) ? "nothing recorded" : string.Join(" || ", _attempts.Take(10).ToArray());
	}

	private static bool FreeOutdoor(EntityManager em, TileManager tm, (int x, int z) t)
	{
		Vector3 p = new Vector3(t.x, 0f, t.z);
		CLayoutRoomTile tile = tm.GetTile(p);
		// The game's place-over markers (CAllowPlacingOver) do not count: players walk and put things down over them.
		// Every occupancy layer: putting something down where the game has an occupant swaps it into the chef's hands.
		foreach (KitchenData.OccupancyLayer layer in new KitchenData.OccupancyLayer[4] { KitchenData.OccupancyLayer.Default, KitchenData.OccupancyLayer.Wall, KitchenData.OccupancyLayer.Floor, KitchenData.OccupancyLayer.Ceiling })
		{
			Entity occupant = tm.GetOccupant(p, layer);
			if (occupant != default(Entity) && !em.HasComponent<CAllowPlacingOver>(occupant))
			{
				return false;
			}
		}
		return !Kitchen.Layouts.LayoutHelpers.IsInside(tile.Type) && !tile.HasFeature && AllItemsOn(em, t).All((Entity e) => em.HasComponent<CAllowPlacingOver>(e));
	}

	/// <summary>
	/// Outdoor tiles walkable from the outside door tile by the game's rules (letters / blueprints count as movable),
	/// only inside the area players may stand in (<paramref name="play" />, SpawnPlacer.PlayerBounds).
	/// </summary>
	private static HashSet<(int x, int z)> OutdoorWalkable(EntityManager em, TileManager tm, (int x, int z) start, Bounds play)
	{
		HashSet<(int x, int z)> seen = new HashSet<(int x, int z)> { start };
		Queue<(int x, int z)> queue = new Queue<(int x, int z)>();
		queue.Enqueue(start);
		while (queue.Count > 0 && seen.Count < 5000)
		{
			(int x, int z) tile = queue.Dequeue();
			foreach ((int x, int z) next in Neighbours(tile))
			{
				Vector3 p = new Vector3(next.x, 0f, next.z);
				if (seen.Contains(next) || !InPlayerArea(play, next) || next.z > start.z)
				{
					continue;
				}
				CLayoutRoomTile room = tm.GetTile(p);
				if (Kitchen.Layouts.LayoutHelpers.IsInside(room.Type) || room.HasFeature || !tm.CanReach(new Vector3(tile.x, 0f, tile.z), p))
				{
					continue;
				}
				Entity occupant = tm.GetOccupant(p);
				if (occupant != default(Entity) && !em.HasComponent<CAllowPlacingOver>(occupant) && !SpawnPlacer.IsStackable(em, occupant))
				{
					continue;
				}
				seen.Add(next);
				queue.Enqueue(next);
			}
		}
		return seen;
	}

	/// <summary>Every blueprint letter / blueprint / decor roll lying on a tile (not carried).</summary>
	private static List<((int x, int z) tile, Entity e)> PortableItems(EntityManager em)
	{
		List<((int x, int z) tile, Entity e)> list = new List<((int x, int z) tile, Entity e)>();
		using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[1] { ComponentType.ReadOnly<CPosition>() },
			Any = new ComponentType[3]
			{
				ComponentType.ReadOnly<CLetterBlueprint>(),
				ComponentType.ReadOnly<CApplianceBlueprint>(),
				ComponentType.ReadOnly<CApplyDecor>()
			},
			None = new ComponentType[1] { ComponentType.ReadOnly<CHeldBy>() }
		});
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			list.Add((TileOf(em.GetComponentData<CPosition>(e).Position), e));
		}
		return list;
	}

	private static Dictionary<(int x, int z), List<Entity>> NewItemsByTile(EntityManager em, HashSet<Entity> before)
	{
		Dictionary<(int x, int z), List<Entity>> map = new Dictionary<(int x, int z), List<Entity>>();
		foreach (((int x, int z) tile, Entity e) in PortableItems(em))
		{
			if (before.Contains(e))
			{
				continue;
			}
			if (!map.TryGetValue(tile, out var list))
			{
				list = (map[tile] = new List<Entity>());
			}
			list.Add(e);
		}
		return map;
	}

	private static List<Entity> ItemsOn(EntityManager em, (int x, int z) tile, HashSet<Entity> before)
	{
		return NewItemsByTile(em, before).TryGetValue(tile, out var list) ? list : new List<Entity>();
	}

	/// <summary>Everything lying on the tile (appliances and ones still being created), carried items excluded.</summary>
	private static List<Entity> AllItemsOn(EntityManager em, (int x, int z) tile)
	{
		List<Entity> list = new List<Entity>();
		using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[1] { ComponentType.ReadOnly<CPosition>() },
			Any = new ComponentType[2]
			{
				ComponentType.ReadOnly<CAppliance>(),
				ComponentType.ReadOnly<CCreateAppliance>()
			},
			None = new ComponentType[2]
			{
				ComponentType.ReadOnly<CHeldBy>(),
				ComponentType.ReadOnly<CDoesNotOccupy>()
			}
		});
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (TileOf(em.GetComponentData<CPosition>(e).Position) == tile)
			{
				list.Add(e);
			}
		}
		return list;
	}

	private static List<(int x, int z)> PlayerTiles(EntityManager em)
	{
		List<(int x, int z)> list = new List<(int x, int z)>();
		using EntityQuery query = em.CreateEntityQuery(typeof(CPlayer), typeof(CPosition));
		using NativeArray<CPosition> positions = query.ToComponentDataArray<CPosition>(Allocator.Temp);
		foreach (CPosition p in positions)
		{
			list.Add(TileOf(p.Position));
		}
		return list;
	}

	private static Entity LocalPlayerEntity(EntityManager em)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(CPlayer));
		using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (em.GetComponentData<CPlayer>(e).ID == PlayerUpdatePatch.LocalPlayerId)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	private static Entity Held(EntityManager em, Entity holder)
	{
		Entity held = (holder != Entity.Null && em.Exists(holder) && em.HasComponent<CItemHolder>(holder)) ? em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;
		return (held != Entity.Null && em.Exists(held)) ? held : Entity.Null;
	}

	private static Component LocalPlayerView()
	{
		FieldInfo mine = AccessTools.Field(typeof(PlayerView), "IsMyPlayer");
		foreach (PlayerView view in UnityEngine.Object.FindObjectsOfType<PlayerView>())
		{
			if (mine != null && mine.GetValue(view) is bool b && b)
			{
				return view;
			}
		}
		return null;
	}

	/// <summary>Moves the local chef onto the tile, facing <paramref name="facing" />, and waits until the host sees it there.</summary>
	private static IEnumerator Teleport(Component view, (int x, int z) tile, Vector3 facing)
	{
		Vector3 p = new Vector3(tile.x, 0f, tile.z);
		object movement = AccessTools.Field(typeof(PlayerView), "PlayerMovementComp")?.GetValue(view);
		Transform root = (movement != null) ? (AccessTools.Field(movement.GetType(), "RootTransform")?.GetValue(movement) as Transform) : null;
		object body = (movement != null) ? AccessTools.Field(movement.GetType(), "Rigidbody")?.GetValue(movement) : null;
		Quaternion rotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
		if (body != null)
		{
			body.GetType().GetProperty("velocity")?.SetValue(body, Vector3.zero);
			body.GetType().GetProperty("position")?.SetValue(body, p);
			body.GetType().GetProperty("rotation")?.SetValue(body, rotation);
		}
		if (root != null)
		{
			root.position = p;
			root.rotation = rotation;
		}
		yield return new WaitForSecondsRealtime(0.6f);
	}

	private static bool QueueKeys(string[] keyNames)
	{
		try
		{
			Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
			Type keyType = Type.GetType("UnityEngine.InputSystem.Key, Unity.InputSystem");
			Type stateType = Type.GetType("UnityEngine.InputSystem.LowLevel.KeyboardState, Unity.InputSystem");
			IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
			object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
			if (keyboard == null || keyType == null || stateType == null)
			{
				return false;
			}
			Array keys = Array.CreateInstance(keyType, keyNames.Length);
			for (int i = 0; i < keyNames.Length; i++)
			{
				keys.SetValue(Enum.Parse(keyType, keyNames[i]), i);
			}
			object state = Activator.CreateInstance(stateType, keys);
			MethodInfo queue = inputSystem.GetMethods().First((MethodInfo m) => m.Name == "QueueStateEvent" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3).MakeGenericMethod(stateType);
			queue.Invoke(null, new object[3] { keyboard, state, -1.0 });
			return true;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] self-test: queue keys failed: " + ex.Message);
			return false;
		}
	}

	/// <summary>
	/// Puts the (virtual) mouse pointer over a world position (only inside the game; the OS cursor stays). Vanilla
	/// ignores the mouse for the chef; FreeBuild's pointer targeting picks what is under it, so it must point at the
	/// tile the key press is meant for. Only while the player is the chef: in build mode the crane follows it.
	/// </summary>
	private static void QueueMouse(Vector3 world)
	{
		try
		{
			Camera camera = Camera.main;
			if (camera == null)
			{
				return;
			}
			Vector3 screen = camera.WorldToScreenPoint(world);
			Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
			Type stateType = Type.GetType("UnityEngine.InputSystem.LowLevel.MouseState, Unity.InputSystem");
			IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
			object mouse = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Mouse");
			if (mouse == null || stateType == null)
			{
				return;
			}
			object state = Activator.CreateInstance(stateType);
			stateType.GetField("position")?.SetValue(state, new Vector2(screen.x, screen.y));
			MethodInfo queue = inputSystem.GetMethods().First((MethodInfo m) => m.Name == "QueueStateEvent" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3).MakeGenericMethod(stateType);
			queue.Invoke(null, new object[3] { mouse, state, -1.0 });
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] self-test: queue mouse failed: " + ex.Message);
		}
	}
}
