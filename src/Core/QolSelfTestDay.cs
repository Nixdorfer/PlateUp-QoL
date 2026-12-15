using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core;

/// <summary>
/// Self-test helper: starts the day the way a host pressing "start" would, past what blocks vanilla StartNewDay on a fresh
/// run's night 0 (the starting parcels' CPreventStartDayPost, open popups). Batch test: several suites never left night 0.
/// </summary>
internal static class QolSelfTestDay
{
	/// <summary>One nudge (call every frame or so until SIsDayTime exists).</summary>
	public static void Nudge(EntityManager em)
	{
		try
		{
			using (EntityQuery prevent = em.CreateEntityQuery(ComponentType.ReadOnly<CPreventStartDayPost>()))
			{
				em.RemoveComponent<CPreventStartDayPost>(prevent);
			}
			using (EntityQuery trigger = em.CreateEntityQuery(ComponentType.ReadOnly<StartNewDay.STriggerStartDay>()))
			{
				if (trigger.CalculateEntityCount() == 0)
				{
					em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
				}
			}
			AcceptPopups(em);
		}
		catch (Exception)
		{
		}
	}

	/// <summary>Accepts generic choice popups and picks the first card of a card popup (night 0 offers the starting card).</summary>
	public static void AcceptPopups(EntityManager em)
	{
		try
		{
			using (EntityQuery q = em.CreateEntityQuery(typeof(CPopup)))
			using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in all)
				{
					if (em.HasComponent<CGenericChoicePopup>(e))
					{
						CGenericChoicePopup c = em.GetComponentData<CGenericChoicePopup>(e);
						if (c.Decision == GenericChoiceDecision.None)
						{
							c.Decision = GenericChoiceDecision.Accept;
							em.SetComponentData(e, c);
						}
					}
				}
			}
			using (EntityQuery cards = em.CreateEntityQuery(typeof(CUnlockSelectPopup)))
			using (NativeArray<Entity> popups = cards.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in popups)
				{
					if (!em.HasComponent<CUnlockSelectPopupResult>(e) && em.HasComponent<CUnlockSelectPopupOption>(e))
					{
						DynamicBuffer<CUnlockSelectPopupOption> options = em.GetBuffer<CUnlockSelectPopupOption>(e);
						if (options.Length > 0)
						{
							em.AddComponentData(e, new CUnlockSelectPopupResult { Selection = options[0].Entity });
						}
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}

	/// <summary>What still blocks vanilla StartNewDay (for a FAIL detail).</summary>
	public static string Blockers(EntityManager em)
	{
		List<string> b = new List<string>();
		try
		{
			Add(em, b, typeof(SGameOver), "game over");
			Add(em, b, typeof(CHeldAppliance), "carried appliances");
			Add(em, b, typeof(CPreventStartDayPost), "unopened start parcels");
			Add(em, b, typeof(CRequireStartDayWarningRecalculation), "warnings recalculating");
			Add(em, b, typeof(CPopup), "popups");
			Add(em, b, typeof(StartNewDay.STriggerStartDay), "start triggers");
			using (EntityQuery w = em.CreateEntityQuery(ComponentType.ReadOnly<SStartDayWarnings>()))
			{
				if (w.CalculateEntityCount() == 0)
				{
					b.Add("no SStartDayWarnings");
				}
				else
				{
					SStartDayWarnings s = w.GetSingleton<SStartDayWarnings>();
					b.Add("post " + s.PostUnopened + " popups " + s.PopupsOpen);
				}
			}
		}
		catch (Exception ex)
		{
			b.Add("? " + ex.Message);
		}
		return string.Join(", ", b);
	}

	// ---------------------------------------------------------------- night 0 like a player leaves it

	private static MethodInfo _parcelPossible;

	private static MethodInfo _parcelPerform;

	/// <summary>
	/// Opens every appliance parcel through vanilla <c>OpenApplianceParcel</c> (what a player pressing interact does; the same
	/// call the "Auto Open Envelopes" mod makes). With <paramref name="tiles"/>, a dining-table parcel that is not in a dining
	/// room is first carried to a free spot in the largest one, as a player would: vanilla drops parcels on the street in front
	/// of the door (GetPostTiles, unless the LettersSpawnInside preference is on), and a table opened there is no dining table
	/// for the tests (buffet FirstTable skips it; round 3 orderhud: a table set existed, the group queued 240 s unseated).
	/// Returns how many were opened.
	/// </summary>
	public static int OpenParcels(World world, TileManager tiles = null)
	{
		int opened = 0;
		try
		{
			EntityManager em = world.EntityManager;
			OpenApplianceParcel system = world.GetExistingSystem<OpenApplianceParcel>();
			if (system == null)
			{
				return 0;
			}
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			_parcelPossible ??= typeof(OpenApplianceParcel).GetMethod("IsPossible", flags);
			_parcelPerform ??= typeof(OpenApplianceParcel).GetMethod("Perform", flags);
			if (_parcelPossible == null || _parcelPerform == null)
			{
				return 0;
			}
			using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CLetterAppliance>(), ComponentType.ReadOnly<CPosition>());
			using NativeArray<Entity> parcels = q.ToEntityArray(Allocator.Temp);
			bool carried = false;
			foreach (Entity parcel in parcels)
			{
				if (tiles != null && IsTableAppliance(em.GetComponentData<CLetterAppliance>(parcel).ApplianceID) && !OnDiningTile(tiles, em.GetComponentData<CPosition>(parcel).Position))
				{
					// One table carried in per call: the spot check reads the tile occupancy, which the new table fills next frame.
					if (carried)
					{
						continue;
					}
					if (TryTableSpot(em, tiles, out Vector3 inside))
					{
						em.SetComponentData(parcel, new CPosition(inside));
						carried = true;
					}
				}
				InteractionData data = new InteractionData
				{
					Context = new EntityContext(em),
					Attempt = new CAttemptingInteraction { Target = parcel }
				};
				object[] args = { data };
				if ((bool)_parcelPossible.Invoke(system, args))
				{
					_parcelPerform.Invoke(system, args);
					opened++;
				}
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL] self-test: opening the parcels failed: " + ex.Message);
		}
		return opened;
	}

