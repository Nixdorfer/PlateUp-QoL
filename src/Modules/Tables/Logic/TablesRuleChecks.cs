using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Tables.Logic;

/// <summary>
/// Checks of the pure dining table rules (<see cref="TablesAxisRules"/>, <see cref="TablesMergeModel"/>). Run by
/// tests/Tables/OfflineTests and again on the game's Mono runtime by the in-game self-test (mono.*).
/// </summary>
public static class TablesRuleChecks
{
	public static void Run(Action<string, bool, string> check)
	{
		Facing(check);
		Joining(check);
		Drop(check);
		Model(check);
	}

	private static (float x, float z) Forward(double yawDegrees)
	{
		double r = yawDegrees * Math.PI / 180.0;
		return ((float)Math.Sin(r), (float)Math.Cos(r));
	}

	private static void Facing(Action<string, bool, string> check)
	{
		(double yaw, TableFacing want)[] cases =
		{
			(0, TableFacing.Up), (90, TableFacing.Right), (180, TableFacing.Down), (270, TableFacing.Left), (-90, TableFacing.Left),
			(360, TableFacing.Up), (450, TableFacing.Right), (0.01, TableFacing.Up), (-0.01, TableFacing.Up), (89.99, TableFacing.Right),
			(90.01, TableFacing.Right), (179.999, TableFacing.Down), (180.001, TableFacing.Down), (269.99, TableFacing.Left), (5, TableFacing.Up)
		};
		foreach ((double yaw, TableFacing want) in cases)
		{
			(float x, float z) = Forward(yaw);
			TableFacing got = TablesAxisRules.FacingOfForward(x, z);
			check("facing.yaw" + yaw.ToString(System.Globalization.CultureInfo.InvariantCulture), got == want, got + " (want " + want + ")");
		}
		// float noise of a quaternion product (math.mul of RotateY(pi/2) twice): tiny x, z ~ -1.
		check("facing.noise-180", TablesAxisRules.FacingOfForward(-4.37e-8f, -1f) == TableFacing.Down && TablesAxisRules.FacingOfForward(1e-7f, 0.99999994f) == TableFacing.Up, "");
		check("facing.dead-zone-matches-game", TablesAxisRules.FacingOfForward(0.1f, 0.99f) == TableFacing.Up && TablesAxisRules.FacingOfForward(0.11f, 0.99f) == TableFacing.Right && TablesAxisRules.FacingOfForward(-0.11f, 0.99f) == TableFacing.Left, "GetRelativeOrientation uses a 0.1 margin");
		check("axis.up-down-north-south", TablesAxisRules.AxisOf(TableFacing.Up) == TableAxis.NorthSouth && TablesAxisRules.AxisOf(TableFacing.Down) == TableAxis.NorthSouth, "");
		check("axis.left-right-east-west", TablesAxisRules.AxisOf(TableFacing.Left) == TableAxis.EastWest && TablesAxisRules.AxisOf(TableFacing.Right) == TableAxis.EastWest, "");
		check("axis.mod-180", Enumerable.Range(0, 8).All(k => TablesAxisRules.AxisOfForward(Forward(k * 90).x, Forward(k * 90).z) == TablesAxisRules.AxisOfForward(Forward(k * 90 + 180).x, Forward(k * 90 + 180).z)), "a table and the same table turned 180° have one axis");
		check("offset.directions", TablesAxisRules.Offset(TableFacing.Up) == (0, 1) && TablesAxisRules.Offset(TableFacing.Right) == (1, 0) && TablesAxisRules.Offset(TableFacing.Down) == (0, -1) && TablesAxisRules.Offset(TableFacing.Left) == (-1, 0), "");
		check("offset.matches-facing", Enum.GetValues(typeof(TableFacing)).Cast<TableFacing>().All(f => TablesAxisRules.FacingOfForward(TablesAxisRules.Offset(f).x, TablesAxisRules.Offset(f).z) == f), "");
		check("yaw.of-facing", TablesAxisRules.Yaw(TableFacing.Right) == 90f && TablesAxisRules.Yaw(TableFacing.Left) == 270f && Enum.GetValues(typeof(TableFacing)).Cast<TableFacing>().All(f => TablesAxisRules.FacingOfForward(Forward(TablesAxisRules.Yaw(f)).x, Forward(TablesAxisRules.Yaw(f)).z) == f), "");
		check("preferred-order.game", TablesAxisRules.PreferredOrder.SequenceEqual(new[] { TableFacing.Up, TableFacing.Right, TableFacing.Left, TableFacing.Down }), "OrientationHelpers.PreferredRotations");
	}

