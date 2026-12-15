using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Builder;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Core;
using PlateUpQoL.Sushi.Gdo;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Runtime;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Sushi.Ecs;

/// <summary>Entity helpers shared by the sushi systems.</summary>
internal static class SushiEcs
{
	public static int ApplianceId(EntityManager em, Entity e)
	{
		if (em.HasComponent<CAppliance>(e))
		{
			return em.GetComponentData<CAppliance>(e).ID;
		}
		if (em.HasComponent<CCreateAppliance>(e))
		{
			return em.GetComponentData<CCreateAppliance>(e).ID;
		}
		return 0;
	}

	/// <summary>A proxy or plate of this module (the site reader ignores them: the belt does not block itself).</summary>
	public static bool IsOwn(EntityManager em, Entity e)
	{
		if (e == Entity.Null || !em.Exists(e))
		{
			return false;
		}
		int id = ApplianceId(em, e);
		return id != 0 && (id == SushiGdo.TileId || id == SushiGdo.CarrierId);
	}

	public static SushiVec2 Flat(Vector3 p) => new SushiVec2(p.x, p.z);

	public static SushiTile TileOf(Vector3 p) => new SushiTile(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));

	public static Vector3 World(SushiTile t) => new Vector3(t.X, 0f, t.Y);

	public static Entity HeldItem(EntityManager em, Entity holder)
	{
		return holder != Entity.Null && em.Exists(holder) && em.HasComponent<CItemHolder>(holder) ? em.GetComponentData<CItemHolder>(holder).HeldItem : Entity.Null;
	}

	public static bool Full(EntityManager em, SushiSlotRef slot)
	{
		return SushiHost.Carriers.TryGetValue(slot, out Entity c) && em.Exists(c) && em.HasComponent<CItemHolder>(c) && HeldItem(em, c) != Entity.Null;
	}

	public static bool Empty(EntityManager em, SushiSlotRef slot)
	{
		return SushiHost.Carriers.TryGetValue(slot, out Entity c) && em.Exists(c) && em.HasComponent<CItemHolder>(c) && HeldItem(em, c) == Entity.Null;
	}
}

/// <summary>
/// Host: keeps the belt entities in line with the applied track (one proxy per belt tile, one plate per tile lane, all
/// CDoNotPersist), restores the track from the side file after a load / for a new restaurant (same day and coins only),
/// writes it before a full save, refreshes the editor's site / balance and runs the editor's apply request (night only,
/// always charged at the F1 sushi prices; a downgrade refunds in full, U5). A restored track, and the track when the module
/// is switched on again, is validated against the live restaurant (after the world settles) before anything is built; an
/// invalid one is dropped. Module off: every proxy and plate is removed (with the food on it; exact vanilla), nothing is
/// built or applied; the track itself is kept for the side file and for switching on again.
/// </summary>
public class SushiBuildSystem : GameSystemBase, IModSystem
{
	private EntityQuery _own;

	private EntityQuery _creating;

	private EntityQuery _creatingAny;

	private string _fingerprint;

	private bool _resetPending = true;

	private int _syncedVersion = -1;

	private int _frame;

	private readonly List<Entity> _destroy = new List<Entity>();

	/// <summary>Frames the world gets after a load / switch-on before the track is validated against it.</summary>
	public const int SettleFrames = 20;

	private const int MaxWaitFrames = 300;

	private bool _wasOn;

	private bool _validatePending = true;

	private int _settle = SettleFrames;

	private int? _loadMoney;

	/// <summary>Tracks dropped by the restore / switch-on validation (self-test, diagnostics).</summary>
	public static int Dropped;

	/// <summary>The belt is validated and built (false while a restored / re-enabled track waits for its check).</summary>
	public static bool Settled { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_own = GetEntityQuery(new QueryHelper().All(typeof(CAppliance), typeof(CPosition), typeof(CDoNotPersist)));
		_creating = GetEntityQuery(new QueryHelper().All(typeof(CCreateAppliance), typeof(CPosition), typeof(CDoNotPersist)));
		_creatingAny = GetEntityQuery(new QueryHelper().All(typeof(CCreateAppliance)));
	}

