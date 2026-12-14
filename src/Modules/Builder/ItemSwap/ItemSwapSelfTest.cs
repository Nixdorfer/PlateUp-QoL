using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;
using PlateUpQoL.Builder.Options;
using PlateUpQoL.Builder.Pointer;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Builder.ItemSwap;

/// <summary>
/// In-game checks of the item swap (part of the full self-test, or alone with
/// <c>--freebuild-swap-selftest --freebuild-selftest-startrun</c>). Needs the host in a restaurant at
/// night: it spawns its own appliances and items next to the chef, forces the chefs into item mode
/// (night = appliance mode; the swap only exists in item mode) and presses the real grab key (P) with
/// the pointer on each target, so the whole vanilla interaction pipeline runs. Every case also counts
/// all item entities before and after (no duplication / loss) and checks both items' holders.
/// Night's item cleanup (<c>DestroyItemsOvernight</c>) is paused while the cases run. Leaves the spawned
/// appliances in the throw-away test run.
/// </summary>
internal sealed class ItemSwapSelfTest
{
	public const string Argument = "--freebuild-swap-selftest";

	/// <summary>Self-test: chefs stay in item mode at night (vanilla <c>ManagePlayerCanPickUp</c> postfix).</summary>
	internal static bool ForceItemsMode;

	[HarmonyPatch]
	private static class ForceItemsPatch
	{
		private static EntityQuery Query;

		private static World QueryWorld;

		private static MethodBase TargetMethod() => AccessTools.Method(typeof(ManagePlayerCanPickUp), "OnUpdate");

		private static void Postfix(ComponentSystemBase __instance)
		{
			if (!global::PlateUpQoL.Core.QolGate.Builder) return;
			if (!ForceItemsMode)
			{
				return;
			}
			try
			{
				EntityManager em = __instance.EntityManager;
				if (QueryWorld != __instance.World)
				{
					QueryWorld = __instance.World;
					Query = em.CreateEntityQuery(typeof(CIsInteractor), typeof(CPlayer));
				}
				using NativeArray<Entity> chefs = Query.ToEntityArray(Allocator.Temp);
				foreach (Entity e in chefs)
				{
					CIsInteractor i = em.GetComponentData<CIsInteractor>(e);
					if (i.Mode != InteractionMode.Items)
					{
						i.Mode = InteractionMode.Items;
						em.SetComponentData(e, i);
					}
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FreeBuild] swap self-test item mode: " + ex.Message);
				ForceItemsMode = false;
			}
		}
	}

	public static void PureChecks()
	{
		ItemSwapTests.Run(delegate(string name, bool ok)
		{
			SelfTest.Check("itemswap.offline." + name.Replace("swap rules: ", "").Replace(' ', '-'), ok);
		});
	}

	private World W;

	private EntityManager Em;

	private TileManager Tiles;

	private PlayerView View;

	private int PlayerId;

	private Entity Chef;

	private EntityQuery ItemQuery;

	private readonly List<(Vector2Int spot, Vector2Int stand)> Spots = new List<(Vector2Int, Vector2Int)>();

	private int NextSpot;

	/// <summary>Appliances the cases spawned; removed again at the end (later phases need the floor free).</summary>
	private readonly List<Entity> Spawned = new List<Entity>();

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("itemswap." + name, ok, detail);

	private static void Info(string text) => SelfTest.Line("INFO itemswap " + text);

