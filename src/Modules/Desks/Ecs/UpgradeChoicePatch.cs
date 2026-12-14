using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;
using PlateUpQoL.Desks.Logic;
using Unity.Entities;

namespace PlateUpQoL.Desks.Ecs;

/// <summary>
/// Chosen upgrade / enchantment results (desks.md §4.2). A prefix on the lambda body of
/// <c>ImproveBlueprintAfterDuration</c> checks, with vanilla's own conditions, whether this call will upgrade
/// (or enchant) the target cabinet; if the cabinet has a valid chosen result it swaps <c>Appliance.Upgrades</c>
/// (or <c>Enchantments</c>) for a one-item list. The vanilla body ALWAYS runs (price, discount, copy, CIsBroken,
/// clearing the target stay vanilla); the finalizer puts the original list back whatever happens; the postfix
/// marks the choice as used (decision 1). Unlike Rigged Upgrades: no skipped body, no structural change, no
/// component on the cabinet.
/// </summary>
internal static class UpgradeChoicePatch
{
	internal struct Swap
	{
		public Appliance Appliance;

		public List<Appliance> Original;

		public bool Enchant;

		public Entity Cabinet;

		public int CabId;

		public int Target;
	}

	private static ImproveBlueprintAfterDuration _system;

	private static bool _warned;

	public static bool Installed { get; private set; }

	public static void Apply(Harmony harmony)
	{
		MethodInfo onUpdate = AccessTools.Method(typeof(ImproveBlueprintAfterDuration), "OnUpdate");
		Type job = AccessTools.FirstInner(typeof(ImproveBlueprintAfterDuration), (Type t) => t.Name.Contains("LambdaJob0"));
		MethodInfo body = (job != null) ? AccessTools.Method(job, "OriginalLambdaBody") : null;
		if (onUpdate == null || body == null)
		{
			DesksModule.Warn("ImproveBlueprintAfterDuration lambda not found: upgrade choice disabled (targeting still works)");
			return;
		}
		harmony.Patch(onUpdate, prefix: new HarmonyMethod(typeof(UpgradeChoicePatch), nameof(CaptureSystem)));
		harmony.Patch(body, prefix: new HarmonyMethod(typeof(UpgradeChoicePatch), nameof(Prefix)), postfix: new HarmonyMethod(typeof(UpgradeChoicePatch), nameof(Postfix)), finalizer: new HarmonyMethod(typeof(UpgradeChoicePatch), nameof(Finalizer)));
		Installed = true;
	}

	private static void CaptureSystem(ImproveBlueprintAfterDuration __instance)
	{
		_system = __instance;
	}

	private static void Prefix(Entity desk, ref CDeskTarget target, ref CTakesDuration duration, out Swap __state)
	{
		__state = default(Swap);
		if (!DesksModule.Active || !DesksSettings.UpgradeChoice || !DeskHost.Live || _system == null)
		{
			return;
		}
		try
		{
			// Same early-outs as the vanilla body.
			if (!duration.Active || duration.Remaining > 0f || target.Target == default(Entity))
			{
				return;
			}
			EntityManager em = _system.EntityManager;
			if (!em.Exists(target.Target) || !em.HasComponent<CBlueprintStore>(target.Target))
			{
				return;
			}
			CBlueprintStore store = em.GetComponentData<CBlueprintStore>(target.Target);
			Appliance output = DeskClassifier.Appliance(store.ApplianceID);
			if (!store.InUse || output == null || store.HasBeenUpgraded)
			{
				return;
			}
			int cabId = DeskHost.CabIdOf(target.Target);
			CabinetInfo cab = DeskHost.Model.Get(cabId);
			if (cab == null)
			{
				return;
			}
			bool upgrades = em.HasComponent<CModifyBlueprintStoreAfterDuration>(desk) && em.GetComponentData<CModifyBlueprintStoreAfterDuration>(desk).PerformUpgrade && output.HasUpgrades;
			bool enchants = !upgrades && em.HasComponent<CEnchantBlueprintAfterDuration>(desk) && output.HasEnchantments;
			if (!upgrades && !enchants)
			{
				return;
			}
			List<Appliance> list = upgrades ? output.Upgrades : output.Enchantments;
			int chosen = upgrades ? cab.ChosenUpgrade : cab.ChosenEnchant;
			int pick = TargetPicker.ResolveChoice(chosen, cab.ChosenFor, store.ApplianceID, list.Where((Appliance a) => a != null).Select((Appliance a) => a.ID).ToList());
			if (pick == 0)
			{
				return;
			}
			Appliance forced = list.First((Appliance a) => a != null && a.ID == pick);
			__state = new Swap
			{
				Appliance = output,
				Original = list,
				Enchant = enchants,
				Cabinet = target.Target,
				CabId = cabId,
				Target = pick
			};
			if (enchants)
			{
				output.Enchantments = new List<Appliance> { forced };
			}
			else
			{
				output.Upgrades = new List<Appliance> { forced };
			}
		}
		catch (Exception ex)
		{
			Restore(ref __state);
			Warn(ex);
		}
	}

	private static void Postfix(Swap __state)
	{
		if (!DesksModule.Active || __state.Appliance == null || _system == null)
		{
			return;
		}
		try
		{
			EntityManager em = _system.EntityManager;
			if (em.Exists(__state.Cabinet) && em.HasComponent<CBlueprintStore>(__state.Cabinet))
			{
				CBlueprintStore store = em.GetComponentData<CBlueprintStore>(__state.Cabinet);
				if (store.HasBeenUpgraded && store.ApplianceID == __state.Target)
				{
					DeskHost.Model.OnChosenApplied(__state.CabId);
					DesksModule.Log("chosen result applied: cabinet " + __state.CabId + " -> " + __state.Target);
				}
			}
		}
		catch (Exception ex)
		{
			Warn(ex);
		}
	}

	[global::PlateUpQoL.Core.QolGateExempt("Safety: puts back the GameData upgrade/enchantment list the prefix swapped; no-op when the prefix did nothing (module off).")]
	private static Exception Finalizer(Exception __exception, Swap __state)
	{
		Restore(ref __state);
		return __exception;
	}

	private static void Restore(ref Swap state)
	{
		if (state.Appliance == null || state.Original == null)
		{
			return;
		}
		if (state.Enchant)
		{
			state.Appliance.Enchantments = state.Original;
		}
		else
		{
			state.Appliance.Upgrades = state.Original;
		}
	}

	private static void Warn(Exception ex)
	{
		if (!_warned)
		{
			_warned = true;
			DesksModule.Warn("upgrade choice failed: " + ex);
		}
	}
}