	protected override void OnUpdate()
	{
		bool on = QolGate.Sushi;
		SushiHost.InKitchen = HasSingleton<SKitchenMarker>();
		if (!SushiHost.InKitchen)
		{
			SushiHost.IsDay = false;
			SushiHost.IsNight = false;
			return;
		}
		SushiHost.IsDay = HasSingleton<SIsDayTime>();
		SushiHost.IsNight = HasSingleton<SIsNightTime>();
		SushiHost.Balance = TryGetSingleton(out SMoney money) ? money.Amount : (int?)null;
		try
		{
			string fp = TryGetSingleton(out SFixedSeed seed) ? (seed.Seed.StrValue ?? "") : "";
			if (_resetPending || fp != _fingerprint)
			{
				_resetPending = false;
				_fingerprint = fp;
				Restore();
			}
			if (SushiHost.SiteWanted && (SushiHost.Site == null || ++_frame % 30 == 0))
			{
				SushiHost.Site = SushiSiteReader.ReadLive(EntityManager, TileManager, e => SushiEcs.IsOwn(EntityManager, e));
				SushiHost.SiteReads++;
			}
			if (SushiHost.Pending != null)
			{
				HandleApply(SushiHost.Pending, on);
				SushiHost.Pending = null;
			}
			if (!on)
			{
				// off = vanilla: no belt entity may stay (they block tiles and hold food nobody can reach)
				if (_wasOn || SushiHost.Tiles.Count > 0 || SushiHost.Carriers.Count > 0 || ++_frame % 60 == 0)
				{
					Teardown();
				}
				_wasOn = false;
				_validatePending = true;
				_settle = SettleFrames;
				Settled = false;
				return;
			}
			if (!_wasOn)
			{
				_wasOn = true;
				_validatePending = true;
				_settle = SettleFrames;
			}
			if (_validatePending)
			{
				Settled = false;
				// wait for the world to settle; appliances still being created delay the check (at most MaxWaitFrames)
				if (--_settle > 0 || _settle > -MaxWaitFrames && HasPendingAppliances())
				{
					return;
				}
				ValidateTrack();
				_validatePending = false;
				_syncedVersion = -1;
			}
			if (_syncedVersion != SushiHost.Version || UnityEngine.Time.frameCount % 60 == 0 || MapsStale())
			{
				Sync();
				_syncedVersion = SushiHost.Version;
			}
			Settled = true;
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("build", ex);
		}
	}

	private int Day() => TryGetSingleton(out SDay day) ? day.Day : 0;

	private void Restore()
	{
		SushiTrack track = null;
		try
		{
			int? money = TryGetSingleton(out SMoney m) ? m.Amount : (int?)null;
			track = SushiPersist.Load(_fingerprint, Day(), money, _loadMoney);
		}
		catch (Exception ex)
		{
			SushiModule.Warn("side file not read: " + ex.Message);
		}
		SushiHost.ClearMaps();
		SushiHost.Set(track ?? new SushiTrack());
		SushiHost.Stats.Restores++;
		_syncedVersion = -1;
		_loadMoney = null;
		_validatePending = true;
		_settle = SettleFrames;
		Settled = false;
		if (track != null && track.Count > 0)
		{
			SushiModule.Log("belt restored (day " + Day() + ", " + track.Count + " lanes, " + SushiHost.Layout.Loops.Count + " loops)");
		}
	}