	private static bool IsTableAppliance(int id) => GameData.Main.TryGet<Appliance>(id, out Appliance a, warn_if_fail: false) && a.Properties != null && a.Properties.Any(p => p is CApplianceTable);

	private static bool OnDiningTile(TileManager tiles, Vector3 p)
	{
		CLayoutRoomTile t = tiles.GetTile(p);
		return t.Type == RoomType.Dining && t.RoomID != 0;
	}

	/// <summary>A dining table standing (not carried) on a dining-room tile, optionally already part of a table set.</summary>
	private static bool DiningTableStands(EntityManager em, TileManager tiles, bool inSet)
	{
		using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CApplianceTable>(), ComponentType.ReadOnly<CPosition>());
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			if (em.HasComponent<CHeldBy>(e) || (inSet && !em.HasComponent<CPartOfTableSet>(e)))
			{
				continue;
			}
			if (tiles == null || OnDiningTile(tiles, em.GetComponentData<CPosition>(e).Position))
			{
				return true;
			}
		}
		return false;
	}

	private static int Count(EntityManager em, Type t)
	{
		using EntityQuery q = em.CreateEntityQuery(t);
		return q.CalculateEntityCount();
	}

	/// <summary>
	/// Night 0 of a fresh run as a player leaves it before starting the day: the starting card picked, the granted parcels
	/// opened (a table parcel carried into the dining room first), and a dining-room table that vanilla has made a table set
	/// of. A run with no table in a dining room then gets a vanilla table in the largest one. Batch test round 3: on night 0
	/// there is no table yet (vanilla grants it as a parcel on the street once the card is picked), so the buffet test found
	/// no table; the order bar test had only the street table the "Auto Open Envelopes" mod opened, and no group got seated.
	/// </summary>
	public static IEnumerator SettleNightZero(World world, TileManager tiles, Action<string> info, float seconds = 20f)
	{
		EntityManager em = world.EntityManager;
		int opened = 0;
		float until = Time.realtimeSinceStartup + seconds;
		float quietSince = Time.realtimeSinceStartup;
		while (Time.realtimeSinceStartup < until)
		{
			AcceptPopups(em);
			int n = OpenParcels(world, tiles);
			opened += n;
			bool busy = n > 0 || Count(em, typeof(CCreateAppliance)) > 0 || Count(em, typeof(CLetterAppliance)) > 0 || Count(em, typeof(CPopup)) > 0;
			if (busy)
			{
				quietSince = Time.realtimeSinceStartup;
			}
			else if (DiningTableStands(em, tiles, inSet: true) && Time.realtimeSinceStartup - quietSince > 1f)
			{
				break;
			}
			else if (!DiningTableStands(em, tiles, inSet: false) && Time.realtimeSinceStartup - quietSince > 4f)
			{
				break;
			}
			yield return null;
		}
		if (tiles != null && !DiningTableStands(em, tiles, inSet: false))
		{
			if (TryTableSpot(em, tiles, out Vector3 spot))
			{
				Entity e = em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
				em.SetComponentData(e, new CCreateAppliance { ID = AssetReference.Table });
				em.SetComponentData(e, new CPosition(spot));
				info?.Invoke("night 0: no table in a dining room (tables anywhere " + Count(em, typeof(CApplianceTable)) + "), a vanilla table was placed at " + spot);
			}
			else
			{
				info?.Invoke("night 0: no table in a dining room and no free 3x3 spot in one for a table");
			}
		}
		float tableUntil = Time.realtimeSinceStartup + 6f;
		while (!DiningTableStands(em, tiles, inSet: true) && Time.realtimeSinceStartup < tableUntil)
		{
			yield return null;
		}
		yield return null;
		info?.Invoke("night 0 settled: parcels opened " + opened + ", tables " + Count(em, typeof(CApplianceTable)) + " (one in a dining room " + DiningTableStands(em, tiles, inSet: false)
			+ ", in a table set " + DiningTableStands(em, tiles, inSet: true) + "), table sets " + Count(em, typeof(CTableSet)) + ", popups " + Count(em, typeof(CPopup)));
	}

	/// <summary>A dining-room tile whose 8 neighbours are free inside tiles of the same room, away from the front door; biggest room first.</summary>
	private static bool TryTableSpot(EntityManager em, TileManager tiles, out Vector3 spot)
	{
		spot = default;
		Dictionary<(int x, int z), CLayoutRoomTile> layout = new Dictionary<(int x, int z), CLayoutRoomTile>();
		Vector3 door = new Vector3(float.MaxValue, 0f, float.MaxValue);
		using (EntityQuery q = em.CreateEntityQuery(typeof(SLayout)))
		using (NativeArray<Entity> layouts = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity l in layouts)
			{
				if (em.HasComponent<CFrontDoorMarker>(l))
				{
					door = em.GetComponentData<CFrontDoorMarker>(l).Location;
				}
				if (!em.HasComponent<CLayoutRoomTile>(l))
				{
					continue;
				}
				DynamicBuffer<CLayoutRoomTile> buf = em.GetBuffer<CLayoutRoomTile>(l);
				for (int i = 0; i < buf.Length; i++)
				{
					layout[(Mathf.RoundToInt(buf[i].Position.x), Mathf.RoundToInt(buf[i].Position.z))] = buf[i];
				}
			}
		}
		Dictionary<int, int> roomSize = layout.Values.GroupBy(t => t.RoomID).ToDictionary(g => g.Key, g => g.Count());
		bool Free((int x, int z) k, int room)
		{
			if (!layout.TryGetValue(k, out CLayoutRoomTile t) || t.RoomID != room || !LayoutHelpers.IsInside(t.Type))
			{
				return false;
			}
			IntVector3 p = new IntVector3(k.x, 0, k.z);
			return tiles.GetPrimaryOccupant(p) == Entity.Null && tiles.GetOccupant(p) == Entity.Null && !tiles.GetTile(p).HasFeature;
		}
		foreach (KeyValuePair<(int x, int z), CLayoutRoomTile> kv in layout.Where(k => k.Value.Type == RoomType.Dining && k.Value.RoomID != 0)
			.OrderByDescending(k => roomSize[k.Value.RoomID]).ThenBy(k => k.Key.z).ThenBy(k => k.Key.x))
		{
			if (Vector2.Distance(new Vector2(door.x, door.z), new Vector2(kv.Key.x, kv.Key.z)) < 3f)
			{
				continue;
			}
			bool ok = true;
			for (int dx = -1; dx <= 1 && ok; dx++)
			{
				for (int dz = -1; dz <= 1 && ok; dz++)
				{
					ok = Free((kv.Key.x + dx, kv.Key.z + dz), kv.Value.RoomID);
				}
			}
			if (ok)
			{
				spot = new Vector3(kv.Key.x, 0f, kv.Key.z);
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// The appliance with <paramref name="id"/> standing on <paramref name="tile"/>. Vanilla's day-start full save moves every
	/// persisted entity to a temporary world and back (FullWorldSaveSystem.Save: MoveEntitiesFrom twice), so an Entity held
	/// across the start of a day is stale afterwards (batch test round 3: the test appliances looked "removed" at the day start).
	/// </summary>
	public static Entity ApplianceAt(EntityManager em, Vector3 tile, int id)
	{
		using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CAppliance>(), ComponentType.ReadOnly<CPosition>());
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			if (em.GetComponentData<CAppliance>(e).ID != id || em.HasComponent<CHeldBy>(e))
			{
				continue;
			}
			Vector3 p = em.GetComponentData<CPosition>(e).Position;
			if (Mathf.Abs(p.x - tile.x) < 0.3f && Mathf.Abs(p.z - tile.z) < 0.3f)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	/// <summary>Re-finds each still-known appliance after a day start; entities whose appliance is gone stay as they were.</summary>
	public static Entity Refind(EntityManager em, Entity old, Vector3 tile, int id)
	{
		if (old != Entity.Null && em.Exists(old) && em.HasComponent<CAppliance>(old) && em.GetComponentData<CAppliance>(old).ID == id)
		{
			return old;
		}
		Entity e = ApplianceAt(em, tile, id);
		return e != Entity.Null ? e : old;
	}

	/// <summary>
	/// Runs nested self-test steps (yielded IEnumerators) inline, so the caller's try / catch around MoveNext also sees their
	/// exceptions. A Unity-run nested coroutine that throws never ends, and its parent waits for ever (round 3: the takeout
	/// run hung until the runner's 20-minute timeout).
	/// </summary>
	public static IEnumerator Flatten(IEnumerator root)
	{
		Stack<IEnumerator> stack = new Stack<IEnumerator>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			IEnumerator top = stack.Peek();
			if (!top.MoveNext())
			{
				stack.Pop();
				continue;
			}
			object current = top.Current;
			if (current is IEnumerator nested && !(current is CustomYieldInstruction))
			{
				stack.Push(nested);
				continue;
			}
			yield return current;
		}
	}

	private static void Add(EntityManager em, List<string> b, Type t, string what)
	{
		using EntityQuery q = em.CreateEntityQuery(t);
		int n = q.CalculateEntityCount();
		if (n > 0)
		{
			b.Add(what + " " + n);
		}
	}
}
