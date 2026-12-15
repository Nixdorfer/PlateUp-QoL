using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Tables.Logic;

/// <summary>
/// Pure model of the game's table grouping (AssembleTableSets) with this module's rule (the TablesAxisSplit step: dissolve the set
/// of a turned table and every mixed set; the JoinTableSets refusal), for the offline tests and the in-game Mono checks. One
/// table per tile.
/// </summary>
public sealed class TablesMergeModel
{
	public sealed class Table
	{
		public int X;

		public int Z;

		public int Room = 1;

		public int ApplianceId = 1;

		public bool Individual;

		public bool Waiting;

		public TableFacing Facing = TableFacing.Up;

		/// <summary>Set id (0 = unassigned).</summary>
		public int Set;

		public TableAxis Axis => TablesAxisRules.AxisOf(Facing);
	}

	/// <summary>Neighbour order of the game (LayoutHelpers.Directions): the result does not depend on it.</summary>
	private static readonly (int dx, int dz)[] Directions = { (1, 0), (-1, 0), (0, 1), (0, -1) };

	public readonly List<Table> Tables = new List<Table>();

	/// <summary>Set id → parts in join order (parts[0] = the table the set was created for).</summary>
	public readonly Dictionary<int, List<Table>> Sets = new Dictionary<int, List<Table>>();

	public bool RuleOn = true;

	private int _nextSet = 1;

	private readonly Dictionary<Table, TableAxis> _lastAxis = new Dictionary<Table, TableAxis>();

	public Table Add(int x, int z, TableFacing facing = TableFacing.Up, int applianceId = 1, int room = 1, bool individual = false, bool waiting = false)
	{
		Table t = new Table { X = x, Z = z, Facing = facing, ApplianceId = applianceId, Room = room, Individual = individual, Waiting = waiting };
		Tables.Add(t);
		return t;
	}

	public Table At(int x, int z) => Tables.FirstOrDefault(t => t.X == x && t.Z == z);

	/// <summary>One table update: the split step (rule on), then the game's assembly of every unassigned table.</summary>
	public void Update()
	{
		if (!RuleOn)
		{
			_lastAxis.Clear();
		}
		else
		{
			foreach (Table t in Tables.Where(t => t.Set != 0).ToList())
			{
				if (_lastAxis.TryGetValue(t, out TableAxis last) && last != t.Axis && t.Set != 0)
				{
					Dissolve(t.Set);
				}
			}
			foreach (int id in Sets.Keys.ToList())
			{
				if (TablesAxisRules.IsMixed(Sets[id].Select(p => p.Axis)))
				{
					Dissolve(id);
				}
			}
		}
		foreach (Table t in Tables.Where(t => t.Set == 0).ToList())
		{
			int set = _nextSet++;
			t.Set = set;
			Sets[set] = new List<Table> { t };
			if (t.Individual)
			{
				continue;
			}
			foreach ((int dx, int dz) in Directions)
			{
				Table n = At(t.X + dx, t.Z + dz);
				if (n == null || n.Room != t.Room || n.Set == 0 || n.ApplianceId != t.ApplianceId || n.Individual || n.Waiting != t.Waiting)
				{
					continue;
				}
				Join(t.Set, n.Set);
			}
		}
		if (RuleOn)
		{
			foreach (Table t in Tables.Where(t => t.Set != 0))
			{
				_lastAxis[t] = t.Axis;
			}
		}
	}

	/// <summary>The rule was switched off: every set dissolves once and regroups like vanilla.</summary>
	public void SwitchOff()
	{
		RuleOn = false;
		_lastAxis.Clear();
		foreach (int id in Sets.Keys.ToList())
		{
			Dissolve(id);
		}
	}

	private void Join(int set1, int set2)
	{
		if (set1 == set2)
		{
			return;
		}
		if (!TablesAxisRules.MayJoin(Sets[set1][0].Axis, Sets[set2][0].Axis, RuleOn))
		{
			return;
		}
		foreach (Table p in Sets[set2])
		{
			p.Set = set1;
			Sets[set1].Add(p);
		}
		Sets.Remove(set2);
	}

	private void Dissolve(int set)
	{
		foreach (Table p in Sets[set])
		{
			p.Set = 0;
		}
		Sets.Remove(set);
	}

	/// <summary>Number of sets with at least one table.</summary>
	public int SetCount => Sets.Count;

	public bool SameSet(Table a, Table b) => a.Set != 0 && a.Set == b.Set;

	/// <summary>Every set holds one axis (the invariant the JoinTableSets check relies on).</summary>
	public bool EverySetUniform => !RuleOn || Sets.Values.All(s => !TablesAxisRules.IsMixed(s.Select(p => p.Axis)));

	/// <summary>
	/// The facing the game's PerformDrop gives an appliance dropped on (x, z): first direction in Up, Right, Left, Down order whose
	/// neighbour is in another room (<paramref name="roomAt"/>), else Up.
	/// </summary>
	public static TableFacing VanillaDropFacing(int x, int z, Func<int, int, int> roomAt)
	{
		int room = roomAt(x, z);
		foreach (TableFacing f in TablesAxisRules.PreferredOrder)
		{
			(int dx, int dz) = TablesAxisRules.Offset(f);
			if (roomAt(x + dx, z + dz) != room)
			{
				return f;
			}
		}
		return TableFacing.Up;
	}

	/// <summary>This module's facing of a table dropped on (x, z) (<see cref="TablesAxisRules.ChooseDropFacing"/>).</summary>
	public TableFacing RuleDropFacing(int x, int z, int applianceId, int room, TableFacing? remembered, out DropFacingSource source)
	{
		List<TableFacing?> neighbours = new List<TableFacing?>();
		foreach (TableFacing f in TablesAxisRules.PreferredOrder)
		{
			(int dx, int dz) = TablesAxisRules.Offset(f);
			Table n = At(x + dx, z + dz);
			neighbours.Add(n != null && n.Room == room && n.ApplianceId == applianceId && !n.Individual ? n.Facing : (TableFacing?)null);
		}
		return TablesAxisRules.ChooseDropFacing(neighbours, remembered, out source);
	}
}