	/// <summary>Appliances still waiting for their creation (a load / swap in progress): the site is not final yet.</summary>
	private bool HasPendingAppliances()
	{
		using (NativeArray<Entity> creating = _creatingAny.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in creating)
			{
				if (!EntityManager.HasComponent<CAppliance>(e) && !SushiEcs.IsOwn(EntityManager, e))
				{
					return true;
				}
			}
		}
		return false;
	}

	/// <summary>
	/// The rules a restored / re-enabled track is checked with: the hard conflicts only (an appliance, a wall, the front door,
	/// the entrance / street, outside the lot or outdoors). Reachability is the editor's rule at apply time; the restaurant may
	/// change afterwards (a parcel unpacked at day start, appliances moved at night) and a belt that was paid for is not
	/// thrown away because some floor behind it is no longer walkable (vanilla lets a player box himself in too).
	/// </summary>
	public static SushiRuleOptions RevalidateOptions => new SushiRuleOptions { CheckReachability = false, CheckAppliances = false };

	/// <summary>
	/// A restored / re-enabled track must still fit the live restaurant (appliances placed meanwhile, another layout): checked
	/// with the hard rules (<see cref="RevalidateOptions"/>); a track that fails is dropped (never built on top of something).
	/// </summary>
	private void ValidateTrack()
	{
		SushiTrack track = SushiHost.Track;
		if (track == null || track.Count == 0)
		{
			return;
		}
		SushiValidation v;
		try
		{
			SushiSite site = SushiSiteReader.ReadLive(EntityManager, TileManager, e => SushiEcs.IsOwn(EntityManager, e));
			v = SushiRules.Validate(track, site, RevalidateOptions);
		}
		catch (Exception ex)
		{
			SushiModule.Warn("belt not validated (" + ex.Message + "): dropped");
			v = null;
		}
		// a door put on a crossed edge while the module was off (no F8 guard then) is not converted here: the belt is dropped
		if (v != null && v.Ok && v.DoorsToHatch.Count == 0)
		{
			return;
		}
		Dropped++;
		SushiModule.Warn("belt dropped: it no longer fits the restaurant (" + (v?.First != null ? v.First.Key + " at " + v.First.Tile : v != null && v.DoorsToHatch.Count > 0 ? "door on a crossed edge" : "no site") + ")");
		SushiHost.Set(new SushiTrack());
	}

	/// <summary>Removes every proxy and plate (and the food on them).</summary>
	public void Teardown()
	{
		Sync(SushiRunLayout.Empty);
	}

	private bool MapsStale()
	{
		foreach (Entity e in SushiHost.TileEntities)
		{
			if (!EntityManager.Exists(e))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Brings the proxies / plates in line with <see cref="SushiHost.Layout"/>.</summary>
	public void Sync()
	{
		Sync(SushiHost.Layout);
	}

	private void Sync(SushiRunLayout layout)
	{
		SushiHost.ClearMaps();
		_destroy.Clear();
		using (NativeArray<Entity> own = _own.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in own)
			{
				Classify(e, layout);
			}
		}
		using (NativeArray<Entity> creating = _creating.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in creating)
			{
				if (!EntityManager.HasComponent<CAppliance>(e))
				{
					Classify(e, layout);
				}
			}
		}
		foreach (Entity e in _destroy)
		{
			Entity item = SushiEcs.HeldItem(EntityManager, e);
			if (item != Entity.Null && EntityManager.Exists(item))
			{
				EntityManager.DestroyEntity(item);
			}
			EntityManager.DestroyEntity(e);
			SushiHost.Stats.Destroyed++;
		}
		if (SushiGdo.TileId == 0 || SushiGdo.CarrierId == 0 || layout.IsEmpty)
		{
			return;
		}
		foreach (SushiTile t in layout.Tiles)
		{
			if (!SushiHost.Tiles.ContainsKey(t))
			{
				Entity e = Create(SushiGdo.TileId, SushiEcs.World(t));
				SushiHost.Tiles[t] = e;
				SushiHost.TileEntities.Add(e);
			}
		}
		foreach (SushiRunLoop loop in layout.Loops)
		{
			for (int s = 0; s < loop.Slots; s++)
			{
				SushiSlotRef r = new SushiSlotRef(loop.Index, s);
				if (!SushiHost.Carriers.ContainsKey(r))
				{
					SushiVec2 rest = layout.RestPosition(r);
					SushiHost.Carriers[r] = Create(SushiGdo.CarrierId, new Vector3(rest.X, 0f, rest.Y));
				}
			}
		}
		SushiHost.Stats.Builds++;
	}

	private void Classify(Entity e, SushiRunLayout layout)
	{
		int id = SushiEcs.ApplianceId(EntityManager, e);
		if (id == 0 || id != SushiGdo.TileId && id != SushiGdo.CarrierId)
		{
			return;
		}
		Vector3 p = EntityManager.GetComponentData<CPosition>(e).Position;
		if (id == SushiGdo.TileId)
		{
			SushiTile t = SushiEcs.TileOf(p);
			if (layout.Occupies(t) && !SushiHost.Tiles.ContainsKey(t))
			{
				SushiHost.Tiles[t] = e;
				SushiHost.TileEntities.Add(e);
			}
			else
			{
				_destroy.Add(e);
			}
			return;
		}
		if (layout.TryIdentify(SushiEcs.Flat(p), out SushiSlotRef slot) && !SushiHost.Carriers.ContainsKey(slot))
		{
			SushiHost.Carriers[slot] = e;
		}
		else
		{
			_destroy.Add(e);
		}
	}

	private Entity Create(int id, Vector3 position)
	{
		Entity e = EntityManager.CreateEntity();
		EntityManager.AddComponentData(e, new CCreateAppliance { ID = id });
		EntityManager.AddComponentData(e, new CPosition(position));
		EntityManager.AddComponent<CDoNotPersist>(e);
		SushiHost.Stats.Created++;
		return e;
	}

	private void HandleApply(SushiHost.ApplyRequest req, bool on)
	{
		try
		{
			RunApply(req, on);
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("apply", ex);
			req.Result = req.Result ?? SushiApplyRules.KeyFailed;
		}
		finally
		{
			req.Done = true;
			try
			{
				req.OnDone?.Invoke(req);
			}
			catch (Exception ex)
			{
				SushiModule.WarnOnce("apply reply", ex);
			}
		}
	}

	private void RunApply(SushiHost.ApplyRequest req, bool on)
	{
		if (!on)
		{
			req.Result = "sushi.edit.moduleOff";
			return;
		}
		if (req.Baseline != null && !req.Baseline.SameAs(SushiHost.Track))
		{
			req.Result = Net.SushiNet.KeyConflict;
			return;
		}
		if (SushiHost.IsDay || !SushiHost.IsNight)
		{
			req.Result = "sushi.edit.prepOnly";
			return;
		}
		SushiSite site = SushiSiteReader.ReadLive(EntityManager, TileManager, e => SushiEcs.IsOwn(EntityManager, e));
		SushiValidation v = SushiRules.Validate(req.Track, site);
		SushiQuote quote = SushiRules.Quote(SushiHost.Track, req.Track, SushiHost.Prices);
		req.Quote = quote;
		bool charge = SushiHost.ChargeCosts;
		string why = SushiApplyRules.Blocker(!req.Track.SameAs(SushiHost.Track), v, quote, charge, SushiHost.Balance);
		if (why != null)
		{
			req.Result = why;
			return;
		}
		// WP16: ordinary doors the belt passes become hatches in the same apply (free; the belt is paid below). Done first, so a
		// failed layout change leaves belt and coins untouched.
		if (v.DoorsToHatch.Count > 0)
		{
			string doors = Net.SushiDoors.ConvertToHatches(v.DoorsToHatch);
			if (doors != null)
			{
				SushiModule.Warn("belt not applied: crossed doors not converted (" + doors + ")");
				req.Result = SushiApplyRules.KeyDoorsFailed;
				return;
			}
			req.DoorsConverted = v.DoorsToHatch.Count;
		}
		void Apply()
		{
			SushiHost.Set(req.Track);
		}
		if (charge && quote.Net > 0)
		{
			try
			{
				ConstructionCosts.Commit(EntityManager, quote.Net, Apply);
			}
			catch (InvalidOperationException)
			{
				req.Result = SushiApplyRules.KeyCoins;
				return;
			}
		}
		else
		{
			Apply();
			if (charge && quote.Net < 0)
			{
				ConstructionCosts.Refund(EntityManager, -quote.Net);
			}
		}
		SushiHost.Stats.Applies++;
		req.Result = null;
		req.Net = charge ? quote.Net : 0;
		_validatePending = false;
		SushiModule.Log("belt applied: " + req.Track.Count + " lanes, " + SushiHost.Layout.Loops.Count + " loops, net " + (charge ? quote.Net : 0));
		Sync();
		_syncedVersion = SushiHost.Version;
	}

	public override void BeforeSaving(SaveSystemType system_type)
	{
		base.BeforeSaving(system_type);
		try
		{
			// written while off too (the track is kept; it is validated again when the module is switched on)
			if (system_type == SaveSystemType.FullWorld && SushiHost.InKitchen && !string.IsNullOrEmpty(_fingerprint))
			{
				SushiPersist.Save(_fingerprint, Day(), SushiHost.Track, TryGetSingleton(out SMoney money) ? money.Amount : (int?)null);
				SushiHost.Stats.Saves++;
			}
		}
		catch (Exception ex)
		{
			SushiModule.Warn("side file not written: " + ex.Message);
		}
	}

	public override void AfterLoading(SaveSystemType system_type)
	{
		base.AfterLoading(system_type);
		if (system_type == SaveSystemType.FullWorld)
		{
			_resetPending = true;
			try
			{
				_loadMoney = TryGetSingleton(out SMoney money) ? money.Amount : (int?)null;
			}
			catch (Exception)
			{
				_loadMoney = null;
			}
		}
	}
}

