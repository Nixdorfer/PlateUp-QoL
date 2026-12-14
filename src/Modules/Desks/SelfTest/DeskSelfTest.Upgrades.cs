using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Net;
using PlateUpQoL.Desks.Ecs;
using PlateUpQoL.Desks.Logic;
using PlateUpQoL.Desks.Net;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Desks.SelfTest;

/// <summary>
/// <c>--qol-desks-selftest-upgrades</c>: chosen upgrade / enchantment results with real desks (bug "I chose the
/// upgrade but it became something else"). Cabinet A (and a second cabinet F1) next to two research desks and an
/// enchanting desk. The user's case first: Prep Station, upgrade chosen at night (a client's message arriving at the
/// host through CoreChannel.DispatchHost), the real day starts, every desk finishes. Then trials on a blueprint with
/// several upgrades (each trial: fresh blueprint, choice by F5 request or client message, every desk finishes together
/// through vanilla UpdateTakesDuration -> ImproveBlueprintAfterDuration, then "the next night" with HasBeenUpgraded
/// cleared), the reserve rule (vanilla targeting, a desk forced onto the cabinet), a repro without the rule, a random
/// control, and a real day -> night -> day cycle at the end. Desks only work by day (Items-mode duration, reset at night).
/// </summary>
internal sealed partial class DeskSelfTest
{
	internal const string UpgradesArgument = "--qol-desks-selftest-upgrades";

	/// <summary>Blueprint with several upgrades (trials).</summary>
	private Appliance _blueprint;

	/// <summary>The user's blueprint: Prep Station (upgrade Frozen Prep Station, enchantment Pickling Station).</summary>
	private Appliance _prep;

	/// <summary>What Fresh() puts in A and F1.</summary>
	private Appliance _bp;

	private Entity _r1;

	private Entity _r2;

	private Entity _ench;

	private readonly Dictionary<Entity, bool> _manual = new Dictionary<Entity, bool>();

	private bool _manualDefault = true;

	private int _refinds;

	private Vector2Int _tileA;

	private Vector2Int _tileF1;

	private Vector2Int[] _deskTiles;

