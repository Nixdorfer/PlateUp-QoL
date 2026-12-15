using System;
using System.Collections.Generic;
using Kitchen.Layouts;
using PlateUpQoL.Builder;
using PlateUpQoL.Core;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using PlateUpQoL.Sushi.Net.Logic;
using PlateUpQoL.Sushi.Runtime;

namespace PlateUpQoL.Sushi.Net;

/// <summary>
/// Walls / doors and the belt (WP16, design §H "编辑器 / 穿普通门", P4):
/// <list type="bullet">
/// <item>an apply whose lanes pass ordinary doors turns them into hatches (half walls) in the same apply, through the Builder's
/// host construction (<see cref="ConstructionSystem.ApplyNow"/>; free, silent = not an F8 step: undo / undo all keep the hatches);</item>
/// <item>the Builder guard: F8 refuses a wall or any door on an edge a lane crosses (edge tools on every player,
/// <see cref="EditContext.EdgeRefusal"/>; again on the host for every applied layout, <see cref="ConstructionSystem.LayoutGuard"/>),
/// key <see cref="SushiCrossing.Key"/>. Module off: no guard (vanilla F8).</item>
/// </list>
/// The front door is never crossed (the belt rules refuse it before).
/// </summary>
public static class SushiDoors
{
	/// <summary>Write the Builder's layout backup for a conversion (the self-test turns it off: no file of its own left).</summary>
	public static bool Backup = true;

	/// <summary>Conversions done (self-test, diagnostics).</summary>
	public static int Conversions { get; private set; }

	/// <summary>Refusals of the guard (edge tool or host).</summary>
	public static int Refusals { get; private set; }

	private static int _edgesVersion = -1;

	private static HashSet<SushiEdge> _edges = new HashSet<SushiEdge>();

	private static bool _registered;

	public static void Register()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		EditContext.EdgeRefusal = RefuseEdge;
		ConstructionSystem.LayoutGuard = GuardLayout;
	}

	/// <summary>Edges the running belt crosses (cached per belt version; client copy on a client).</summary>
	public static HashSet<SushiEdge> Crossed
	{
		get
		{
			if (_edgesVersion != SushiHost.Version)
			{
				_edgesVersion = SushiHost.Version;
				_edges = SushiCrossing.Edges(SushiHost.Track);
			}
			return _edges;
		}
	}

	private static SushiEdge EdgeOf(LayoutPosition a, LayoutPosition b) => new SushiEdge(SushiSiteReader.Tile(a), SushiSiteReader.Tile(b));

	/// <summary>Edge tool check: a wall / door on a crossed edge is refused.</summary>
	public static string RefuseEdge(LayoutPosition a, LayoutPosition b, FeatureType type)
	{
		if (!QolGate.Sushi || Crossed.Count == 0 || !Crossed.Contains(EdgeOf(a, b)) || SushiCrossing.Allows(SushiSiteReader.KindOf(type)))
		{
			return null;
		}
		Refusals++;
		return SushiCrossing.Key;
	}

	/// <summary>Effective belt kind of an edge in a blueprint (a wall when either side is not an interior tile).</summary>
	public static SushiEdgeKind KindIn(LayoutBlueprint bp, SushiEdge e)
	{
		LayoutPosition a = SushiSiteReader.Position(e.A);
		LayoutPosition b = SushiSiteReader.Position(e.B);
		if (bp == null || !Editing.EditableEdge(bp, a, b))
		{
			return SushiEdgeKind.Wall;
		}
		return SushiSiteReader.KindOf(Editing.EdgeType(bp, a, b));
	}

	/// <summary>Host guard of every applied layout: no new wall / door on a crossed edge.</summary>
	public static string GuardLayout(LayoutBlueprint before, LayoutBlueprint next)
	{
		if (!QolGate.Sushi || Crossed.Count == 0)
		{
			return null;
		}
		SushiEdge? bad = SushiCrossing.Violation(SushiHost.Track, e => KindIn(before, e), e => KindIn(next, e));
		if (bad == null)
		{
			return null;
		}
		Refusals++;
		SushiModule.Log("layout refused: " + SushiCrossing.Key + " at " + bad.Value.A + "|" + bad.Value.B);
		return SushiCrossing.Key;
	}

	/// <summary>
	/// Host: turns the given ordinary doors into hatches now (one silent Builder job). Null when done, else the error (nothing
	/// changed then).
	/// </summary>
	public static string ConvertToHatches(IEnumerable<SushiEdge> doors)
	{
		ConstructionSystem cs = ConstructionSystem.Current;
		if (cs == null)
		{
			return "srv.nightOnly";
		}
		LayoutBlueprint next;
		List<SushiEdge> hatched = new List<SushiEdge>();
		try
		{
			next = cs.Read();
			int n = 0;
			foreach (SushiEdge e in doors)
			{
				LayoutPosition a = SushiSiteReader.Position(e.A);
				LayoutPosition b = SushiSiteReader.Position(e.B);
				if (KindIn(next, e) != SushiEdgeKind.Door)
				{
					return "srv.notApplied";
				}
				Editing.Set(next, a, b, FeatureType.Hatch);
				hatched.Add(e);
				n++;
			}
			if (n == 0)
			{
				return null;
			}
		}
		catch (Exception ex)
		{
			return ex.Message;
		}
		string error = cs.ApplyNow(new ConstructionJob
		{
			Layout = next,
			Paid = false,
			Silent = true,
			NoBackup = !Backup,
			// not an F8 step: "undo" / "undo all" keep the hatches (else the guard refuses them and the player's own undo is lost)
			CarryOver = delegate(LayoutBlueprint target)
			{
				foreach (SushiEdge e in hatched)
				{
					LayoutPosition a = SushiSiteReader.Position(e.A);
					LayoutPosition b = SushiSiteReader.Position(e.B);
					if (Editing.EditableEdge(target, a, b) && SushiSiteReader.KindOf(Editing.EdgeType(target, a, b)) == SushiEdgeKind.Door)
					{
						Editing.Set(target, a, b, FeatureType.Hatch);
					}
				}
			}
		});
		if (error == null)
		{
			Conversions++;
			SushiModule.Log("crossed doors turned into hatches");
		}
		return error;
	}
}