/// <summary>Host: moves the plates during the day (each loop at its own speed, F1 speeds); stops at night and while off.</summary>
public class SushiMoveSystem : GameSystemBase, IModSystem
{
	protected override void OnUpdate()
	{
		if (!QolGate.Sushi || !SushiHost.IsDay || SushiHost.Layout.IsEmpty)
		{
			return;
		}
		SushiHost.Layout.Advance(Time.DeltaTime, SushiHost.SlowSpeed, SushiHost.FastMul);
	}
}

/// <summary>
/// Host: vanilla pushers / grabbers at a belt tile (U5: grabbers incl. smart and corner ones take from the nearest belt).
/// A pusher facing a belt tile puts its item on an empty plate of the lane nearest to it (after its usual delay, same
/// progress animation); a grabber with a belt tile behind it takes the food of a full plate of the lane nearest to it
/// (smart filter respected). Runs after vanilla <see cref="GrabItems"/>, which found nothing at the proxy (no item holder).
/// </summary>
[UpdateAfter(typeof(GrabItems))]
[UpdateBefore(typeof(InteractionGroup))]
public class SushiPortSystem : GameSystemBase, IModSystem
{
	private EntityQuery _conveyors;

	private readonly Dictionary<Entity, float> _progress = new Dictionary<Entity, float>();

	private readonly HashSet<Entity> _seen = new HashSet<Entity>();

	private readonly List<Entity> _drop = new List<Entity>();

