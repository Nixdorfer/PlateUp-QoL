using System;
using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder.ItemSwap;

/// <summary>
/// Host: grab with an item in the hand at a target that holds an item, where the game did nothing,
/// swaps the two items. Runs at the end of the vanilla <c>InteractionGroup</c> (after the post-interaction
/// command buffer), so every vanilla interaction of the frame (pick up, put down, merge, providers,
/// processes, any mod's interaction) has already had its chance: the swap is the lowest-priority outcome.
///
/// The swap reuses the game's own transfer systems, never its own acceptance rules:
/// 1. "Take" check: the hand is emptied for a moment and a vanilla <c>TakeFromHolder</c> proposal
///    target -> chef is judged by the real prune / accept / late-prune systems (locks, automations,
///    "prevent taking", filters), then discarded.
/// 2. "Put down": the target's item is lifted out of the slot for a moment and a vanilla proposal
///    chef -> target is judged by the same systems (dish-specific holders, filters, processes, mixers ...).
///    Refused -> the item goes straight back, nothing changed. Accepted -> the real resolve / post-resolve
///    systems carry it out (sounds, process start, grabber setup ...) and the lifted item goes into the
///    now empty hand exactly the way vanilla <c>AcceptIntoHolder</c> does (CHeldBy + CItemHolder).
/// All of it happens inside this one system update: no frame ever sees a half swap, and nothing is
/// created or destroyed (the two item entities only change holders).
///
/// "First item" = the item in the target's slot (<c>CItemHolder</c>), the one shown on top / in front; a plate
/// with food on it is one item. Storage behind the slot (rack, storage cupboard) stays as it is. Stacks (slot +
/// same-kind items that move up when the slot empties) with items behind the slot are refused. Providers
/// without a slot (dish washer, prep stations, plate / ingredient sources: items made on demand) have no item
/// to take, buffets and customer tables are never swap targets.
/// On look frames (no button) a feasible swap only marks the attempt "possible", like vanilla does for
/// any possible grab, so pointer targeting and highlights keep the target.
/// </summary>
[UpdateInGroup(typeof(InteractionGroup), OrderLast = true)]
[UpdateAfter(typeof(PostInteractionBarrier))]
public class ItemSwapSystem : GenericSystemBase, IModSystem
{
	public enum Outcome
	{
		None,
		Swapped,
		Possible,
		Refused,
		Skipped
	}

	/// <summary>Last evaluated attempt per chef (self-test / debugging).</summary>
	public struct Record
	{
		public Outcome Outcome;

		public string Reason;

		public Entity Target;

		public Entity Held;

		public Entity TargetItem;

		public int Frame;
	}

	public static readonly Dictionary<Entity, Record> LastPress = new Dictionary<Entity, Record>();

	/// <summary>Swaps performed since start (self-test).</summary>
	public static int SwapCount;

	/// <summary>Diagnostics: grab presses evaluated (every outcome) and the last few as text.</summary>
	public static int PressCount;

	public static readonly List<string> History = new List<string>();

	private struct LookCache
	{
		public Entity Target;

		public Entity Held;

		public Entity Item;

		public bool Feasible;

		public int Frame;
	}

	private readonly Dictionary<Entity, LookCache> Looks = new Dictionary<Entity, LookCache>();

	private EntityQuery Chefs;

	private EntityQuery Proposals;

	private EntityQuery Accepts;

	private HashSet<int> NonSlotHashes;

	private static bool LoggedError;

	protected override void Initialise()
	{
		base.Initialise();
		Chefs = GetEntityQuery(new QueryHelper().All(typeof(CPlayer), typeof(CAttemptingInteraction), typeof(CItemHolder)));
		Proposals = GetEntityQuery(typeof(CItemTransferProposal));
		Accepts = GetEntityQuery(typeof(CItemTransferAccept));
		NonSlotHashes = new HashSet<int>();
		foreach (string name in ItemSwapRules.NonSlotAcceptors)
		{
			// SystemReference hashes a system by its type name.
			NonSlotHashes.Add(name.GetHashCode());
		}
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		try
		{
			if (Chefs.IsEmpty)
			{
				return;
			}
			bool paused = HasSingleton<SGameTime>() && base.Time.IsPaused;
			using NativeArray<Entity> chefs = Chefs.ToEntityArray(Allocator.Temp);
			foreach (Entity chef in chefs)
			{
				try
				{
					// Each player's own option (clients send theirs, see ItemSwapSettings).
					bool on = ItemSwapSettings.EnabledFor(base.EntityManager.GetComponentData<CPlayer>(chef).ID);
					Evaluate(chef, on, paused);
				}
				catch (Exception ex)
				{
					if (!LoggedError)
					{
						LoggedError = true;
						Debug.LogError("[FreeBuild] Item swap failed: " + ex);
					}
				}
			}
		}
		finally
		{
			// What the transfer pipeline did this frame (incl. this update's swaps) is only for this frame.
			ItemSwapTransferWatch.Clear();
		}
	}

