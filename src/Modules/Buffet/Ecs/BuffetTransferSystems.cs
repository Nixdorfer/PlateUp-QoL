using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Buffet.Logic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Buffet.Ecs;

/// <summary>
/// R1 / R2 (design §2 K.2): a transfer onto a buffet counter is pruned when it carries a plate (clean or dirty) or plated food, when
/// a Buffet Counter (+ Heated) would get food that is not served in portions, or a Buffet Platter food that is. Players, grabbers
/// and conveyors all go through the same proposals, so one early-prune system covers them. Food already on a counter stays.
/// </summary>
[UpdateInGroup(typeof(ItemTransferEarlyPrune))]
public class QolBuffetPlacePrune : GameSystemBase, IModSystem
{
	private EntityQuery _proposals;

	/// <summary>Proposals pruned since the game started (self-test).</summary>
	public static int Pruned { get; private set; }

	/// <summary>Reason (L10n key) of the last prune (self-test).</summary>
	public static string LastReason { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_proposals = GetEntityQuery(typeof(CItemTransferProposal));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Buffet || _proposals.IsEmpty)
		{
			return;
		}
		using NativeArray<Entity> entities = _proposals.ToEntityArray(Allocator.Temp);
		using NativeArray<CItemTransferProposal> proposals = _proposals.ToComponentDataArray<CItemTransferProposal>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			CItemTransferProposal p = proposals[i];
			if (p.Status == ItemTransferStatus.Pruned || p.Destination == Entity.Null || !Has<CProvidesBuffet>(p.Destination))
			{
				continue;
			}
			string why = BuffetEcs.RefuseReason(EntityManager, p.Destination, p.ItemData);
			if (why == null)
			{
				continue;
			}
			p.Status = ItemTransferStatus.Pruned;
			p.PrunedBy = this;
			EntityManager.SetComponentData(entities[i], p);
			Pruned++;
			LastReason = why;
		}
	}
}

/// <summary>
/// After vanilla <see cref="TakeForCustomerOrders"/> (host, day): (1) for every customer whose next plated order still needs its
/// plate, a "take a plate" proposal from each usable plate stack of the customer's room (K-U3: same room, front tile in it and free,
/// a plate available) to the table, flagged like a vanilla buffet proposal (Buffet + OnlyOrderSatisfaction + member), so the
/// vanilla buffet walk (<c>HandleBuffetUsers</c>) sends the customer there once <see cref="QolBuffetPieceAccept"/> accepts it;
/// (2) for customers with a plated order, a portion of a pizza-like dish (split by copying) on a Buffet Counter without the player's
/// split progress vanilla requires (design K.5 risk: the copy split fallback). Nothing is proposed without a buffet in the restaurant.
/// </summary>
[UpdateInGroup(typeof(ItemTransferPropose))]
[UpdateAfter(typeof(TakeForCustomerOrders))]
public class QolBuffetPlateProposals : GameSystemBase, IModSystem
{
	private EntityQuery _buffets;

	private EntityQuery _stacks;

	private EntityQuery _tables;

	private readonly List<(Entity e, int room, int available)> _usable = new List<(Entity, int, int)>();

	private readonly List<Entity> _copyCounters = new List<Entity>();

	/// <summary>Plate proposals made since the game started (self-test).</summary>
	public static int PlateProposals { get; private set; }