	protected override void Initialise()
	{
		base.Initialise();
		_conveyors = GetEntityQuery(new QueryHelper().All(typeof(CConveyCooldown), typeof(CConveyPushItems), typeof(CItemHolder), typeof(CPosition)).None(typeof(CDisableAutomation)));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Sushi || SushiHost.Layout.IsEmpty || SushiHost.Tiles.Count == 0)
		{
			_progress.Clear();
			return;
		}
		_seen.Clear();
		float dt = Time.DeltaTime;
		using (NativeArray<Entity> entities = _conveyors.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in entities)
			{
				try
				{
					Port(e, dt);
				}
				catch (Exception ex)
				{
					SushiModule.WarnOnce("port", ex);
				}
			}
		}
		_drop.Clear();
		foreach (Entity e in _progress.Keys)
		{
			if (!_seen.Contains(e))
			{
				_drop.Add(e);
			}
		}
		foreach (Entity e in _drop)
		{
			_progress.Remove(e);
		}
	}

	private void Port(Entity e, float dt)
	{
		CConveyCooldown cool = EntityManager.GetComponentData<CConveyCooldown>(e);
		CConveyPushItems conv = EntityManager.GetComponentData<CConveyPushItems>(e);
		CItemHolder holder = EntityManager.GetComponentData<CItemHolder>(e);
		CPosition pos = EntityManager.GetComponentData<CPosition>(e);
		if (cool.Remaining > 0f)
		{
			return;
		}
		bool holds = holder.HeldItem != Entity.Null && EntityManager.Exists(holder.HeldItem) && EntityManager.HasComponent<CItem>(holder.HeldItem);
		if (holds && conv.Push && conv.State != CConveyPushItems.ConveyState.Grab)
		{
			Orientation o = Orientation.Up;
			if (EntityManager.HasComponent<CConveyPushRotatable>(e))
			{
				CConveyPushRotatable rot = EntityManager.GetComponentData<CConveyPushRotatable>(e);
				if (rot.Target != Orientation.Null)
				{
					o = rot.Target;
				}
			}
			Vector3 target = pos.Position + pos.Rotation.RotateOrientation(o).ToOffset() * (conv.Reversed ? -1f : 1f);
			Push(e, pos.Position, target, holder.HeldItem, ref conv, ref cool, dt);
			return;
		}
		if (!holds && conv.Grab && conv.State != CConveyPushItems.ConveyState.Push)
		{
			Vector3 from = pos.Position + pos.Forward(-1f);
			Grab(e, pos.Position, from, ref conv);
		}
	}

	private bool AtBelt(Vector3 self, Vector3 tilePos, out SushiTile tile)
	{
		tile = SushiEcs.TileOf(tilePos);
		if (!SushiHost.Tiles.TryGetValue(tile, out Entity proxy) || !EntityManager.Exists(proxy))
		{
			return false;
		}
		Entity occupant = TileManager.GetOccupant(tilePos);
		return occupant == proxy && TileManager.CanReach(self, tilePos);
	}

	private void Push(Entity e, Vector3 self, Vector3 target, Entity item, ref CConveyPushItems conv, ref CConveyCooldown cool, float dt)
	{
		if (!AtBelt(self, target, out SushiTile tile))
		{
			return;
		}
		CItem ci = EntityManager.GetComponentData<CItem>(item);
		if (ci.Category != ItemCategory.Generic || conv.IgnoreProcessingItems && EntityManager.HasComponent<CItemUndergoingProcess>(item) && !EntityManager.GetComponentData<CItemUndergoingProcess>(item).IsBad)
		{
			return;
		}
		SushiRunLayout layout = SushiHost.Layout;
		if (!layout.NearestLane(tile, SushiEcs.Flat(self), out SushiLane lane))
		{
			return;
		}
		EntityManager em = EntityManager;
		SushiSlotRef slot = layout.PickSlot(lane, SushiEcs.Flat(self), SushiRunLayout.HandMargin, r => SushiEcs.Empty(em, r));
		if (!slot.Valid)
		{
			_progress.Remove(e);
			return;
		}
		_seen.Add(e);
		float progress = _progress.TryGetValue(e, out float p) ? p : 0f;
		if (progress < conv.Delay)
		{
			progress += dt;
			_progress[e] = progress;
			conv.State = CConveyPushItems.ConveyState.Push;
			conv.Progress = progress;
			EntityManager.SetComponentData(e, conv);
			return;
		}
		Entity carrier = SushiHost.Carriers[slot];
		EntityContext ctx = new EntityContext(EntityManager);
		ctx.UpdateHolder(item, carrier);
		conv.State = CConveyPushItems.ConveyState.None;
		conv.Progress = 0f;
		cool.Remaining = cool.Total;
		EntityManager.SetComponentData(e, conv);
		EntityManager.SetComponentData(e, cool);
		_progress.Remove(e);
		SushiHost.Stats.Pushed++;
	}

	private void Grab(Entity e, Vector3 self, Vector3 from, ref CConveyPushItems conv)
	{
		if (!AtBelt(self, from, out SushiTile tile))
		{
			return;
		}
		SushiRunLayout layout = SushiHost.Layout;
		if (!layout.NearestLane(tile, SushiEcs.Flat(self), out SushiLane lane))
		{
			return;
		}
		EntityManager em = EntityManager;
		CConveyPushItems filter = conv;
		SushiSlotRef slot = layout.PickSlot(lane, SushiEcs.Flat(self), SushiRunLayout.HandMargin, r => SushiEcs.Full(em, r) && Accepts(em, filter, SushiEcs.HeldItem(em, SushiHost.Carriers[r])));
		if (!slot.Valid)
		{
			return;
		}
		Entity item = SushiEcs.HeldItem(EntityManager, SushiHost.Carriers[slot]);
		EntityContext ctx = new EntityContext(EntityManager);
		ctx.UpdateHolder(item, e);
		if (EntityManager.HasComponent<CItemUndergoingProcess>(item))
		{
			EntityManager.RemoveComponent<CItemUndergoingProcess>(item);
		}
		conv = EntityManager.GetComponentData<CConveyPushItems>(e);
		conv.Progress = 0f;
		conv.State = CConveyPushItems.ConveyState.Grab;
		EntityManager.SetComponentData(e, conv);
		SushiHost.Stats.Grabbed++;
	}

	/// <summary>Vanilla AttemptGrabHolder's filter: a smart grabber set to a type only takes that item.</summary>
	private static bool Accepts(EntityManager em, CConveyPushItems grab, Entity item)
	{
		if (item == Entity.Null || !em.HasComponent<CItem>(item))
		{
			return false;
		}
		if (grab.GrabSpecificType && grab.SpecificType != 0)
		{
			CItem ci = em.GetComponentData<CItem>(item);
			return ci.ID == grab.SpecificType && ci.Items.IsEquivalent(grab.SpecificComponents);
		}
		return true;
	}
}

