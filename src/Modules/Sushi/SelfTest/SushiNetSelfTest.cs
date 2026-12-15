using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.Layouts;
using PlateUpQoL.Builder;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Sushi.Ecs;
using PlateUpQoL.Sushi.Editor;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Net;
using PlateUpQoL.Sushi.Net.Logic;
using PlateUpQoL.Sushi.Runtime;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Sushi.SelfTest;

/// <summary>
/// In-game self-test of WP16 (conveyor sushi multiplayer, doors, F8 guard). Flags: <c>--qol-sushinet-selftest</c>,
/// <c>--qol-sushinet-selftest-quit</c>, <c>--qol-sushinet-selftest-out=DIR</c>. One game instance (single player host): the client
/// side is exercised through the same code a client runs (the editor's remote path over QolNet with <see cref="SushiNet.ForceRemote"/>,
/// the wire formats and <see cref="SushiPhaseSync"/> fed with the host's real pushes).
/// Title: the pure WP16 checks in the game's Mono, registration, texts. Restaurant night 0: a test door on an edge of a free 2 x 4 / 4 x 2 / 3 x 3
/// ring; the belt editor in client mode reads the host's site (<c>sushi.site</c>), draws the ring with four strokes and applies it
/// over <c>sushi.apply</c> → the door becomes a hatch in the same apply (free; the belt charged); track / phase pushes; a stale draft
/// is refused; F8 guard (edge tools, a host job, a real <c>fb.apply</c>) refuses a door on the crossed edge; the hatch model under
/// the belt is hidden (shown again while the module is off, when the requests are refused and nothing is pushed); belt removed and the
/// night's layout restored, the ring applied again without a door. Day 1: phase pushes at 2 Hz (running) and a client copy built
/// from the pushes follows the host's plates. Everything is removed again. Expected: <see cref="ExpectedPass"/> PASS, 0 FAIL.
/// </summary>
public sealed class SushiNetSelfTest : MonoBehaviour
{
	public const string Argument = "--qol-sushinet-selftest";

	public const string QuitArgument = "--qol-sushinet-selftest-quit";

	/// <summary>Checks this test reports besides the pure WP16 checks.</summary>
	public const int OwnChecks = 33;

	public static int ExpectedPass => OwnChecks + SushiNetChecks.Count;