	public IEnumerator Run()
	{
		SelfTest.Line("PHASE item swap");
		if (!NetChannel.IsAuthority)
		{
			Info("needs the host / single player; skipped");
			yield break;
		}
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
			yield return new WaitForSecondsRealtime(0.5f);
		}
		// Restored at the end: the next phase (quick camera changes) expects the state the build mode phase left.
		bool wasBuildMode = Crane.CraneSelfTest.InBuildMode();
		yield return Crane.CraneSelfTest.EnsureCharacter();
		W = PointerNet.GameWorld;
		if (W == null || LocalPlayers.Local().Count == 0)
		{
			Check("setup", ok: false, "no game world / local player");
			yield break;
		}
		Em = W.EntityManager;
		Tiles = W.GetExistingSystem<TileManager>();
		View = LocalPlayers.Local()[0];
		PlayerId = LocalPlayers.PlayerId(View);
		Chef = PlayerEntity();
		ItemQuery = Em.CreateEntityQuery(typeof(CItem));
		HashSet<Entity> itemsAtStart;
		using (NativeArray<Entity> startItems = ItemQuery.ToEntityArray(Allocator.Temp))
		{
			itemsAtStart = new HashSet<Entity>(startItems);
		}
		Dump();
		Check("system-registered", W.GetExistingSystem<ItemSwapSystem>() != null);
		Check("option-default-on", ItemSwapRules.DefaultOn && PointerOptions.RegisteredDefault(ItemSwapRules.OptionKey), "registered default=" + PointerOptions.RegisteredDefault(ItemSwapRules.OptionKey) + " current=" + ItemSwapSettings.LocalEnabled);
		ForceItemsMode = true;
		// Night destroys every loose item each frame (DestroyItemsOvernight); paused for the test items, the
		// re-enabled system clears them again afterwards.
		ComponentSystemBase nightCleanup = W.GetExistingSystem<DestroyItemsOvernight>();
		bool cleanupWasOn = nightCleanup != null && nightCleanup.Enabled;
		if (nightCleanup != null)
		{
			nightCleanup.Enabled = false;
		}
		ItemSwapSettings.TestEnabled = true;
		LocalPointer.TestForceKeyboard = true;
		PointerOptions.TestFacing = true;
		PointerOptions.TestArm = 1;
		PointerInteractionSystem.TestNoFeedback = true;
		// Later phases (quick camera changes walk the chef from where they find it) must see the chef where
		// this phase found it, with empty hands.
		Vector3 startPos = LocalPlayers.Position(View);
		try
		{
			yield return new WaitForSecondsRealtime(0.5f);
			CIsInteractor mode = Em.GetComponentData<CIsInteractor>(Chef);
			Check("setup.items-mode", mode.Mode == InteractionMode.Items, mode.Mode.ToString());
			FindSpots(14);
			Info("spots=" + Spots.Count + " chef=" + Tile(LocalPlayers.Position(View)));
			if (Spots.Count < 6)
			{
				Check("setup.free-tiles", ok: false, "only " + Spots.Count + " free spots");
				yield break;
			}
			yield return Cases();
		}
		finally
		{
			ForceItemsMode = false;
			int removed = 0;
			foreach (Entity e in Spawned)
			{
				if (Em.Exists(e))
				{
					// Same as vanilla DestroyAppliancesAtNight; the night item cleanup below takes their items.
					Em.DestroyEntity(e);
					removed++;
				}
			}
			Spawned.Clear();
			Info("removed " + removed + " test appliances");
			if (nightCleanup != null)
			{
				nightCleanup.Enabled = cleanupWasOn;
			}
			ItemSwapSettings.TestEnabled = null;
			PointerInteractionSystem.TestNoFeedback = false;
			PointerSelfTest.Restore();
		}
		Entity left = Held(Chef);
		if (left != Entity.Null)
		{
			Em.SetComponentData(Chef, default(CItemHolder));
			if (Em.Exists(left))
			{
				Em.DestroyEntity(left);
			}
		}
		yield return PointerSelfTest.Teleport(View, startPos);
		yield return new WaitForSecondsRealtime(0.3f);
		// Later phases must not inherit test items (e.g. ones stored in a destroyed test appliance).
		int leftover = 0;
		using (NativeArray<Entity> now = ItemQuery.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in now)
			{
				if (!itemsAtStart.Contains(e) && Em.Exists(e))
				{
					Em.DestroyEntity(e);
					leftover++;
				}
			}
		}
		Check("cleanup.items-as-before", ItemCount() == itemsAtStart.Count, "items at start=" + itemsAtStart.Count + " now=" + ItemCount() + " leftover test items destroyed=" + leftover);
		Info("chef back " + Vector3.Distance(LocalPlayers.Position(View), startPos).ToString("0.00") + " m from where the phase found it, hand emptied=" + (left != Entity.Null));
		if (wasBuildMode)
		{
			yield return Crane.CraneSelfTest.ReturnToBuildMode();
		}
	}

	// ---------------- cases ----------------

	private Appliance Counter;

	private IEnumerator Cases()
	{
		Counter = FindAppliance("Countertop", "Counter - Weak Starting", "Counter");
		Item plate = FindItem("Plate");
		Item dirty = FindItem("Plate - Dirty", "Dirty Plate", "PlateDirty", "Plate Dirty");
		Item raw = FindItem("Meat", "Tomato", "Onion", "Potato", "Lettuce");
		Info("counter=" + Name(Counter) + " plate=" + Name(plate) + " dirty=" + Name(dirty) + " raw=" + Name(raw));
		if (Counter == null || dirty == null || raw == null)
		{
			Check("setup.gdos", ok: false, "counter / dirty plate / raw item not found");
			yield break;
		}
		// 1. Counter with a dirty plate, chef holds a raw ingredient: swap.
		yield return Basic("counter.swap", Counter, dirty.ID, raw.ID, expectSwap: true, null);
		// 2. Same with this player's own option off (through the per-player publish path): nothing happens.
		yield return OptionOff(dirty.ID, raw.ID);
		// 3. Look frames: a feasible swap marks the attempt possible, so pointer targeting keeps the target.
		yield return LookKeepsTarget(dirty.ID, raw.ID);
		// 4. Vanilla facing (pointer facing off): the plain grab button swaps too.
		yield return VanillaFacing(dirty.ID, raw.ID);
		// 5. Pick up > put down > swap: an empty counter is a put down, an empty hand a pick up.
		yield return Priority(dirty.ID, raw.ID);
		// 6. Customer table: never a swap target.
		yield return Table(dirty.ID, raw.ID);
		// 7. Specific appliances (coffee machine, dish washer, prep station, tray, filters).
		yield return Specifics(plate, dirty, raw);
		// 8. The game's own acceptance decides the put down (holders that only take one item / no direct insertion).
		yield return Acceptance(dirty, raw);
	}

	/// <summary>
	/// The option is per player: this instance's own value goes to the host's table via
	/// <see cref="ItemSwapSettings.PublishLocal"/> (the same path a client's value takes, minus the network).
	/// </summary>
	private IEnumerator OptionOff(int targetItem, int heldItem)
	{
		ItemSwapSettings.TestEnabled = null;
		ItemSwapSettings.TestLocal = false;
		try
		{
			float until = Time.realtimeSinceStartup + 2f;
			while (Time.realtimeSinceStartup < until && ItemSwapSettings.Known(PlayerId) != false)
			{
				yield return null;
			}
			int other = PlayerId + 100000;
			Check("option.per-player", ItemSwapSettings.Known(PlayerId) == false && !ItemSwapSettings.EnabledFor(PlayerId) && ItemSwapSettings.EnabledFor(other) == ItemSwapRules.DefaultOn, "own=" + ItemSwapSettings.Known(PlayerId) + " other player=" + ItemSwapSettings.EnabledFor(other));
			yield return Basic("counter.option-off", Counter, targetItem, heldItem, expectSwap: false, "off");
		}
		finally
		{
			ItemSwapSettings.TestLocal = null;
			ItemSwapSettings.TestEnabled = true;
		}
	}

	/// <summary>
	/// Cases that pass every precheck and are decided by the game's own accept systems (AcceptIntoHolder): a counter
	/// that only takes the plate (like a dish-specific holder) refuses the hand item, an Auto Plater style holder
	/// (no direct insertion) refuses everything, and the same counter that only takes the hand item swaps.
	/// </summary>
	private IEnumerator Acceptance(Item onCounter, Item inHand)
	{
		Setup s = new Setup();
		yield return Prepare(s, Counter, onCounter.ID, inHand.ID);
		if (s.Appliance != Entity.Null && Em.Exists(s.Appliance))
		{
			Em.AddComponentData(s.Appliance, new CItemHolderOnlySpecificItem
			{
				ItemID = onCounter.ID
			});
		}
		yield return null;
		yield return PressAndCheck("accept.only-specific-item-refused", s, expectSwap: false, "put down refused");
		s = new Setup();
		yield return Prepare(s, Counter, onCounter.ID, inHand.ID);
		if (s.Appliance != Entity.Null && Em.Exists(s.Appliance))
		{
			Em.AddComponentData(s.Appliance, new CItemHolderFilter
			{
				Category = ItemCategory.Generic,
				AllowAny = true,
				NoDirectInsertion = true
			});
		}
		yield return null;
		yield return PressAndCheck("accept.no-direct-insertion-refused", s, expectSwap: false, "put down refused");
		s = new Setup();
		yield return Prepare(s, Counter, onCounter.ID, inHand.ID);
		if (s.Appliance != Entity.Null && Em.Exists(s.Appliance))
		{
			Em.AddComponentData(s.Appliance, new CItemHolderOnlySpecificItem
			{
				ItemID = inHand.ID
			});
		}
		yield return null;
		yield return PressAndCheck("accept.only-hand-item-swaps", s, expectSwap: true, null);
	}

	private class Setup
	{
		public Entity Appliance;

		public Entity TargetItem;

		public Entity Held;

		public Vector2Int Spot;

		public Vector2Int Stand;
	}

	/// <summary>Spawns <paramref name="gdo"/> at the next free spot, fills it and the chef's hand.</summary>
	private IEnumerator Prepare(Setup s, Appliance gdo, int targetItem, int heldItem)
	{
		ClearHand();
		if (NextSpot >= Spots.Count)
		{
			yield break;
		}
		(s.Spot, s.Stand) = Spots[NextSpot++];
		s.Appliance = Em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		Em.SetComponentData(s.Appliance, new CCreateAppliance
		{
			ID = gdo.ID
		});
		Em.SetComponentData(s.Appliance, new CPosition(new Vector3(s.Spot.x, 0f, s.Spot.y)));
		Spawned.Add(s.Appliance);
		float until = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < until && !(Em.Exists(s.Appliance) && Em.HasComponent<CAppliance>(s.Appliance)))
		{
			yield return null;
		}
		yield return null;
		EntityContext ctx = new EntityContext(Em);
		if (targetItem != 0 && Em.Exists(s.Appliance) && Em.HasComponent<CItemHolder>(s.Appliance))
		{
			// Some appliances fill their own slot first (the coffee machine places a cup from its stock): take
			// that item out cleanly so exactly one item claims the slot.
			Entity own = Held(s.Appliance);
			if (own != Entity.Null)
			{
				Info(Name(gdo) + " came with " + ItemName(own) + " in its slot; removed");
				Em.SetComponentData(s.Appliance, default(CItemHolder));
				if (Em.Exists(own))
				{
					Em.DestroyEntity(own);
				}
			}
			s.TargetItem = ctx.CreateItem(targetItem);
			ctx.UpdateHolder(s.TargetItem, s.Appliance);
		}
		if (heldItem != 0)
		{
			s.Held = ctx.CreateItem(heldItem);
			ctx.UpdateHolder(s.Held, Chef);
		}
		yield return PointerSelfTest.Teleport(View, s.Stand);
		PointAt(s.Spot);
		yield return new WaitForSecondsRealtime(0.6f);
	}

	private IEnumerator Basic(string name, Appliance gdo, int targetItem, int heldItem, bool expectSwap, string expectReason)
	{
		Setup s = new Setup();
		yield return Prepare(s, gdo, targetItem, heldItem);
		yield return PressAndCheck(name, s, expectSwap, expectReason);
	}

	/// <summary>Presses the real grab key and checks the outcome, the holders and the item count.</summary>
	private IEnumerator PressAndCheck(string name, Setup s, bool expectSwap, string expectReason)
	{
		if (s.Appliance == Entity.Null || !Em.Exists(s.Appliance))
		{
			Check(name, ok: false, "appliance not created");
			yield break;
		}
		int before = ItemCount();
		int swaps = ItemSwapSystem.SwapCount;
		int presses = ItemSwapSystem.PressCount;
		ItemSwapSystem.LastPress.Remove(Chef);
		yield return PressGrab();
		int after = ItemCount();
		int evaluated = ItemSwapSystem.PressCount - presses;
		ItemSwapSystem.LastPress.TryGetValue(Chef, out ItemSwapSystem.Record r);
		Entity inTarget = Held(s.Appliance);
		Entity inHand = Held(Chef);
		bool swapped = inTarget == s.Held && inHand == s.TargetItem && HeldBy(s.Held) == s.Appliance && HeldBy(s.TargetItem) == Chef;
		bool unchanged = inTarget == s.TargetItem && inHand == s.Held;
		bool alive = (s.Held == Entity.Null || Em.Exists(s.Held)) && (s.TargetItem == Entity.Null || Em.Exists(s.TargetItem));
		string detail = "outcome=" + r.Outcome + " reason=" + (r.Reason ?? "-") + " target=" + (r.Target == s.Appliance ? "ok" : r.Target.ToString()) + " items " + before + "->" + after + " slot=" + ItemName(inTarget) + " hand=" + ItemName(inHand) + " swaps+" + (ItemSwapSystem.SwapCount - swaps) + " presses=" + evaluated;
		if (expectSwap)
		{
			Check(name, swapped && after == before && alive && r.Outcome == ItemSwapSystem.Outcome.Swapped && ItemSwapSystem.SwapCount == swaps + 1 && evaluated == 1, detail);
		}
		else
		{
			Check(name, unchanged && after == before && alive && ItemSwapSystem.SwapCount == swaps && evaluated == 1 && (expectReason == null || (r.Reason ?? "").Contains(expectReason)), detail);
		}
		yield return SelfTest.Shot("swap-" + name);
	}

	private IEnumerator LookKeepsTarget(int targetItem, int heldItem)
	{
		Setup s = new Setup();
		PointerInteractionSystem.TestNoFeedback = false;
		yield return Prepare(s, Counter, targetItem, heldItem);
		yield return new WaitForSecondsRealtime(0.8f);
		CAttemptingInteraction look = Attempt();
		PointerInteractionSystem.LastDecisions.TryGetValue(PlayerId, out PointerInteractionSystem.Decision d);
		Check("look.marks-possible", look.Target == s.Appliance && look.Type == InteractionType.Look && look.Result == InteractionResult.Possible, "target=" + (look.Target == s.Appliance) + " type=" + look.Type + " result=" + look.Result + " pointer overridden=" + d.Overridden + " picked=" + (d.Target == s.Appliance));
		yield return PressAndCheck("look.pointer-feedback-swap", s, expectSwap: true, null);
		PointerInteractionSystem.TestNoFeedback = true;
	}

	private IEnumerator VanillaFacing(int targetItem, int heldItem)
	{
		Setup s = new Setup();
		PointerOptions.TestFacing = false;
		LocalPointer.TestGround = null;
		LocalPointer.TestTop = null;
		yield return Prepare(s, Counter, targetItem, heldItem);
		LocalPointer.TestGround = null;
		LocalPointer.TestTop = null;
		CAttemptingInteraction a = default(CAttemptingInteraction);
		for (int i = 0; i < 4; i++)
		{
			Face(s.Spot);
			yield return new WaitForSecondsRealtime(0.4f);
			a = Attempt();
			if (a.Target == s.Appliance)
			{
				break;
			}
		}
		Info("vanilla facing target ok=" + (a.Target == s.Appliance) + " result=" + a.Result);
		yield return PressAndCheck("vanilla-facing.swap", s, expectSwap: true, null);
		PointerOptions.TestFacing = true;
	}

	private IEnumerator Priority(int targetItem, int heldItem)
	{
		// Empty counter + full hand = vanilla put down, never a swap.
		Setup s = new Setup();
		yield return Prepare(s, Counter, 0, heldItem);
		int swaps = ItemSwapSystem.SwapCount;
		yield return PressGrab();
		Check("priority.put-down-on-empty-counter", Held(s.Appliance) == s.Held && Held(Chef) == Entity.Null && ItemSwapSystem.SwapCount == swaps, "slot=" + ItemName(Held(s.Appliance)) + " hand=" + ItemName(Held(Chef)));
		// Empty hand + full counter = vanilla pick up.
		yield return PressGrab();
		Check("priority.pick-up-with-empty-hand", Held(Chef) == s.Held && Held(s.Appliance) == Entity.Null && ItemSwapSystem.SwapCount == swaps, "slot=" + ItemName(Held(s.Appliance)) + " hand=" + ItemName(Held(Chef)));
	}

	private IEnumerator Table(int targetItem, int heldItem)
	{
		// A real dining table (not a pet bowl or a waiting-area table).
		Appliance table = FindAppliance("Table - Basic Cloth", "Table - Weak Starting", "Table - Large", "Table - Cheap Metal", "Table - Fancy Cloth");
		Info("table=" + Name(table));
		if (table == null)
		{
			Check("table.no-swap", ok: false, "no dining table appliance");
			yield break;
		}
		Setup s = new Setup();
		yield return Prepare(s, table, targetItem, heldItem);
		if (s.TargetItem == Entity.Null)
		{
			Check("table.no-swap", ok: false, "no item slot on the table: " + (s.Appliance == Entity.Null ? "-" : string.Join(",", Components(s.Appliance))));
			yield break;
		}
		yield return PressAndCheck("table.no-swap", s, expectSwap: false, "table");
	}

	private IEnumerator Specifics(Item plate, Item dirty, Item raw)
	{
		yield return Coffee();
		yield return DishWasher(plate, dirty);
		yield return MultiItem(dirty, plate, raw);
		yield return TrayCase(dirty, raw);
	}

	/// <summary>Empty cup at a coffee machine with a full cup in its slot: vanilla returns the cup, no swap.</summary>
	private IEnumerator Coffee()
	{
		Appliance machine = FindAppliance("Coffee Machine");
		Item cup = FindItem("Coffee Cup");
		Item full = FindItem("Coffee Cup - Coffee");
		Info("coffee machine=" + Name(machine) + " cup=" + Name(cup) + " full=" + Name(full));
		if (machine == null || cup == null || full == null)
		{
			Check("coffee.place-not-swap", ok: false, "coffee machine / cups not found");
			yield break;
		}
		Setup s = new Setup();
		yield return Prepare(s, machine, full.ID, cup.ID);
		if (s.Appliance == Entity.Null || !Em.HasComponent<CItemProvider>(s.Appliance))
		{
			Check("coffee.place-not-swap", ok: false, "no provider on the machine");
			yield break;
		}
		CItemProvider provider = Em.GetComponentData<CItemProvider>(s.Appliance);
		Info("coffee provider item=" + provider.ProvidedItem + " available=" + provider.Available + " max=" + provider.Maximum + " preventReturns=" + provider.PreventReturns);
		if (provider.Maximum > 0 && provider.Available >= provider.Maximum)
		{
			provider.Available = provider.Maximum - 1;
			Em.SetComponentData(s.Appliance, provider);
		}
		int available = Em.GetComponentData<CItemProvider>(s.Appliance).Available;
		Info("coffee machine components: " + string.Join(",", Components(s.Appliance)));
		// The case is about priority, not about a machine that happens to be unusable (run4: "target blocked").
		List<string> cleared = new List<string>();
		foreach (ComponentType t in new[] { ComponentType.ReadWrite<CIsBroken>(), ComponentType.ReadWrite<CDisableAppliance>(), ComponentType.ReadWrite<CIsOnFire>(), ComponentType.ReadWrite<CPreventUse>(), ComponentType.ReadWrite<CPreventItemTransfer>(), ComponentType.ReadWrite<CItemHolderPreventTransfer>() })
		{
			if (Em.HasComponent(s.Appliance, t))
			{
				Em.RemoveComponent(s.Appliance, t);
				cleared.Add(t.GetManagedType().Name);
			}
		}
		if (cleared.Count > 0)
		{
			Info("coffee machine was unusable, cleared " + string.Join(",", cleared));
			yield return null;
		}
		int before = ItemCount();
		int swaps = ItemSwapSystem.SwapCount;
		ItemSwapSystem.LastPress.Remove(Chef);
		yield return PressGrab();
		ItemSwapSystem.LastPress.TryGetValue(Chef, out ItemSwapSystem.Record r);
		CItemProvider after = Em.GetComponentData<CItemProvider>(s.Appliance);
		bool returned = Held(Chef) == Entity.Null && !Em.Exists(s.Held) && Held(s.Appliance) == s.TargetItem && HeldBy(s.TargetItem) == s.Appliance && ItemCount() == before - 1 && (after.Maximum <= 0 || after.Available == available + 1);
		Info("coffee presses: " + string.Join(" | ", ItemSwapSystem.History));
		Check("coffee.place-not-swap", returned && ItemSwapSystem.SwapCount == swaps && r.Outcome != ItemSwapSystem.Outcome.Swapped, "outcome=" + r.Outcome + " reason=" + (r.Reason ?? "-") + " items " + before + "->" + ItemCount() + " hand=" + ItemName(Held(Chef)) + " slot=" + ItemName(Held(s.Appliance)) + " available " + available + "->" + after.Available);
		yield return SelfTest.Shot("swap-coffee");
	}

	/// <summary>
	/// Dish washer holding clean plates, chef holds a dirty plate: refused (the washer is a dispenser without an
	/// item slot; a swap would put the dirty plate next to the clean ones).
	/// </summary>
	private IEnumerator DishWasher(Item plate, Item dirty)
	{
		Appliance washer = FindAppliance("Dish Washer");
		Info("dish washer=" + Name(washer));
		if (washer == null || plate == null)
		{
			Check("dishwasher.refused", ok: false, "dish washer / plate not found");
			yield break;
		}
		Setup s = new Setup();
		yield return Prepare(s, washer, 0, dirty.ID);
		if (s.Appliance == Entity.Null || !Em.HasComponent<CItemProvider>(s.Appliance))
		{
			Check("dishwasher.refused", ok: false, "no provider on the dish washer");
			yield break;
		}
		CItemProvider provider = Em.GetComponentData<CItemProvider>(s.Appliance);
		provider.SetAsItem(plate.ID);
		provider.Available = 3;
		if (provider.Maximum > 0 && provider.Maximum < 4)
		{
			provider.Maximum = 4;
		}
		Em.SetComponentData(s.Appliance, provider);
		yield return new WaitForSecondsRealtime(0.3f);
		CItemProvider set = Em.GetComponentData<CItemProvider>(s.Appliance);
		Info("dish washer provider item=" + set.ProvidedItem + " available=" + set.Available + " max=" + set.Maximum + " slot=" + Em.HasComponent<CItemHolder>(s.Appliance));
		int before = ItemCount();
		int swaps = ItemSwapSystem.SwapCount;
		ItemSwapSystem.LastPress.Remove(Chef);
		yield return PressGrab();
		ItemSwapSystem.LastPress.TryGetValue(Chef, out ItemSwapSystem.Record r);
		CItemProvider after = Em.GetComponentData<CItemProvider>(s.Appliance);
		bool unchanged = Held(Chef) == s.Held && HeldBy(s.Held) == Chef && ItemCount() == before && after.ProvidedItem == set.ProvidedItem && after.Available == set.Available;
		Check("dishwasher.refused", unchanged && ItemSwapSystem.SwapCount == swaps && r.Outcome != ItemSwapSystem.Outcome.Swapped && r.Reason != null, "outcome=" + r.Outcome + " reason=" + (r.Reason ?? "-") + " items " + before + "->" + ItemCount() + " hand=" + ItemName(Held(Chef)) + " washer " + set.ProvidedItem + "x" + set.Available + "->" + after.ProvidedItem + "x" + after.Available);
		yield return SelfTest.Shot("swap-dishwasher");
	}

	/// <summary>Rack with an item in its slot and two more stored behind it: the slot item (the first) is swapped, the stored ones stay.</summary>
	private IEnumerator MultiItem(Item first, Item other, Item held)
	{
		Appliance rack = FindAppliance("Rack", "Storage Cupboard");
		Info("multi-item target=" + Name(rack));
		if (rack == null || other == null)
		{
			Check("multi.first-swapped", ok: false, "rack not found");
			yield break;
		}
		Setup s = new Setup();
		yield return Prepare(s, rack, first.ID, held.ID);
		if (s.Appliance == Entity.Null || !Em.HasComponent<CItemStorage>(s.Appliance) || !Em.HasComponent<CItemStored>(s.Appliance) || s.TargetItem == Entity.Null)
		{
			Check("multi.first-swapped", ok: false, "no slot / storage: " + (s.Appliance == Entity.Null ? "-" : string.Join(",", Components(s.Appliance))));
			yield break;
		}
		CItemStorage storage = Em.GetComponentData<CItemStorage>(s.Appliance);
		EntityContext ctx = new EntityContext(Em);
		List<Entity> stored = new List<Entity>();
		for (int i = 0; i < storage.Capacity; i++)
		{
			Entity e = Entity.Null;
			if (i != storage.ActiveIndex && stored.Count < 2)
			{
				e = ctx.CreateItem(other.ID);
				Em.AddComponentData(e, new CStoredBy
				{
					Storage = s.Appliance
				});
				stored.Add(e);
			}
			DynamicBuffer<CItemStored> buffer = Em.GetBuffer<CItemStored>(s.Appliance);
			buffer.Add(e);
		}
		yield return new WaitForSecondsRealtime(0.3f);
		int storedBefore = StoredCount(s.Appliance);
		Info("rack capacity=" + storage.Capacity + " active=" + storage.ActiveIndex + " stored=" + storedBefore + " slot=" + ItemName(Held(s.Appliance)));
		yield return PressAndCheck("multi.first-swapped", s, expectSwap: true, null);
		bool kept = stored.All(e => Em.Exists(e) && Em.HasComponent<CStoredBy>(e) && Em.GetComponentData<CStoredBy>(e).Storage == s.Appliance) && StoredCount(s.Appliance) == storedBefore;
		Check("multi.stored-items-stay", kept, "stored " + storedBefore + "->" + StoredCount(s.Appliance));
	}

	private int StoredCount(Entity e)
	{
		if (!Em.Exists(e) || !Em.HasComponent<CItemStored>(e))
		{
			return -1;
		}
		int n = 0;
		foreach (CItemStored s in Em.GetBuffer<CItemStored>(e))
		{
			if (s.StoredItem != Entity.Null && Em.Exists(s.StoredItem))
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>Chef carrying a full tray, counter with an item: no swap (the feature is off with a tray).</summary>
	private IEnumerator TrayCase(Item onCounter, Item onTray)
	{
		Item trayGdo = FindItem("Tray");
		Info("tray=" + Name(trayGdo));
		if (trayGdo == null)
		{
			Check("tray.no-swap", ok: false, "tray item not found");
			yield break;
		}
		Setup s = new Setup();
		yield return Prepare(s, Counter, onCounter.ID, 0);
		EntityContext ctx = new EntityContext(Em);
		Entity tray = ctx.CreateItem(trayGdo.ID);
		Em.SetComponentData(Chef, new CToolUser
		{
			CurrentTool = tray
		});
		ctx.Set(tray, new CToolInUse
		{
			User = Chef
		});
		ctx.Set(tray, default(CHeldBy));
		float until = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < until && !Em.HasComponent<CItemStored>(tray))
		{
			yield return null;
		}
		List<Entity> carried = new List<Entity>();
		if (Em.HasComponent<CItemStored>(tray))
		{
			int capacity = Em.GetComponentData<CItemStorage>(tray).Capacity;
			for (int i = 0; i < capacity; i++)
			{
				Entity e = ctx.CreateItem(onTray.ID);
				Em.AddComponentData(e, new CStoredBy
				{
					Storage = tray
				});
				Em.GetBuffer<CItemStored>(tray).Add(e);
				carried.Add(e);
			}
		}
		yield return new WaitForSecondsRealtime(0.4f);
		int before = ItemCount();
		int swaps = ItemSwapSystem.SwapCount;
		ItemSwapSystem.LastPress.Remove(Chef);
		yield return PressGrab();
		ItemSwapSystem.LastPress.TryGetValue(Chef, out ItemSwapSystem.Record r);
		bool unchanged = Held(s.Appliance) == s.TargetItem && HeldBy(s.TargetItem) == s.Appliance && StoredCount(tray) == carried.Count && carried.All(e => Em.Exists(e)) && ItemCount() == before;
		Check("tray.no-swap", carried.Count > 0 && unchanged && ItemSwapSystem.SwapCount == swaps && r.Outcome != ItemSwapSystem.Outcome.Swapped && r.Reason == "tray", "outcome=" + r.Outcome + " reason=" + (r.Reason ?? "-") + " tray items=" + StoredCount(tray) + "/" + carried.Count + " items " + before + "->" + ItemCount() + " slot=" + ItemName(Held(s.Appliance)) + " hand=" + ItemName(Held(Chef)));
		yield return SelfTest.Shot("swap-tray");
		// Put the tray away again (throw-away run, but later cases expect a free hand).
		Em.SetComponentData(Chef, default(CToolUser));
		foreach (Entity e in carried)
		{
			if (Em.Exists(e))
			{
				Em.DestroyEntity(e);
			}
		}
		if (Em.Exists(tray))
		{
			Em.DestroyEntity(tray);
		}
	}

	// ---------------- helpers ----------------

	private IEnumerator PressGrab()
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

	private void PointAt(Vector2Int t)
	{
		if (PointerOptions.TestFacing == false)
		{
			return;
		}
		LocalPointer.TestGround = new Vector3(t.x, 0f, t.y);
		LocalPointer.TestTop = LocalPointer.TestGround;
	}

	private void Face(Vector2Int t)
	{
		PlayerMovementComponent movement = LocalPlayers.Movement(View);
		Rigidbody body = FacingPatch.Body(movement);
		Transform root = FacingPatch.Root(movement);
		Vector3 from = LocalPlayers.Position(View);
		Vector3 dir = new Vector3(t.x - from.x, 0f, t.y - from.z);
		if (dir.sqrMagnitude < 1e-4f)
		{
			return;
		}
		Quaternion q = Quaternion.LookRotation(dir.normalized, Vector3.up);
		if (body != null)
		{
			body.rotation = q;
			body.angularVelocity = Vector3.zero;
		}
		if (root != null)
		{
			root.rotation = q;
		}
	}

	private void ClearHand()
	{
		Entity h = Held(Chef);
		if (h != Entity.Null)
		{
			Em.SetComponentData(Chef, default(CItemHolder));
			if (Em.Exists(h))
			{
				Em.DestroyEntity(h);
			}
		}
	}

	private CAttemptingInteraction Attempt() => Em.HasComponent<CAttemptingInteraction>(Chef) ? Em.GetComponentData<CAttemptingInteraction>(Chef) : default(CAttemptingInteraction);

	private Entity Held(Entity holder) => holder != Entity.Null && Em.Exists(holder) && Em.HasComponent<CItemHolder>(holder) ? Em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;

	private Entity HeldBy(Entity item) => item != Entity.Null && Em.Exists(item) && Em.HasComponent<CHeldBy>(item) ? Em.GetComponentData<CHeldBy>(item).Holder : Entity.Null;

	private int ItemCount() => ItemQuery.CalculateEntityCount();

	private string ItemName(Entity e)
	{
		if (e == Entity.Null || !Em.Exists(e) || !Em.HasComponent<CItem>(e))
		{
			return e == Entity.Null ? "-" : e.ToString();
		}
		int id = Em.GetComponentData<CItem>(e).ID;
		return GameData.Main.TryGet(id, out Item item) ? N(item) : id.ToString();
	}

	private IEnumerable<string> Components(Entity e)
	{
		using NativeArray<ComponentType> types = Em.GetComponentTypes(e);
		return types.Select(t => t.GetManagedType()?.Name ?? "?").ToList();
	}

	private Entity PlayerEntity()
	{
		using EntityQuery q = Em.CreateEntityQuery(typeof(CPlayer));
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			if (Em.GetComponentData<CPlayer>(e).ID == PlayerId)
			{
				return e;
			}
		}
		return Entity.Null;
	}

	private static Vector2Int Tile(Vector3 p) => PointerSelfTest.Tile(p);

	/// <summary>Free floor tiles (each with a free neighbour to stand on), nearest to the chef first.</summary>
	private void FindSpots(int wanted)
	{
		Spots.Clear();
		NextSpot = 0;
		Vector2Int c = Tile(LocalPlayers.Position(View));
		HashSet<Vector2Int> used = new HashSet<Vector2Int>();
		List<Vector2Int> candidates = new List<Vector2Int>();
		for (int dx = -12; dx <= 12; dx++)
		{
			for (int dz = -12; dz <= 12; dz++)
			{
				candidates.Add(new Vector2Int(c.x + dx, c.y + dz));
			}
		}
		foreach (Vector2Int t in candidates.OrderBy(t => (t - c).sqrMagnitude))
		{
			if (Spots.Count >= wanted)
			{
				break;
			}
			if (used.Contains(t) || !Floor(t))
			{
				continue;
			}
			foreach (Vector2Int d in new[] { Vector2Int.down, Vector2Int.up, Vector2Int.left, Vector2Int.right })
			{
				Vector2Int stand = t + d;
				if (!used.Contains(stand) && Floor(stand) && PointerReach.VanillaCanReach(Tiles, stand.x, stand.y, t.x, t.y))
				{
					Spots.Add((t, stand));
					// Keep a ring around each pair free so the chef always reaches its own spot.
					for (int ox = -1; ox <= 1; ox++)
					{
						for (int oz = -1; oz <= 1; oz++)
						{
							used.Add(t + new Vector2Int(ox, oz));
							used.Add(stand + new Vector2Int(ox, oz));
						}
					}
					break;
				}
			}
		}
	}

	private bool Floor(Vector2Int t)
	{
		return PointerSelfTest.Free(Tiles, t) && Tiles.IsSuitableEmptyTile(new IntVector3(t.x, 0, t.y), allow_oob: false, allow_outside: false, allow_features: false);
	}

	private static string Name(GameDataObject g) => g == null ? "-" : N(g) + "#" + g.ID;

	/// <summary>Unity object name (GDOs derive from Sirenix types this project does not reference).</summary>
	private static string N(object o) => (o as UnityEngine.Object)?.name;

	private static Appliance FindAppliance(params string[] names) => Find<Appliance>(names);

	private static Item FindItem(params string[] names) => Find<Item>(names);

	private static T Find<T>(string[] names) where T : GameDataObject
	{
		List<T> all = GameData.Main.Get<T>().ToList();
		foreach (string n in names)
		{
			T exact = all.FirstOrDefault(g => string.Equals(N(g), n, StringComparison.OrdinalIgnoreCase));
			if (exact != null)
			{
				return exact;
			}
		}
		return null;
	}

	private static Appliance FindApplianceWith<TProp>() where TProp : IApplianceProperty
	{
		return GameData.Main.Get<Appliance>().Where(a => a.Properties != null && a.Properties.Any(p => p is TProp)).OrderBy(a => a.Properties.Count).FirstOrDefault();
	}

	/// <summary>Appliances and items with their properties (reference for the cases; itemswap-gdo.txt).</summary>
	private static void Dump()
	{
		try
		{
			using StreamWriter w = new StreamWriter(Path.Combine(SelfTest.Folder, "itemswap-gdo.txt"), append: false);
			foreach (Appliance a in GameData.Main.Get<Appliance>().OrderBy(a => a.ID))
			{
				w.WriteLine("A\t" + a.ID + "\t" + N(a) + "\t" + string.Join(" ", (a.Properties ?? new List<IApplianceProperty>()).Select(Describe)) + "\tproc=" + string.Join(",", (a.Processes ?? new List<Appliance.ApplianceProcesses>()).Select(p => N(p.Process))));
			}
			foreach (Item i in GameData.Main.Get<Item>().OrderBy(i => i.ID))
			{
				w.WriteLine("I\t" + i.ID + "\t" + N(i) + "\t" + i.ItemCategory + "\t" + string.Join(" ", (i.Properties ?? new List<IItemProperty>()).Select(Describe)));
			}
		}
		catch (Exception ex)
		{
			Info("dump failed: " + ex.Message);
		}
	}

	private static string Describe(object p)
	{
		if (p == null)
		{
			return "null";
		}
		Type t = p.GetType();
		FieldInfo[] fields = t.GetFields(BindingFlags.Instance | BindingFlags.Public);
		if (fields.Length == 0 || fields.Length > 8)
		{
			return t.Name;
		}
		return t.Name + "{" + string.Join(",", fields.Select(f => f.Name + "=" + f.GetValue(p))) + "}";
	}
}