	/// <summary>Copy-split proposals made since the game started (self-test).</summary>
	public static int CopyProposals { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_buffets = GetEntityQuery(typeof(CProvidesBuffet), typeof(CPosition));
		_stacks = GetEntityQuery(typeof(CAppliance), typeof(CItemProvider), typeof(CPosition));
		_tables = GetEntityQuery(typeof(CTableSet), typeof(COccupiedByGroup));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Buffet || _buffets.IsEmpty || _tables.IsEmpty)
		{
			return;
		}
		CollectStacks();
		CollectCopyCounters();
		EntityContext ctx = new EntityContext(EntityManager);
		using NativeArray<Entity> tables = _tables.ToEntityArray(Allocator.Temp);
		foreach (Entity table in tables)
		{
			Entity group = GetComponent<COccupiedByGroup>(table).Group;
			if (group == Entity.Null || !EntityManager.Exists(group) || !HasBuffer<CWaitingForItem>(group) || !HasBuffer<CGroupMember>(group))
			{
				continue;
			}
			int room = BuffetEcs.TablePosition(EntityManager, table, out Vector3 at) ? GetRoom(at) : 0;
			CWaitingForItem[] orders = GetBuffer<CWaitingForItem>(group).ToNativeArray(Allocator.Temp).ToArray();
			int members = GetBuffer<CGroupMember>(group).Length;
			for (int m = 0; m < members; m++)
			{
				bool needsPlate = false;
				bool holding = false;
				bool vanillaPiecemeal = false;
				foreach (CWaitingForItem o in orders)
				{
					if (o.MemberIndex != m || o.Satisfied)
					{
						continue;
					}
					vanillaPiecemeal |= BuffetEcs.IsVanillaPiecemeal(o.ItemID);
					PlatePhase phase = BuffetEcs.Phase(EntityManager, o);
					needsPlate |= phase == PlatePhase.NeedsPlate;
					holding |= phase == PlatePhase.Holding;
				}
				int member = m;
				// A plate proposal would also be taken by vanilla piecemeal acceptance for a piecemeal order whose next piece is a
				// plate (it does not look at K-U5): no plate trips for such a member until that order is done.
				if (needsPlate && !holding && !vanillaPiecemeal)
				{
					foreach ((Entity stack, int stackRoom, int _) in _usable)
					{
						if (stackRoom != room)
						{
							continue;
						}
						TakeFromProvider.CreateProposal(typeof(TakeFromProvider), ctx, stack, table, TransferFlags.OnlyOrderSatisfaction | TransferFlags.Buffet, default(Entity), delegate(Entity prop)
						{
							ctx.Set(prop, new CProposalForMember { MemberIndex = member });
						});
						PlateProposals++;
					}
				}
				if (holding || needsPlate)
				{
					foreach (Entity counter in _copyCounters)
					{
						ProposeCopySplit(ctx, counter, table, member);
					}
				}
			}
		}
	}

	/// <summary>Plate stacks a customer may use now (K-U3): whitelisted, front tile in the stack's room, free and reachable, a plate left.</summary>
	private void CollectStacks()
	{
		_usable.Clear();
		bool selfCleaning = BuffetSettings.SelfCleaningOn;
		using NativeArray<Entity> entities = _stacks.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (!BuffetEcs.IsStack(EntityManager, e, selfCleaning) || Has<CPreventUse>(e) || Has<CPreventItemTransfer>(e) || Has<CHeldAppliance>(e))
			{
				continue;
			}
			CPosition pos = GetComponent<CPosition>(e);
			CItemProvider provider = GetComponent<CItemProvider>(e);
			Vector3 front = pos.ForwardPosition;
			int room = GetRoom(pos.Position);
			bool ok = BuffetRules.StackUsable(room, GetRoom(front), room, FrontFree(front), CanReach(pos.Position, front), provider.Available);
			if (ok)
			{
				_usable.Add((e, room, provider.Available));
			}
		}
	}

	/// <summary>As vanilla MarkPathableHostStands: the tile ahead has no appliance (chairs, letters, blueprints, binned ones do not count).</summary>
	private bool FrontFree(Vector3 front)
	{
		Entity occupant = GetOccupant(front);
		return !(occupant != Entity.Null && Has<CAppliance>(occupant) && !Has<CApplianceChair>(occupant) && !Has<CApplianceGhostChair>(occupant) && !Has<CLetter>(occupant)
			&& !Has<CApplianceBlueprint>(occupant) && !Has<CDestroyApplianceAtDay>(occupant));
	}

	private void CollectCopyCounters()
	{
		_copyCounters.Clear();
		using NativeArray<Entity> entities = _buffets.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (!Has<CItemHolder>(e) || !Has<CPathable>(e) || !Has<CEmptyAhead>(e))
			{
				continue;
			}
			Entity held = GetComponent<CItemHolder>(e).HeldItem;
			if (held == Entity.Null || !EntityManager.Exists(held) || !Has<CSplittableItem>(held) || !Has<CItem>(held))
			{
				continue;
			}
			CSplittableItem split = GetComponent<CSplittableItem>(held);
			if (split.CopySplit && split.RemainingCount > 0 && split.SubItem != 0 && !split.PreventExplicitSplit)
			{
				_copyCounters.Add(e);
			}
		}
	}

	/// <summary>Vanilla TakeFromCopySplit.CreateProposal without the split progress (the counter's portion keeps the dish's components).</summary>
	private void ProposeCopySplit(EntityContext ctx, Entity counter, Entity table, int member)
	{
		Entity held = GetComponent<CItemHolder>(counter).HeldItem;
		if (held == Entity.Null || !EntityManager.Exists(held))
		{
			return;
		}
		CSplittableItem split = GetComponent<CSplittableItem>(held);
		CItem item = GetComponent<CItem>(held);
		Entity portion = ctx.CreateItemGroup(split.SubItem, item.Items);
		Entity prop = TransferProposalSystem.CreateProposal(ctx, typeof(TakeFromCopySplit), portion, counter, table, TransferFlags.OnlyOrderSatisfaction | TransferFlags.Buffet | TransferFlags.Holder | TransferFlags.Split, split.RefuseSplitWith);
		if (prop == Entity.Null)
		{
			ctx.Destroy(portion);
			return;
		}
		ctx.Set(prop, new CProposalForMember { MemberIndex = member });
		CopyProposals++;
	}
}

