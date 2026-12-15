using System.Collections.Generic;

namespace PlateUpQoL.Tables.Logic;

/// <summary>Facing of a table in layout space (forward = +Z = Up). Same snapping as the game's OrientationHelpers.</summary>
public enum TableFacing
{
	Up = 0,
	Right = 1,
	Down = 2,
	Left = 3
}

/// <summary>Axis of a table: rotation modulo 180° (a symmetric table looks the same at 0° and 180°).</summary>
public enum TableAxis
{
	/// <summary>Facing Up or Down (rotation 0° / 180°; identity = the game's default for new tables).</summary>
	NorthSouth = 0,

	/// <summary>Facing Right or Left (rotation 90° / 270°).</summary>
	EastWest = 1
}

/// <summary>Where the facing of a dropped table came from (<see cref="TablesAxisRules.ChooseDropFacing"/>).</summary>
public enum DropFacingSource
{
	/// <summary>A touching table of the same kind in the same room (first in the game's preferred order Up, Right, Left, Down).</summary>
	Neighbour,

	/// <summary>The facing the table had before it was picked up.</summary>
	Remembered,

	/// <summary>Nothing known: identity (facing Up), like new tables and the starting layout.</summary>
	Default
}

/// <summary>
/// Pure rules of the dining table module (design §2 D1, tables.md §2; no Unity / game types, offline-tested):
/// tables join only with the same axis; a table put down takes the axis of a touching table of its kind, else the axis it
/// had before it was picked up, else identity (instead of the game's "back to the wall" rotation, which splits a row of
/// tables along a side wall from the ones in the middle of the room).
/// </summary>
public static class TablesAxisRules
{
	/// <summary>The game's preferred rotation order of a dropped appliance (OrientationHelpers.PreferredRotations).</summary>
	public static readonly TableFacing[] PreferredOrder = { TableFacing.Up, TableFacing.Right, TableFacing.Left, TableFacing.Down };

	/// <summary>
	/// Facing of a rotated forward vector (x, z): mirrors OrientationHelpers.GetRelativeOrientation(0, forward) with its 0.1 dead
	/// zone, so float noise of a 90° / 180° / 270° quaternion snaps the same way the game snaps it.
	/// </summary>
	public static TableFacing FacingOfForward(float x, float z)
	{
		if (x > 0.1f)
		{
			return TableFacing.Right;
		}
		if (x < -0.1f)
		{
			return TableFacing.Left;
		}
		if (z < -0.1f)
		{
			return TableFacing.Down;
		}
		return TableFacing.Up;
	}

	public static TableAxis AxisOf(TableFacing facing) => facing == TableFacing.Right || facing == TableFacing.Left ? TableAxis.EastWest : TableAxis.NorthSouth;

	public static TableAxis AxisOfForward(float x, float z) => AxisOf(FacingOfForward(x, z));

	/// <summary>Layout offset (x, z) of a facing (Up = +Z).</summary>
	public static (int x, int z) Offset(TableFacing facing)
	{
		switch (facing)
		{
		case TableFacing.Right:
			return (1, 0);
		case TableFacing.Down:
			return (0, -1);
		case TableFacing.Left:
			return (-1, 0);
		default:
			return (0, 1);
		}
	}

	/// <summary>Yaw in degrees (clockwise seen from above, Up = 0, Right = 90) of a facing.</summary>
	public static float Yaw(TableFacing facing) => (int)facing * 90f;

	/// <summary>Whether two table sets may join: always with the rule off, else only with the same axis.</summary>
	public static bool MayJoin(TableAxis a, TableAxis b, bool ruleOn) => !ruleOn || a == b;

	/// <summary>True when a table set holds parts of both axes (it must be split; the game reassembles it the same frame).</summary>
	public static bool IsMixed(IEnumerable<TableAxis> parts)
	{
		bool any = false;
		TableAxis first = TableAxis.NorthSouth;
		foreach (TableAxis a in parts)
		{
			if (!any)
			{
				any = true;
				first = a;
			}
			else if (a != first)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Facing of a dropped mergeable table. <paramref name="neighbours"/>: per <see cref="PreferredOrder"/> entry the facing of the
	/// touching table that could join it (same appliance, same room, not individual), or null. First neighbour wins, then
	/// <paramref name="remembered"/>, then Up (identity).
	/// </summary>
	public static TableFacing ChooseDropFacing(IList<TableFacing?> neighbours, TableFacing? remembered, out DropFacingSource source)
	{
		if (neighbours != null)
		{
			foreach (TableFacing? n in neighbours)
			{
				if (n.HasValue)
				{
					source = DropFacingSource.Neighbour;
					return n.Value;
				}
			}
		}
		if (remembered.HasValue)
		{
			source = DropFacingSource.Remembered;
			return remembered.Value;
		}
		source = DropFacingSource.Default;
		return TableFacing.Up;
	}

	/// <summary>
	/// Whether the drop override applies to a table kind: mergeable (not individual) and without blocked sides. Tables with
	/// PreventSitting sides (bar, basic cloth, service counter) keep the game's wall rotation: their seats depend on it.
	/// </summary>
	public static bool KeepsAxisOnDrop(bool isTable, bool isIndividual, bool anyPreventSitting) => isTable && !isIndividual && !anyPreventSitting;
}