	private static void Joining(Action<string, bool, string> check)
	{
		check("join.same-axis", TablesAxisRules.MayJoin(TableAxis.NorthSouth, TableAxis.NorthSouth, true) && TablesAxisRules.MayJoin(TableAxis.EastWest, TableAxis.EastWest, true), "");
		check("join.cross-axis-refused", !TablesAxisRules.MayJoin(TableAxis.NorthSouth, TableAxis.EastWest, true) && !TablesAxisRules.MayJoin(TableAxis.EastWest, TableAxis.NorthSouth, true), "");
		check("join.rule-off-always", TablesAxisRules.MayJoin(TableAxis.NorthSouth, TableAxis.EastWest, false), "");
		check("mixed.empty-single-uniform", !TablesAxisRules.IsMixed(new TableAxis[0]) && !TablesAxisRules.IsMixed(new[] { TableAxis.EastWest }) && !TablesAxisRules.IsMixed(new[] { TableAxis.EastWest, TableAxis.EastWest, TableAxis.EastWest }), "");
		check("mixed.detected", TablesAxisRules.IsMixed(new[] { TableAxis.NorthSouth, TableAxis.NorthSouth, TableAxis.EastWest }) && TablesAxisRules.IsMixed(new[] { TableAxis.EastWest, TableAxis.NorthSouth }), "");
	}

	private static void Drop(Action<string, bool, string> check)
	{
		TableFacing f = TablesAxisRules.ChooseDropFacing(new TableFacing?[] { null, TableFacing.Right, TableFacing.Up, null }, TableFacing.Down, out DropFacingSource s);
		check("drop.first-neighbour-wins", f == TableFacing.Right && s == DropFacingSource.Neighbour, f + "/" + s);
		f = TablesAxisRules.ChooseDropFacing(new TableFacing?[] { null, null, null, null }, TableFacing.Left, out s);
		check("drop.remembered", f == TableFacing.Left && s == DropFacingSource.Remembered, f + "/" + s);
		f = TablesAxisRules.ChooseDropFacing(new TableFacing?[] { null, null, null, null }, null, out s);
		check("drop.default-identity", f == TableFacing.Up && s == DropFacingSource.Default, f + "/" + s);
		f = TablesAxisRules.ChooseDropFacing(null, null, out s);
		check("drop.no-list", f == TableFacing.Up && s == DropFacingSource.Default, "");
		f = TablesAxisRules.ChooseDropFacing(new TableFacing?[] { TableFacing.Down }, TableFacing.Right, out s);
		check("drop.neighbour-over-remembered", f == TableFacing.Down && s == DropFacingSource.Neighbour, "");
		check("drop.kinds", TablesAxisRules.KeepsAxisOnDrop(true, false, false) && !TablesAxisRules.KeepsAxisOnDrop(true, true, true) && !TablesAxisRules.KeepsAxisOnDrop(true, true, false) && !TablesAxisRules.KeepsAxisOnDrop(true, false, true) && !TablesAxisRules.KeepsAxisOnDrop(false, false, false), "joinable without blocked sides only (bar / basic cloth / service counter keep the wall rotation)");
	}