	private void Evaluate(Entity chef, bool on, bool paused)
	{
		EntityManager em = base.EntityManager;
		CAttemptingInteraction attempt = em.GetComponentData<CAttemptingInteraction>(chef);
		bool press = attempt.Type == InteractionType.Grab && !attempt.IsHeld;
		bool look = attempt.Type == InteractionType.Look;
		if (!press && !look)
		{
			return;
		}
		if (look && attempt.Result != InteractionResult.None)
		{
			return;
		}
		Entity held = em.GetComponentData<CItemHolder>(chef).HeldItem;
		Entity target = attempt.Target;
		Entity item = Entity.Null;
		SwapFacts f = new SwapFacts
		{
			FeatureOn = on,
			GrabPress = press,
			Look = look,
			Paused = paused,
			ItemsMode = attempt.Mode == InteractionMode.Items,
			TransferOnly = attempt.TransferOnly,
			VanillaPerformed = attempt.Result == InteractionResult.Performed,
			IsPlayer = !Has<CAutomatedInteractor>(chef),
			LostConflict = ItemSwapTransferWatch.Conflicted.Contains(chef),
			TouchedThisFrame = (target != Entity.Null && ItemSwapTransferWatch.Touched.Contains(target)) || ItemSwapTransferWatch.Touched.Contains(chef),
			HoldsItem = held != Entity.Null && em.Exists(held) && Has<CItem>(held),
			HasTarget = target != Entity.Null && em.Exists(target)
		};
		if (Require(chef, out CToolUser tools) && tools.CurrentTool != Entity.Null && em.Exists(tools.CurrentTool) && Has<CToolStorage>(tools.CurrentTool))
		{
			f.TrayEquipped = true;
		}
		if (f.HoldsItem)
		{
			f.HeldIsTool = Has<CEquippableTool>(held) || Has<CToolStorage>(held);
		}
		if (f.HasTarget)
		{
			f.TargetIsPlayer = Has<CPlayer>(target) || target == chef;
			f.TargetIsTable = Has<CApplianceTable>(target) || Has<CPartOfTableSet>(target) || HasBuffer<CTablePlace>(target);
			f.TargetIsBuffet = Has<CProvidesBuffet>(target);
			f.TargetBlocked = Has<CPreventItemTransfer>(target) || Has<CPreventUse>(target) || Has<CIsOnFire>(target) || Has<CCrateInbox>(target) || (Require(target, out CItemHolderPreventTransfer pt) && (pt.PreventTakingFrom || pt.PreventInsertingInto));
			f.TargetHasSlot = Require(target, out CItemHolder slot);
			if (f.TargetHasSlot && slot.HeldItem != Entity.Null && em.Exists(slot.HeldItem) && Has<CItem>(slot.HeldItem))
			{
				item = slot.HeldItem;
				f.TargetHoldsItem = item != held;
				f.TargetItemIsTool = Has<CEquippableTool>(item) || Has<CToolStorage>(item);
			}
			if (Require(target, out CItemStorage storage) && storage.IsStack && RequireBuffer(target, out DynamicBuffer<CItemStored> stored))
			{
				foreach (CItemStored s in stored)
				{
					if (s.StoredItem != Entity.Null && em.Exists(s.StoredItem))
					{
						f.TargetStoresMore = true;
						break;
					}
				}
			}
		}
		// Conveniences "put it back" (WP05): a portion that goes back into its source is never swapped.
		f.CanPutBack = f.HoldsItem && f.HasTarget && global::PlateUpQoL.Extras.Ecs.PutBackGame.CanPutBack(em, chef, target);
		string reason = ItemSwapRules.Precheck(f);
		if (reason == "target blocked")
		{
			reason += " (" + (Has<CPreventItemTransfer>(target) ? "CPreventItemTransfer " : "") + (Has<CPreventUse>(target) ? "CPreventUse " : "") + (Has<CIsOnFire>(target) ? "CIsOnFire " : "") + (Has<CCrateInbox>(target) ? "CCrateInbox " : "") + (Has<CItemHolderPreventTransfer>(target) ? "CItemHolderPreventTransfer" : "") + ")";
		}
		if (reason != null)
		{
			if (press)
			{
				Note(chef, Outcome.Skipped, reason, target, held, item);
			}
			return;
		}
		if (look)
		{
			int frame = UnityEngine.Time.frameCount;
			if (!Looks.TryGetValue(chef, out LookCache c) || c.Target != target || c.Held != held || c.Item != item || frame - c.Frame >= ItemSwapRules.LookRecheckFrames || frame < c.Frame)
			{
				c = new LookCache
				{
					Target = target,
					Held = held,
					Item = item,
					Feasible = Transact(chef, held, target, item, commit: false, out _),
					Frame = frame
				};
				Looks[chef] = c;
			}
			if (c.Feasible)
			{
				attempt = em.GetComponentData<CAttemptingInteraction>(chef);
				attempt.Result = InteractionResult.Possible;
				em.SetComponentData(chef, attempt);
			}
			return;
		}
		Looks.Remove(chef);
		bool swapped = Transact(chef, held, target, item, commit: true, out string why);
		Note(chef, swapped ? Outcome.Swapped : Outcome.Refused, why, target, held, item);
		if (swapped)
		{
			SwapCount++;
		}
	}

