using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using PlateUpQoL.Picker.Logic;
using HarmonyLib;
using KitchenData;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.Net;

/// <summary>This restaurant already received its starting loadout. Scene-local, never saved.</summary>
public struct SStartingLoadoutProvided : IComponentData, IModComponent
{
}

/// <summary>
/// Host: hands out the starting loadout in the first frame of a brand-new restaurant, right after the game's own
/// CreateStartingItems (same group, same frame, same way: entities created directly with the EntityManager).
/// So the letters exist before the first night's full autosave is written, and "restart day" / continuing the
/// run from the HQ (both LoadFullAutosave) load them back instead of losing them.
/// Loading a saved run is a different scene type (LoadFullAutosave) and the HQ is SceneType.Franchise, so neither
/// gets the loadout. CreateNewKitchen.SKitchenFirstFrame only lives for that one frame.
/// </summary>
[UpdateInGroup(typeof(ChangeModeGroup))]
[UpdateAfter(typeof(CreateNewKitchen))]
[UpdateAfter(typeof(CreateStartingItems))]
public class ProvideStartingLoadout : GenericSystemBase, IModSystem
{
	/// <summary>Seconds before the loadout toasts appear: the new restaurant is still fading in on its first frame.</summary>
	private const float ToastDelay = 2.5f;

	private EntityQuery _provided;

	protected override void Initialise()
	{
		base.Initialise();
		RequireSingletonForUpdate<SCreateScene>();
		_provided = GetEntityQuery(typeof(SStartingLoadoutProvided));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (!(global::PlateUpQoL.Core.Settings.Registry.PickerSettings.Loadout?.On ?? true) || !PickerNet.Simulates(base.World) || GetSingleton<SCreateScene>().Type != SceneType.Kitchen || !Has<CreateNewKitchen.SKitchenFirstFrame>() || !Has<SLayout>() || !_provided.IsEmptyIgnoreFilter)
		{
			return;
		}
		base.EntityManager.CreateEntity(typeof(SStartingLoadoutProvided), typeof(CDoNotPersist));
		try
		{
			Provide();
		}
		catch (Exception ex)
		{
			Debug.LogError("[Dory's Appliance Picker] Starting loadout failed: " + ex);
		}
	}

	private void Provide()
	{
		List<KeyValuePair<int, int>> items = StartingLoadout.ToProvide().ToList();
		// Original furniture off: the counters / tables / kitchen set taken out of the layout come as blueprints at the door.
		Dictionary<int, int> replace = TrimOriginalFurniture.TakeReplacements();
		LastReplacements = new Dictionary<int, int>();
		Dictionary<int, int> provided = new Dictionary<int, int>();
		List<(int id, Vector3 position)> placed = new List<(int, Vector3)>();
		if (items.Count == 0 && replace.Count == 0)
		{
			StartingLoadout.NoteProvided(provided, placed);
			return;
		}
		// Entries without blueprint mode: ready furniture placed in the restaurant first (RoomPlanner), so the door
		// placement below already sees them. Where no suitable tile is left, that copy comes as a letter instead.
		List<int> roomIds = new List<int>();
		foreach (KeyValuePair<int, int> item in items)
		{
			if (PlacedInRoom(item.Key))
			{
				for (int i = 0; i < item.Value; i++)
				{
					roomIds.Add(item.Key);
				}
			}
		}
		SpawnPlacer placer = SpawnPlacer.For(base.World);
		List<SpawnPlacer.RoomSpot?> roomSpots = (roomIds.Count > 0 && placer != null) ? placer.PlanRoom(roomIds) : roomIds.Select((int _) => (SpawnPlacer.RoomSpot?)null).ToList();
		Dictionary<int, List<Placement>> kinds = items.ToDictionary((KeyValuePair<int, int> p) => p.Key, (KeyValuePair<int, int> _) => new List<Placement>());
		Dictionary<int, int> toDoor = items.ToDictionary((KeyValuePair<int, int> p) => p.Key, (KeyValuePair<int, int> p) => PlacedInRoom(p.Key) ? 0 : p.Value);
		for (int r = 0; r < roomIds.Count; r++)
		{
			if (roomSpots[r].HasValue)
			{
				placer.CreatePlaced(roomIds[r], roomSpots[r].Value);
				kinds[roomIds[r]].Add(Placement.Placed);
				placed.Add((roomIds[r], roomSpots[r].Value.Position));
			}
			else
			{
				toDoor[roomIds[r]]++;
			}
		}
		// Blueprint mode, wallpapers / floors and room overflow: one tile per item at the front door first, then
		// inside (SpawnPlacer). The booking desk letter (ProvideStartingEnvelopes, next frame) takes the first free
		// post tile: keep it.
		bool keepBookingDeskTile = HasSingleton<SPlayerLevel>() && GetSingleton<SPlayerLevel>().Level >= 1;
		List<SpawnPlacer.Spot> spots = SpawnService.Place(base.World, toDoor.Values.Sum() + replace.Values.Sum(), Vector3.zero, keepBookingDeskTile);
		int next = 0;
		foreach (KeyValuePair<int, int> item in items)
		{
			for (int i = 0; i < toDoor[item.Key] && next < spots.Count; i++)
			{
				SpawnPlacer.Spot spot = spots[next++];
				if (!SpawnFree(item.Key, spot.Position))
				{
					break;
				}
				kinds[item.Key].Add(spot.Kind);
			}
			if (kinds[item.Key].Count > 0)
			{
				provided[item.Key] = kinds[item.Key].Count;
				// One toast per blueprint and place (×N), shown once the new restaurant has faded in.
				SpawnService.Announce(item.Key, kinds[item.Key], 0, ToastDelay);
			}
			else
			{
				Debug.LogWarning("[Dory's Appliance Picker] Starting loadout: unknown blueprint " + item.Key + " skipped");
			}
		}
		foreach (KeyValuePair<int, int> item in replace)
		{
			List<Placement> got = new List<Placement>();
			for (int i = 0; i < item.Value && next < spots.Count; i++)
			{
				SpawnPlacer.Spot spot = spots[next++];
				if (!SpawnFree(item.Key, spot.Position))
				{
					break;
				}
				got.Add(spot.Kind);
			}
			if (got.Count > 0)
			{
				LastReplacements[item.Key] = got.Count;
				SpawnService.Announce(item.Key, got, 0, ToastDelay);
			}
		}
		if (replace.Count > 0)
		{
			Debug.Log("[Dory's Appliance Picker] Original furniture as " + (Paid ? "original-price" : "free") + " blueprints: " + string.Join(", ", LastReplacements.Select((KeyValuePair<int, int> p) => TrimOriginalFurniture.Name(p.Key) + "x" + p.Value).ToArray()));
		}
		StartingLoadout.NoteProvided(provided, placed);
		Debug.Log("[Dory's Appliance Picker] Starting loadout: " + provided.Values.Sum() + " items (" + string.Join(", ", provided.Select((KeyValuePair<int, int> p) => p.Key + "x" + p.Value).ToArray()) + "), " + placed.Count + " placed in the restaurant");
	}