/// <summary>
/// The customer's plated-order walk (host; K-U2, K-U5, K-U6), accepted like vanilla piecemeal orders so the vanilla buffet walk,
/// patience bonus, sharing, money and dirty plates all apply:
/// <list type="number">
/// <item>Plate: a customer whose next plated order still needs its plate may fetch one only when the buffets offer everything else of
/// that order right now (after what customers already holding a plate need, <see cref="BuffetRules.PlanPlates"/>): partial acceptance
/// of a plate-stack proposal → the plate leaves the order item.</item>
/// <item>Pieces: a customer holding a plate takes the main portion first, then each extra (sauce, stuffing…), from any buffet counter
/// (partial acceptances); the last piece completes the order (<c>COrderAcceptance</c>, delivered item = the plated dish, so vanilla
/// AddDirtItems leaves its dirty plate on the table).</item>
/// <item>Food gone: nothing is accepted, vanilla HandleInvalidBuffetUsers sends the customer back to the seat with the plate after 5 s;
/// when the food is back the walk goes on without a new plate.</item>
/// </list>
/// Orders without a plate (soup, sides, desserts) stay vanilla (<c>AcceptIntoOrderSatisfaction</c>).
/// </summary>
[UpdateInGroup(typeof(ItemTransferAccept))]
public class QolBuffetPieceAccept : TransferAcceptSystem, IModSystem
{
	private sealed class MemberWork
	{
		public int Index;

		public int Order = -1;

		public PlatePhase Phase;

		public int[] Remaining;

		public HashSet<int> Mandatory;

		public readonly List<(Entity e, CItemTransferProposal p)> Buffets = new List<(Entity, CItemTransferProposal)>();

		public readonly List<(Entity e, CItemTransferProposal p)> Stacks = new List<(Entity, CItemTransferProposal)>();

		public bool Walking;
	}

	private EntityQuery _proposals;

	private EntityQuery _buffets;

	/// <summary>Plates taken by customers since the game started (self-test).</summary>
	public static int PlatesTaken { get; private set; }

	/// <summary>Buffet pieces taken onto a held plate (partial) since the game started (self-test).</summary>
	public static int PiecesTaken { get; private set; }

	/// <summary>Plated orders completed at a buffet since the game started (self-test).</summary>
	public static int Completed { get; private set; }

	/// <summary>Diagnostics of the last update with buffet proposals (self-test FAIL details): buffet / stack proposals seen for
	/// plated members, plate candidates, members allowed a plate, plate acceptances made.</summary>
	public static int DiagBuffetProposals, DiagStackProposals, DiagCandidates, DiagAllowed, DiagPlateAccepts, DiagUpdates, DiagWithProposals;

	protected override void Initialise()
	{
		base.Initialise();
		_proposals = GetEntityQuery(typeof(CItemTransferProposal), typeof(CProposalForMember));
		_buffets = GetEntityQuery(typeof(CProvidesBuffet));
	}

