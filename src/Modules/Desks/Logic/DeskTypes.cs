using System;

namespace PlateUpQoL.Desks.Logic;

/// <summary>The desk types that work on blueprint cabinets. The value is also the bit in masks and the index in per-kind arrays.</summary>
public enum DeskKind
{
	Research = 0,
	Discount = 1,
	Copy = 2,
	Enchant = 3
}

/// <summary>What the host observed about a cabinet this frame (vanilla components, read only).</summary>
[Flags]
public enum CabFlags
{
	None = 0,
	InUse = 1,
	Upgraded = 2,
	MadeFree = 4,
	Copied = 8,
	OrigIsCopy = 16,
	Held = 32,
	CanUpgrade = 64,
	CanEnchant = 128
}

/// <summary>Which cabinets a desk may target.</summary>
public enum DeskScope
{
	/// <summary>Vanilla: the 8 neighbouring tiles, same room.</summary>
	Adjacent = 0,
	/// <summary>Every cabinet in the desk's room.</summary>
	Room = 1,
	/// <summary>Every cabinet in the restaurant (default).</summary>
	Restaurant = 2
}

/// <summary>Where a newly placed cabinet goes in every priority list.</summary>
public enum NewCabinetPolicy
{
	AppendEnabled = 0,
	AppendDisabled = 1,
	Top = 2
}

/// <summary>Copy page colouring (user decision 5: full = red, original-is-a-copy = yellow; full wins).</summary>
public enum CopyState
{
	Normal = 0,
	Full = 1,
	OriginalIsCopy = 2
}

public static class DeskKinds
{
	public const int Count = 4;

	public static readonly DeskKind[] All = { DeskKind.Research, DeskKind.Discount, DeskKind.Copy, DeskKind.Enchant };

	public static int Bit(DeskKind kind)
	{
		return 1 << (int)kind;
	}

	public static bool InMask(int mask, DeskKind kind)
	{
		return (mask & Bit(kind)) != 0;
	}

	public static bool IsValid(int value)
	{
		return value >= 0 && value < Count;
	}
}