	private static void Note(Entity chef, Outcome outcome, string reason, Entity target, Entity held, Entity item)
	{
		PressCount++;
		History.Add("f" + UnityEngine.Time.frameCount + " " + outcome + " (" + (reason ?? "-") + ") target=" + target + " held=" + held + " item=" + item);
		if (History.Count > 8)
		{
			History.RemoveAt(0);
		}
		LastPress[chef] = new Record
		{
			Outcome = outcome,
			Reason = reason,
			Target = target,
			Held = held,
			TargetItem = item,
			Frame = UnityEngine.Time.frameCount
		};
	}

	/// <summary>
	/// The swap as one transaction (see the class comment). <paramref name="commit"/> = false only judges it
	/// (look frames). Every temporary change is undone in <c>finally</c>, also after an exception.
	/// </summary>
	private bool Transact(Entity chef, Entity held, Entity target, Entity item, bool commit, out string why)
	{
		why = null;
		EntityManager em = base.EntityManager;
		World world = base.World;
		ComponentSystemGroup early = world.GetExistingSystem<ItemTransferEarlyPrune>();
		ComponentSystemGroup accept = world.GetExistingSystem<ItemTransferAccept>();
		ComponentSystemGroup late = world.GetExistingSystem<ItemTransferLatePrune>();
		ComponentSystemGroup resolve = world.GetExistingSystem<ItemTransferResolve>();
		ComponentSystemGroup post = world.GetExistingSystem<ItemTransferPostResolve>();
		TakeFromHolder taker = world.GetExistingSystem<TakeFromHolder>();
		if (early == null || accept == null || late == null || resolve == null || post == null || taker == null)
		{
			why = "transfer systems missing";
			return false;
		}
		if (!Proposals.IsEmpty || !Accepts.IsEmpty)
		{
			why = "transfers pending";
			return false;
		}
		CAttemptingInteraction original = em.GetComponentData<CAttemptingInteraction>(chef);
		// Judge it as a press (PruneByInteraction keeps grab proposals only on grab presses).
		CAttemptingInteraction asPress = original;
		asPress.Type = InteractionType.Grab;
		asPress.IsHeld = false;
		asPress.Result = InteractionResult.None;
		EntityContext ctx = new EntityContext(em);
		bool handEmptied = false;
		bool itemLifted = false;
		bool swapped = false;
		try
		{
			em.SetComponentData(chef, asPress);
			// 1. Would the game let this chef take the target's item with an empty hand?
			ctx.Set(chef, default(CItemHolder));
			handEmptied = true;
			Entity take = Propose(taker, ctx, target, chef, chef, TransferFlags.Interaction);
			string takeWhy = "no take proposal";
			bool takeOk = take != Entity.Null && Judge(early, accept, late, take, out takeWhy);
			Tidy(ctx);
			ctx.Set(chef, new CItemHolder
			{
				HeldItem = held
			});
			handEmptied = false;
			if (!takeOk)
			{
				why = "take refused (" + takeWhy + ")";
				return false;
			}
			em.SetComponentData(chef, asPress);
			// 2. Would the game let the chef put the hand item into the target once its item is out?
			ctx.Set(target, default(CItemHolder));
			ctx.Set(item, default(CHeldBy));
			itemLifted = true;
			Entity place = Propose(taker, ctx, chef, target, chef, TransferFlags.Interaction | TransferFlags.Drop);
			if (place == Entity.Null)
			{
				why = "no put-down proposal";
				return false;
			}
			if (!Judge(early, accept, late, place, out string placeWhy))
			{
				why = "put down refused (" + placeWhy + ")";
				return false;
			}
			string other = NonSlotAcceptor(place);
			if (other != null)
			{
				why = "put down would not go into the slot (" + other + ")";
				return false;
			}
			if (!commit)
			{
				return true;
			}
			// 3. Carry it out with the game's own resolver, then hand over the lifted item.
			resolve.Update();
			bool resolved = em.Exists(place) && em.GetComponentData<CItemTransferProposal>(place).Status == ItemTransferStatus.Resolved;
			Entity hand = em.GetComponentData<CItemHolder>(chef).HeldItem;
			if (resolved && hand == Entity.Null)
			{
				ctx.Set(item, new CHeldBy
				{
					Holder = chef
				});
				ctx.Set(chef, new CItemHolder
				{
					HeldItem = item
				});
				itemLifted = false;
				swapped = true;
				CSoundEvent.Create(em, KitchenData.SoundEvent.PlayerItemPickUp);
			}
			else
			{
				why = resolved ? "hand not empty after put down" : "put down not resolved";
			}
			post.Update();
			return swapped;
		}
		finally
		{
			if (handEmptied)
			{
				ctx.Set(chef, new CItemHolder
				{
					HeldItem = held
				});
			}
			if (itemLifted)
			{
				if (em.Exists(target) && em.GetComponentData<CItemHolder>(target).HeldItem == Entity.Null)
				{
					ctx.Set(item, new CHeldBy
					{
						Holder = target
					});
					ctx.Set(target, new CItemHolder
					{
						HeldItem = item
					});
				}
				else
				{
					Debug.LogError("[FreeBuild] Item swap: " + item + " could not go back into " + target + " (" + why + ")");
				}
			}
			Tidy(ctx);
			CAttemptingInteraction final = original;
			if (swapped)
			{
				final.Result = InteractionResult.Performed;
				final.PerformedBy = this;
			}
			if (em.Exists(chef))
			{
				em.SetComponentData(chef, final);
			}
		}
	}