/// <summary>
/// Host, day: customers take from any belt next to their table (U5: any belt, either speed). Full plates of every lane in a
/// belt tile reachable from a part of an occupied table set join that set's grab points just before vanilla
/// <see cref="TakeForCustomerOrders"/> makes its proposals; last frame's additions are taken out first (night / off: all).
/// </summary>
[UpdateInGroup(typeof(ItemTransferPropose))]
[UpdateBefore(typeof(TakeForCustomerOrders))]
public class SushiGrabPointSystem : GameSystemBase, IModSystem
{
	private EntityQuery _parts;

	private readonly List<(Entity set, Entity carrier)> _added = new List<(Entity, Entity)>();

	private readonly List<SushiSlotRef> _slots = new List<SushiSlotRef>();

	private static readonly Vector3[] Around = { new Vector3(1f, 0f, 0f), new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, -1f) };

	/// <summary>Grab points added in the last frame (self-test).</summary>
	public static int LastAdded;

	/// <summary>Diagnostics (self-test): frames run, occupied sets seen, belt tiles next to a part, full plates offered.</summary>
	public static int Runs, OccupiedSets, BeltNeighbours, FullSeen;

	protected override void Initialise()
	{
		base.Initialise();
		_parts = GetEntityQuery(typeof(CPartOfTableSet), typeof(CPosition));
	}

	protected override void OnUpdate()
	{
		RemovePrevious();
		LastAdded = 0;
		if (!QolGate.Sushi || !SushiHost.IsDay || SushiHost.Layout.IsEmpty || SushiHost.Carriers.Count == 0)
		{
			return;
		}
		Runs++;
		SushiRunLayout layout = SushiHost.Layout;
		using NativeArray<Entity> parts = _parts.ToEntityArray(Allocator.Temp);
		foreach (Entity part in parts)
		{
			CPartOfTableSet of = EntityManager.GetComponentData<CPartOfTableSet>(part);
			Entity set = of.TableSet;
			if (set == Entity.Null || !EntityManager.Exists(set) || !EntityManager.HasComponent<COccupiedByGroup>(set) || !EntityManager.HasComponent<CTableSetGrabPoints>(set))
			{
				continue;
			}
			OccupiedSets++;
			Vector3 p = EntityManager.GetComponentData<CPosition>(part).Position;
			foreach (Vector3 d in Around)
			{
				Vector3 q = p + d;
				SushiTile tile = SushiEcs.TileOf(q);
				if (!layout.Occupies(tile) || !TileManager.CanReach(p, q))
				{
					continue;
				}
				BeltNeighbours++;
				foreach (SushiLane lane in layout.LanesIn(tile))
				{
					_slots.Clear();
					layout.SlotsInLane(lane, _slots);
					foreach (SushiSlotRef s in _slots)
					{
						if (SushiEcs.Full(EntityManager, s))
						{
							FullSeen++;
							Add(set, SushiHost.Carriers[s]);
						}
					}
				}
			}
		}
	}

	private void Add(Entity set, Entity carrier)
	{
		DynamicBuffer<CTableSetGrabPoints> buffer = EntityManager.GetBuffer<CTableSetGrabPoints>(set);
		for (int i = 0; i < buffer.Length; i++)
		{
			if (buffer[i].Entity == carrier)
			{
				return;
			}
		}
		buffer.Add(new CTableSetGrabPoints { Entity = carrier });
		_added.Add((set, carrier));
		LastAdded++;
		SushiHost.Stats.GrabPoints++;
	}

	private void RemovePrevious()
	{
		foreach ((Entity set, Entity carrier) in _added)
		{
			if (!EntityManager.Exists(set) || !EntityManager.HasComponent<CTableSetGrabPoints>(set))
			{
				continue;
			}
			DynamicBuffer<CTableSetGrabPoints> buffer = EntityManager.GetBuffer<CTableSetGrabPoints>(set);
			for (int i = buffer.Length - 1; i >= 0; i--)
			{
				if (buffer[i].Entity == carrier)
				{
					buffer.RemoveAt(i);
				}
			}
		}
		_added.Clear();
	}
}

