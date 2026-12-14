using System;
using System.Collections.Generic;

namespace PlateUpQoL.Desks.Logic;

/// <summary>The three indicators a blueprint cabinet can show (vanilla CCabinetModifier Upgrades / Duplicates / MakesFree).</summary>
[Flags]
public enum CabIcon
{
	None = 0,
	/// <summary>Research flask (CCabinetModifier.Upgrades; the enchanting desk sets the same flag).</summary>
	Upgrade = 1,
	/// <summary>Copier (CCabinetModifier.Duplicates).</summary>
	Copy = 2,
	/// <summary>Discount tag (CCabinetModifier.MakesFree).</summary>
	MakeFree = 4
}

/// <summary>Something that can light a cabinet's indicator: a desk, or another effect source vanilla put in its CAffectedBy.</summary>
public struct IconSource
{
	/// <summary>Desk kind; null = not a desk this module knows.</summary>
	public DeskKind? Kind;

	/// <summary>QoL decides this desk's targets (module on, targeting on, kind on): it lights a cabinet iff it would respond to it.</summary>
	public bool Managed;

	/// <summary>Vanilla CAppliesEffect.IsActive (false while held, for example).</summary>
	public bool Active;

	/// <summary>The source's own CCabinetModifier flags.</summary>
	public CabIcon Effect;

	/// <summary>Vanilla: the source is in the cabinet's CAffectedBy (effect range).</summary>
	public bool VanillaInRange;

	/// <summary>Managed desks: the cabinet is inside the desk's targeting scope.</summary>
	public bool InScope;
}

/// <summary>
/// Which indicators a cabinet shows (desks.md §4.3, bug "flask / copier don't follow the F5 settings"). Vanilla lights
/// them by effect range only; a desk QoL manages lights a cabinet exactly when it would respond to it: inside its
/// scope, enabled for its kind (priority &gt; 0) and eligible (same rules as the targeting). Pure so it can be tested offline.
/// </summary>
public static class CabinetIcons
{
	public static CabIcon Of(bool upgrades, bool duplicates, bool makesFree)
	{
		return (upgrades ? CabIcon.Upgrade : CabIcon.None) | (duplicates ? CabIcon.Copy : CabIcon.None) | (makesFree ? CabIcon.MakeFree : CabIcon.None);
	}

	/// <summary>A desk of this kind would respond to the cabinet: known, enabled (not greyed) and eligible (Eligible).</summary>
	public static bool Responds(DeskModel model, DeskKind kind, int cabId)
	{
		CabinetInfo cab = model?.Get(cabId);
		return cab != null && model.IsEnabled(kind, cabId) && Eligible(kind, cab);
	}

	/// <summary>
	/// The targeting's own eligibility (vanilla DeskPickTarget.MeetsConditions plus "not held"), stricter than the page
	/// (DeskRules.Visible): already upgraded / copied / original-is-copy / made free tonight is shown on the page but
	/// never picked, so it must not light the indicator either. Neither is a cabinet reserved for the other improving
	/// desk's chosen result (DeskRules.LeftForOtherDesk).
	/// </summary>
	private static bool Reserved(DeskKind kind, CabinetInfo cab)
	{
		return ReserveApplies() && DeskRules.LeftForOtherDesk(kind, cab);
	}

	/// <summary>Whether the targeting applies the reserve rule now (chosen results on); offline tests: always.</summary>
	public static System.Func<bool> ReserveApplies = () => true;

	public static bool Eligible(DeskKind kind, CabinetInfo cab)
	{
		if (cab == null || !cab.Has(CabFlags.InUse) || cab.Has(CabFlags.Held))
		{
			return false;
		}
		switch (kind)
		{
		case DeskKind.Research:
			return cab.Has(CabFlags.CanUpgrade) && !cab.Has(CabFlags.Upgraded) && !Reserved(kind, cab);
		case DeskKind.Enchant:
			return cab.Has(CabFlags.CanEnchant) && !cab.Has(CabFlags.Upgraded) && !Reserved(kind, cab);
		case DeskKind.Copy:
			return !cab.Has(CabFlags.Copied) && !cab.Has(CabFlags.OrigIsCopy);
		case DeskKind.Discount:
			return cab.Price > 1 && !cab.Has(CabFlags.MadeFree);
		default:
			return DeskRules.Visible(kind, cab);
		}
	}

	/// <summary>The cabinet is inside a desk's scope (same rule as the targeting: Adjacent = the 8 neighbours in the same room).</summary>
	public static bool InScope(DeskScope scope, int dx, int dz, bool sameRoom)
	{
		switch (scope)
		{
		case DeskScope.Adjacent:
			return sameRoom && Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && (dx != 0 || dz != 0);
		case DeskScope.Room:
			return sameRoom;
		default:
			return true;
		}
	}

	public static CabIcon Contribution(in IconSource source, DeskModel model, int cabId)
	{
		if (!source.Active)
		{
			return CabIcon.None;
		}
		if (source.Managed && source.Kind.HasValue)
		{
			return (source.InScope && Responds(model, source.Kind.Value, cabId)) ? source.Effect : CabIcon.None;
		}
		return source.VanillaInRange ? source.Effect : CabIcon.None;
	}

	/// <summary>The cabinet's indicators: its own defaults plus every source's contribution (vanilla Reset + Combine).</summary>
	public static CabIcon Compute(CabIcon defaults, IEnumerable<IconSource> sources, DeskModel model, int cabId)
	{
		CabIcon icons = defaults;
		if (sources != null)
		{
			foreach (IconSource source in sources)
			{
				icons |= Contribution(in source, model, cabId);
			}
		}
		return icons;
	}
}
