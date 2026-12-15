using System;
using System.Collections.Generic;

namespace PlateUpQoL.Dishes.Logic;

/// <summary>Grid direction of a neighbour tile (x east, z north).</summary>
public struct DishTileStep
{
	public int X;

	public int Z;

	public DishTileStep(int x, int z)
	{
		X = x;
		Z = z;
	}

	public override string ToString() => "(" + X + "," + Z + ")";
}

/// <summary>What the unload system sees of the cabinet (pure copy of the vanilla components it reads).</summary>
public struct DishCabinetState
{
	/// <summary>CItemProvider.Available / Maximum.</summary>
	public int Available;

	public int Maximum;

	/// <summary>The provider holds plain dirty plates (ProvidedItem == Plate - Dirty, not a group).</summary>
	public bool HoldsDirty;

	/// <summary>The provider holds plain clean plates (ProvidedItem == Plate, not a group).</summary>
	public bool HoldsClean;

	/// <summary>Has CIsInactive (idle, not washing).</summary>
	public bool Inactive;

	/// <summary>CTakesDuration.Active (a wash is running or just ended this frame).</summary>
	public bool DurationActive;

	/// <summary>CPreventUse / CPreventItemTransfer / held by a player / on fire: never touched.</summary>
	public bool Blocked;
}

/// <summary>One neighbour tile, as the unload system sees its occupant.</summary>
public struct DishUnloadTarget
{
	/// <summary>An appliance occupies the tile.</summary>
	public bool Exists;

	/// <summary>Its CItemProvider.Matches(Plate): a provider of plain clean plates.</summary>
	public bool ProvidesPlate;

	public bool PreventReturns;

	public bool DirectInsertionOnly;

	public int Available;

	public int Maximum;

	/// <summary>CPreventUse / CPreventItemTransfer / held / on fire.</summary>
	public bool Blocked;

	/// <summary>A washer (any appliance that turns its provider into another item: vanilla Dish Washer, Wash Basin, another cabinet).</summary>
	public bool IsWasher;

	/// <summary>TileManager.CanReach(cabinet tile, neighbour tile): no wall between them.</summary>
	public bool Reachable;
}

/// <summary>
/// Pure rules of the Dish Cabinet (WP19, design §2.K.3 + user K-U4). No Unity / game types, so tests/Dishes/OfflineTests and the
/// in-game self-test (mono.*) run the same checks (<see cref="DishCabinetRuleChecks"/>).
/// </summary>
public static class DishCabinetRules
{
	/// <summary>Plates per wash (vanilla Dish Washer: 4).</summary>
	public const int Capacity = 8;

	/// <summary>Vanilla Dish Washer CTakesDuration.Total (asset value, tools/gdo-extract 2026-12-14); used only when the GDO cannot be read.</summary>
	public const float FallbackVanillaTotal = 10f;

	/// <summary>F1 wash speed (K-U4): duration = vanilla Dish Washer duration ÷ speed.</summary>
	public const float SpeedMin = 0.5f;

	public const float SpeedMax = 5f;

	public const float SpeedStep = 0.25f;

	public const float SpeedDefault = 1f;

	/// <summary>Seconds between two plates moved to a neighbouring plate stack.</summary>
	public const float UnloadInterval = 0.25f;

	/// <summary>Vanilla components of the Dish Washer the cabinet does not copy (it does not spill).</summary>
	public static readonly string[] DroppedProperties = { "CCausesSpills" };

	/// <summary>Vanilla components the cabinet adds to the Dish Washer copy (progress bar; tip leftovers into it like a Wash Basin).</summary>
	public static readonly string[] AddedProperties = { "CDisplayDuration", "CApplianceSinkBin" };

	/// <summary>Price ladder of normal appliances (KitchenData.PriceTier names, cheapest first).</summary>
	public static readonly string[] PriceLadder = { "Free", "VeryCheap", "Cheap", "MediumCheap", "Medium", "Expensive", "VeryExpensive", "ExtremelyExpensive" };

	/// <summary>The tier one step above <paramref name="tier"/> on <see cref="PriceLadder"/> (the top and unknown names stay).</summary>
	public static string NextPriceTier(string tier)
	{
		int i = Array.IndexOf(PriceLadder, tier);
		return i < 0 || i >= PriceLadder.Length - 1 ? tier : PriceLadder[i + 1];
	}