/// <summary>
/// Self-test probe (idle unless <see cref="Probing"/>): counts the proposals vanilla <see cref="TakeForCustomerOrders"/> made
/// from a belt plate to a table set this frame, i.e. that the grab points <see cref="SushiGrabPointSystem"/> adds really reach
/// the customers' transfer path.
/// </summary>
[UpdateInGroup(typeof(ItemTransferPropose))]
[UpdateAfter(typeof(TakeForCustomerOrders))]
public class SushiCustomerProbeSystem : GameSystemBase, IModSystem
{
	public static bool Probing;

	public static int Proposals;

	private EntityQuery _proposals;

	private readonly HashSet<Entity> _plates = new HashSet<Entity>();

	protected override void Initialise()
	{
		base.Initialise();
		_proposals = GetEntityQuery(typeof(CItemTransferProposal));
	}

	protected override void OnUpdate()
	{
		if (!Probing || !QolGate.Sushi || SushiHost.Carriers.Count == 0)
		{
			return;
		}
		_plates.Clear();
		foreach (Entity c in SushiHost.Carriers.Values)
		{
			_plates.Add(c);
		}
		using NativeArray<CItemTransferProposal> all = _proposals.ToComponentDataArray<CItemTransferProposal>(Allocator.Temp);
		foreach (CItemTransferProposal p in all)
		{
			if (_plates.Contains(p.Source) && p.Destination != Entity.Null && EntityManager.Exists(p.Destination) && EntityManager.HasComponent<CTableSet>(p.Destination))
			{
				Proposals++;
			}
		}
	}
}

/// <summary>
/// Host: a player's grab at a belt tile (U5: any belt, either speed). Empty hand: takes the food of a full plate; holding a
/// plain item: puts it on an empty plate. The lane: with the QoL pointer active the one under the mouse (U9), else the one
/// nearest to the player (vanilla control). Plates within <see cref="SushiRunLayout.HandMargin"/> of that lane's piece count.
/// </summary>
public class SushiTakePlaceInteraction : ItemInteractionSystem, IModSystem
{
	private Entity _carrier;

	private Entity _item;

	private bool _take;

	protected override InteractionType RequiredType => InteractionType.Grab;

	/// <summary>Diagnostics (self-test): runs of the system, IsPossible calls at a belt tile, the last answer and why.</summary>
	public static int Runs, Calls, Performed;

	public static string LastWhy = "-";

	protected override bool BeforeRun()
	{
		bool run = QolGate.Sushi && !SushiHost.Layout.IsEmpty;
		if (run)
		{
			Runs++;
		}
		return run;
	}

	protected override bool IsPossible(ref InteractionData data)
	{
		_carrier = Entity.Null;
		_item = Entity.Null;
		if (!QolGate.Sushi || !SushiHost.IsProxy(data.Target))
		{
			return false;
		}
		Calls++;
		try
		{
			Entity proxy = data.Target;
			bool ok = Decide(EntityManager, proxy, HandPoint(EntityManager, data.Interactor, SushiEcs.TileOf(EntityManager.GetComponentData<CPosition>(proxy).Position)), SushiEcs.HeldItem(EntityManager, data.Interactor), out _carrier, out _item, out _take, out string why);
			LastWhy = (data.ShouldAct ? "press " : "look ") + data.Attempt.Type + ": " + why;
			return ok;
		}
		catch (Exception ex)
		{
			LastWhy = "exception " + ex.Message;
			SushiModule.WarnOnce("take/place", ex);
			return false;
		}
	}

	public static bool Decide(EntityManager em, Entity proxy, SushiVec2 point, Entity hand, out Entity carrier, out Entity item, out bool take)
	{
		return Decide(em, proxy, point, hand, out carrier, out item, out take, out _);
	}