	/// <summary>An appliance entry without blueprint mode: placed in the restaurant as ready furniture.</summary>
	private static bool PlacedInRoom(int id)
	{
		return !StartingLoadout.Local.IsBlueprint(id) && GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false) && appliance != null;
	}

	/// <summary>Removed original furniture handed out as blueprints by the last new restaurant (appliance -> copies; self-test).</summary>
	public static Dictionary<int, int> LastReplacements { get; private set; } = new Dictionary<int, int>();

	/// <summary>Loadout blueprints cost the original price (F1 picker.loadout.paidBlueprints, host, default on).</summary>
	internal static bool Paid => global::PlateUpQoL.Core.Settings.Registry.PickerSettings.LoadoutPaid?.On ?? true;

	/// <summary>A blueprint letter for an appliance (original price or free, <see cref="Paid"/>), or a wallpaper / floor roll for a decor.</summary>
	private bool SpawnFree(int id, Vector3 position)
	{
		if (GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false) && appliance != null)
		{
			bool paid = Paid;
			PostHelpers.CreateBlueprintLetter(base.EntityManager, position, appliance.ID, paid ? 1f : 0f, paid ? appliance.PurchaseCost : 0);
			return true;
		}
		if (GameData.Main.TryGet<Decor>(id, out var decor, warn_if_fail: false) && decor != null && decor.ApplicatorAppliance != null)
		{
			SpawnService.SpawnDecor(base.EntityManager, decor, position);
			return true;
		}
		return false;
	}
}

/// <summary>
/// The game's Booking Desk letter (ProvideStartingEnvelopes, the frame after the starting loadout) takes the first post
/// tile the tile manager has no occupant on. Letters created the frame before are not registered there yet, and with
/// "letters inside" the post tiles are shuffled on every call, so the loadout cannot keep that tile free in advance
/// (seen: Booking Desk and a loadout letter on one tile). Skip tiles something already lies on (SpawnPlacer's direct
/// scan); with no free post tile left the game uses its own fallback tile, as before.
/// </summary>
[HarmonyPatch(typeof(ProvideStartingEnvelopes), nameof(ProvideStartingEnvelopes.FindTile))]
internal static class BookingDeskTilePatch
{
	private static bool _searching;

	private static void Postfix(ProvideStartingEnvelopes __instance, ref int placed_tile, List<Vector3> floor_tiles, ref Vector3 candidate, ref bool __result)
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (_searching || !__result)
		{
			return;
		}
		try
		{
			SpawnPlacer placer = SpawnPlacer.For(__instance.World);
			if (placer == null)
			{
				return;
			}
			HashSet<(int x, int z)> occupied = placer.OccupiedTiles();
			_searching = true;
			Vector3 first = candidate;
			while (__result && occupied.Contains(PlacementPlanner.Key(candidate.x, candidate.z)))
			{
				__result = __instance.FindTile(ref placed_tile, floor_tiles, out candidate);
			}
			if (!__result || candidate != first)
			{
				Debug.Log("[Dory's Appliance Picker] Booking Desk letter: post tile " + first + " is taken, " + (__result ? ("using " + candidate) : "using the game's fallback tile"));
			}
		}
		catch (Exception ex)
		{
			Debug.LogError("[Dory's Appliance Picker] Booking Desk tile check failed: " + ex);
		}
		finally
		{
			_searching = false;
		}
	}
}