	private static void Model(Action<string, bool, string> check)
	{
		// Two touching tables of one axis join; turning one by 90° splits them, by 180° rejoins.
		TablesMergeModel m = new TablesMergeModel();
		TablesMergeModel.Table a = m.Add(0, 0);
		TablesMergeModel.Table b = m.Add(1, 0);
		m.Update();
		check("model.pair-joins", m.SetCount == 1 && m.SameSet(a, b), "sets=" + m.SetCount);
		b.Facing = TableFacing.Right;
		m.Update();
		check("model.turn-90-splits", m.SetCount == 2 && !m.SameSet(a, b), "sets=" + m.SetCount);
		b.Facing = TableFacing.Down;
		m.Update();
		check("model.turn-180-rejoins", m.SetCount == 1 && m.SameSet(a, b), "sets=" + m.SetCount);
		a.Facing = TableFacing.Left;
		b.Facing = TableFacing.Right;
		m.Update();
		check("model.both-east-west-join", m.SetCount == 1 && m.SameSet(a, b) && m.EverySetUniform, "sets=" + m.SetCount);

		// A row N-E-N: three sets (the middle one blocks the bridge); turn the ends east-west: one set.
		m = new TablesMergeModel();
		a = m.Add(0, 0);
		b = m.Add(1, 0, TableFacing.Right);
		TablesMergeModel.Table c = m.Add(2, 0);
		m.Update();
		check("model.row-mixed-three-sets", m.SetCount == 3, "sets=" + m.SetCount);
		a.Facing = TableFacing.Right;
		c.Facing = TableFacing.Left;
		m.Update();
		check("model.row-uniform-one-set", m.SetCount == 1 && m.EverySetUniform, "sets=" + m.SetCount);
		c.Facing = TableFacing.Up;
		m.Update();
		check("model.row-end-turned", m.SetCount == 2 && m.SameSet(a, b) && !m.SameSet(b, c), "sets=" + m.SetCount);

		// Rule switched off: everything touching joins (vanilla), also sets that existed before.
		m.SwitchOff();
		m.Update();
		check("model.rule-off-vanilla", m.SetCount == 1 && m.SameSet(a, c), "sets=" + m.SetCount);
		m.RuleOn = true;
		m.Update();
		check("model.rule-back-on-splits", m.SetCount == 2 && !m.SameSet(b, c), "sets=" + m.SetCount);

		// 3x3 block in a checkerboard of axes: nothing joins; uniform: one set; insertion order does not matter.
		m = new TablesMergeModel();
		for (int x = 0; x < 3; x++)
		{
			for (int z = 0; z < 3; z++)
			{
				m.Add(x, z, (x + z) % 2 == 0 ? TableFacing.Up : TableFacing.Right);
			}
		}
		m.Update();
		check("model.checkerboard-no-joins", m.SetCount == 9, "sets=" + m.SetCount);
		foreach (TablesMergeModel.Table t in m.Tables)
		{
			t.Facing = TableFacing.Down;
		}
		m.Update();
		check("model.block-uniform-one-set", m.SetCount == 1, "sets=" + m.SetCount);
		// L-shape: arm along X north-south, arm along Z east-west -> two sets meeting at the corner (corner keeps its own axis).
		m = new TablesMergeModel();
		for (int x = 0; x < 3; x++)
		{
			m.Add(x, 0);
		}
		for (int z = 1; z < 3; z++)
		{
			m.Add(0, z, TableFacing.Right);
		}
		m.Update();
		check("model.l-shape-two-sets", m.SetCount == 2 && m.EverySetUniform, "sets=" + m.SetCount);
		bool orderFree = true;
		for (int seed = 1; seed <= 12; seed++)
		{
			TablesMergeModel r = new TablesMergeModel();
			Random rnd = new Random(seed);
			List<(int x, int z, TableFacing f)> cells = new List<(int, int, TableFacing)>();
			for (int x = 0; x < 4; x++)
			{
				for (int z = 0; z < 4; z++)
				{
					if (rnd.Next(5) > 0)
					{
						cells.Add((x, z, rnd.Next(2) == 0 ? TableFacing.Up : TableFacing.Left));
					}
				}
			}
			TablesMergeModel r2 = new TablesMergeModel();
			foreach ((int x, int z, TableFacing f) in cells)
			{
				r.Add(x, z, f);
			}
			foreach ((int x, int z, TableFacing f) in cells.AsEnumerable().Reverse())
			{
				r2.Add(x, z, f);
			}
			r.Update();
			r2.Update();
			if (r.SetCount != r2.SetCount || r.SetCount != Components(cells) || !r.EverySetUniform)
			{
				orderFree = false;
			}
		}
		check("model.sets-are-same-axis-components", orderFree, "12 random grids: sets = connected components of same-axis tables, either insertion order");

		// Vanilla still separates: other appliance, other room, individual, waiting vs normal.
		m = new TablesMergeModel();
		m.Add(0, 0);
		m.Add(1, 0, applianceId: 2);
		m.Add(0, 1, room: 2);
		m.Add(-1, 0, individual: true);
		m.Add(0, -1, waiting: true);
		m.Update();
		check("model.vanilla-separations-kept", m.SetCount == 5, "sets=" + m.SetCount);

		// A row along a left wall, then out into the room: vanilla drop facings split it, the rule's facings keep it whole.
		Func<int, int, int> room = (x, z) => x >= 0 && x <= 4 && z >= 0 && z <= 4 ? 1 : 0;
		TableFacing atWall = TablesMergeModel.VanillaDropFacing(0, 2, room);
		TableFacing inside = TablesMergeModel.VanillaDropFacing(1, 2, room);
		check("model.vanilla-drop-wall-facing", atWall == TableFacing.Left && inside == TableFacing.Up, atWall + "/" + inside);
		TablesMergeModel v = new TablesMergeModel();
		v.Add(0, 2, atWall);
		v.Add(1, 2, inside);
		v.Add(2, 2, TablesMergeModel.VanillaDropFacing(2, 2, room));
		v.Update();
		check("model.vanilla-drop-splits-row", v.SetCount == 2, "sets=" + v.SetCount + " (the reason for the drop rule)");
		TablesMergeModel q = new TablesMergeModel();
		q.Add(1, 2, q.RuleDropFacing(1, 2, 1, 1, null, out DropFacingSource s1));
		q.Add(0, 2, q.RuleDropFacing(0, 2, 1, 1, null, out DropFacingSource s2));
		q.Add(2, 2, q.RuleDropFacing(2, 2, 1, 1, null, out DropFacingSource s3));
		q.Update();
		check("model.rule-drop-keeps-row", q.SetCount == 1 && s1 == DropFacingSource.Default && s2 == DropFacingSource.Neighbour && s3 == DropFacingSource.Neighbour, "sets=" + q.SetCount + " " + s1 + "/" + s2 + "/" + s3);
		TablesMergeModel w = new TablesMergeModel();
		w.Add(0, 3, TableFacing.Right);
		TableFacing joined = w.RuleDropFacing(0, 2, 1, 1, TableFacing.Up, out DropFacingSource s4);
		check("model.rule-drop-follows-neighbour-axis", joined == TableFacing.Right && s4 == DropFacingSource.Neighbour, joined + "/" + s4);
		TableFacing otherKind = w.RuleDropFacing(0, 2, 7, 1, TableFacing.Left, out DropFacingSource s5);
		check("model.rule-drop-ignores-other-kinds", otherKind == TableFacing.Left && s5 == DropFacingSource.Remembered, otherKind + "/" + s5);
	}

	/// <summary>Connected components of same-axis 4-neighbour tables (expected set count).</summary>
	private static int Components(List<(int x, int z, TableFacing f)> cells)
	{
		Dictionary<(int, int), TableAxis> at = cells.ToDictionary(c => (c.x, c.z), c => TablesAxisRules.AxisOf(c.f));
		HashSet<(int, int)> seen = new HashSet<(int, int)>();
		int n = 0;
		foreach ((int, int) start in at.Keys)
		{
			if (!seen.Add(start))
			{
				continue;
			}
			n++;
			Stack<(int x, int z)> stack = new Stack<(int, int)>();
			stack.Push(start);
			while (stack.Count > 0)
			{
				(int x, int z) p = stack.Pop();
				foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
				{
					(int, int) q = (p.x + dx, p.z + dz);
					if (at.TryGetValue(q, out TableAxis ax) && ax == at[(p.x, p.z)] && seen.Add(q))
					{
						stack.Push(q);
					}
				}
			}
		}
		return n;
	}
}