	/// <summary>
	/// The take / place at belt tile <paramref name="proxy"/> for a hand at <paramref name="point"/> holding <paramref name="hand"/>
	/// (Entity.Null = empty): the plate and the item that would move, and whether it is a take. False = nothing to do
	/// (<paramref name="why"/> says which step refused).
	/// </summary>
	public static bool Decide(EntityManager em, Entity proxy, SushiVec2 point, Entity hand, out Entity carrier, out Entity item, out bool take, out string why)
	{
		carrier = Entity.Null;
		item = Entity.Null;
		take = false;
		SushiTile tile = SushiEcs.TileOf(em.GetComponentData<CPosition>(proxy).Position);
		SushiRunLayout layout = SushiHost.Layout;
		if (!layout.NearestLane(tile, point, out SushiLane lane))
		{
			why = "no lane in " + tile;
			return false;
		}
		if (hand == Entity.Null)
		{
			SushiSlotRef full = layout.PickSlot(lane, point, SushiRunLayout.HandMargin, r => SushiEcs.Full(em, r));
			if (!full.Valid)
			{
				why = "take: no full plate on " + lane;
				return false;
			}
			take = true;
			carrier = SushiHost.Carriers[full];
			item = SushiEcs.HeldItem(em, carrier);
			why = "take " + full + " on " + lane;
			return item != Entity.Null;
		}
		if (!em.HasComponent<CItem>(hand) || em.GetComponentData<CItem>(hand).Category != ItemCategory.Generic)
		{
			why = "place: the hand item is no plain item";
			return false;
		}
		SushiSlotRef empty = layout.PickSlot(lane, point, SushiRunLayout.HandMargin, r => SushiEcs.Empty(em, r));
		if (!empty.Valid)
		{
			why = "place: no empty plate on " + lane;
			return false;
		}
		carrier = SushiHost.Carriers[empty];
		item = hand;
		why = "place " + empty + " on " + lane;
		return true;
	}

	/// <summary>
	/// The point that chooses the lane (U9). With the QoL pointer aiming: where the pointer meets the belt tile - the counter-top
	/// plane hit (the belt surface is at table height) when it lies in that tile, else the floor hit when that does, else the
	/// player (the pointer aims elsewhere; vanilla fallback target). Vanilla control: the player's own position (nearest lane).
	/// </summary>
	public static SushiVec2 HandPoint(EntityManager em, Entity player, SushiTile tile)
	{
		if (em.HasComponent<CPlayer>(player))
		{
			int id = em.GetComponentData<CPlayer>(player).ID;
			if (PointerRegistry.TryGetFresh(id, UnityEngine.Time.realtimeSinceStartup, out PointerState s) && s.Active)
			{
				if (Inside(tile, s.TopX, s.TopZ))
				{
					return new SushiVec2(s.TopX, s.TopZ);
				}
				if (Inside(tile, s.GroundX, s.GroundZ))
				{
					return new SushiVec2(s.GroundX, s.GroundZ);
				}
			}
		}
		return SushiEcs.Flat(em.GetComponentData<CPosition>(player).Position);
	}

	private static bool Inside(SushiTile t, float x, float z) => Math.Abs(x - t.X) <= 0.5f && Math.Abs(z - t.Y) <= 0.5f;

	protected override void Perform(ref InteractionData data)
	{
		if (!QolGate.Sushi || _carrier == Entity.Null || _item == Entity.Null)
		{
			return;
		}
		data.Context.UpdateHolder(_item, _take ? data.Interactor : _carrier);
		Performed++;
		if (_take)
		{
			SushiHost.Stats.Taken++;
		}
		else
		{
			SushiHost.Stats.Placed++;
		}
	}
}

/// <summary>
/// U9, QoL pointer: a target behind belt tiles is reached over them. The belt tiles on the line from the chef to the target
/// (target excluded) add their count to the arm length while they hold at most <see cref="MaxLanes"/> lanes in all ("the
/// pointer may pass over two belts"); more lanes = no bonus. Vanilla control is unaffected (the pointer only).
/// </summary>
public static class SushiReach
{
	public const int MaxLanes = 2;

	public static int Bonus(int px, int pz, int tx, int tz)
	{
		SushiRunLayout layout = SushiHost.Layout;
		if (!QolGate.Sushi || layout.IsEmpty || px == tx && pz == tz)
		{
			return 0;
		}
		List<(int x, int y)> line = PointerMath.LineTiles(px, pz, tx, tz, biasHigh: true);
		int tiles = 0;
		int lanes = 0;
		for (int i = 0; i < line.Count - 1; i++)
		{
			SushiTile t = new SushiTile(line[i].x, line[i].y);
			if (!layout.Occupies(t))
			{
				continue;
			}
			tiles++;
			lanes += layout.LanesIn(t).Count;
		}
		return lanes > 0 && lanes <= MaxLanes ? tiles : 0;
	}
}

/// <summary>With the module off the console is not offered in the shop (placed consoles stay; vanilla otherwise).</summary>
public class SushiShopFilter : ShopBuilderFilter, IModSystem
{
	private EntityQuery _options;

	protected override void Initialise()
	{
		base.Initialise();
		_options = GetEntityQuery(typeof(CShopBuilderOption));
	}

	protected override void Filter()
	{
		if (QolGate.Sushi || SushiGdo.ConsoleId == 0)
		{
			return;
		}
		using NativeArray<Entity> entities = _options.ToEntityArray(Allocator.Temp);
		using NativeArray<CShopBuilderOption> options = _options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			CShopBuilderOption o = options[i];
			if (o.Appliance != SushiGdo.ConsoleId || o.IsRemoved)
			{
				continue;
			}
			o.IsRemoved = true;
			EntityManager.SetComponentData(entities[i], o);
		}
	}
}