	private IEnumerator RunUpgrades()
	{
		Log("PHASE upgrade targets (setup, night)");
		float until = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < until && (FindWorld() == null || !DeskHost.Live))
		{
			yield return null;
		}
		_world = FindWorld();
		Check("up.setup.restaurant", _world != null && DeskHost.Live, "scene=" + GameInfo.CurrentScene + " live=" + DeskHost.Live);
		if (_world == null)
		{
			yield break;
		}
		_em = _world.EntityManager;
		_tiles = _world.GetExistingSystem<TileManager>();
		Check("up.patch.installed", UpgradeChoicePatch.Installed && UpgradeChoicePatch.GuardInstalled, "lambda prefix " + UpgradeChoicePatch.Installed + ", MeetsConditions postfix " + UpgradeChoicePatch.GuardInstalled);
		if (!FindGdos())
		{
			yield break;
		}
		DescribeBlueprints();
		List<Appliance> all = GameData.Main.Get<Appliance>().ToList();
		_blueprint = all.Where((Appliance x) => x.Upgrades != null && x.Upgrades.Count((Appliance u) => u != null) >= 2 && x.PurchaseCost > 1 && !Has<CDeskTarget>(x)).OrderByDescending((Appliance x) => x.HasEnchantments ? x.Enchantments.Count : 0).FirstOrDefault();
		_prep = all.FirstOrDefault((Appliance x) => x.name == "Prep Station" && x.HasUpgrades && x.HasEnchantments);
		Check("up.setup.blueprint", _blueprint != null && _prep != null && _enchantGdo != null, "trials " + Name(_blueprint) + " upgrades [" + Names(_blueprint?.Upgrades) + "] enchantments [" + Names(_blueprint?.Enchantments) + "]; user's case " + Name(_prep) + "; enchanting desk " + Name(_enchantGdo));
		if (_blueprint == null || _prep == null || _enchantGdo == null)
		{
			yield break;
		}
		DesksSettings.Targeting = true;
		DesksSettings.Scope = DeskScope.Restaurant;
		DesksSettings.UsePriority = true;
		DesksSettings.AvoidSameCabinet = true;
		DesksSettings.UpgradeChoice = true;
		DesksSettings.ClientsCanEdit = true;
		DesksSettings.NewCabinets = NewCabinetPolicy.AppendEnabled;
		for (int k = 0; k < DesksSettings.KindEnabled.Length; k++)
		{
			DesksSettings.KindEnabled[k] = true;
		}
		global::PlateUpQoL.Core.QolGate.Desks = true;
		if (!PlanTiles(out Vector2Int a, out List<Vector2Int> deskTiles, out Vector2Int f1, out _, out _) || deskTiles.Count < 3)
		{
			Check("up.setup.tiles", false, "need A with three free neighbours");
			yield break;
		}
		_tileA = a;
		_tileF1 = f1;
		_deskTiles = new[] { deskTiles[0], deskTiles[1], deskTiles[2] };
		_cabA = Spawn(_cabinetGdo, a);
		_cabF1 = Spawn(_cabinetGdo, f1);
		_r1 = Spawn(_researchGdo, deskTiles[0]);
		_r2 = Spawn(_researchGdo, deskTiles[1]);
		_ench = Spawn(_enchantGdo, deskTiles[2]);
		_research = _r1;
		until = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < until && !_spawned.All((Entity e) => _em.Exists(e) && _em.HasComponent<CAppliance>(e) && (!_em.HasComponent<CBlueprintStore>(e) || Id(e) != 0)))
		{
			yield return null;
		}
		Check("up.setup.spawned", _spawned.All((Entity e) => _em.Exists(e) && _em.HasComponent<CAppliance>(e)) && _em.HasComponent<CTakesDuration>(_r1) && _em.HasComponent<CTakesDuration>(_ench), _spawned.Count + " appliances");
		_bp = _prep;
		yield return Fresh();
		_idA = Id(_cabA);
		_idF1 = Id(_cabF1);
		Check("up.setup.model", _idA != 0 && _idF1 != 0 && DeskHost.Model.Get(_idA)?.ApplianceId == _prep.ID, "ids A=" + _idA + " F1=" + _idF1);
		// Only the two test cabinets for research and enchanting; A first in both orders.
		foreach (CabinetInfo c in DeskHost.Model.Cabinets.Values.ToList())
		{
			if (c.Id != _idA && c.Id != _idF1)
			{
				DeskNet.Request(DeskOp.Enable(DeskKind.Research, c.Id, on: false));
				DeskNet.Request(DeskOp.Enable(DeskKind.Enchant, c.Id, on: false));
			}
		}
		foreach (DeskKind kind in new[] { DeskKind.Research, DeskKind.Enchant })
		{
			List<int> order = DeskHost.Model.OrderOf(kind);
			if (order.Count > 0 && order[0] != _idA)
			{
				DeskNet.Request(DeskOp.Move(kind, _idA, order[0]));
			}
		}
		DescribeDesks();
		DescribeDurations();
		Entity[] desks = { _r1, _r2, _ench };
		int frozen = _prep.Upgrades.First((Appliance u) => u != null).ID;

		Log("PHASE the user's case: Prep Station, upgrade chosen at night by a client, enchantment random; the day starts; every desk finishes");
		yield return Choose(_idA, enchant: false, frozen, viaClient: true, "up.user");
		yield return CompleteFor(desks, 1f);
		Check("up.user.night-no-progress", Store(_cabA).ApplianceID == _prep.ID, "desks don't finish at night (vanilla ResetDurationAtNight)");
		yield return StartDayReal("day 1");
		desks = Refind();
		Check("up.user.day-started", Has<SIsDayTime>() && !Has<SIsNightTime>(), "day=" + Has<SIsDayTime>() + " night=" + Has<SIsNightTime>());
		Check("up.user.choice-survived-day-start", DeskHost.Model.Get(_idA)?.ChosenUpgrade == frozen);
		yield return CompleteUntilImproved(desks, _cabA, 5f);
		Check("up.user.result", Store(_cabA).HasBeenUpgraded && Store(_cabA).ApplianceID == frozen, "A " + AName(Store(_cabA).ApplianceID) + " (Pickling Station would be the enchanting desk's random result)");
		yield return NextNight(desks, frozen, "up.user");

		_bp = _blueprint;
		List<int> ups = _blueprint.Upgrades.Where((Appliance u) => u != null).Select((Appliance u) => u.ID).Distinct().ToList();
		List<int> enchs = _blueprint.HasEnchantments ? _blueprint.Enchantments.Where((Appliance u) => u != null).Select((Appliance u) => u.ID).Distinct().ToList() : new List<int>();

		Log("PHASE chosen upgrade: 2 research desks + enchanting desk finish together, then the next night");
		for (int i = 0; i < 6; i++)
		{
			int want = ups[i % ups.Count];
			bool viaClient = i % 2 == 1;
			yield return Fresh();
			yield return Choose(_idA, enchant: false, want, viaClient, "up.research." + i);
			yield return CompleteUntilImproved(desks, _cabA, 4f);
			CBlueprintStore st = Store(_cabA);
			Check("up.research." + i + ".result", st.HasBeenUpgraded && st.ApplianceID == want, "want " + AName(want) + " got " + AName(st.ApplianceID) + " upgraded=" + st.HasBeenUpgraded + " via " + (viaClient ? "client message" : "F5 request") + "; F1 now " + AName(Store(_cabF1).ApplianceID));
			CabinetInfo info = DeskHost.Model.Get(_idA);
			Check("up.research." + i + ".one-shot", info != null && info.ChosenUpgrade == 0 && !DeskHost.Model.IsEnabled(DeskKind.Research, _idA) && !DeskHost.Model.IsEnabled(DeskKind.Enchant, _idA), "choice cleared, A greyed for research + enchanting (decision 1)");
			yield return NextNight(desks, want, "up.research." + i);
		}

		if (enchs.Count > 0)
		{
			Log("PHASE chosen enchantment (upgrade left random): every desk finishes together");
			for (int i = 0; i < Mathf.Min(4, Mathf.Max(2, enchs.Count)); i++)
			{
				int want = enchs[i % enchs.Count];
				yield return Fresh();
				yield return Choose(_idA, enchant: true, want, viaClient: i % 2 == 1, "up.enchant." + i);
				yield return CompleteUntilImproved(desks, _cabA, 4f);
				CBlueprintStore st = Store(_cabA);
				Check("up.enchant." + i + ".result", st.HasBeenUpgraded && st.ApplianceID == want, "want " + AName(want) + " got " + AName(st.ApplianceID));
				yield return NextNight(desks, want, "up.enchant." + i);
			}

			Log("PHASE reserve rule: upgrade chosen, enchantment random -> the enchanting desk leaves A alone");
			yield return Fresh();
			int chosen = ups[0];
			yield return Choose(_idA, enchant: false, chosen, viaClient: false, "up.reserve");
			DesksSettings.Targeting = false;
			yield return CompleteFor(new[] { _ench }, 2f);
			Check("up.reserve.vanilla-targeting", Store(_cabA).ApplianceID == _bp.ID && !Store(_cabA).HasBeenUpgraded, "enchanting desk next to A, vanilla targeting: A still " + AName(Store(_cabA).ApplianceID) + ", desk target " + Target(_ench));
			DesksSettings.Targeting = true;
			yield return CompleteFor(new[] { _ench }, 2f);
			Check("up.reserve.qol-targeting", Store(_cabA).ApplianceID == _bp.ID && !Store(_cabA).HasBeenUpgraded, "A still " + AName(Store(_cabA).ApplianceID) + ", desk target " + Target(_ench));
			int refused = UpgradeChoicePatch.RefusedCount;
			// The desk runs out on its own (not manual, a hundredth of a second left) while it is kept on A.
			for (int round = 0; round < 3 && UpgradeChoicePatch.RefusedCount == refused; round++)
			{
				ForceTarget(_ench, _cabA);
				Complete(_ench);
				for (int n = 0; n < 20 && UpgradeChoicePatch.RefusedCount == refused; n++)
				{
					yield return null;
					if (UpgradeChoicePatch.RefusedCount == refused)
					{
						ForceTarget(_ench, _cabA);
					}
				}
			}
			Release(new[] { _ench });
			Check("up.reserve.forced-target", Store(_cabA).ApplianceID == _bp.ID && !Store(_cabA).HasBeenUpgraded && UpgradeChoicePatch.RefusedCount > refused, "enchanting desk forced onto A as it finished: refused " + (UpgradeChoicePatch.RefusedCount - refused) + "x, A still " + AName(Store(_cabA).ApplianceID));
			Check("up.reserve.choice-kept", DeskHost.Model.Get(_idA)?.ChosenUpgrade == chosen, "the choice survives the refusals");
			yield return CompleteUntilImproved(new[] { _r1 }, _cabA, 4f);
			Check("up.reserve.research-applies", Store(_cabA).ApplianceID == chosen, "then research: " + AName(Store(_cabA).ApplianceID));

			Log("PHASE repro: the old behaviour (no reserve rule) - the enchanting desk finishes first on a cabinet with a chosen upgrade");
			UpgradeChoicePatch.ReserveRule = false;
			yield return Fresh();
			chosen = ups[ups.Count - 1];
			yield return Choose(_idA, enchant: false, chosen, viaClient: false, "up.repro");
			yield return CompleteUntilImproved(new[] { _ench }, _cabA, 4f);
			int got = Store(_cabA).ApplianceID;
			UpgradeChoicePatch.ReserveRule = true;
			Check("up.repro.symptom", got != chosen && enchs.Contains(got), "chose upgrade " + AName(chosen) + ", enchanting desk finished first -> " + AName(got) + " (the user's report)");
		}
		else
		{
			Log("SKIP enchant phases - " + Name(_blueprint) + " has no enchantments");
		}

		Log("PHASE control: choice off -> vanilla random, always one of the options");
		DesksSettings.UpgradeChoice = false;
		HashSet<int> seen = new HashSet<int>();
		bool allValid = true;
		for (int i = 0; i < 8; i++)
		{
			yield return Fresh();
			yield return CompleteUntilImproved(new[] { _r1, _r2 }, _cabA, 4f);
			int got = Store(_cabA).ApplianceID;
			seen.Add(got);
			allValid &= ups.Contains(got);
		}
		DesksSettings.UpgradeChoice = true;
		Check("up.control.random-valid", allValid, "results " + string.Join(", ", seen.Select(AName)));
		Info("control: " + seen.Count + " distinct results over 8 random upgrades");

		Log("PHASE real night: Prep Station upgraded to the choice, the day ends, vanilla resets the flags, next day every desk finishes again");
		_bp = _prep;
		yield return Fresh();
		yield return Choose(_idA, enchant: false, frozen, viaClient: false, "up.cycle");
		yield return CompleteUntilImproved(desks, _cabA, 4f);
		Check("up.cycle.result", Store(_cabA).ApplianceID == frozen && Store(_cabA).HasBeenUpgraded, "A " + AName(Store(_cabA).ApplianceID));
		yield return EndDayReal();
		desks = Refind();
		Check("up.cycle.night", Has<SIsNightTime>(), "night=" + Has<SIsNightTime>());
		Check("up.cycle.flags-reset-by-vanilla", Store(_cabA).ApplianceID == frozen && !Store(_cabA).HasBeenUpgraded, "ClearUpgradedStatus at the start of night: upgraded=" + Store(_cabA).HasBeenUpgraded);
		Check("up.cycle.greyed", !DeskHost.Model.IsEnabled(DeskKind.Research, _idA) && !DeskHost.Model.IsEnabled(DeskKind.Enchant, _idA), "A ignored by research + enchanting after the chosen result");
		yield return StartDayReal("day 2");
		desks = Refind();
		yield return CompleteFor(desks, 2.5f);
		Check("up.cycle.next-day-kept", Store(_cabA).ApplianceID == frozen && !Store(_cabA).HasBeenUpgraded, "day 2, every desk finished for 2.5 s: A " + AName(Store(_cabA).ApplianceID) + " (the enchanting desk would make it Pickling Station without the grey-out)");
		Info("counters: applied " + UpgradeChoicePatch.AppliedCount + ", refused " + UpgradeChoicePatch.RefusedCount);
		RestoreManual();
	}

	/// <summary>Fresh blueprint (<see cref="_bp" />) in A and F1, A re-enabled for research + enchanting, choices cleared.</summary>
	private IEnumerator Fresh()
	{
		SetStore(_cabA, _bp);
		SetStore(_cabF1, _bp);
		// Two frames: DeskWorld observes the new blueprint before a choice is made for it.
		yield return null;
		yield return null;
		int id = Id(_cabA);
		if (id != 0)
		{
			DeskNet.Request(DeskOp.Enable(DeskKind.Research, id, on: true));
			DeskNet.Request(DeskOp.Enable(DeskKind.Enchant, id, on: true));
			DeskNet.Request(DeskOp.Choose(id, enchant: false, 0));
			DeskNet.Request(DeskOp.Choose(id, enchant: true, 0));
		}
		yield return null;
	}

	/// <summary>Chooses like the F5 window (host) or like a client's channel message arriving at the host.</summary>
	private IEnumerator Choose(int cab, bool enchant, int appliance, bool viaClient, string name)
	{
		DeskOp op = DeskOp.Choose(cab, enchant, appliance);
		if (viaClient)
		{
			int before = DeskHost.Model.Version;
			CoreChannel.DispatchHost(ChannelEnvelope.Wrap(DeskCodec.OpTag, DeskCodec.EncodeOp(op)));
			bool snap = DeskCodec.TryDecodeSnapshot(DeskNet.LastSnapshot, out DeskModel clientView);
			CabinetInfo seen = snap ? clientView.Get(cab) : null;
			Check(name + ".client-reply", DeskHost.Model.Version != before && seen != null && (enchant ? seen.ChosenEnchant : seen.ChosenUpgrade) == appliance && seen.ChosenFor == _bp.ID, "the host answered the client's message with a snapshot carrying the choice");
		}
		else
		{
			DeskNet.Request(op);
		}
		yield return null;
		yield return null;
		CabinetInfo info = DeskHost.Model.Get(cab);
		Check(name + ".recorded", info != null && (enchant ? info.ChosenEnchant : info.ChosenUpgrade) == appliance && info.ChosenFor == _bp.ID, "chose " + AName(appliance) + (enchant ? " (enchantment)" : " (upgrade)") + " for " + AName(info?.ApplianceId ?? 0));
	}

	/// <summary>"The next night" (vanilla ClearUpgradedStatus resets the flag), then every desk finishes again: the cabinet must keep the chosen result.</summary>
	private IEnumerator NextNight(Entity[] desks, int want, string name)
	{
		CBlueprintStore st = Store(_cabA);
		st.HasBeenUpgraded = false;
		_em.SetComponentData(_cabA, st);
		yield return CompleteFor(desks, 1.5f);
		st = Store(_cabA);
		Check(name + ".next-night-kept", st.ApplianceID == want && !st.HasBeenUpgraded, "A " + AName(st.ApplianceID) + " upgraded=" + st.HasBeenUpgraded + " (no second, random improvement)");
	}

	private IEnumerator CompleteUntilImproved(Entity[] desks, Entity cab, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < until && !Store(cab).HasBeenUpgraded)
		{
			foreach (Entity desk in desks)
			{
				Complete(desk);
			}
			yield return null;
		}
		Release(desks);
		yield return null;
	}

	private IEnumerator CompleteFor(Entity[] desks, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < until)
		{
			foreach (Entity desk in desks)
			{
				Complete(desk);
			}
			yield return null;
		}
		Release(desks);
	}

	/// <summary>Back to vanilla: the desk needs a player again (else it keeps finishing on its own every few seconds).</summary>
	private void Release(Entity[] desks)
	{
		foreach (Entity desk in desks)
		{
			if (_em.Exists(desk) && _em.HasComponent<CTakesDuration>(desk))
			{
				CTakesDuration d = _em.GetComponentData<CTakesDuration>(desk);
				d.Manual = _manualDefault;
				d.Remaining = d.Total;
				_em.SetComponentData(desk, d);
			}
		}
	}

	/// <summary>Lets the desk's own duration run out next frame (no player needed, a hundredth of a second left).</summary>
	private void Complete(Entity desk)
	{
		if (!_em.Exists(desk) || !_em.HasComponent<CTakesDuration>(desk))
		{
			return;
		}
		CTakesDuration d = _em.GetComponentData<CTakesDuration>(desk);
		if (!_manual.ContainsKey(desk))
		{
			_manual[desk] = d.Manual;
			if (_manual.Count == 1)
			{
				_manualDefault = d.Manual;
			}
		}
		d.Manual = false;
		d.IsLocked = false;
		d.Active = true;
		d.Remaining = 0.01f;
		_em.SetComponentData(desk, d);
	}

	private void RestoreManual()
	{
		foreach (KeyValuePair<Entity, bool> pair in _manual)
		{
			if (_em.Exists(pair.Key) && _em.HasComponent<CTakesDuration>(pair.Key))
			{
				CTakesDuration d = _em.GetComponentData<CTakesDuration>(pair.Key);
				d.Manual = pair.Value;
				_em.SetComponentData(pair.Key, d);
			}
		}
	}

	private void ForceTarget(Entity desk, Entity cab)
	{
		CDeskTarget t = _em.GetComponentData<CDeskTarget>(desk);
		t.Target = cab;
		t.NextTarget = float.MaxValue;
		_em.SetComponentData(desk, t);
	}

	// ---------------------------------------------------------------- real day / night

	private bool Has<T>() where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.CalculateEntityCount() > 0;
	}

	private int DestroyScheduled()
	{
		using EntityQuery scheduled = _em.CreateEntityQuery(ComponentType.ReadOnly<CScheduledCustomer>());
		int n = scheduled.CalculateEntityCount();
		_em.DestroyEntity(scheduled);
		return n;
	}

	/// <summary>
	/// After a day / night change: the world, A, F1 and the three desks found again by tile (they may have been
	/// recreated), with a log of what changed.
	/// </summary>
	private Entity[] Refind()
	{
		World w = FindWorld();
		if (w != null && w != _world)
		{
			Info("world changed: " + _world?.Name + " -> " + w.Name);
			_world = w;
			_em = w.EntityManager;
			_tiles = w.GetExistingSystem<TileManager>();
		}
		Entity oldA = _cabA;
		Entity oldR1 = _r1;
		_cabA = At<CBlueprintStore>(_tileA, false);
		_cabF1 = At<CBlueprintStore>(_tileF1, false);
		_r1 = At<CDeskTarget>(_deskTiles[0], false);
		_r2 = At<CDeskTarget>(_deskTiles[1], false);
		_ench = At<CDeskTarget>(_deskTiles[2], true);
		_research = _r1;
		int idA = Id(_cabA);
		Info("refind: A " + oldA + " -> " + _cabA + " (id " + _idA + " -> " + idA + ", holds " + AName(Store(_cabA).ApplianceID) + "), R1 " + oldR1 + " -> " + _r1 + ", R2 " + _r2 + ", E " + _ench + "; cabinets " + CountOf<CBlueprintStore>() + " desks " + CountOf<CDeskTarget>());
		Check("up.rebind." + (++_refinds), oldA == _cabA || (idA != 0 && idA == _idA), "A " + (oldA == _cabA ? "same entity" : "recreated by the game") + ": F5 id " + _idA + " -> " + idA + " (priority, grey-out and choice belong to the id)");
		if (idA != 0)
		{
			_idA = idA;
		}
		if (Id(_cabF1) != 0)
		{
			_idF1 = Id(_cabF1);
		}
		return new[] { _r1, _r2, _ench };
	}

	private Entity At<T>(Vector2Int tile, bool enchanting) where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<T>(), ComponentType.ReadOnly<CPosition>());
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity e in all)
		{
			Vector3 p = _em.GetComponentData<CPosition>(e).Position;
			if (Mathf.RoundToInt(p.x) == tile.x && Mathf.RoundToInt(p.z) == tile.y && (typeof(T) != typeof(CDeskTarget) || _em.HasComponent<CDeskRequiresEnchantment>(e) == enchanting))
			{
				return e;
			}
		}
		return Entity.Null;
	}

	private int CountOf<T>() where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.CalculateEntityCount();
	}

	/// <summary>No customers during the test (an unserved group would end the run).</summary>
	private int ClearCustomers()
	{
		int n;
		using (EntityQuery scheduled = _em.CreateEntityQuery(ComponentType.ReadOnly<CScheduledCustomer>()))
		{
			n = scheduled.CalculateEntityCount();
			_em.DestroyEntity(scheduled);
		}
		using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<CCustomerGroup>());
		using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
		foreach (Entity g in groups)
		{
			if (_em.HasComponent<CGroupMember>(g))
			{
				foreach (CGroupMember m in _em.GetBuffer<CGroupMember>(g).ToNativeArray(Allocator.Temp))
				{
					if (_em.Exists(m.Customer))
					{
						_em.DestroyEntity(m.Customer);
					}
				}
			}
			_em.DestroyEntity(g);
			n++;
		}
		return n;
	}

	/// <summary>Dismisses popups (accepts choice popups, takes the first card offered).</summary>
	private int ClosePopups()
	{
		int closed = 0;
		using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<CUnlockSelectPopup>()))
		{
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				if (!_em.HasComponent<CUnlockSelectPopupResult>(e) && _em.HasComponent<CUnlockSelectPopupOption>(e))
				{
					DynamicBuffer<CUnlockSelectPopupOption> options = _em.GetBuffer<CUnlockSelectPopupOption>(e);
					if (options.Length > 0)
					{
						_em.AddComponentData(e, new CUnlockSelectPopupResult { Selection = options[0].Entity });
						closed++;
					}
				}
			}
		}
		using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadWrite<CPopup>()))
		{
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				if (_em.HasComponent<CGenericChoicePopup>(e))
				{
					CGenericChoicePopup c = _em.GetComponentData<CGenericChoicePopup>(e);
					if (c.Decision == GenericChoiceDecision.None)
					{
						c.Decision = GenericChoiceDecision.Accept;
						_em.SetComponentData(e, c);
						closed++;
					}
					continue;
				}
				CPopup p = _em.GetComponentData<CPopup>(e);
				if (!p.Dismiss)
				{
					p.Dismiss = true;
					_em.SetComponentData(e, p);
					closed++;
				}
			}
		}
		return closed;
	}

	/// <summary>Starts the day the way the game's own "start anyway" does (StartNewDay.STriggerStartDay).</summary>
	private IEnumerator StartDayReal(string label)
	{
		float until = Time.realtimeSinceStartup + 60f;
		while (!Has<SIsDayTime>() && Time.realtimeSinceStartup < until)
		{
			ClosePopups();
			using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<CPreventStartDayPost>()))
			{
				_em.RemoveComponent<CPreventStartDayPost>(q);
			}
			if (!Has<StartNewDay.STriggerStartDay>())
			{
				_em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
			}
			yield return new WaitForSecondsRealtime(0.5f);
		}
		yield return new WaitForSecondsRealtime(1f);
		int removed = DestroyScheduled();
		Info(label + ": daytime=" + Has<SIsDayTime>() + " scheduled customers removed=" + removed + " popups closed=" + ClosePopups());
	}

	/// <summary>Ends the day: no customers, clock just before closing time, QoL's manual day end off for the test.</summary>
	private IEnumerator EndDayReal()
	{
		bool? savedDayEnd = global::PlateUpQoL.Builder.DayEnd.DayEndMode.TestOverride;
		global::PlateUpQoL.Builder.DayEnd.DayEndMode.TestOverride = false;
		float until = Time.realtimeSinceStartup + 40f;
		while (!Has<SIsNightTime>() && Time.realtimeSinceStartup < until)
		{
			ClearCustomers();
			using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadWrite<STime>()))
			{
				if (q.CalculateEntityCount() == 1)
				{
					STime time = q.GetSingleton<STime>();
					if (time.TimeOfDayUnbounded < 0.995f)
					{
						time.TimeOfDayUnbounded = 0.995f;
						time.TimeOfDay = 0.995f;
						time.SecondsSinceDayBegan = 0.995f * time.DayLength;
						q.SetSingleton(time);
					}
				}
			}
			yield return new WaitForSecondsRealtime(0.25f);
		}
		yield return new WaitForSecondsRealtime(1.5f);
		Info("end of day: night=" + Has<SIsNightTime>() + " popups closed=" + ClosePopups());
		global::PlateUpQoL.Builder.DayEnd.DayEndMode.TestOverride = savedDayEnd;
	}

	// ---------------------------------------------------------------- helpers

	private string Target(Entity desk)
	{
		if (!_em.Exists(desk) || !_em.HasComponent<CDeskTarget>(desk))
		{
			return "-";
		}
		Entity t = _em.GetComponentData<CDeskTarget>(desk).Target;
		return (t == _cabA) ? "A" : (t == _cabF1) ? "F1" : t.ToString();
	}

	private CBlueprintStore Store(Entity cab)
	{
		return (_em.Exists(cab) && _em.HasComponent<CBlueprintStore>(cab)) ? _em.GetComponentData<CBlueprintStore>(cab) : default(CBlueprintStore);
	}

	private static string AName(int id)
	{
		Appliance a = DeskClassifier.Appliance(id);
		return (a == null) ? id.ToString() : (a.name + "#" + id);
	}

	private static string Names(List<Appliance> list)
	{
		return (list == null) ? "-" : string.Join(", ", list.Select((Appliance x) => (x == null) ? "null" : x.name));
	}

	private void DescribeBlueprints()
	{
		foreach (Appliance x in GameData.Main.Get<Appliance>().Where((Appliance x) => x.name != null && x.name.IndexOf("Prep", StringComparison.OrdinalIgnoreCase) >= 0))
		{
			Info("blueprint " + Name(x) + " upgrades [" + Names(x.Upgrades) + "] enchantments [" + Names(x.Enchantments) + "]");
		}
	}

	private void DescribeDurations()
	{
		foreach (Entity d in new[] { _r1, _r2, _ench })
		{
			if (_em.Exists(d) && _em.HasComponent<CTakesDuration>(d))
			{
				CTakesDuration t = _em.GetComponentData<CTakesDuration>(d);
				Info("duration " + d + " total=" + t.Total + " remaining=" + t.Remaining + " active=" + t.Active + " manual=" + t.Manual + " mode=" + t.Mode + " locked=" + t.IsLocked + " target=" + Target(d));
			}
		}
	}
}
