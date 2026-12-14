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
/// <para>Research and enchanting desks share one improvement per cabinet per night, so the first desk to finish
/// wins. A cabinet whose upgrade is chosen but whose enchantment is random (or the other way round) is reserved
/// for the desk kind that was chosen (<see cref="DeskRules.LeftForOtherDesk" />): a postfix on
/// <c>DeskPickTarget.MeetsConditions</c> keeps the other kind from targeting it (QoL and vanilla targeting), and
/// should that desk still finish on it, the prefix lets the desk lose its target instead of improving at random.</para>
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

	/// <summary>The MeetsConditions postfix (reserved cabinets) is installed.</summary>
	public static bool GuardInstalled { get; private set; }

	/// <summary>Self-test counters: chosen results applied, random improvements refused on a reserved cabinet.</summary>
	internal static int AppliedCount;

	internal static int RefusedCount;

	/// <summary>Self-test only: false reproduces the bug (no reserve rule, the first desk to finish wins).</summary>
	internal static bool ReserveRule = true;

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
		MethodInfo meets = AccessTools.Method(typeof(DeskPickTarget), "MeetsConditions");
		try
		{
			if (meets == null)
			{
				throw new MissingMethodException("DeskPickTarget.MeetsConditions");
			}
			harmony.Patch(meets, postfix: new HarmonyMethod(typeof(UpgradeChoicePatch), nameof(MeetsPostfix)));
			GuardInstalled = true;
		}
		catch (Exception ex)
		{
			// The improvement-time guard in Prefix still keeps the chosen result; desks just may waste a run on it.
			DesksModule.Warn("MeetsConditions postfix not installed (" + ex.Message + "): reserved cabinets are only guarded when a desk finishes");
		}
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
			if (ReserveRule && DeskRules.LeftForOtherDesk(enchants ? DeskKind.Enchant : DeskKind.Research, cab))
			{
				// This desk would improve at random and replace the other kind's chosen result: the desk drops the
				// target (vanilla's body then returns at once) and retargets next frame.
				target.Target = default(Entity);
				target.NextTarget = 0f;
				RefusedCount++;
				DesksModule.Log("cabinet " + cabId + " is reserved for its chosen " + (enchants ? "upgrade" : "enchantment") + ": " + (enchants ? "enchanting" : "research") + " desk " + desk + " left it alone");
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
					AppliedCount++;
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

	/// <summary>Vanilla and QoL targeting: a desk may not take a cabinet reserved for the other kind's chosen result.</summary>
	private static void MeetsPostfix(Entity ent, CDeskTarget conditions, bool needs_enchant, ref bool __result)
	{
		if (!__result || !DesksModule.Active || !DesksSettings.UpgradeChoice || !DeskHost.Live)
		{
			return;
		}
		try
		{
			if (Reserved(ent, conditions, needs_enchant))
			{
				__result = false;
			}
		}
		catch (Exception ex)
		{
			Warn(ex);
		}
	}

	/// <summary>The cabinet is reserved for the other improving desk kind (see <see cref="DeskRules.LeftForOtherDesk" />).</summary>
	internal static bool Reserved(Entity cab, CDeskTarget conditions, bool needsEnchant)
	{
		DeskKind kind;
		if (needsEnchant)
		{
			kind = DeskKind.Enchant;
		}
		else if (conditions.RequireUpgrade)
		{
			kind = DeskKind.Research;
		}
		else
		{
			return false;
		}
		int id = DeskHost.CabIdOf(cab);
		if (id == 0)
		{
			return false;
		}
		// Decision 1: a cabinet whose chosen result was applied is greyed for research and enchanting desks. QoL
		// targeting skips greyed cabinets itself; vanilla targeting (Targeting off, or this kind off) must too, or the
		// next day a desk improves it again at random.
		if (!DeskHost.Model.IsEnabled(kind, id))
		{
			return true;
		}
		return ReserveRule && DeskRules.LeftForOtherDesk(kind, DeskHost.Model.Get(id));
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