	/// <summary>Creates the same proposal vanilla <c>TakeFromHolder</c> makes for a chef's grab.</summary>
	private static Entity Propose(TakeFromHolder taker, EntityContext ctx, Entity from, Entity to, Entity chef, TransferFlags flags)
	{
		Entity created = Entity.Null;
		TakeFromHolder.CreateProposal(taker, ctx, from, to, flags, chef, delegate(Entity e)
		{
			created = e;
		});
		return created;
	}

	/// <summary>Runs the game's prune / accept / late-prune systems on the single pending proposal.</summary>
	private bool Judge(ComponentSystemGroup early, ComponentSystemGroup accept, ComponentSystemGroup late, Entity proposal, out string why)
	{
		early.Update();
		accept.Update();
		foreach (ComponentSystemBase system in late.Systems)
		{
			if (!ItemSwapRules.SkipInSwapPass(system.GetType().Name))
			{
				system.Update();
			}
		}
		CItemTransferProposal p = base.EntityManager.GetComponentData<CItemTransferProposal>(proposal);
		why = p.Status == ItemTransferStatus.Pruned ? ("pruned by " + SystemReference.GetName(p.PrunedBy)) : p.Status.ToString();
		return p.Status == ItemTransferStatus.Accepted;
	}

	private string NonSlotAcceptor(Entity proposal)
	{
		using NativeArray<CItemTransferAccept> accepts = Accepts.ToComponentDataArray<CItemTransferAccept>(Allocator.Temp);
		foreach (CItemTransferAccept a in accepts)
		{
			if (a.Proposal == proposal && a.Status == ItemAcceptStatus.Accepted && NonSlotHashes.Contains(a.ResolutionSystem))
			{
				return SystemReference.GetName(a.ResolutionSystem);
			}
		}
		return null;
	}

	/// <summary>Same as vanilla <c>PostTransferTidy</c>: each proposal's sender tidies up, then proposals and acceptances go.</summary>
	private void Tidy(EntityContext ctx)
	{
		if (Proposals.IsEmpty && Accepts.IsEmpty)
		{
			return;
		}
		ResolveTransfers resolver = base.World.GetExistingSystem<ResolveTransfers>();
		using (NativeArray<CItemTransferProposal> proposals = Proposals.ToComponentDataArray<CItemTransferProposal>(Allocator.Temp))
		{
			foreach (CItemTransferProposal p in proposals)
			{
				if (resolver != null && resolver.ResolveSend(p.ResolutionSystem, out ISendTransfers sender))
				{
					sender.Tidy(ctx, p);
				}
			}
		}
		base.EntityManager.DestroyEntity(Proposals);
		base.EntityManager.DestroyEntity(Accepts);
	}
}
