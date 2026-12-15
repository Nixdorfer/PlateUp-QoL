using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Tables.Ecs;
using PlateUpQoL.Tables.Logic;
using PlateUpQoL.Tables.View;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace PlateUpQoL.Tables.SelfTest;

/// <summary>
/// In-game self-test of the dining tables module (WP06), inert unless the game is started with <c>--qol-tables-selftest</c>
/// (<c>--qol-tables-selftest-quit</c> quits afterwards, <c>--qol-tables-selftest-out=DIR</c> sets the result folder).
/// Title -> HQ -> random restaurant (night 0), then on test tables of a kind the layout does not have yet:
/// <list type="bullet">
/// <item>mono.*: the pure rule checks (<see cref="TablesRuleChecks"/>) on the game's Mono runtime;</item>
/// <item>merge.*: same-axis tables join, turning one (vanilla RotateAppliances maths) splits / rejoins, a mixed row, rule off
/// (F1) and module off = vanilla (everything touching joins), back on = split again;</item>
/// <item>overlay.*: the night axis lines on the test tables (direction per table, off switches), offscreen screenshot with the
/// line colour read back;</item>
/// <item>drop.*: the vanilla PerformDrop / PerformPickUp (called directly) with the drop patch: neighbour axis at a side wall,
/// vanilla wall facing with the rule off / module off, remembered facing in the middle of the room, identity without
/// neighbour / memory, bar table keeps the vanilla rotation;</item>
/// <item>spawn.*: the F6 loadout facing helper; cleanup.*: the test leaves no appliance behind, settings and gate restored.</item>
/// </list>
/// Writes PASS / FAIL / SKIP lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class TablesSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-tables-selftest";

	internal const string QuitArgument = "--qol-tables-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-tables-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp06/result";

	/// <summary>Joinable kinds to test with (the first one the restaurant does not have yet).</summary>
	private static readonly int[] TestKinds = { -203679687, -2019409936, 209074140, 2000892639 };

	private const int BarTable = -3721951;

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static TablesSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private PickUpAndDropAppliance _dropSystem;

	private Entity _player;

	private int _kind;

	private readonly List<Entity> _spawned = new List<Entity>();

	private Dictionary<(int x, int z), CLayoutRoomTile> _layout;

	private Vector3 _door;

	private static void Log(object m) => Debug.Log("[QoL/Tables] " + m);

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
		Log("tables self-test armed");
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
		GameObject go = new GameObject("QoL tables self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<TablesSelfTest>();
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
		Write("QoL tables self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		MonoChecks();
		yield return StartRun();
		bool sameAxis = TablesSettings.SameAxis?.Value ?? true;
		bool overlay = TablesSettings.AxisOverlay?.Value ?? true;
		bool gate = QolGate.Tables;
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
		QolGate.Tables = gate;
		TablesSettings.SameAxis?.Set(sameAxis);
		TablesSettings.AxisOverlay?.Set(overlay);
		TablesAxisOverlay.TestForceVisible = null;
		yield return CleanupChecks();
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private void MonoChecks()
	{
		int pass = 0;
		int fail = 0;
		try
		{
			TablesRuleChecks.Run(delegate(string name, bool ok, string detail)
			{
				if (ok)
				{
					pass++;
				}
				else
				{
					fail++;
					Check("mono." + name, ok: false, detail);
				}
			});
		}
		catch (Exception ex)
		{
			Check("mono.exception", ok: false, ex.ToString());
		}
		Check("mono.offline-checks", fail == 0 && pass >= 40, pass + " passed, " + fail + " failed on " + Environment.Version);
	}

	// ---------------------------------------------------------------- the checks

	private int _appliancesBefore;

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
		_dropSystem = _world.GetExistingSystem<PickUpAndDropAppliance>();
		until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && Count(typeof(SIsNightTime)) == 0)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2f);
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && GameInfo.IsPreparationTime, "prep=" + GameInfo.IsPreparationTime);
		_player = First(typeof(CPlayer));
		Check("setup.systems", _tiles != null && _dropSystem != null && _player != Entity.Null, "tiles=" + (_tiles != null) + " drop=" + (_dropSystem != null) + " player=" + _player);
		if (_tiles == null || _dropSystem == null || _player == Entity.Null)
		{
			yield break;
		}
		_appliancesBefore = Count(typeof(CAppliance));
		HashSet<int> present = new HashSet<int>();
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance)))
		using (NativeArray<CAppliance> all = q.ToComponentDataArray<CAppliance>(Allocator.Temp))
		{
			foreach (CAppliance a in all)
			{
				present.Add(a.ID);
			}
		}
		_kind = TestKinds.FirstOrDefault(k => !present.Contains(k) && GameData.Main.TryGet<Appliance>(k, out _, warn_if_fail: false));
		Check("setup.test-kind", _kind != 0 && TablesGame.IsJoinableKind(_kind) && TablesGame.KeepsAxisKind(_kind) && !TablesGame.IsJoinableKind(BarTable), "kind " + _kind);
		if (_kind == 0)
		{
			yield break;
		}
		TablesSettings.SameAxis?.Set(true);
		TablesSettings.AxisOverlay?.Set(true);
		QolGate.Tables = true;
		ReadLayout();
		if (!FindSpots(out Vector2Int rowStart, out Vector2Int wall, out Vector2Int wallNeighbour, out Vector2Int middle, out TableFacing wallFacing))
		{
			Check("setup.spots", ok: false, "no free row / wall tile / middle tile found in this restaurant");
			yield break;
		}
		Info("row " + rowStart + " wall " + wall + " (vanilla facing " + wallFacing + ") wall neighbour " + wallNeighbour + " middle " + middle + " door " + _door);
		yield return MergeChecks(rowStart);
		yield return DropChecks(wall, wallNeighbour, middle, wallFacing);
		SpawnChecks();
	}

	// ---------------------------------------------------------------- merge / split

	private Entity _a;

	private Entity _b;

	private Entity _c;

	private IEnumerator MergeChecks(Vector2Int row)
	{
		Entity a = Entity.Null;
		Entity b = Entity.Null;
		yield return Spawn(_kind, row, TableFacing.Up, e => a = e);
		yield return Spawn(_kind, row + Vector2Int.right, TableFacing.Up, e => b = e);
		_a = a;
		_b = b;
		yield return Frames(4);
		Check("merge.same-axis-joins", SameSet(a, b) && Parts(SetOf(a)) == 2, Describe(a, b));
		int splitsBefore = TablesAxisSplit.SplitCount;
		RotateLikeVanilla(b);
		yield return Frames(4);
		Check("merge.turn-90-splits", HasSet(a) && HasSet(b) && !SameSet(a, b) && TablesAxisSplit.SplitCount > splitsBefore, Describe(a, b) + " splits " + splitsBefore + "->" + TablesAxisSplit.SplitCount + " facing " + FacingOf(b));
		RotateLikeVanilla(b);
		yield return Frames(4);
		Check("merge.turn-180-rejoins", SameSet(a, b), Describe(a, b) + " facing " + FacingOf(b) + " (rotation " + Rot(b) + ")");
		RotateLikeVanilla(b);
		Entity c = Entity.Null;
		yield return Spawn(_kind, row + Vector2Int.right * 2, TableFacing.Up, e => c = e);
		_c = c;
		yield return Frames(4);
		Check("merge.row-mixed-three-sets", HasSet(a) && HasSet(b) && HasSet(c) && !SameSet(a, b) && !SameSet(b, c), Describe(a, b, c) + " facings " + FacingOf(a) + "/" + FacingOf(b) + "/" + FacingOf(c));
		Entity sa = SetOf(a);
		Entity sb = SetOf(b);
		Entity sc = SetOf(c);
		int splits = TablesAxisSplit.SplitCount;
		yield return Frames(4);
		Check("merge.stable-no-thrash", SetOf(a) == sa && SetOf(b) == sb && SetOf(c) == sc && TablesAxisSplit.SplitCount == splits, "sets unchanged over 4 table updates, splits " + splits + "->" + TablesAxisSplit.SplitCount + ", refused joins " + TablesJoinPatch.Refused);

		// F1 rule off = vanilla: every touching table joins, also sets that already existed.
		int dissolveBefore = TablesAxisSplit.DissolveCount;
		TablesSettings.SameAxis?.Set(false);
		yield return Frames(4);
		Check("merge.rule-off-vanilla", SameSet(a, b) && SameSet(b, c) && Parts(SetOf(a)) == 3 && TablesAxisSplit.DissolveCount > dissolveBefore, Describe(a, b, c) + " dissolves " + dissolveBefore + "->" + TablesAxisSplit.DissolveCount);
		TablesSettings.SameAxis?.Set(true);
		yield return Frames(4);
		Check("merge.rule-on-splits-again", !SameSet(a, b) && !SameSet(b, c), Describe(a, b, c));

		// Module off (F1 module switch / hot gate) = vanilla too.
		QolGate.Tables = false;
		yield return Frames(4);
		Check("merge.module-off-vanilla", SameSet(a, b) && SameSet(b, c), Describe(a, b, c));
		QolGate.Tables = true;
		yield return Frames(4);
		Check("merge.module-on-splits-again", !SameSet(a, b) && !SameSet(b, c), Describe(a, b, c));

		// Overlay on the mixed row (a, c north-south; b east-west).
		yield return OverlayChecks(row);

		// Turn the ends to the middle's axis: one set of three.
		RotateLikeVanilla(a);
		RotateLikeVanilla(c);
		RotateLikeVanilla(c);
		RotateLikeVanilla(c);
		yield return Frames(4);
		Check("merge.row-uniform-one-set", SameSet(a, b) && SameSet(b, c) && Parts(SetOf(a)) == 3, Describe(a, b, c) + " facings " + FacingOf(a) + "/" + FacingOf(b) + "/" + FacingOf(c));
		Check("merge.vanilla-fields-kept", _em.HasComponent<CTableSet>(SetOf(a)) && _em.HasComponent<CTableSetParts>(SetOf(a)), "set entity still a vanilla CTableSet");
	}

	// ---------------------------------------------------------------- overlay

	private IEnumerator OverlayChecks(Vector2Int row)
	{
		TablesAxisOverlay.TestForceVisible = null;
		yield return new WaitForSecondsRealtime(1.2f);
		TablesAxisOverlay ov = TablesAxisOverlay.Instance;
		Check("overlay.instance", ov != null, "kept by QolKeeper: " + Core.UI.QolKeeper.Creations(TablesAxisOverlay.KeeperName) + " creation(s)");
		if (ov == null)
		{
			yield break;
		}
		int joinableViews = UnityEngine.Object.FindObjectsOfType<ApplianceView>().Count(v => !v.IsBeingDestroyed && TablesGame.IsJoinableKind(TablesAxisOverlay.ApplianceIdOf(v)));
		Check("overlay.one-mark-per-joinable-table", ov.MarkCount == joinableViews && joinableViews >= 3, ov.MarkCount + " marks, " + joinableViews + " joinable table views");
		(Entity e, Vector2Int t, TableAxis want)[] rows = { (_a, row, TableAxis.NorthSouth), (_b, row + Vector2Int.right, TableAxis.EastWest), (_c, row + Vector2Int.right * 2, TableAxis.NorthSouth) };
		foreach ((Entity e, Vector2Int t, TableAxis want) in rows)
		{
			ApplianceView view = ViewAt(t);
			bool line = ov.TryGetLine(view, out Vector3 p0, out Vector3 p1);
			Vector3 d = p1 - p0;
			TableAxis got = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? TableAxis.EastWest : TableAxis.NorthSouth;
			Vector3 mid = (p0 + p1) / 2f;
			bool onTable = line && Mathf.Abs(mid.x - t.x) < 0.05f && Mathf.Abs(mid.z - t.y) < 0.05f && mid.y > 0.3f;
			Check("overlay.axis." + t.x + "_" + t.y, view != null && line && got == want && onTable && Mathf.Abs(d.magnitude - TablesAxisOverlay.LineLength) < 0.01f, "view=" + (view != null) + " line=" + line + " axis " + got + " (want " + want + ") mid " + mid.ToString("F2"));
		}
		Vector3 focus = new Vector3(row.x + 1f, 0f, row.y);
		yield return Capture("tables_axis_overlay", focus, 4f, rows.Select(r => (r.t, r.want)).ToArray());
		TablesSettings.AxisOverlay?.Set(false);
		yield return new WaitForSecondsRealtime(0.5f);
		Check("overlay.setting-off-hides", ov.MarkCount == 0, ov.MarkCount + " marks");
		TablesSettings.AxisOverlay?.Set(true);
		yield return new WaitForSecondsRealtime(0.6f);
		Check("overlay.setting-on-shows", ov.MarkCount == joinableViews, ov.MarkCount + " marks");
		TablesSettings.SameAxis?.Set(false);
		yield return new WaitForSecondsRealtime(0.5f);
		Check("overlay.rule-off-hides", ov.MarkCount == 0, ov.MarkCount + " marks (the overlay needs the rule: F1 requires)");
		TablesSettings.SameAxis?.Set(true);
		QolGate.Tables = false;
		yield return new WaitForSecondsRealtime(0.5f);
		Check("overlay.module-off-hides", ov.MarkCount == 0, ov.MarkCount + " marks");
		QolGate.Tables = true;
		yield return Frames(4);
		TablesAxisOverlay.TestForceVisible = false;
		yield return new WaitForSecondsRealtime(0.5f);
		Check("overlay.hidden-outside-preparation", ov.MarkCount == 0, ov.MarkCount + " marks (forced: not the preparation phase)");
		TablesAxisOverlay.TestForceVisible = null;
		yield return new WaitForSecondsRealtime(0.6f);
	}

	// ---------------------------------------------------------------- drop (vanilla PerformPickUp / PerformDrop + the patch)

	private IEnumerator DropChecks(Vector2Int wall, Vector2Int neighbourTile, Vector2Int middle, TableFacing wallFacing)
	{
		Entity n = Entity.Null;
		Entity x = Entity.Null;
		yield return Spawn(_kind, neighbourTile, TableFacing.Up, e => n = e);
		yield return Spawn(_kind, middle, TableFacing.Up, e => x = e);
		yield return Frames(4);
		if (!BeforeRun())
		{
			Check("drop.setup", ok: false, "PickUpAndDropAppliance.BeforeRun not callable");
			yield break;
		}

		// Pick up and drop in separate frames, as in play: the table update sees the table held and takes it out of its set.
		// 1) at a side wall next to a north-south table: the neighbour's facing, not the wall facing; joins it.
		int overrides = TablesDropPatch.Overrides;
		yield return Move(middle, wall);
		Check("drop.neighbour-axis-at-wall", _moved && FacingOf(x) == TableFacing.Up && TablesDropPatch.Last.Source == DropFacingSource.Neighbour && TablesDropPatch.Last.Table == x && TablesDropPatch.Overrides > overrides, _moveInfo + " facing " + FacingOf(x) + " (vanilla " + wallFacing + ") source " + TablesDropPatch.Last.Source);
		Check("drop.neighbour-joins", SameSet(x, n), Describe(x, n));

		// 2) rule off: vanilla wall facing, and the pair splits once it is back on.
		TablesSettings.SameAxis?.Set(false);
		yield return Frames(2);
		overrides = TablesDropPatch.Overrides;
		yield return Move(wall, wall);
		Check("drop.rule-off-vanilla-wall-facing", _moved && FacingOf(x) == wallFacing && TablesDropPatch.Overrides == overrides, _moveInfo + " facing " + FacingOf(x) + " (vanilla " + wallFacing + ")");
		TablesSettings.SameAxis?.Set(true);
		yield return Frames(4);
		Check("drop.wall-facing-table-splits", HasSet(x) && HasSet(n) && !SameSet(x, n), Describe(x, n));

		// 3) module off: vanilla too.
		QolGate.Tables = false;
		overrides = TablesDropPatch.Overrides;
		yield return Move(wall, wall);
		QolGate.Tables = true;
		yield return Frames(3);
		Check("drop.module-off-vanilla", _moved && FacingOf(x) == wallFacing && TablesDropPatch.Overrides == overrides, _moveInfo + " facing " + FacingOf(x));

		// 4) into the middle of the room (no neighbour): the facing it had (east-west at the wall), not identity.
		yield return Move(wall, middle);
		Check("drop.remembered-facing", _moved && FacingOf(x) == wallFacing && TablesDropPatch.Last.Source == DropFacingSource.Remembered, _moveInfo + " facing " + FacingOf(x) + " source " + TablesDropPatch.Last.Source + " (vanilla: Up)");

		// 5) no neighbour, nothing remembered: identity at the wall (vanilla: the wall facing).
		Remove(n);
		yield return Frames(4);
		yield return Move(middle, wall, forget: x);
		Check("drop.default-identity", _moved && FacingOf(x) == TableFacing.Up && TablesDropPatch.Last.Source == DropFacingSource.Default, _moveInfo + " facing " + FacingOf(x) + " source " + TablesDropPatch.Last.Source + " (vanilla " + wallFacing + ")");

		// 6) a bar table (individual, blocked sides) keeps the vanilla wall facing.
		yield return Move(wall, middle);
		Entity bar = Entity.Null;
		yield return Spawn(BarTable, neighbourTile, TableFacing.Up, e => bar = e);
		yield return Frames(2);
		overrides = TablesDropPatch.Overrides;
		yield return Move(neighbourTile, wall);
		Check("drop.bar-table-vanilla", _moved && FacingOf(bar) == wallFacing && TablesDropPatch.Overrides == overrides, _moveInfo + " facing " + FacingOf(bar) + " (vanilla " + wallFacing + ")");
		yield return Capture("tables_drop_middle", new Vector3(middle.x, 0f, middle.y), 4f, new (Vector2Int, TableAxis)[] { (middle, TablesAxisRules.AxisOf(FacingOf(x))) });
		Check("drop.hand-empty", Held(_player) == Entity.Null, "player holds " + Held(_player));
	}

	private bool _moved;

	private string _moveInfo;

	/// <summary>Picks the table on <paramref name="from"/> up, holds it a few frames (table updates see it held), drops it on <paramref name="to"/>.</summary>
	private IEnumerator Move(Vector2Int from, Vector2Int to, Entity forget = default)
	{
		bool up = PickUp(from);
		Entity held = Held(_player);
		yield return Frames(3);
		bool outOfSet = !HasSet(held);
		if (forget != Entity.Null)
		{
			TablesFacingMemory.Forget(forget);
		}
		bool down = up && Drop(to);
		yield return Frames(4);
		_moved = up && down;
		_moveInfo = "pick " + up + " (held out of its set " + outOfSet + ") drop " + down;
	}

	private void SpawnChecks()
	{
		bool on = TablesGame.SpawnWithIdentity(_kind) && !TablesGame.SpawnWithIdentity(BarTable);
		TablesSettings.SameAxis?.Set(false);
		bool off = !TablesGame.SpawnWithIdentity(_kind);
		TablesSettings.SameAxis?.Set(true);
		QolGate.Tables = false;
		bool gateOff = !TablesGame.SpawnWithIdentity(_kind);
		QolGate.Tables = true;
		Check("spawn.loadout-identity-facing", on && off && gateOff, "joinable on=" + on + " rule off vanilla=" + off + " module off vanilla=" + gateOff);
		PlanRoomCheck();
	}

	/// <summary>
	/// The real F6 room planner (SpawnPlacer.PlanRoom, the shared Room.cs line): many joinable tables fill the open floor, the
	/// rest go against walls. Module off: some spots are turned to a wall (vanilla); rule on: every spot keeps identity.
	/// </summary>
	private void PlanRoomCheck()
	{
		string info;
		bool ok = false;
		try
		{
			global::PlateUpQoL.Picker.Net.SpawnPlacer placer = global::PlateUpQoL.Picker.Net.SpawnPlacer.For(_world);
			if (placer == null || !placer.HasDoor)
			{
				info = "no host SpawnPlacer / front door (placer " + (placer != null) + ")";
			}
			else
			{
				int[] ids = Enumerable.Repeat(_kind, 48).ToArray();
				QolGate.Tables = false;
				List<global::PlateUpQoL.Picker.Net.SpawnPlacer.RoomSpot?> vanilla;
				try
				{
					vanilla = placer.PlanRoom(ids);
				}
				finally
				{
					QolGate.Tables = true;
				}
				List<global::PlateUpQoL.Picker.Net.SpawnPlacer.RoomSpot?> ruled = placer.PlanRoom(ids);
				int vanillaTurned = vanilla.Count(s => s.HasValue && Quaternion.Angle(s.Value.Rotation, Quaternion.identity) > 1f);
				int ruledPlaced = ruled.Count(s => s.HasValue);
				int ruledTurned = ruled.Count(s => s.HasValue && Quaternion.Angle(s.Value.Rotation, Quaternion.identity) > 1f);
				ok = vanillaTurned > 0 && ruledPlaced > 0 && ruledTurned == 0;
				info = "module off: " + vanilla.Count(s => s.HasValue) + " placed, " + vanillaTurned + " turned to a wall; rule on: " + ruledPlaced + " placed, " + ruledTurned + " turned" + (vanillaTurned == 0 ? " (no wall spot on this map: rerun)" : "");
			}
		}
		catch (Exception ex)
		{
			info = ex.GetType().Name + ": " + ex.Message;
		}
		Check("spawn.planroom-identity-facing", ok, info);
	}

	private IEnumerator CleanupChecks()
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		Entity held = _player != Entity.Null && _em.Exists(_player) ? Held(_player) : Entity.Null;
		if (held != Entity.Null && _spawned.Contains(held))
		{
			_em.SetComponentData(_player, default(CItemHolder));
		}
		int removed = 0;
		foreach (Entity e in _spawned.ToList())
		{
			if (Remove(e))
			{
				removed++;
			}
		}
		_spawned.Clear();
		yield return Frames(6);
		int after = Count(typeof(CAppliance));
		Check("cleanup.no-test-appliance-left", after == _appliancesBefore, "appliances " + _appliancesBefore + " -> " + after + ", removed " + removed);
		Check("cleanup.settings-restored", QolGate.Tables && TablesAxisOverlay.TestForceVisible == null, "gate " + QolGate.Tables + " sameAxis " + (TablesSettings.SameAxis?.Value) + " overlay " + (TablesSettings.AxisOverlay?.Value));
	}

	// ---------------------------------------------------------------- spots

	private void ReadLayout()
	{
		_layout = new Dictionary<(int x, int z), CLayoutRoomTile>();
		using (EntityQuery q = _em.CreateEntityQuery(typeof(SLayout)))
		using (NativeArray<Entity> layouts = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity l in layouts)
			{
				if (_em.HasComponent<CFrontDoorMarker>(l))
				{
					_door = _em.GetComponentData<CFrontDoorMarker>(l).Location;
				}
				if (!_em.HasComponent<CLayoutRoomTile>(l))
				{
					continue;
				}
				DynamicBuffer<CLayoutRoomTile> buf = _em.GetBuffer<CLayoutRoomTile>(l);
				for (int i = 0; i < buf.Length; i++)
				{
					_layout[(Mathf.RoundToInt(buf[i].Position.x), Mathf.RoundToInt(buf[i].Position.z))] = buf[i];
				}
			}
		}
	}

	private int RoomAt(int x, int z) => _layout.TryGetValue((x, z), out CLayoutRoomTile t) ? t.RoomID : 0;

	private bool Free(Vector2Int t)
	{
		if (!_layout.TryGetValue((t.x, t.y), out CLayoutRoomTile tile) || tile.RoomID == 0 || !LayoutHelpers.IsInside(tile.Type))
		{
			return false;
		}
		if (Vector2.Distance(new Vector2(_door.x, _door.z), t) < 2.5f)
		{
			return false;
		}
		IntVector3 p = new IntVector3(t.x, 0, t.y);
		return _tiles.GetPrimaryOccupant(p) == Entity.Null && _tiles.GetOccupant(p) == Entity.Null;
	}

	private bool FreeAround(Vector2Int t) => Free(t) && Free(t + Vector2Int.up) && Free(t + Vector2Int.down) && Free(t + Vector2Int.left) && Free(t + Vector2Int.right);

	private bool FindSpots(out Vector2Int row, out Vector2Int wall, out Vector2Int wallNeighbour, out Vector2Int middle, out TableFacing wallFacing)
	{
		row = wall = wallNeighbour = middle = default;
		wallFacing = TableFacing.Up;
		List<Vector2Int> used = new List<Vector2Int>();
		bool Apart(Vector2Int t) => used.All(u => Mathf.Abs(u.x - t.x) + Mathf.Abs(u.y - t.y) > 2);
		List<Vector2Int> all = _layout.Keys.Select(k => new Vector2Int(k.x, k.z)).OrderBy(t => t.y).ThenBy(t => t.x).ToList();
		bool foundRow = false;
		foreach (Vector2Int t in all)
		{
			Vector2Int r1 = t + Vector2Int.right;
			Vector2Int r2 = t + Vector2Int.right * 2;
			int room = RoomAt(t.x, t.y);
			if (FreeAround(t) && FreeAround(r1) && FreeAround(r2) && RoomAt(r1.x, r1.y) == room && RoomAt(r2.x, r2.y) == room)
			{
				row = t;
				used.AddRange(new[] { t, r1, r2 });
				foundRow = true;
				break;
			}
		}
		bool foundWall = false;
		foreach (Vector2Int t in all)
		{
			if (!Free(t) || !Apart(t))
			{
				continue;
			}
			TableFacing f = TablesMergeModel.VanillaDropFacing(t.x, t.y, RoomAt);
			Vector2Int n = t + Vector2Int.up;
			if ((f == TableFacing.Left || f == TableFacing.Right) && Free(n) && RoomAt(n.x, n.y) == RoomAt(t.x, t.y) && Apart(n))
			{
				wall = t;
				wallNeighbour = n;
				wallFacing = f;
				used.AddRange(new[] { t, n });
				foundWall = true;
				break;
			}
		}
		bool foundMiddle = false;
		foreach (Vector2Int t in all)
		{
			if (FreeAround(t) && Apart(t) && all.Contains(t + Vector2Int.up) && TablesMergeModel.VanillaDropFacing(t.x, t.y, RoomAt) == TableFacing.Up)
			{
				middle = t;
				used.Add(t);
				foundMiddle = true;
				break;
			}
		}
		return foundRow && foundWall && foundMiddle;
	}

	// ---------------------------------------------------------------- game actions

	private IEnumerator Spawn(int applianceId, Vector2Int tile, TableFacing facing, Action<Entity> made)
	{
		Entity e = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(e, new CCreateAppliance
		{
			ID = applianceId
		});
		_em.SetComponentData(e, new CPosition(new Vector3(tile.x, 0f, tile.y), TablesGame.RotationOf(facing)));
		_spawned.Add(e);
		float until = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < until && !(_em.Exists(e) && _em.HasComponent<CAppliance>(e)))
		{
			yield return null;
		}
		_tiles.SetOccupant(new IntVector3(tile.x, 0, tile.y), e);
		yield return null;
		made(e);
	}

	/// <summary>Vanilla RotateAppliances.Perform: rotation = RotateY(pi / 2) * rotation (keeps the set membership).</summary>
	private void RotateLikeVanilla(Entity e)
	{
		CPosition p = _em.GetComponentData<CPosition>(e);
		_em.SetComponentData(e, new CPosition
		{
			Position = p.Position,
			Rotation = math.mul(quaternion.RotateY((float)Math.PI / 2f), p.Rotation)
		});
	}

	private bool Remove(Entity e)
	{
		if (e == Entity.Null || !_em.Exists(e))
		{
			return false;
		}
		if (_em.HasComponent<CPartOfTableSet>(e))
		{
			Entity set = _em.GetComponentData<CPartOfTableSet>(e).TableSet;
			if (_em.Exists(set) && _em.HasComponent<CTableSetParts>(set))
			{
				using NativeArray<CTableSetParts> parts = _em.GetBuffer<CTableSetParts>(set).ToNativeArray(Allocator.Temp);
				foreach (CTableSetParts p in parts)
				{
					if (_em.Exists(p.Entity) && _em.HasComponent<CPartOfTableSet>(p.Entity))
					{
						_em.RemoveComponent<CPartOfTableSet>(p.Entity);
					}
				}
				_em.DestroyEntity(set);
			}
		}
		if (_em.HasComponent<CPosition>(e))
		{
			IntVector3 at = _em.GetComponentData<CPosition>(e).Position;
			if (_tiles.GetOccupant(at) == e)
			{
				_tiles.SetOccupant(at, Entity.Null);
			}
		}
		_em.DestroyEntity(e);
		return true;
	}

	private static readonly MethodInfo BeforeRunMethod = AccessTools.Method(typeof(PickUpAndDropAppliance), "BeforeRun");

	private static readonly MethodInfo PickUpMethod = AccessTools.Method(typeof(PickUpAndDropAppliance), "PerformPickUp", new[] { typeof(EntityContext), typeof(Entity), typeof(CAttemptingInteraction).MakeByRefType(), typeof(CPosition).MakeByRefType(), typeof(bool), typeof(OccupancyLayer) });

	private static readonly MethodInfo DropMethod = AccessTools.Method(typeof(PickUpAndDropAppliance), "PerformDrop");

	private bool BeforeRun()
	{
		try
		{
			return BeforeRunMethod != null && PickUpMethod != null && DropMethod != null && (bool)BeforeRunMethod.Invoke(_dropSystem, null);
		}
		catch (Exception ex)
		{
			Info("BeforeRun failed: " + (ex.InnerException ?? ex).Message);
			return false;
		}
	}

	/// <summary>The vanilla PerformPickUp of the table on <paramref name="tile"/> into the player's hands (should_act).</summary>
	private bool PickUp(Vector2Int tile)
	{
		try
		{
			Vector3 at = new Vector3(tile.x, 0f, tile.y);
			CAttemptingInteraction interact = new CAttemptingInteraction
			{
				Type = InteractionType.Grab,
				Location = at,
				Target = _tiles.GetPrimaryOccupant(at),
				Mode = InteractionMode.Appliances
			};
			object[] args = { new EntityContext(_em), _player, interact, new CPosition(at), true, OccupancyLayer.Default };
			bool ok = (bool)PickUpMethod.Invoke(_dropSystem, args);
			return ok && Held(_player) != Entity.Null;
		}
		catch (Exception ex)
		{
			Info("pick up failed: " + (ex.InnerException ?? ex));
			return false;
		}
	}

	/// <summary>The vanilla PerformDrop of the held table onto <paramref name="tile"/> (should_act; the patch runs as in game).</summary>
	private bool Drop(Vector2Int tile)
	{
		try
		{
			Vector3 at = new Vector3(tile.x, 0f, tile.y);
			CAttemptingInteraction interact = new CAttemptingInteraction
			{
				Type = InteractionType.Grab,
				Location = at,
				Mode = InteractionMode.Appliances
			};
			CItemHolder holder = _em.GetComponentData<CItemHolder>(_player);
			object[] args = { new EntityContext(_em), _player, interact, holder, new CPosition(at), true };
			bool ok = (bool)DropMethod.Invoke(_dropSystem, args);
			return ok && Held(_player) == Entity.Null;
		}
		catch (Exception ex)
		{
			Info("drop failed: " + (ex.InnerException ?? ex));
			return false;
		}
	}

	// ---------------------------------------------------------------- queries

	private Entity Held(Entity e) => _em.Exists(e) && _em.HasComponent<CItemHolder>(e) ? _em.GetComponentData<CItemHolder>(e).HeldItem : Entity.Null;

	private Entity SetOf(Entity e) => e != Entity.Null && _em.Exists(e) && _em.HasComponent<CPartOfTableSet>(e) ? _em.GetComponentData<CPartOfTableSet>(e).TableSet : Entity.Null;

	private bool HasSet(Entity e) => SetOf(e) != Entity.Null;

	private bool SameSet(Entity a, Entity b) => HasSet(a) && SetOf(a) == SetOf(b);

	private int Parts(Entity set) => set != Entity.Null && _em.Exists(set) && _em.HasComponent<CTableSetParts>(set) ? _em.GetBuffer<CTableSetParts>(set).Length : 0;

	private TableFacing FacingOf(Entity e) => _em.Exists(e) && _em.HasComponent<CPosition>(e) ? TablesGame.FacingOf(_em.GetComponentData<CPosition>(e).Rotation) : TableFacing.Up;

	private string Rot(Entity e)
	{
		quaternion q = _em.GetComponentData<CPosition>(e).Rotation;
		return q.value.x.ToString("F3", CultureInfo.InvariantCulture) + "," + q.value.y.ToString("F3", CultureInfo.InvariantCulture) + "," + q.value.z.ToString("F3", CultureInfo.InvariantCulture) + "," + q.value.w.ToString("F3", CultureInfo.InvariantCulture);
	}

	private string Describe(params Entity[] tables) => "sets " + string.Join("/", tables.Select(t => SetOf(t).Index + "(" + Parts(SetOf(t)) + ")"));

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
	}

	private ApplianceView ViewAt(Vector2Int t)
	{
		foreach (ApplianceView v in UnityEngine.Object.FindObjectsOfType<ApplianceView>())
		{
			Vector3 p = v.transform.position;
			if (Mathf.Abs(p.x - t.x) < 0.2f && Mathf.Abs(p.z - t.y) < 0.2f && TablesGame.IsJoinableKind(TablesAxisOverlay.ApplianceIdOf(v)))
			{
				return v;
			}
		}
		return null;
	}

	private int Count(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		return q.CalculateEntityCount();
	}

	private Entity First(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		return all.Length > 0 ? all[0] : Entity.Null;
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

	// ---------------------------------------------------------------- offscreen screenshot + line pixels

	private IEnumerator Capture(string name, Vector3 focus, float spread, (Vector2Int Tile, TableAxis Axis)[] lines)
	{
		// A table that was just dropped: its view glides to the tile and the overlay scans 4×/s, so wait (≤ 2 s) until
		// every table to check has a view on its tile and a placed line (batch test: tables_drop_middle had none yet).
		float settle = Time.realtimeSinceStartup + 2f;
		while (Time.realtimeSinceStartup < settle && !lines.All(l => TablesAxisOverlay.Instance != null && TablesAxisOverlay.Instance.TryGetLine(ViewAt(l.Tile), out _, out _)))
		{
			yield return null;
		}
		yield return Frames(2);
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		if (main == null)
		{
			Skip("overlay.screenshot." + name, "no main camera");
			yield break;
		}
		TablesAxisOverlay ov = TablesAxisOverlay.Instance;
		GameObject go = new GameObject("tables self-test camera");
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
			foreach ((Vector2Int tile, TableAxis axis) in lines)
			{
				ApplianceView view = ViewAt(tile);
				if (ov == null || !ov.TryGetLine(view, out Vector3 p0, out Vector3 p1))
				{
					Check("overlay.pixels." + name + "." + tile.x + "_" + tile.y, ok: false, "no line on the table (view " + (view != null ? view.transform.position.ToString() : "none on the tile") + ", marks " + (ov != null ? ov.MarkCount : -1) + ")");
					continue;
				}
				int hits = 0;
				int visible = 0;
				for (int i = 0; i < 7; i++)
				{
					Vector3 world = Vector3.Lerp(p0, p1, 0.1f + 0.8f * i / 6f);
					Vector3 sp = camera.WorldToScreenPoint(world);
					if (sp.z <= 0f || sp.x < 2f || sp.y < 2f || sp.x > rt.width - 3 || sp.y > rt.height - 3)
					{
						continue;
					}
					visible++;
					if (LineColourNear(texture, (int)sp.x, (int)sp.y))
					{
						hits++;
					}
				}
				// Off the line, across it: the table top must not be line-coloured (the line is narrow and runs along the axis).
				Vector3 across = (axis == TableAxis.EastWest ? Vector3.forward : Vector3.right) * 0.3f;
				Vector3 side = camera.WorldToScreenPoint((p0 + p1) / 2f + across);
				bool sideClean = !LineColourExact(texture, (int)side.x, (int)side.y);
				Check("overlay.pixels." + name + "." + tile.x + "_" + tile.y, visible >= 5 && hits >= visible * 7 / 10 && sideClean, hits + " of " + visible + " points on the " + axis + " line show its colour; across the line clean=" + sideClean + "; line y " + p0.y.ToString("F2") + " view y " + view.transform.position.y.ToString("F2") + " top renderers " + string.Join(",", view.GetComponentsInChildren<Renderer>().Where(r => r.enabled).Select(r => r.name + "@" + r.bounds.max.y.ToString("F2")).Take(6)));
			}
		}
		catch (Exception ex)
		{
			Check("overlay.screenshot." + name, ok: false, "capture failed: " + ex.Message);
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

	private static bool IsLineColour(Color c) => c.b > 0.55f && c.g > 0.45f && c.r < c.b - 0.25f && c.r < 0.6f;

	private static bool LineColourExact(Texture2D tex, int x, int y) => IsLineColour(tex.GetPixel(x, y));

	private static bool LineColourNear(Texture2D tex, int x, int y)
	{
		for (int dx = -2; dx <= 2; dx++)
		{
			for (int dy = -2; dy <= 2; dy++)
			{
				if (IsLineColour(tex.GetPixel(x + dx, y + dy)))
				{
					return true;
				}
			}
		}
		return false;
	}

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the sushi / desks self-tests)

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