	protected override void OnUpdate()
	{
		DiagUpdates++;
		if (!QolGate.Buffet || _buffets.IsEmpty || _proposals.IsEmpty)
		{
			return;
		}
		DiagWithProposals++;
		Core.QolTransferRegistry.Ensure(this);
		bool selfCleaning = BuffetSettings.SelfCleaningOn;
		Dictionary<Entity, List<(Entity e, CItemTransferProposal p)>> byTable = new Dictionary<Entity, List<(Entity, CItemTransferProposal)>>();
		using (NativeArray<Entity> entities = _proposals.ToEntityArray(Allocator.Temp))
		using (NativeArray<CItemTransferProposal> proposals = _proposals.ToComponentDataArray<CItemTransferProposal>(Allocator.Temp))
		{
			for (int i = 0; i < entities.Length; i++)
			{
				CItemTransferProposal p = proposals[i];
				if (p.Status == ItemTransferStatus.Pruned || (p.Flags & TransferFlags.Buffet) == 0)
				{
					continue;
				}
				Entity table = BuffetEcs.TableSetOf(EntityManager, p.Destination);
				if (table == Entity.Null)
				{
					continue;
				}
				if (!byTable.TryGetValue(table, out List<(Entity, CItemTransferProposal)> list))
				{
					list = new List<(Entity, CItemTransferProposal)>();
					byTable[table] = list;
				}
				list.Add((entities[i], p));
			}
		}
		if (byTable.Count == 0)
		{
			return;
		}
		Dictionary<long, int> units = new Dictionary<long, int>();
		Dictionary<int, int> plates = new Dictionary<int, int>();
		HashSet<Entity> stacksCounted = new HashSet<Entity>();
		List<PlateCandidate> candidates = new List<PlateCandidate>();
		Dictionary<long, (Entity group, Entity table, MemberWork work)> byKey = new Dictionary<long, (Entity, Entity, MemberWork)>();
		EntityContext ctx = new EntityContext(EntityManager);
		foreach (KeyValuePair<Entity, List<(Entity e, CItemTransferProposal p)>> kv in byTable)
		{
			Entity table = kv.Key;
			if (!Require(table, out COccupiedByGroup occ) || occ.Group == Entity.Null || !EntityManager.Exists(occ.Group) || !HasBuffer<CWaitingForItem>(occ.Group) || !HasBuffer<CGroupMember>(occ.Group))
			{
				continue;
			}
			Entity group = occ.Group;
			CWaitingForItem[] orders = GetBuffer<CWaitingForItem>(group).ToNativeArray(Allocator.Temp).ToArray();
			CGroupMember[] members = GetBuffer<CGroupMember>(group).ToNativeArray(Allocator.Temp).ToArray();
			int room = BuffetEcs.TablePosition(EntityManager, table, out Vector3 at) ? GetRoom(at) : 0;
			Dictionary<int, MemberWork> work = new Dictionary<int, MemberWork>();
			foreach ((Entity e, CItemTransferProposal p) in kv.Value)
			{
				int m = GetComponent<CProposalForMember>(e).MemberIndex;
				if (m < 0 || m >= members.Length)
				{
					continue;
				}
				if (!work.TryGetValue(m, out MemberWork w))
				{
					w = NewWork(m, orders, members[m].Customer);
					work[m] = w;
				}
				if (w.Order < 0)
				{
					continue;
				}
				if (Has<CProvidesBuffet>(p.Source))
				{
					if (BuffetEcs.IsWholeSplittable(EntityManager, p.Item))
					{
						// Vanilla TakeFromHolder offers the whole dish of a Buffet Counter too (a whole pizza has the components of
						// its slice): never a piece of one order, as vanilla AcceptIntoOrderSatisfaction (portions come as split proposals).
						continue;
					}
					w.Buffets.Add((e, p));
					long src = p.Source.Index;
					if (!units.ContainsKey(src))
					{
						units[src] = BuffetEcs.Units(EntityManager, p.Source);
					}
				}
				else if (BuffetEcs.IsStack(EntityManager, p.Source, selfCleaning))
				{
					w.Stacks.Add((e, p));
					if (stacksCounted.Add(p.Source))
					{
						int stackRoom = Require(p.Source, out CPosition sp) ? GetRoom(sp.Position) : 0;
						plates[stackRoom] = (plates.TryGetValue(stackRoom, out int n) ? n : 0) + GetComponent<CItemProvider>(p.Source).Available;
					}
				}
			}
			foreach (MemberWork w in work.Values)
			{
				if (w.Order < 0)
				{
					continue;
				}
				long key = BuffetRules.MemberKey(group.Index, w.Index);
				byKey[key] = (group, table, w);
				if (w.Phase == PlatePhase.Holding)
				{
					PlateCandidate holder = new PlateCandidate { Key = key, Room = room, Needs = w.Remaining, Holding = true };
					foreach ((Entity e, CItemTransferProposal p) in w.Buffets)
					{
						int[] gives = BuffetRules.Contribution(p.ItemData.ID, BuffetEcs.Arr(p.ItemData.Items), w.Remaining);
						if (gives != null)
						{
							holder.Offers.Add(new BuffetOffer(p.Source.Index, gives));
						}
						if (BuffetRules.AcceptsPiece(w.Remaining, gives, w.Mandatory))
						{
							AcceptPiece(ctx, e, p, group, table, w, orders[w.Order], gives);
						}
					}
					candidates.Add(holder);
				}
				else if (w.Phase == PlatePhase.NeedsPlate)
				{
					int[] needs = BuffetRules.NeedsWithoutPlate(w.Remaining);
					PlateCandidate c = new PlateCandidate { Key = key, Room = room, Needs = needs, Walking = w.Walking };
					foreach ((Entity _, CItemTransferProposal p) in w.Buffets)
					{
						int[] gives = BuffetRules.Contribution(p.ItemData.ID, BuffetEcs.Arr(p.ItemData.Items), needs);
						if (gives != null)
						{
							c.Offers.Add(new BuffetOffer(p.Source.Index, gives));
						}
					}
					candidates.Add(c);
				}
			}
		}
		HashSet<long> allowed = BuffetRules.PlanPlates(candidates, units, plates);
		DiagBuffetProposals = byKey.Values.Sum(t => t.work.Buffets.Count);
		DiagStackProposals = byKey.Values.Sum(t => t.work.Stacks.Count);
		DiagCandidates = candidates.Count;
		DiagAllowed = allowed.Count;
		foreach (long key in allowed)
		{
			if (!byKey.TryGetValue(key, out (Entity group, Entity table, MemberWork work) t))
			{
				continue;
			}
			foreach ((Entity e, CItemTransferProposal p) in t.work.Stacks)
			{
				AcceptPartial(ctx, e, p, t.group, t.work, BuffetRules.Plate);
				DiagPlateAccepts++;
			}
		}
	}