	private static readonly string OutDir = ArgValue("--qol-sushinet-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp16/result";

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static SushiNetSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private SushiTrack _ring;

	private int _x0;

	private int _y0;

	private int _x1;

	private int _y1;

	private LayoutPosition _doorA;

	private LayoutPosition _doorB;

	private LayoutBlueprint _origLayout;

	private int? _moneyBefore;

	private readonly List<(float At, string Payload)> _trackPushes = new List<(float, string)>();

	private readonly List<(float At, string Payload)> _phasePushes = new List<(float, string)>();

	private static void Log(object m) => Debug.Log(SushiModule.LogPrefix + "[net] " + m);

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any(a => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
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
			string arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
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
		// a MonoBehaviour created during mod activation is destroyed by the boot sequence
		Application.onBeforeRender += EnsureRunner;
		Log("sushinet self-test armed");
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
		GameObject go = new GameObject("QoL sushinet self-test");
		DontDestroyOnLoad(go);
		_runner = go.AddComponent<SushiNetSelfTest>();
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
		Write((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " - " + detail));
	}

	private void OnTrackPush(string payload) => _trackPushes.Add((Time.realtimeSinceStartup, payload));

	private void OnPhasePush(string payload) => _phasePushes.Add((Time.realtimeSinceStartup, payload));

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL sushinet self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ", expected PASS " + ExpectedPass);
		bool gate = QolGate.Sushi;
		bool builder = QolGate.Builder;
		string swap = Core.Gdo.QolGdoSaveSwap.SidecarOverride;
		string dir = SushiPersist.DirectoryOverride;
		// the start of the day writes a real autosave: keep the side files in the result folder; no layout backups of our own
		Core.Gdo.QolGdoSaveSwap.SidecarOverride = Path.Combine(OutDir, "gdo-swap.json");
		SushiPersist.DirectoryOverride = Path.Combine(OutDir, "sushi");
		SushiDoors.Backup = false;
		QolNet.Subscribe(ModuleIds.Sushi, QolNetTopics.SushiTrack, OnTrackPush);
		QolNet.Subscribe(ModuleIds.Sushi, QolNetTopics.SushiPhase, OnPhasePush);
		IEnumerator body = Body();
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
		SushiNet.ForceRemote = false;
		QolGate.Sushi = gate;
		QolGate.Builder = builder;
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
		}
		yield return Cleanup();
		QolNet.Unsubscribe(QolNetTopics.SushiTrack, OnTrackPush);
		QolNet.Unsubscribe(QolNetTopics.SushiPhase, OnPhasePush);
		SushiDoors.Backup = true;
		Core.Gdo.QolGdoSaveSwap.SidecarOverride = swap;
		SushiPersist.DirectoryOverride = dir;
		Check("cleanup.settings-restored", QolGate.Sushi == gate && QolGate.Builder == builder && !SushiNet.ForceRemote && SushiDoors.Backup && Core.Gdo.QolGdoSaveSwap.SidecarOverride == swap && SushiPersist.DirectoryOverride == dir && (_moneyBefore == null || _world == null || !_world.IsCreated || Money() == _moneyBefore),
			"gate " + QolGate.Sushi + " money " + _moneyBefore + " -> " + (_world != null && _world.IsCreated ? Money() : null));
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private IEnumerator Body()
	{
		SushiNetChecks.Run((name, ok, detail) => Check("mono." + name, ok, detail));
		Title();
		yield return StartRun();
		yield return Night();
	}

	// ---------------------------------------------------------------- title screen

	private void Title()
	{
		bool topics = QolNetTopics.Reserved.Any(t => t.Topic == QolNetTopics.SushiSite && t.Module == ModuleIds.Sushi) && QolNetTopics.IsWellFormed(QolNetTopics.SushiSite);
		bool handlers = QolNet.HandlerModule(QolNetTopics.SushiApply) == ModuleIds.Sushi && QolNet.HandlerModule(QolNetTopics.SushiSite) == ModuleIds.Sushi;
		Check("setup.registered", topics && handlers && EditContext.EdgeRefusal != null && ConstructionSystem.LayoutGuard != null && SushiApplyRules.ConvertDoors, "topics " + topics + " handlers " + handlers);
		string[] keys = { SushiNet.KeyConflict, SushiNet.KeyBusy, SushiNet.KeyNoHost, SushiNet.KeyTimeout, SushiApplyRules.KeyFailed, SushiApplyRules.KeyDoorsFailed, "sushi.edit.doors", "sushi.edit.appliedDoors" };
		List<string> missing = new List<string>();
		foreach (string k in keys)
		{
			foreach (QolLang lang in new[] { QolLang.En, QolLang.ZhHans, QolLang.ZhHant, QolLang.De })
			{
				string t = QolText.T(k, lang);
				if (!QolText.Has(k) || string.IsNullOrEmpty(t) || t == k)
				{
					missing.Add(k + "/" + lang);
				}
			}
		}
		bool guardText = UiText.Has(SushiCrossing.Key) && UiText.Get(SushiCrossing.Key) != SushiCrossing.Key;
		Check("setup.texts", missing.Count == 0 && guardText && QolText.T("sushi.edit.doors", QolLang.ZhHans) != QolText.T("sushi.edit.doors", QolLang.En), string.Join(",", missing) + " guard " + guardText);
	}

	// ---------------------------------------------------------------- night

	private IEnumerator Night()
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
		until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && (Count(typeof(SIsNightTime)) == 0 || ConstructionSystem.Current == null || !ConstructionSystem.Current.Ready))
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2f);
		ConstructionSystem cs = ConstructionSystem.Current;
		bool systems = _world.GetExistingSystem<SushiNetSystem>() != null && _world.GetExistingSystem<SushiBuildSystem>() != null;
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && _tiles != null && systems && cs != null && cs.Ready && QolGate.Builder && QolGate.Sushi, "systems " + systems + " construction " + (cs != null && cs.Ready));
		if (_tiles == null || !systems || cs == null || !cs.Ready)
		{
			yield break;
		}
		_moneyBefore = Money();
		SushiSite site = LiveSite();
		bool spot = FindSpot(site, cs.Read());
		string how = "free";
		if (!spot)
		{
			// no free spot: clear the cheapest rings that pass the hard rules (the test's own fresh run), then the full rules again
			string freeWhy = SushiTestSpots.Why(site);
			LayoutBlueprint bp0 = cs.Read();
			List<(SushiTrack track, int x0, int y0, int x1, int y1)> hard = SushiTestSpots.Candidates(site).Where(c => SushiTestSpots.HardOkIgnoringAppliances(c.track, site) && FirstEdgeOk(site, bp0, c.x0, c.y0)).OrderBy(c => SushiTestSpots.Cost(c.track, site)).Take(SushiTestSpots.MaxClears).ToList();
			int cleared = 0;
			foreach ((SushiTrack track, int x0, int y0, int x1, int y1) c in hard)
			{
				cleared += SushiTestSpots.Clear(_em, _tiles, c.track, e => SushiEcs.IsOwn(_em, e));
				yield return Frames(6);
				if (TryRing(LiveSite(), cs.Read(), c.track, c.x0, c.y0, c.x1, c.y1))
				{
					spot = true;
					break;
				}
			}
			how = (spot ? "cleared " : "no fit after clearing ") + cleared + " appliances (" + hard.Count + " hard-rule rings); free search: " + freeWhy;
		}
		Check("setup.spot", spot, how + "; " + (spot ? "ring " + _x0 + "," + _y0 + " .. " + _x1 + "," + _y1 + ", door " + _doorA + "|" + _doorB : "no free 2 x 4 / 4 x 2 / 3 x 3 indoor ring with an open interior edge on that map"));
		if (!spot)
		{
			yield break;
		}
		_origLayout = cs.Read();
		string origDigest = LayoutDigest.Of(_origLayout);
		// a test door on the first edge of the ring (inside one room)
		LayoutBlueprint withDoor = cs.Read();
		Editing.Set(withDoor, _doorA, _doorB, FeatureType.Door);
		string doorError = cs.ApplyNow(new ConstructionJob { Layout = withDoor, Silent = true, NoBackup = true });
		yield return Frames(4);
		SushiSite doorSite = LiveSite();
		SushiValidation dv = SushiRules.Validate(_ring, doorSite);
		Check("door.placed", doorError == null && KindNow() == SushiEdgeKind.Door && dv.Ok && dv.DoorsToHatch.Count == 1, "error " + (doorError ?? "-") + " kind " + KindNow() + " validation " + dv);
		if (doorError != null)
		{
			yield break;
		}
		// the host's site as a client gets it
		int replies = SushiNet.Stats.SiteReplies;
		SushiNet.RequestSite();
		until = Time.realtimeSinceStartup + 5f;
		while (SushiNet.Stats.SiteReplies == replies && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		string why = "";
		bool same = SushiNet.Stats.SiteReplies > replies && SushiHost.Site != null && SushiNetChecks.SameSite(LiveSite(), SushiHost.Site, out why);
		Check("remote.site", same && SushiHost.Balance == Money(), "replies " + (SushiNet.Stats.SiteReplies - replies) + " " + why + " balance " + SushiHost.Balance + " / " + Money());
		yield return RemoteEditorApply();
		yield return Pushes();
		yield return Conflict();
		yield return Guards();
		yield return Hatches();
		yield return RestoreNight(origDigest);
		yield return Day();
	}

	/// <summary>The belt editor in client mode: site over sushi.site, four strokes, apply over sushi.apply (door → hatch).</summary>
	private IEnumerator RemoteEditorApply()
	{
		SushiNet.ForceRemote = true;
		SushiQuote quote = SushiRules.Quote(SushiHost.Track, _ring, SushiHost.Prices);
		if ((Money() ?? 0) < quote.Net + 50)
		{
			SetMoney(quote.Net + 50);
		}
		int sent = SushiNet.Stats.SiteRequestsSent;
		SushiEditorDocument.Open();
		float until = Time.realtimeSinceStartup + 10f;
		while (!EditMode.IsActive && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		SushiEditorDocument doc = SushiEditorDocument.Instance;
		until = Time.realtimeSinceStartup + 5f;
		// Blocker stays null until the document's first revalidation (batch test: read one frame too early, "blocker " empty).
		while (EditMode.IsActive && (doc.Blocker == null || doc.Blocker == SushiEditorDocument.KeyWait) && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("editor.remote-open", EditMode.IsActive && doc.IsOpen && SushiNet.Remote && SushiNet.Stats.SiteRequestsSent > sent && doc.Blocker == SushiApplyRules.KeyNothing, "active " + EditMode.IsActive + " blocker " + doc.Blocker + " requests +" + (SushiNet.Stats.SiteRequestsSent - sent));
		if (!doc.IsOpen)
		{
			SushiNet.ForceRemote = false;
			yield break;
		}
		float x = _x0, y = _y0, x1 = _x1, y1 = _y1;
		doc.Model.Left(new SushiVec2(x, y - 0.2f), new SushiVec2(x1, y), SushiSpeed.Slow);
		doc.Model.Left(new SushiVec2(x1 + 0.2f, y), new SushiVec2(x1, y1), SushiSpeed.Slow);
		doc.Model.Left(new SushiVec2(x1, y1 + 0.2f), new SushiVec2(x, y1), SushiSpeed.Slow);
		doc.Model.Left(new SushiVec2(x - 0.2f, y1), new SushiVec2(x, y), SushiSpeed.Slow);
		yield return Frames(4);
		HashSet<SushiTile> ringTiles = new HashSet<SushiTile>(_ring.Tiles);
		bool tiles = ringTiles.SetEquals(doc.Model.Track.Tiles) && doc.Model.Track.Count == 8;
		Check("editor.remote-draws", tiles && doc.Validation != null && doc.Validation.Ok && doc.Validation.DoorsToHatch.Count == 1 && doc.Blocker == null, "lanes " + doc.Model.Track.Count + " validation " + doc.Validation + " blocker " + (doc.Blocker ?? "-"));
		SushiTrack drawn = doc.Model.Track.Clone();
		SushiQuote q = SushiRules.Quote(SushiHost.Track, drawn, SushiHost.Prices);
		int? money = Money();
		int remote = SushiNet.Stats.RemoteApplies;
		int conversions = SushiDoors.Conversions;
		doc.RequestApply();
		until = Time.realtimeSinceStartup + 8f;
		while (doc.LastFinished == null && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return Frames(6);
		SushiHost.ApplyRequest done = doc.LastFinished;
		Check("apply.remote-doors", done != null && done.Result == null && done.DoorsConverted == 1 && KindNow() == SushiEdgeKind.Hatch && SushiHost.Track.SameAs(drawn) && SushiNet.Stats.RemoteApplies == remote + 1 && SushiDoors.Conversions == conversions + 1 && q.Net > 0 && done.Net == q.Net && Money() == money - q.Net && SushiHost.Tiles.Count == 8,
			"result " + (done == null ? "time-out" : done.Result ?? "ok") + " doors " + done?.DoorsConverted + " edge " + KindNow() + " net " + done?.Net + "/" + q.Net + " money " + money + " -> " + Money() + " proxies " + SushiHost.Tiles.Count);
		_ring = SushiHost.Track.Clone();
		yield return CaptureWorld("sushinet_editor_remote");
		EditMode.Exit(null);
		yield return Frames(3);
		Check("editor.remote-closes", !EditMode.IsActive && !doc.IsOpen && !doc.Model.Changed, "");
		SushiNet.ForceRemote = false;
	}

	/// <summary>Host pushes: the track on change and again for late joiners, the phases at night (not running).</summary>
	private IEnumerator Pushes()
	{
		float t0 = Time.realtimeSinceStartup;
		yield return new WaitForSecondsRealtime(4f);
		List<(float At, string Payload)> recent = _trackPushes.Where(p => p.At >= t0 - 2f).ToList();
		bool decodes = recent.Count > 0 && SushiWire.TryDecodeTrack(recent.Last().Payload, out SushiTrack pushed) && pushed.SameAs(SushiHost.Track);
		Check("push.track-on-change", decodes && _trackPushes.Any(p => SushiWire.TryDecodeTrack(p.Payload, out SushiTrack t) && t.SameAs(SushiHost.Track)), recent.Count + " pushes in the last seconds");
		Check("push.track-repeat", _trackPushes.Count(p => p.At >= t0) >= 1 && _trackPushes.Count(p => p.At >= t0) <= 3, _trackPushes.Count(p => p.At >= t0) + " pushes in 4 s (one per " + SushiNetSystem.TrackRepeat + " s)");
		SushiPhaseMessage last = null;
		bool phase = _phasePushes.Count > 0 && SushiWire.TryDecodePhase(_phasePushes.Last().Payload, out last);
		Check("push.phase-night", phase && !last.Running && last.TrackHash == SushiWire.Hash(SushiHost.Track) && last.Phases.Length == SushiHost.Layout.Loops.Count && last.Phases.Length == 1, phase ? SushiWire.EncodePhase(last) : _phasePushes.Count + " phase pushes");
	}

	/// <summary>A draft made on an older belt is refused (the client's base hash differs).</summary>
	private IEnumerator Conflict()
	{
		SushiHost.ApplyRequest stale = new SushiHost.ApplyRequest { Track = new SushiTrack(_ring.Pieces.Select(p => p.WithSpeed(SushiSpeed.Fast))) };
		bool sent = SushiNet.SendApply(new SushiTrack(), stale);
		float until = Time.realtimeSinceStartup + 5f;
		while (!stale.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("remote.conflict", sent && stale.Done && stale.Result == SushiNet.KeyConflict && SushiHost.Track.SameAs(_ring), "result " + stale.Result);
		// the host's own editor: a draft drawn on an older belt (here: none) must not replace the belt applied meanwhile
		int? money = Money();
		SushiHost.ApplyRequest local = new SushiHost.ApplyRequest { Track = stale.Track.Clone(), Baseline = new SushiTrack() };
		SushiHost.Pending = local;
		until = Time.realtimeSinceStartup + 5f;
		while (!local.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("local.conflict", local.Done && local.Result == SushiNet.KeyConflict && SushiHost.Track.SameAs(_ring) && Money() == money, "result " + (local.Done ? local.Result ?? "applied" : "time-out") + " money " + money + " -> " + Money());
	}

	/// <summary>F8 guard: no door / wall on the crossed edge (edge tools, host job, a real fb.apply request).</summary>
	private IEnumerator Guards()
	{
		ConstructionSystem cs = ConstructionSystem.Current;
		LayoutBlueprint now = cs.Read();
		EditTarget edge = EditTarget.Edge(_doorA, _doorB);
		CheckResult door = EditTools.Find("door").Check(now, edge, out string doorWhy);
		CheckResult wall = EditTools.Find("wall").Check(now, edge, out string wallWhy);
		CheckResult open = EditTools.Find("passage").Check(now, edge, out _);
		// an interior edge the belt does not cross: the guard says nothing
		EditTarget free = EditOps.InteriorEdges(now).FirstOrDefault(t => !SushiDoors.Crossed.Contains(new SushiEdge(SushiSiteReader.Tile(t.A), SushiSiteReader.Tile(t.B))));
		string elsewhere = free.IsNone ? "none" : EditContext.RefuseEdge(free.A, free.B, FeatureType.Door);
		Check("guard.edge-tools", door == CheckResult.Invalid && doorWhy == SushiCrossing.Key && wall == CheckResult.Invalid && wallWhy == SushiCrossing.Key && open == CheckResult.Valid && elsewhere == null,
			"door " + door + "/" + doorWhy + " wall " + wall + "/" + wallWhy + " passage " + open + " elsewhere " + (elsewhere ?? "-"));
		LayoutBlueprint bad = cs.Read();
		Editing.Set(bad, _doorA, _doorB, FeatureType.Door);
		string job = cs.ApplyNow(new ConstructionJob { Layout = bad, Silent = true, NoBackup = true });
		yield return Frames(2);
		Check("guard.host-job", job == SushiCrossing.Key && KindNow() == SushiEdgeKind.Hatch, "error " + (job ?? "applied") + " edge " + KindNow());
		// the real F8 apply request of a player
		LayoutBlueprint current = cs.Read();
		LayoutBlueprint next = new LayoutBlueprint(current);
		Editing.Set(next, _doorA, _doorB, FeatureType.Door);
		ApplyRequest request = new ApplyRequest { Base = LayoutDigest.Of(current), Ops = EditOps.Encode(EditOps.Diff(current, next)) };
		NetMessage reply = null;
		string id = NetChannel.Send(FreeBuildService.ApplyOp, JsonUtility.ToJson(request), m => reply = m);
		float until = Time.realtimeSinceStartup + 5f;
		while (reply == null && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return Frames(2);
		Check("guard.f8-apply", id != null && reply != null && !reply.Ok && reply.Error == SushiCrossing.Key && KindNow() == SushiEdgeKind.Hatch, "reply " + (reply == null ? "none" : reply.Ok + " " + reply.Error) + " edge " + KindNow());
	}

	/// <summary>The hatch under the belt is hidden; module off shows it (and refuses / pushes nothing); on hides it again.</summary>
	private IEnumerator Hatches()
	{
		yield return new WaitForSecondsRealtime(2.5f);
		List<Renderer> hidden = SushiHatches.HiddenRenderers.ToList();
		Check("hatch.hidden", SushiHatches.HiddenWalls == 1 && hidden.Count > 0 && hidden.All(r => r != null && !r.enabled), SushiHatches.HiddenWalls + " walls, " + hidden.Count + " renderers");
		yield return CaptureWorld("sushinet_hatch_belt");
		QolGate.Sushi = false;
		yield return Frames(6);
		bool shown = SushiHatches.HiddenWalls == 0 && hidden.All(r => r == null || r.enabled);
		string guardOff = EditContext.RefuseEdge(_doorA, _doorB, FeatureType.Door);
		Check("hatch.module-off-shows", shown && guardOff == null, "hidden " + SushiHatches.HiddenWalls + " guard " + (guardOff ?? "-"));
		int pushes = _trackPushes.Count + _phasePushes.Count;
		NetMessage reply = null;
		QolNet.Send(QolNetTopics.SushiSite, "", m => reply = m);
		float until = Time.realtimeSinceStartup + 5f;
		while (reply == null && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(3.5f);
		Check("remote.module-off-refused", reply != null && !reply.Ok && reply.Error == QolNet.ModuleOffError && SushiNet.ErrorKey(reply.Error) == "sushi.edit.moduleOff" && _trackPushes.Count + _phasePushes.Count == pushes, "reply " + (reply == null ? "none" : reply.Ok + " " + reply.Error) + " pushes +" + (_trackPushes.Count + _phasePushes.Count - pushes));
		QolGate.Sushi = true;
		yield return Frames(3);
		until = Time.realtimeSinceStartup + 10f;
		while (!SushiBuildSystem.Settled && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2.5f);
		Check("hatch.module-on-hides", SushiHost.Track.SameAs(_ring) && SushiHost.Tiles.Count == 8 && SushiHatches.HiddenWalls == 1, "lanes " + SushiHost.Track.Count + " proxies " + SushiHost.Tiles.Count + " hidden " + SushiHatches.HiddenWalls);
	}

	/// <summary>Removes the belt (client path, free), restores the night's layout and applies the ring again (no door now).</summary>
	private IEnumerator RestoreNight(string origDigest)
	{
		int? money = Money();
		SushiHost.ApplyRequest remove = new SushiHost.ApplyRequest { Track = new SushiTrack() };
		SushiNet.SendApply(SushiHost.Track, remove);
		float until = Time.realtimeSinceStartup + 5f;
		while (!remove.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return Frames(6);
		Check("restore.belt-removed", remove.Done && remove.Result == null && SushiHost.Track.Count == 0 && SushiHost.Tiles.Count == 0 && Money() == money, "result " + (remove.Done ? remove.Result ?? "ok" : "time-out") + " money " + money + " -> " + Money());
		ConstructionSystem cs = ConstructionSystem.Current;
		string error = cs == null ? "no construction" : cs.ApplyNow(new ConstructionJob { Layout = new LayoutBlueprint(_origLayout), Silent = true, NoBackup = true });
		yield return Frames(4);
		string digest = cs == null ? "" : LayoutDigest.Of(cs.Read());
		Check("restore.layout", error == null && digest == origDigest && KindNow() == SushiEdgeKind.Open, "error " + (error ?? "-") + " edge " + KindNow());
		SushiTrack ring = SushiDraft.Rectangle(_x0, _y0, _x1, _y1, clockwise: false, SushiSide.Right);
		SushiQuote q = SushiRules.Quote(SushiHost.Track, ring, SushiHost.Prices);
		if ((Money() ?? 0) < q.Net + 50)
		{
			SetMoney(q.Net + 50);
		}
		SushiHost.ApplyRequest req = new SushiHost.ApplyRequest { Track = ring.Clone() };
		SushiHost.Pending = req;
		until = Time.realtimeSinceStartup + 5f;
		while (!req.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return Frames(6);
		_ring = SushiHost.Track.Clone();
		Check("day.reapplied", req.Done && req.Result == null && req.DoorsConverted == 0 && SushiHost.Tiles.Count == 8 && SushiHost.Carriers.Count == 8, "result " + (req.Done ? req.Result ?? "ok" : "time-out"));
	}

	// ---------------------------------------------------------------- day

	private IEnumerator Day()
	{
		// Night 0: the starting parcels (CPreventStartDayPost) block vanilla StartNewDay even with the trigger (batch test: day 0 -> 0).
		float until = Time.realtimeSinceStartup + 60f;
		while (Count(typeof(SIsDayTime)) == 0 && Time.realtimeSinceStartup < until)
		{
			Core.QolSelfTestDay.Nudge(_em);
			yield return null;
		}
		yield return new WaitForSecondsRealtime(3f);
		Check("day.started", Count(typeof(SIsDayTime)) > 0 && SushiHost.IsDay && SushiHost.Carriers.Count == 8, "day " + (Count(typeof(SIsDayTime)) > 0) + " blockers: " + Core.QolSelfTestDay.Blockers(_em));
		// a client's copy: built from the last track push, moved by the phase pushes exactly as SushiNet does on a client
		SushiTrack pushed = null;
		bool haveTrack = _trackPushes.Count > 0 && SushiWire.TryDecodeTrack(_trackPushes.Last().Payload, out pushed) && pushed.SameAs(SushiHost.Track);
		SushiRunLayout mirror = SushiRunLayout.Build(haveTrack ? pushed : new SushiTrack());
		uint hash = SushiWire.Hash(mirror.Track);
		SushiPhaseSync sync = new SushiPhaseSync();
		int seen = _phasePushes.Count;
		float t0 = Time.realtimeSinceStartup;
		float hostStart = SushiHost.Layout.IsEmpty ? 0f : SushiHost.Layout.Loops[0].Phase;
		float maxError = 0f;
		int compared = 0;
		while (Time.realtimeSinceStartup - t0 < 6f)
		{
			for (; seen < _phasePushes.Count; seen++)
			{
				if (SushiWire.TryDecodePhase(_phasePushes[seen].Payload, out SushiPhaseMessage m))
				{
					sync.Receive(m, mirror, hash);
				}
			}
			sync.Tick(mirror, Time.deltaTime);
			if (Time.realtimeSinceStartup - t0 > 1.5f && haveTrack && mirror.Loops.Count == SushiHost.Layout.Loops.Count)
			{
				for (int l = 0; l < mirror.Loops.Count; l++)
				{
					for (int s = 0; s < mirror.Loops[l].Slots; s++)
					{
						SushiVec2 a = mirror.Loops[l].SlotPose(s).Position;
						SushiVec2 b = SushiHost.Layout.Loops[l].SlotPose(s).Position;
						maxError = Math.Max(maxError, (a - b).Length);
						compared++;
					}
				}
			}
			yield return null;
		}
		List<(float At, string Payload)> dayPushes = _phasePushes.Where(p => p.At >= t0 + 0.6f && p.At <= t0 + 5.6f).ToList();
		bool running = dayPushes.Count > 0 && dayPushes.All(p => SushiWire.TryDecodePhase(p.Payload, out SushiPhaseMessage m) && m.Running);
		Check("push.phase-2hz", dayPushes.Count >= 8 && dayPushes.Count <= 12 && running, dayPushes.Count + " phase pushes in 5 s, running " + running);
		float moved = SushiHost.Layout.IsEmpty ? 0f : Math.Abs(SushiPhaseSync.ShortestDelta(SushiHost.Layout.Loops[0].Loop.Length, hostStart, SushiHost.Layout.Loops[0].Phase));
		Check("mirror.follows", haveTrack && compared > 0 && maxError < 0.15f && moved > 0.5f && sync.Received >= 8, "max error " + maxError.ToString("0.###", CultureInfo.InvariantCulture) + " over " + compared + " poses, host moved " + moved.ToString("0.##", CultureInfo.InvariantCulture) + ", pushes " + sync.Received + ", snaps " + sync.HardSnaps);
		yield return CaptureWorld("sushinet_belt_day");
	}

	// ---------------------------------------------------------------- helpers

	private SushiSite LiveSite() => SushiSiteReader.ReadLive(_em, _tiles, e => SushiEcs.IsOwn(_em, e));

	private SushiEdgeKind KindNow()
	{
		ConstructionSystem cs = ConstructionSystem.Current;
		return cs == null ? SushiEdgeKind.Wall : SushiDoors.KindIn(cs.Read(), new SushiEdge(SushiSiteReader.Tile(_doorA), SushiSiteReader.Tile(_doorB)));
	}

	/// <summary>
	/// An 8-tile ring the belt rules accept whose first edge is an open interior edge (the test door goes there): 2 x 4 / 4 x 2
	/// first (a 3 x 3 ring encloses its middle tile, which the rules refuse unless that tile is blocked anyway), then 3 x 3.
	/// </summary>
	private bool FindSpot(SushiSite site, LayoutBlueprint bp)
	{
		foreach ((SushiTrack track, int x0, int y0, int x1, int y1) in SushiTestSpots.Candidates(site))
		{
			if (TryRing(site, bp, track, x0, y0, x1, y1))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>The ring's first edge (x0, y0)-(x0 + 1, y0) is an editable open passage inside one room (the test door goes there).</summary>
	private static bool FirstEdgeOk(SushiSite site, LayoutBlueprint bp, int x0, int y0)
	{
		LayoutPosition a = new LayoutPosition(x0, y0);
		LayoutPosition b = new LayoutPosition(x0 + 1, y0);
		return Editing.EditableEdge(bp, a, b) && Editing.EdgeType(bp, a, b) == Editing.Passage && site.Edge(new SushiTile(x0, y0), new SushiTile(x0 + 1, y0)) == SushiEdgeKind.Open;
	}

	private bool TryRing(SushiSite site, LayoutBlueprint bp, SushiTrack track, int x0, int y0, int x1, int y1)
	{
		if (!FirstEdgeOk(site, bp, x0, y0) || !SushiRules.Validate(track, site).Ok)
		{
			return false;
		}
		_ring = track;
		_x0 = x0;
		_y0 = y0;
		_x1 = x1;
		_y1 = y1;
		_doorA = new LayoutPosition(x0, y0);
		_doorB = new LayoutPosition(x0 + 1, y0);
		return true;
	}

	private int? Money()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SMoney));
		return q.CalculateEntityCount() == 1 ? q.GetSingleton<SMoney>().Amount : (int?)null;
	}

	private void SetMoney(int amount)
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SMoney));
		if (q.CalculateEntityCount() == 1)
		{
			SMoney m = q.GetSingleton<SMoney>();
			m.Amount = amount;
			q.SetSingleton(m);
		}
	}

	private IEnumerator Cleanup()
	{
		if (_world == null || !_world.IsCreated)
		{
			yield break;
		}
		SushiHost.Set(new SushiTrack());
		yield return Frames(8);
		int own = 0;
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CAppliance), typeof(CDoNotPersist)))
		using (Unity.Collections.NativeArray<Entity> all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
		{
			own = all.Count(e => SushiEcs.IsOwn(_em, e));
		}
		Check("cleanup.belt-removed", own == 0 && SushiHost.Tiles.Count == 0 && SushiHost.Carriers.Count == 0 && SushiHatches.HiddenWalls == 0, own + " belt entities left, hidden hatches " + SushiHatches.HiddenWalls);
		if (_moneyBefore.HasValue)
		{
			SetMoney(_moneyBefore.Value);
		}
	}

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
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

	// ---------------------------------------------------------------- offscreen screenshots (as the sushi self-test)

	private IEnumerator CaptureWorld(string name)
	{
		Vector3 focus = new Vector3((_x0 + _x1) * 0.5f, 0.6f, (_y0 + _y1) * 0.5f);
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		GameObject go = new GameObject("sushinet self-test camera");
		RenderTexture rt = new RenderTexture(1280, 720, 24);
		Texture2D texture = null;
		try
		{
			Camera camera = go.AddComponent<Camera>();
			if (main != null)
			{
				camera.CopyFrom(main);
			}
			Vector3 offset = new Vector3(0.6f, 3.4f, -3.2f);
			camera.orthographic = false;
			camera.fieldOfView = 35f;
			camera.nearClipPlane = 0.1f;
			camera.farClipPlane = 300f;
			camera.transform.position = focus + offset.normalized * 3.2f * 2.4f;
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
			Vector3 sp = camera.WorldToScreenPoint(focus);
			HashSet<int> colours = new HashSet<int>();
			for (int dx = -60; dx <= 60; dx += 12)
			{
				for (int dy = -60; dy <= 60; dy += 12)
				{
					Color c = texture.GetPixel(Mathf.Clamp((int)sp.x + dx, 0, rt.width - 1), Mathf.Clamp((int)sp.y + dy, 0, rt.height - 1));
					colours.Add(Mathf.RoundToInt(c.r * 20f) * 10000 + Mathf.RoundToInt(c.g * 20f) * 100 + Mathf.RoundToInt(c.b * 20f));
				}
			}
			Check("shot." + name, colours.Count >= 4, name + ".png, " + colours.Count + " colours around the focus");
		}
		catch (Exception ex)
		{
			Check("shot." + name, ok: false, "capture failed: " + ex.Message);
		}
		finally
		{
			RenderTexture.active = null;
			rt.Release();
			Destroy(rt);
			Destroy(go);
			if (texture != null)
			{
				Destroy(texture);
			}
		}
	}

	// ---------------------------------------------------------------- reaching a restaurant (as the sushi / tables / dishes self-tests)

	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 90f;
		while (FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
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
				object keyboard = devices?.Cast<object>().FirstOrDefault(d => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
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
