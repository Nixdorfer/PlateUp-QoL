using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Sushi.Geometry.Game;

/// <summary>
/// In-game self-test of the sushi belt geometry library (WP11), inert unless the game is started with
/// <c>--qol-sushi-geo-selftest</c> (<c>--qol-sushi-geo-selftest-quit</c> quits afterwards, <c>--qol-sushi-geo-selftest-out=DIR</c>
/// sets the result folder). Title -> HQ -> random restaurant (night 0), then:
/// <list type="bullet">
/// <item>mono.*: the offline checks (<see cref="SushiGeometryChecks" />) again on the game's Mono runtime;</item>
/// <item>live.site.*: the site read from the live layout agrees with the game (rooms, inside / outside, the game's own
/// per-tile reachability, occupancy, entrance);</item>
/// <item>live.rule.*: belts planned on the real restaurant: a valid loop, a valid loop drawn with editor strokes, and
/// each refusal (entrance, appliance, wall, door -> hatch, enclosed floor, outdoor, outside the lot, front door);</item>
/// <item>live.visual.*: the loops drawn on the floor (blue slow / yellow fast lanes, carrier cubes on the slots, moved
/// by a phase step), offscreen screenshots, and the lane pixels read back where the geometry says they are;</item>
/// <item>live.no-game-changes: the test leaves no entity and no layout change behind.</item>
/// </list>
/// Writes PASS / FAIL / SKIP lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class SushiGeoSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-sushi-geo-selftest";

	internal const string QuitArgument = "--qol-sushi-geo-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-sushi-geo-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp11/result";

	private static readonly Color SlowColour = new Color(0.1f, 0.35f, 1f, 1f);

	private static readonly Color FastColour = new Color(1f, 0.85f, 0.05f, 1f);

	private static readonly Color BadColour = new Color(1f, 0.1f, 0.1f, 1f);

	private const float LineHeight = 0.08f;

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static SushiGeoSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private SushiSite _site;

	private GameObject _root;

	private Material _slowMat;

	private Material _fastMat;

	private Material _badMat;

	private Material _whiteMat;

	private List<SushiTile> _rectTiles = new List<SushiTile>();

	private readonly List<(SushiLoop Loop, Color Colour)> _drawn = new List<(SushiLoop, Color)>();

	private static void Log(object m) => Debug.Log("[QoL/Sushi] " + m);

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any((string a) => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string ArgValue(string prefix)
	{
		try
		{
			string arg = Environment.GetCommandLineArgs().FirstOrDefault((string a) => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
			return arg?.Substring(prefix.Length + 1);
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
		Log("geometry self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		if (_runnerStarted)
		{
			Log("self-test runner was destroyed, restarting it");
		}
		GameObject go = new GameObject("QoL sushi geometry self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<SushiGeoSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Write(string line)
	{
		Log("[selftest] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception ex)
		{
			Log("self-test log failed: " + ex.Message);
		}
	}

	private void Info(string text) => Write("INFO " + text);

	private void Skip(string name, string why) => Write("SKIP " + name + " - " + why);

	private void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_passed++;
		}
		else
		{
			_failed++;
		}
		Write((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" - " + detail)));
	}

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL sushi geometry self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		MonoChecks("title");
		yield return StartRun();
		IEnumerator body = Run();
		while (true)
		{
			object current;
			try
			{
				if (!body.MoveNext())
				{
					break;
				}
				current = body.Current;
			}
			catch (Exception ex)
			{
				Check("selftest.exception", ok: false, ex.ToString());
				break;
			}
			yield return current;
		}
		Cleanup();
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private void MonoChecks(string when)
	{
		int pass = 0;
		int fail = 0;
		try
		{
			SushiGeometryChecks.Run(delegate(string name, bool ok, string detail)
			{
				if (ok)
				{
					pass++;
				}
				else
				{
					fail++;
					Check("mono." + when + "." + name, ok: false, detail);
				}
			});
		}
		catch (Exception ex)
		{
			Check("mono." + when + ".exception", ok: false, ex.ToString());
		}
		Check("mono." + when + ".offline-checks", fail == 0 && pass >= 80, pass + " passed, " + fail + " failed on " + Environment.Version + " culture " + CultureInfo.CurrentCulture.Name);
	}

	// ---------------------------------------------------------------- the checks

	private IEnumerator Run()
	{
		float until = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < until && FindWorld() == null)
		{
			yield return null;
		}
		_world = FindWorld();
		Check("setup.restaurant", _world != null, "scene=" + GameInfo.CurrentScene);
		if (_world == null)
		{
			yield break;
		}
		_em = _world.EntityManager;
		_tiles = _world.GetExistingSystem<TileManager>();
		yield return new WaitForSecondsRealtime(2f);
		MonoChecks("kitchen");
		LayoutBlueprint bp = SushiSiteReader.ReadLayout(_em);
		Check("live.layout", bp != null && bp.Tiles.Count > 0, bp == null ? "no SLayout" : bp.Tiles.Count + " tiles, " + bp.Features.Count + " features");
		if (bp == null)
		{
			yield break;
		}
		string layoutBefore = LayoutKey(bp);
		int appliancesBefore = Count(typeof(CAppliance));
		NativeArray<Entity> allBefore = _em.GetAllEntities(Allocator.Temp);
		int entitiesBefore = allBefore.Length;
		allBefore.Dispose();
		_site = SushiSiteReader.ReadLive(_em, _tiles);
		SiteChecks(bp);
		List<SushiLoop> slow = RuleChecks(out SushiLoop fast, out SushiTrack bad);
		yield return Visual(slow, fast, bad);
		yield return null;
		LayoutBlueprint after = SushiSiteReader.ReadLayout(_em);
		int appliancesAfter = Count(typeof(CAppliance));
		NativeArray<Entity> all = _em.GetAllEntities(Allocator.Temp);
		int entitiesAfter = all.Length;
		all.Dispose();
		Check("live.no-game-changes", after != null && LayoutKey(after) == layoutBefore && appliancesAfter == appliancesBefore, "appliances " + appliancesBefore + " -> " + appliancesAfter + ", entities " + entitiesBefore + " -> " + entitiesAfter + " (info)");
	}

	private void SiteChecks(LayoutBlueprint bp)
	{
		Check("live.site.tiles", _site.TileCount == bp.Tiles.Count && _site.TileCount > 0, _site.TileCount + " / " + bp.Tiles.Count);
		int roomMismatch = 0;
		int insideMismatch = 0;
		int reachMismatch = 0;
		int reachChecked = 0;
		int occupied = 0;
		int occMismatch = 0;
		int decorOnly = 0;
		string firstReach = "";
		foreach (SushiTile t in _site.Tiles.OrderBy(t => t))
		{
			_site.TryGet(t, out SushiSiteTile info);
			CLayoutRoomTile game = _tiles.GetTile(new IntVector3(t.X, 0, t.Y));
			if (game.RoomID != info.Room)
			{
				roomMismatch++;
			}
			if (LayoutHelpers.IsInside(game.Type) != info.Indoor)
			{
				insideMismatch++;
			}
			bool occGame = _tiles.GetOccupant(new IntVector3(t.X, 0, t.Y), SushiSiteReader.BlockingLayer) != default(Entity);
			if (occGame != info.Occupied)
			{
				occMismatch++;
			}
			if (!occGame && _tiles.GetPrimaryOccupant(new IntVector3(t.X, 0, t.Y)) != default(Entity))
			{
				decorOnly++;
			}
			if (info.Occupied)
			{
				occupied++;
			}
			if (!info.Indoor)
			{
				continue;
			}
			foreach (SushiDir d in SushiDirs.All)
			{
				SushiTile n = t.Step(d);
				if (!_site.Indoor(n))
				{
					continue;
				}
				reachChecked++;
				bool ours = SushiSite.Reaching(_site.Edge(t, n));
				bool theirs = game.Reachability[d.Dx(), d.Dy()];
				if (ours != theirs)
				{
					reachMismatch++;
					if (firstReach.Length == 0)
					{
						firstReach = t + "->" + n + " ours " + _site.Edge(t, n) + " game " + theirs;
					}
				}
			}
		}
		Check("live.site.rooms-match-game", roomMismatch == 0 && insideMismatch == 0, "room mismatches " + roomMismatch + ", inside mismatches " + insideMismatch);
		Check("live.site.edges-match-game-reachability", reachMismatch == 0 && reachChecked > 0, reachChecked + " indoor neighbour pairs, " + reachMismatch + " mismatches " + firstReach);
		Check("live.site.occupancy", occMismatch == 0 && occupied > 0, occupied + " occupied tiles, " + decorOnly + " tiles with only wall / floor / ceiling occupants (not blocking)");
		// tile coordinates are world coordinates: every occupant stands on the centre of its tile
		int atCentre = 0;
		string offCentre = "";
		foreach (SushiTile t in _site.Tiles.Where(_site.Occupied).OrderBy(t => t))
		{
			Entity e = _tiles.GetOccupant(new IntVector3(t.X, 0, t.Y), SushiSiteReader.BlockingLayer);
			if (e == default(Entity) || !_em.HasComponent<CPosition>(e))
			{
				continue;
			}
			Vector3 pos = _em.GetComponentData<CPosition>(e).Position;
			if (Mathf.Abs(pos.x - t.X) < 0.05f && Mathf.Abs(pos.z - t.Y) < 0.05f)
			{
				atCentre++;
			}
			else if (offCentre.Length < 200)
			{
				offCentre += " " + t + "@" + pos;
			}
		}
		Check("live.site.world-coords", atCentre > 0 && offCentre.Length == 0, atCentre + " occupants on their tile centre" + offCentre);
		SushiTile? ein = _site.EntranceInside;
		SushiTile? eout = _site.EntranceOutside;
		Check("live.site.entrance", ein != null && eout != null && _site.Indoor(ein.Value) && !_site.Indoor(eout.Value) && _site.Edge(ein.Value, eout.Value) == SushiEdgeKind.FrontDoor && _site.StreetPath.All(t => !_site.Indoor(t) && t.X == ein.Value.X && t.Y < ein.Value.Y), ein + " / " + eout + ", street path tiles in the lot " + _site.StreetPath.Count + (eout != null && !_site.Contains(eout.Value) ? " (door on the lot edge)" : ""));
		HashSet<SushiTile> reach = _site.Reachable(null, null);
		int indoorFree = _site.Tiles.Count(t => _site.Indoor(t) && !_site.Occupied(t));
		Check("live.site.reachable", ein != null && reach.Contains(ein.Value) && reach.Count > 0, reach.Count + " of " + indoorFree + " free indoor tiles reachable from the door");
		if (ein != null)
		{
			// what stands around the door (a boxed-in door leaves nothing to enclose for live.rule.enclosed)
			string around = "";
			foreach (SushiDir d in SushiDirs.All)
			{
				SushiTile n = ein.Value.Step(d);
				Entity e = _tiles.GetOccupant(new IntVector3(n.X, 0, n.Y), SushiSiteReader.BlockingLayer);
				around += " " + n + "=" + _site.Edge(ein.Value, n) + (e == default(Entity) ? "" : "+" + (_em.HasComponent<CAppliance>(e) ? _em.GetComponentData<CAppliance>(e).ID.ToString(CultureInfo.InvariantCulture) : "entity"));
			}
			Info("door neighbours:" + around);
		}
		Info("edges: " + string.Join(", ", Enum.GetValues(typeof(SushiEdgeKind)).Cast<SushiEdgeKind>().Select(k => k + "=" + CountEdges(k))));
	}

	private int CountEdges(SushiEdgeKind kind)
	{
		int n = 0;
		foreach (SushiTile t in _site.Tiles)
		{
			foreach (SushiDir d in new[] { SushiDir.N, SushiDir.E })
			{
				SushiTile o = t.Step(d);
				if (_site.Contains(o) && _site.Edge(t, o) == kind)
				{
					n++;
				}
			}
		}
		return n;
	}

	private List<SushiLoop> RuleChecks(out SushiLoop fastLoop, out SushiTrack badTrack)
	{
		List<SushiLoop> slow = new List<SushiLoop>();
		fastLoop = null;
		badTrack = new SushiTrack();
		List<SushiTile> indoor = _site.Tiles.Where(_site.Indoor).OrderBy(t => t).ToList();
		// a valid loop (largest first)
		// rings 2 wide (3+ in both axes would enclose the middle)
		(int W, int H)[] sizes = { (5, 2), (2, 5), (4, 2), (2, 4), (3, 2), (2, 3), (2, 2) };
		SushiTrack valid = null;
		(int X0, int Y0, int X1, int Y1) rect = default;
		foreach ((int W, int H) size in sizes)
		{
			foreach (SushiTile t in indoor)
			{
				SushiTrack tr = SushiDraft.Rectangle(t.X, t.Y, t.X + size.W - 1, t.Y + size.H - 1, clockwise: true, SushiSide.Right);
				if (SushiRules.Validate(tr, _site).Ok)
				{
					valid = tr;
					rect = (t.X, t.Y, t.X + size.W - 1, t.Y + size.H - 1);
					break;
				}
			}
			if (valid != null)
			{
				break;
			}
		}
		Check("live.rule.valid-loop", valid != null, valid == null ? "no free 2-wide ring found" : "rect " + rect + " " + SushiCodec.Encode(valid));
		if (valid == null)
		{
			return slow;
		}
		SushiValidation vv = SushiRules.Validate(valid, _site);
		_rectTiles = valid.Tiles.ToList();
		Info("valid loop surroundings: " + string.Join(", ", _rectTiles.OrderBy(t => t).SelectMany(t => SushiDirs.All.Where(d => !valid.Occupies(t.Step(d))).Select(d => t + d.Letter().ToString() + "=" + _site.Edge(t, t.Step(d)) + (_site.Occupied(t.Step(d)) ? "+app" : "")))));
		SushiLoop loop = vv.Topology.Loops[0];
		slow.Add(loop);
		Check("live.rule.valid-loop-shape", vv.Topology.Loops.Count == 1 && vv.DoorsToHatch.Count == 0 && Math.Abs(loop.Length - SushiTopology.Build(valid).Loops[0].Length) < 1e-4f, "length " + loop.Length.ToString("0.###", CultureInfo.InvariantCulture) + " slots " + loop.SlotCount() + " price " + SushiRules.Quote(new SushiTrack(), valid));
		// the same loop drawn as the editor would: four drags on real world points
		SushiDraft draft = new SushiDraft();
		SushiTile[] corners = { new SushiTile(rect.X0, rect.Y0), new SushiTile(rect.X0, rect.Y1), new SushiTile(rect.X1, rect.Y1), new SushiTile(rect.X1, rect.Y0) };
		for (int i = 0; i < 4; i++)
		{
			SushiTile a = corners[i];
			SushiTile b = corners[(i + 1) % 4];
			SushiDirs.TryFromDelta(b.X - a.X, b.Y - a.Y, out SushiDir dir);
			SushiVec2 press = a.Centre + dir.Right().Vector() * 0.2f;
			draft.Stroke(press, b.Centre, SushiSpeed.Slow);
		}
		Check("live.rule.editor-strokes-close-loop", SushiCodec.Encode(draft.Track) == SushiCodec.Encode(valid) && SushiRules.Validate(draft.Track, _site).Ok, SushiCodec.Encode(draft.Track));
		// a second, fast loop elsewhere; both together still valid
		foreach (SushiTile t in indoor)
		{
			SushiTrack tr = SushiDraft.Rectangle(t.X, t.Y, t.X + 1, t.Y + 1, clockwise: false, SushiSide.Right, SushiSpeed.Fast);
			if (tr.Tiles.Any(valid.Occupies) || tr.Tiles.Any(x => valid.Tiles.Any(v => SushiTile.Manhattan(v, x) <= 1)))
			{
				continue;
			}
			SushiTrack both = new SushiTrack(valid.Pieces.Concat(tr.Pieces));
			if (SushiRules.Validate(both, _site).Ok)
			{
				fastLoop = SushiTopology.Build(tr).Loops[0];
				Check("live.rule.two-loops-valid", ok: true, "fast ring at " + t + " price " + SushiRules.Quote(valid, both));
				break;
			}
		}
		if (fastLoop == null)
		{
			Skip("live.rule.two-loops-valid", "no room for a second ring");
		}
		// refusals on the real layout
		Expect("entrance", SushiProblemCode.Entrance, RectsAround(_site.EntranceInside));
		Expect("appliance", SushiProblemCode.Occupied, _site.Tiles.Where(t => _site.Indoor(t) && _site.Occupied(t)).OrderBy(t => t).Take(20).SelectMany(t => RectsAround(t)));
		Expect("wall", SushiProblemCode.Wall, EdgeRects(SushiEdgeKind.Wall, indoorBoth: true));
		Expect("outdoor", SushiProblemCode.Outdoor, _site.Tiles.Where(t => !_site.Indoor(t)).OrderBy(t => t).Select(t => Rect(t.X, t.Y, 2, 2)));
		int maxX = _site.Tiles.Max(t => t.X);
		int maxY = _site.Tiles.Max(t => t.Y);
		Expect("outside-lot", SushiProblemCode.OutsideLot, new[] { Rect(maxX + 3, maxY + 3, 2, 2) });
		Expect("front-door", SushiProblemCode.FrontDoor, RectsAcross(_site.EntranceInside, _site.EntranceOutside), new SushiRuleOptions { RequireIndoor = false });
		// a map whose front door is boxed in by starting appliances has nothing reachable to enclose
		int reachFromDoor = _site.Reachable(null, null).Count;
		SushiTrack enclosed = null;
		if (reachFromDoor < 4)
		{
			Skip("live.rule.enclosed", "only " + reachFromDoor + " tiles reachable from the door in this layout");
		}
		else
		{
			enclosed = Expect("enclosed", SushiProblemCode.Enclosed, indoor.Select(t => Rect(t.X, t.Y, 3, 3)));
		}
		if (enclosed != null)
		{
			badTrack = enclosed;
		}
		// doors: a belt through an ordinary door turns it into a hatch
		List<SushiEdge> doors = Edges(SushiEdgeKind.Door, indoorBoth: true);
		if (doors.Count == 0)
		{
			Skip("live.rule.door-to-hatch", "no inner door in this layout");
		}
		else
		{
			SushiTrack hit = null;
			SushiEdge door = default;
			foreach (SushiEdge e in doors)
			{
				foreach (SushiTrack tr in RectsAcross(e.A, e.B))
				{
					if (SushiRules.Validate(tr, _site).DoorsToHatch.Contains(e))
					{
						hit = tr;
						door = e;
						break;
					}
				}
				if (hit != null)
				{
					break;
				}
			}
			Check("live.rule.door-to-hatch", hit != null, hit == null ? doors.Count + " doors, none crossed" : "door " + door + " -> hatch; " + SushiRules.Validate(hit, _site));
		}
		return slow;
	}

	private SushiTrack Expect(string name, SushiProblemCode code, IEnumerable<SushiTrack> candidates, SushiRuleOptions options = null)
	{
		int tried = 0;
		foreach (SushiTrack tr in candidates)
		{
			if (tr == null)
			{
				continue;
			}
			tried++;
			SushiValidation v = SushiRules.Validate(tr, _site, options);
			if (v.Has(code))
			{
				Check("live.rule." + name, ok: true, code + " at " + v.Problems.First(p => p.Code == code).Tile + " (" + v + ")");
				return tr;
			}
		}
		if (tried == 0)
		{
			Skip("live.rule." + name, "no candidate in this layout");
		}
		else
		{
			Check("live.rule." + name, ok: false, tried + " candidates, none reported " + code);
		}
		return null;
	}

	private static SushiTrack Rect(int x, int y, int w, int h) => SushiDraft.Rectangle(x, y, x + w - 1, y + h - 1, clockwise: true, SushiSide.Right);

	/// <summary>2x2 rings containing a tile.</summary>
	private static IEnumerable<SushiTrack> RectsAround(SushiTile? tile)
	{
		if (tile == null)
		{
			yield break;
		}
		SushiTile t = tile.Value;
		yield return Rect(t.X, t.Y, 2, 2);
		yield return Rect(t.X - 1, t.Y, 2, 2);
		yield return Rect(t.X, t.Y - 1, 2, 2);
		yield return Rect(t.X - 1, t.Y - 1, 2, 2);
	}

	/// <summary>2x2 rings containing both tiles of an edge (so the ring crosses it).</summary>
	private static IEnumerable<SushiTrack> RectsAcross(SushiTile? a, SushiTile? b)
	{
		if (a == null || b == null)
		{
			yield break;
		}
		int x = Math.Min(a.Value.X, b.Value.X);
		int y = Math.Min(a.Value.Y, b.Value.Y);
		if (a.Value.Y == b.Value.Y)
		{
			yield return Rect(x, y, 2, 2);
			yield return Rect(x, y - 1, 2, 2);
		}
		else
		{
			yield return Rect(x, y, 2, 2);
			yield return Rect(x - 1, y, 2, 2);
		}
	}

	private List<SushiEdge> Edges(SushiEdgeKind kind, bool indoorBoth)
	{
		List<SushiEdge> list = new List<SushiEdge>();
		foreach (SushiTile t in _site.Tiles.OrderBy(t => t))
		{
			foreach (SushiDir d in new[] { SushiDir.N, SushiDir.E })
			{
				SushiTile o = t.Step(d);
				if (_site.Contains(o) && _site.Edge(t, o) == kind && (!indoorBoth || (_site.Indoor(t) && _site.Indoor(o))))
				{
					list.Add(new SushiEdge(t, o));
				}
			}
		}
		return list;
	}

	private IEnumerable<SushiTrack> EdgeRects(SushiEdgeKind kind, bool indoorBoth) => Edges(kind, indoorBoth).Take(40).SelectMany(e => RectsAcross(e.A, e.B));

	// ---------------------------------------------------------------- drawing + screenshots

	private IEnumerator Visual(List<SushiLoop> slow, SushiLoop fast, SushiTrack bad)
	{
		if (slow.Count == 0)
		{
			Skip("live.visual", "no valid loop to draw");
			yield break;
		}
		_root = new GameObject("QoL sushi geometry self-test drawing");
		_slowMat = MakeMaterial(SlowColour);
		_fastMat = MakeMaterial(FastColour);
		_badMat = MakeMaterial(BadColour);
		Info("line shader " + (_slowMat.shader != null ? _slowMat.shader.name : "none"));
		foreach (SushiLoop l in slow)
		{
			DrawLoop(l, SlowColour, _slowMat);
		}
		// tile outlines (thin white squares at +-0.5) of the valid loop's tiles, to see the lanes against the floor grid
		_whiteMat = MakeMaterial(Color.white);
		foreach (SushiTile t in _rectTiles)
		{
			GameObject go = new GameObject("tile " + t);
			go.transform.SetParent(_root.transform, worldPositionStays: false);
			LineRenderer line = go.AddComponent<LineRenderer>();
			line.sharedMaterial = _whiteMat;
			line.startColor = line.endColor = Color.white;
			line.widthMultiplier = 0.025f;
			line.loop = true;
			line.useWorldSpace = true;
			line.positionCount = 4;
			line.SetPositions(new[] { new Vector3(t.X - 0.5f, LineHeight - 0.01f, t.Y - 0.5f), new Vector3(t.X - 0.5f, LineHeight - 0.01f, t.Y + 0.5f), new Vector3(t.X + 0.5f, LineHeight - 0.01f, t.Y + 0.5f), new Vector3(t.X + 0.5f, LineHeight - 0.01f, t.Y - 0.5f) });
		}
		if (fast != null)
		{
			DrawLoop(fast, FastColour, _fastMat);
		}
		if (bad != null && bad.Count > 0)
		{
			foreach (SushiLoop l in SushiTopology.Build(bad).Loops)
			{
				DrawLoop(l, BadColour, _badMat, carriers: false, track: false);
			}
		}
		// carriers on the slots at phase 0, then one phase step later
		SushiLoop main = slow[0];
		int slots = main.SlotCount();
		List<GameObject> cubes = _root.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("carrier 0.", StringComparison.Ordinal)).Select(t => t.gameObject).ToList();
		bool onLane = cubes.Count == slots && cubes.All(c => OnLoop(main, c.transform.position));
		Check("live.visual.carriers-on-lane", onLane, cubes.Count + " cubes, " + slots + " slots");
		List<Vector3> before = cubes.Select(c => c.transform.position).ToList();
		const float step = 0.4f;
		PlaceCarriers(main, 0, step);
		List<Vector3> after = cubes.Select(c => c.transform.position).ToList();
		bool moved = true;
		for (int i = 0; i < cubes.Count; i++)
		{
			float d = Vector3.Distance(before[i], after[i]);
			moved &= d > 0.05f && d <= step + 1e-3f && OnLoop(main, after[i]);
		}
		Check("live.visual.phase-step-moves-carriers", moved && cubes.Count > 0, "each carrier moved <= " + step + " along the lane");
		PlaceCarriers(main, 0, 0f);
		yield return null;
		yield return null;
		// close-up of the valid loop and the whole lot
		Vector3 centre = Centre(main.Pieces.Select(p => p.Tile));
		yield return Capture("sushi_geo_loop_closeup", centre, 4.5f, mustSeeFirst: true);
		Vector3 lot = Centre(_site.Tiles);
		float spread = Math.Max(_site.Tiles.Max(t => t.X) - _site.Tiles.Min(t => t.X), _site.Tiles.Max(t => t.Y) - _site.Tiles.Min(t => t.Y));
		yield return Capture("sushi_geo_lot", lot, spread * 0.75f, mustSeeFirst: false);
	}

	private static Vector3 Centre(IEnumerable<SushiTile> tiles)
	{
		List<SushiTile> l = tiles.ToList();
		return new Vector3((float)l.Average(t => t.X), 0f, (float)l.Average(t => t.Y));
	}

	private static bool OnLoop(SushiLoop loop, Vector3 world)
	{
		loop.Project(SushiSiteReader.Floor(world), out float d2);
		return d2 < 1e-4f;
	}

	private static Material MakeMaterial(Color colour)
	{
		Shader shader = null;
		foreach (string name in new[] { "Sprites/Default", "Universal Render Pipeline/Unlit", "Unlit/Color" })
		{
			shader = Shader.Find(name);
			if (shader != null)
			{
				break;
			}
		}
		Material m = new Material(shader != null ? shader : Shader.Find("Hidden/InternalErrorShader"));
		m.hideFlags = HideFlags.HideAndDontSave;
		foreach (string prop in new[] { "_Color", "_BaseColor" })
		{
			if (m.HasProperty(prop))
			{
				m.SetColor(prop, colour);
			}
		}
		return m;
	}

	private void DrawLoop(SushiLoop loop, Color colour, Material mat, bool carriers = true, bool track = true)
	{
		int index = _drawn.Count;
		_drawn.Add((loop, colour));
		GameObject go = new GameObject("lane " + index);
		go.transform.SetParent(_root.transform, worldPositionStays: false);
		LineRenderer line = go.AddComponent<LineRenderer>();
		line.sharedMaterial = mat;
		line.startColor = line.endColor = colour;
		line.widthMultiplier = 0.12f;
		line.loop = true;
		line.useWorldSpace = true;
		line.numCornerVertices = 2;
		line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		line.receiveShadows = false;
		int n = Math.Max(8, (int)(loop.Length / 0.05f));
		Vector3[] points = new Vector3[n];
		for (int i = 0; i < n; i++)
		{
			points[i] = SushiSiteReader.World(loop.Sample(loop.Length * i / n).Position, LineHeight);
		}
		line.positionCount = n;
		line.SetPositions(points);
		if (!carriers)
		{
			return;
		}
		int slots = loop.SlotCount();
		for (int s = 0; s < slots; s++)
		{
			GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
			UnityEngine.Object.Destroy(cube.GetComponent<Collider>());
			cube.name = "carrier " + index + "." + s;
			cube.transform.SetParent(_root.transform, worldPositionStays: false);
			cube.transform.localScale = new Vector3(0.22f, 0.06f, 0.22f);
			cube.GetComponent<Renderer>().sharedMaterial = mat;
		}
		PlaceCarriers(loop, index, 0f);
	}

	private void PlaceCarriers(SushiLoop loop, int index, float phase)
	{
		int slots = loop.SlotCount();
		for (int s = 0; s < slots; s++)
		{
			Transform cube = _root.transform.Find("carrier " + index + "." + s);
			if (cube == null)
			{
				continue;
			}
			SushiPose pose = loop.Sample(loop.SlotDistance(s, slots, phase));
			cube.position = SushiSiteReader.World(pose.Position, LineHeight + 0.05f);
			cube.rotation = SushiSiteReader.Rotation(pose);
		}
	}

	private IEnumerator Capture(string name, Vector3 focus, float spread, bool mustSeeFirst)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		if (main == null)
		{
			Skip("live.visual." + name, "no main camera");
			yield break;
		}
		spread = Mathf.Max(4f, spread);
		GameObject go = new GameObject("sushi self-test camera");
		RenderTexture rt = new RenderTexture(1280, 720, 24);
		Texture2D texture = null;
		try
		{
			Camera camera = go.AddComponent<Camera>();
			camera.CopyFrom(main);
			camera.orthographic = false;
			camera.fieldOfView = 45f;
			camera.nearClipPlane = 0.3f;
			camera.farClipPlane = 300f;
			camera.transform.position = focus + new Vector3(0f, spread * 2.2f, -spread * 0.6f);
			camera.transform.LookAt(focus);
			camera.ResetWorldToCameraMatrix();
			camera.ResetProjectionMatrix();
			camera.ResetCullingMatrix();
			camera.rect = new Rect(0f, 0f, 1f, 1f);
			camera.aspect = (float)rt.width / rt.height;
			camera.targetTexture = rt;
			camera.Render();
			RenderTexture.active = rt;
			texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, mipChain: false);
			texture.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
			texture.Apply();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), texture.EncodeToPNG());
			Info("screenshot " + name + ".png focus " + focus + " spread " + spread);
			for (int li = 0; li < _drawn.Count; li++)
			{
				(SushiLoop loop, Color colour) = _drawn[li];
				int hits = 0;
				int total = 0;
				int visible = 0;
				for (int i = 0; i < 24; i++)
				{
					// between the carriers: half a slot spacing after each slot
					Vector3 world = SushiSiteReader.World(loop.Sample(loop.Length * (i + 0.5f) / 24f).Position, LineHeight);
					Vector3 sp = camera.WorldToScreenPoint(world);
					total++;
					if (sp.z <= 0f || sp.x < 2f || sp.y < 2f || sp.x > rt.width - 3 || sp.y > rt.height - 3)
					{
						continue;
					}
					visible++;
					if (Matches(texture, (int)sp.x, (int)sp.y, colour))
					{
						hits++;
					}
				}
				string what = colour == SlowColour ? "slow" : (colour == FastColour ? "fast" : "refused");
				string check = "live.visual." + name + ".lane-pixels." + what + li;
				string detail = hits + " of " + visible + " visible lane points show the " + what + " colour (" + total + " sampled)";
				if (visible < total / 2 && !(mustSeeFirst && li == 0))
				{
					Info(check + " not in view: " + detail);
					continue;
				}
				Check(check, visible >= total / 2 && hits >= visible * 7 / 10, detail);
			}
		}
		catch (Exception ex)
		{
			Check("live.visual." + name, ok: false, "capture failed: " + ex.Message);
		}
		finally
		{
			RenderTexture.active = null;
			rt.Release();
			UnityEngine.Object.Destroy(rt);
			UnityEngine.Object.Destroy(go);
			if (texture != null)
			{
				UnityEngine.Object.Destroy(texture);
			}
		}
	}

	/// <summary>Some pixel within 2 px matches the colour's dominant channels.</summary>
	private static bool Matches(Texture2D tex, int x, int y, Color want)
	{
		for (int dx = -2; dx <= 2; dx++)
		{
			for (int dy = -2; dy <= 2; dy++)
			{
				Color c = tex.GetPixel(x + dx, y + dy);
				bool ok;
				if (want == SlowColour)
				{
					ok = c.b > 0.45f && c.b > c.r + 0.2f && c.b > c.g + 0.1f;
				}
				else if (want == FastColour)
				{
					ok = c.r > 0.5f && c.g > 0.4f && c.b < c.g - 0.2f;
				}
				else
				{
					ok = c.r > 0.5f && c.r > c.g + 0.25f && c.r > c.b + 0.25f;
				}
				if (ok)
				{
					return true;
				}
			}
		}
		return false;
	}

	private void Cleanup()
	{
		if (_root != null)
		{
			UnityEngine.Object.Destroy(_root);
			_root = null;
		}
		foreach (Material m in new[] { _slowMat, _fastMat, _badMat, _whiteMat })
		{
			if (m != null)
			{
				UnityEngine.Object.Destroy(m);
			}
		}
	}

	// ---------------------------------------------------------------- helpers

	private static string LayoutKey(LayoutBlueprint bp)
	{
		IEnumerable<string> tiles = bp.Tiles.OrderBy(t => t.Key.x).ThenBy(t => t.Key.y).Select(t => t.Key.x + "," + t.Key.y + ":" + t.Value.ID + ":" + (int)t.Value.Type);
		IEnumerable<string> features = bp.Features.Select(f => f.Tile1.x + "," + f.Tile1.y + "|" + f.Tile2.x + "," + f.Tile2.y + ":" + (int)f.Type).OrderBy(s => s, StringComparer.Ordinal);
		return string.Join(";", tiles) + "#" + string.Join(";", features);
	}

	private int Count(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		return q.CalculateEntityCount();
	}

	private World FindWorld()
	{
		for (int i = 0; i < World.All.Count; i++)
		{
			World w = World.All[i];
			if (w != null && w.IsCreated && w.GetExistingSystem<PlayerManager>() != null && w.GetExistingSystem<TileManager>() != null)
			{
				using EntityQuery q = w.EntityManager.CreateEntityQuery(typeof(SKitchenMarker));
				using EntityQuery l = w.EntityManager.CreateEntityQuery(typeof(SLayout));
				if (q.CalculateEntityCount() > 0 && l.CalculateEntityCount() > 0)
				{
					return w;
				}
			}
		}
		return null;
	}

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the desks self-test)

	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 90f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		Info("title screen reached, scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(3f);
		IDictionary players = null;
		try
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
			Controllers.InputSource source = Controllers.InputSourceIdentifier.Default;
			players = typeof(Controllers.BaseInputSource).GetField("Players", flags)?.GetValue(source) as IDictionary;
			if (players != null && players.Count == 0)
			{
				Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
				IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
				object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
				typeof(Controllers.InputSource).GetMethod("AssignController", flags)?.Invoke(source, new object[1] { keyboard });
			}
		}
		catch (Exception ex)
		{
			Info("pair keyboard failed: " + ex.Message);
		}
		until = Time.realtimeSinceStartup + 15f;
		while (players != null && players.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		try
		{
			if (players == null || players.Count == 0)
			{
				Info("create game: no local input player");
				yield break;
			}
			int playerId = (int)players.Keys.Cast<object>().First();
			ProfileIdentifier profile = default(ProfileIdentifier);
			bool found = false;
			foreach (ProfileIdentifier candidate in ProfileStore.Main.AvailableProfiles())
			{
				if (ProfileStore.Main.TryGetProfile(candidate, out var data) && !data.RequiresTutorial)
				{
					profile = candidate;
					found = true;
					break;
				}
			}
			if (!found)
			{
				profile = ProfileAccessor.EnsureProfile(Controllers.InputSourceIdentifier.Default.GetPlatformUser(playerId)).Identifier;
			}
			Session.RetainedPlayers.Clear();
			Session.RetainedPlayers.Add(new RetainedPlayer
			{
				PlayerProfile = profile,
				InputPlayerID = playerId
			});
			Session.CreateGame(allow_networking: false, retain_players: false);
			Info("create game: player=" + playerId + " existing profile=" + found);
		}
		catch (Exception ex2)
		{
			Info("create game failed: " + ex2);
		}
	}

	private IEnumerator StartRun()
	{
		yield return StartGameFromMenu();
		float until = Time.realtimeSinceStartup + 180f;
		while (GameInfo.CurrentScene != SceneType.Franchise && GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			yield return new WaitForSecondsRealtime(5f);
			IEnumerator routine = null;
			try
			{
				Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
				object instance = type?.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
				routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
				Info("start run: scene=" + GameInfo.CurrentScene + " routine=" + (routine != null));
			}
			catch (Exception ex)
			{
				Info("start run failed: " + ex.Message);
			}
			if (routine != null)
			{
				StartCoroutine(routine);
			}
			until = Time.realtimeSinceStartup + 120f;
			while (GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		Info("after start run: scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(8f);
	}
}