	/// <summary>The member's first unsatisfied plated order: one being walked (plate held) wins over one that still needs its plate.</summary>
	private MemberWork NewWork(int member, CWaitingForItem[] orders, Entity customer)
	{
		MemberWork w = new MemberWork { Index = member };
		int needs = -1;
		for (int i = 0; i < orders.Length; i++)
		{
			CWaitingForItem o = orders[i];
			if (o.MemberIndex != member || o.Satisfied)
			{
				continue;
			}
			PlatePhase phase = BuffetEcs.Phase(EntityManager, o);
			if (phase == PlatePhase.Holding)
			{
				w.Order = i;
				w.Phase = phase;
				break;
			}
			if (phase == PlatePhase.NeedsPlate && needs < 0)
			{
				needs = i;
			}
		}
		if (w.Order < 0 && needs >= 0)
		{
			w.Order = needs;
			w.Phase = PlatePhase.NeedsPlate;
		}
		if (w.Order >= 0)
		{
			BuffetEcs.OrderLists(EntityManager, orders[w.Order].Item, out _, out int[] current, out _);
			w.Remaining = current;
			w.Mandatory = BuffetEcs.MandatoryOf(orders[w.Order].ItemID);
		}
		if (customer != Entity.Null && Require(customer, out CGoingToBuffet going) && going.Buffet != Entity.Null && BuffetEcs.IsStack(EntityManager, going.Buffet, selfCleaning: true))
		{
			w.Walking = true;
		}
		return w;
	}