	/// <summary>The F1 speed made safe: NaN / non-positive → default, else clamped to [<see cref="SpeedMin"/>, <see cref="SpeedMax"/>].</summary>
	public static float ClampSpeed(float speed)
	{
		if (float.IsNaN(speed) || float.IsInfinity(speed) || speed <= 0f)
		{
			return SpeedDefault;
		}
		return Math.Max(SpeedMin, Math.Min(SpeedMax, speed));
	}

	/// <summary>Wash duration of a cabinet: vanilla Dish Washer duration ÷ speed (K-U4: 1 = vanilla, 0.5 = twice as long, 5 = a fifth).</summary>
	public static float WashTotal(float vanillaTotal, float speed)
	{
		float baseTotal = vanillaTotal > 0f && !float.IsNaN(vanillaTotal) && !float.IsInfinity(vanillaTotal) ? vanillaTotal : FallbackVanillaTotal;
		return baseTotal / ClampSpeed(speed);
	}

	/// <summary>
	/// The duration may be rewritten now: only while no wash runs (vanilla UpdateTakesDuration copies Total into Remaining when the
	/// wash starts, so a running wash keeps its length) and when it differs.
	/// </summary>
	public static bool ShouldSyncTotal(float current, float wanted, bool durationActive)
	{
		return !durationActive && Math.Abs(current - wanted) > 0.0001f;
	}

	/// <summary>Start a full cabinet by itself: setting on, 8 of 8 dirty plates, idle, not locked.</summary>
	public static bool ShouldAutoStart(DishCabinetState s, bool settingOn)
	{
		return settingOn && s.HoldsDirty && s.Maximum > 0 && s.Available >= s.Maximum && s.Inactive && !s.DurationActive && !s.Blocked;
	}

	/// <summary>Clean plates may leave the idle cabinet: setting on, clean, at least one, idle, not locked.</summary>
	public static bool CanUnload(DishCabinetState s, bool settingOn)
	{
		return settingOn && s.HoldsClean && s.Available > 0 && s.Inactive && !s.DurationActive && !s.Blocked;
	}

	/// <summary>A neighbour takes one clean plate: a plate provider with room that accepts returns, reachable, not a washer.</summary>
	public static bool Accepts(DishUnloadTarget t)
	{
		return t.Exists && t.ProvidesPlate && !t.IsWasher && !t.PreventReturns && !t.DirectInsertionOnly && t.Maximum > 0 && t.Available < t.Maximum && !t.Blocked && t.Reachable;
	}

	/// <summary>Index of the first accepting neighbour in <see cref="NeighbourOrder"/> order, or -1.</summary>
	public static int PickUnloadTarget(IReadOnlyList<DishUnloadTarget> inOrder)
	{
		if (inOrder == null)
		{
			return -1;
		}
		for (int i = 0; i < inOrder.Count; i++)
		{
			if (Accepts(inOrder[i]))
			{
				return i;
			}
		}
		return -1;
	}

	/// <summary>
	/// Grid step of the cabinet's door side: the model's door faces the appliance's local -Z (like the drawer of a vanilla counter,
	/// the side the camera sees at identity rotation), so it is minus the rounded CPosition forward (<paramref name="forwardX"/>,
	/// <paramref name="forwardZ"/>).
	/// </summary>
	public static DishTileStep DoorStep(float forwardX, float forwardZ)
	{
		if (Math.Abs(forwardX) > Math.Abs(forwardZ))
		{
			return new DishTileStep(forwardX > 0f ? -1 : 1, 0);
		}
		return new DishTileStep(0, forwardZ > 0f ? -1 : 1);
	}

	/// <summary>
	/// Unload order (design §2.2): in front of the door, the cabinet's right, its left, behind it. "Right" is seen from the cabinet
	/// looking out of its door: door (x, z) → right (z, −x), left (−z, x); for a door facing north (0, 1) right is east (1, 0).
	/// </summary>
	public static DishTileStep[] NeighbourOrder(DishTileStep door)
	{
		DishTileStep right = new DishTileStep(door.Z, -door.X);
		DishTileStep left = new DishTileStep(-door.Z, door.X);
		DishTileStep back = new DishTileStep(-door.X, -door.Z);
		return new[] { door, right, left, back };
	}

	/// <summary>Plates to show in the cabinet's 8 rack slots for a provider amount (vanilla LimitedItemSourceView: slot i shows when i &lt; amount).</summary>
	public static int ShownPlates(int amount, int slots)
	{
		return Math.Max(0, Math.Min(amount, slots));
	}
}