	private void AcceptPiece(EntityContext ctx, Entity proposal, CItemTransferProposal p, Entity group, Entity table, MemberWork w, CWaitingForItem order, int[] gives)
	{
		if (BuffetRules.Strip(w.Remaining, gives).Count > 0)
		{
			AcceptPartial(ctx, proposal, p, group, w, gives[0]);
			return;
		}
		Data.TryGet<Item>(order.ItemID, out Item dish, warn_if_fail: false);
		int sharers = Mathf.Max(dish != null ? dish.MaxOrderSharers : 0, GetOrDefault<CCustomerSettings>(group).Ordering.MinimumShare);
		Entity acc = Accept(ctx, proposal, TransferFlags.OrderSatisfaction);
		ctx.Set(acc, new COrderAcceptance
		{
			OrderIndex = w.Order,
			MemberIndex = w.Index,
			MaxSharers = sharers,
			DeliveredItem = order.ItemID,
			CreditDish = dish != null && dish.CreditSourceDish != null ? dish.CreditSourceDish.ID : order.SourceMenuItem,
			Group = group,
			TableSet = table,
			ProvidedSide = 0,
			AlwaysSatisfyAnything = false,
			Source = p.Source,
			Leftovers = default(Entity),
			IsSide = order.IsSide,
			OrderedItem = GetOrDefault<CItem>(order.Item)
		});
		ctx.Set(acc, new CTransferRequiresUnblockedEntity { Entity = group });
	}

	private void AcceptPartial(EntityContext ctx, Entity proposal, CItemTransferProposal p, Entity group, MemberWork w, int served)
	{
		Entity acc = Accept(ctx, proposal, TransferFlags.OrderSatisfaction | TransferFlags.PartialSatisfaction);
		ctx.Set(acc, new CPartialOrderAcceptance
		{
			OrderIndex = w.Order,
			MemberIndex = w.Index,
			Group = group,
			Source = p.Source,
			MaxSharers = 0,
			ComponentServed = served
		});
		ctx.Set(acc, new CTransferRequiresUnblockedEntity { Entity = group });
	}

	public override void AcceptTransfer(Entity proposal, Entity acceptance, EntityContext ctx, out Entity return_item)
	{
		return_item = default(Entity);
		if (!Require(proposal, out CItemTransferProposal p))
		{
			return;
		}
		if (Require(acceptance, out CPartialOrderAcceptance part))
		{
			TakePiece(ctx, p, part);
			return;
		}
		if (!Require(acceptance, out COrderAcceptance done) || !RequireBuffer(done.Group, out DynamicBuffer<CWaitingForItem> orders) || done.OrderIndex < 0 || done.OrderIndex >= orders.Length)
		{
			DestroyItem(ctx, p);
			return;
		}
		CWaitingForItem order = orders[done.OrderIndex];
		order.Satisfied = true;
		orders[done.OrderIndex] = order;
		if (Require(order.Item, out COriginalOrderBeforePiecemeal original) && Require(order.Item, out CItem item))
		{
			item.Items = original.OriginalItems;
			ctx.Set(order.Item, item);
			done.OrderedItem = new CItem { ID = original.ItemID, Items = original.OriginalItems };
			ctx.Set(acceptance, done);
		}
		DestroyItem(ctx, p);
		Completed++;
	}

	/// <summary>Takes the plate / piece off the order item (vanilla piecemeal bookkeeping) and destroys the transferred item.</summary>
	private void TakePiece(EntityContext ctx, CItemTransferProposal p, CPartialOrderAcceptance part)
	{
		Entity orderItem = Entity.Null;
		if (RequireBuffer(part.Group, out DynamicBuffer<CWaitingForItem> orders) && part.OrderIndex >= 0 && part.OrderIndex < orders.Length)
		{
			orderItem = orders[part.OrderIndex].Item;
		}
		if (orderItem != Entity.Null && Require(orderItem, out CItem current))
		{
			int[] remaining = BuffetEcs.Arr(current.Items);
			int[] gives = BuffetRules.Contribution(p.ItemData.ID, BuffetEcs.Arr(p.ItemData.Items), remaining) ?? new int[0];
			if (!Has<COriginalOrderBeforePiecemeal>(orderItem))
			{
				ctx.Set(orderItem, new COriginalOrderBeforePiecemeal { ItemID = current.ID, OriginalItems = current.Items });
			}
			foreach (int g in gives)
			{
				current.Items = current.Items.Without(g, 1);
			}
			ctx.Set(orderItem, current);
			if (p.ItemData.ID == BuffetRules.Plate)
			{
				PlatesTaken++;
			}
			else
			{
				PiecesTaken++;
			}
		}
		DestroyItem(ctx, p);
	}

	private void DestroyItem(EntityContext ctx, CItemTransferProposal p)
	{
		if (p.Item != Entity.Null && EntityManager.Exists(p.Item))
		{
			ctx.Destroy(p.Item);
		}
	}
}
