using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.OrderHud.SelfTest;

/// <summary>
/// In-game self-test of the order bar (WP13), inert unless the game is started with <c>--qol-orderhud-selftest</c>
/// (<c>--qol-orderhud-selftest-quit</c> quits afterwards, <c>--qol-orderhud-selftest-out=DIR</c> sets the result folder).
/// <list type="bullet">
/// <item>mono.*: the pure rules (<see cref="OrderHudRuleChecks"/>) on the game's Mono runtime; l10n.*: the tags in 4 languages;</item>
/// <item>title → HQ → random restaurant (night 0, a new run). night.*: no cells, bar hidden; source.*: a test takeout source
/// (<see cref="OrderHudSources"/>) is collected, pushed and delivered locally, left out while QolGate.Takeout is closed, a throwing
/// source does not break the bar; picture.*: offscreen pictures of the bar (bands red / yellow / green, icons, "+N") with pixels
/// read back;</item>
/// <item>day.*: the day is started (vanilla STriggerStartDay), the test waits (≤ 240 s) for a real group that ordered; collect.*: its cells
/// match an independent count (vanilla OrderingHelpers.IsEquivalentRequest + sharers), patience seconds, sorting; push.*: local
/// delivery and the 0.5 s period; view.*: the bar shows, counts down between pushes, icons render; offscreen shot of the restaurant with
/// the bar; switch.* / window.*: F1 switch off and an open QoL window hide it.</item>
/// </list>
/// Restores the settings / gate it touched. Writes PASS / FAIL / SKIP / INFO lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class OrderHudSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-orderhud-selftest";

	internal const string QuitArgument = "--qol-orderhud-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-orderhud-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp13/result";

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static OrderHudSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private static void Log(object m) => Debug.Log(OrderHudModule.LogPrefix + m);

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
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
		Log("order bar self-test armed");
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
		GameObject go = new GameObject("QoL order bar self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<OrderHudSelfTest>();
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
		Write("QoL order bar self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		MonoChecks();
		L10nChecks();
		yield return StartRun();
		bool enabled = GeneralSettings.OrderHud?.Value ?? true;
		int maxCells = GeneralSettings.OrderHudMaxCells?.Value ?? 12;
		bool takeoutGate = QolGate.Takeout;
		IEnumerator body = Core.QolSelfTestDay.Flatten(Run());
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
		GeneralSettings.OrderHud?.Set(enabled);
		GeneralSettings.OrderHudMaxCells?.Set(maxCells);
		QolGate.Takeout = takeoutGate;
		OrderHudView.TestForceVisible = null;
		OrderHudSources.Unregister(_source);
		OrderHudSources.Unregister(_thrower);
		try
		{
			if (QolUiHost.Settings != null && QolUiHost.Settings.IsOpen)
			{
				QolUiHost.Settings.Close();
			}
		}
		catch (Exception)
		{
		}
		Check("cleanup.restored", (GeneralSettings.OrderHud?.Value ?? true) == enabled && (GeneralSettings.OrderHudMaxCells?.Value ?? 12) == maxCells && QolGate.Takeout == takeoutGate && OrderHudSources.Count == _sourcesBefore,
			"enabled=" + enabled + " maxCells=" + maxCells + " takeout gate=" + takeoutGate + " sources " + OrderHudSources.Count + "/" + _sourcesBefore);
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
			OrderHudRuleChecks.Run(delegate(string name, bool ok, string detail)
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
		Check("mono.offline-checks", fail == 0 && pass >= 45, pass + " passed, " + fail + " failed on " + Environment.Version);
	}

	private void L10nChecks()
	{
		string[] keys = { "hud.orders.takeout", "hud.orders.extra" };
		List<string> bad = new List<string>();
		foreach (string k in keys)
		{
			foreach (QolLang lang in new[] { QolLang.En, QolLang.ZhHans, QolLang.ZhHant, QolLang.De })
			{
				string t = QolText.T(k, lang);
				if (string.IsNullOrEmpty(t) || t == k)
				{
					bad.Add(k + "/" + lang);
				}
			}
		}
		Check("l10n.tags in en / zh-Hans / zh-Hant / de", bad.Count == 0, string.Join(", ", bad));
		Check("l10n.zh-Hant generated", QolText.T("hud.orders.takeout", QolLang.ZhHant) == "外賣", QolText.T("hud.orders.takeout", QolLang.ZhHant));
	}

	// ---------------------------------------------------------------- test sources

	private sealed class TestSource : IOrderHudSource
	{
		public bool Throw;

		public IEnumerable<OrderHudEntry> Collect(EntityContext ctx)
		{
			if (Throw)
			{
				throw new InvalidOperationException("self-test source throws on purpose");
			}
			return new[] { new OrderHudEntry { Id = "tselftest", ItemId = TestItem, RemainSec = 70f, TotalSec = 90f, Rate = 1f, Kind = OrderHudKind.Takeout } };
		}
	}

	private static int TestItem;

	private readonly TestSource _source = new TestSource();

	private readonly TestSource _thrower = new TestSource { Throw = true };

	private int _sourcesBefore;

	// ---------------------------------------------------------------- the checks

	private IEnumerator Run()
	{
		_sourcesBefore = OrderHudSources.Count;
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
		until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && Count(typeof(SIsNightTime)) == 0)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2f);
		Check("setup.night", Count(typeof(SIsNightTime)) > 0 && GameInfo.IsPreparationTime, "prep=" + GameInfo.IsPreparationTime);
		GeneralSettings.OrderHud?.Set(true);
		GeneralSettings.OrderHudMaxCells?.Set(12);
		QolGate.Takeout = true;
		TestItem = MenuDish();
		Check("setup.menu-dish", TestItem != 0, "item " + TestItem);
		Check("night.no-cells", _world.GetExistingSystem<OrderHudCollector>() != null && OrderHudCollector.LastEntries.Count == 0 && !OrderHudView.ShouldShow(),
			"collector=" + (_world.GetExistingSystem<OrderHudCollector>() != null) + " cells=" + OrderHudCollector.LastEntries.Count + " show=" + OrderHudView.ShouldShow());
		Check("view.kept-alive", OrderHudView.Instance != null && Time.frameCount - OrderHudView.LastUpdateFrame < 5, "last update frame " + OrderHudView.LastUpdateFrame + " now " + Time.frameCount);
		yield return SourceChecks();
		yield return PictureChecks();
		yield return DayChecks();
	}

	private IEnumerator SourceChecks()
	{
		OrderHudSources.Register(ModuleIds.Takeout, _source);
		int pushes = OrderHudCollector.Pushes;
		yield return new WaitForSecondsRealtime(0.4f);
		bool collected = OrderHudCollector.LastEntries.Any(e => e.Id == "tselftest" && e.Kind == OrderHudKind.Takeout);
		Check("source.collected", collected && OrderHudCollector.Pushes > pushes, "cells=" + string.Join(" ", OrderHudCollector.LastEntries) + " pushes +" + (OrderHudCollector.Pushes - pushes));
		OrderHudSnapshot got = OrderHudView.State.Last;
		Check("source.pushed-and-delivered-locally", got != null && got.Entries.Any(e => e.Id == "tselftest" && e.Kind == OrderHudKind.Takeout && Math.Abs(e.TotalSec - 90f) < 0.01f) && OrderHudView.BadPushes == 0,
			"state=" + (got == null ? "none" : string.Join(" ", got.Entries)) + " bad=" + OrderHudView.BadPushes);
		Check("night.bar-hidden-with-cells", OrderHudView.State.Total(Time.realtimeSinceStartup) > 0 && !OrderHudView.ShouldShow(), "prep=" + GameInfo.IsPreparationTime);
		QolGate.Takeout = false;
		yield return new WaitForSecondsRealtime(0.4f);
		Check("source.gate-closed-left-out", !OrderHudCollector.LastEntries.Any(e => e.Id == "tselftest") && (OrderHudView.State.Last == null || !OrderHudView.State.Last.Entries.Any(e => e.Id == "tselftest")),
			"cells=" + string.Join(" ", OrderHudCollector.LastEntries));
		QolGate.Takeout = true;
		OrderHudSources.Register(null, _thrower);
		yield return new WaitForSecondsRealtime(0.4f);
		Check("source.throwing-source-skipped", OrderHudCollector.LastEntries.Any(e => e.Id == "tselftest"), "cells=" + string.Join(" ", OrderHudCollector.LastEntries));
		OrderHudSources.Unregister(_thrower);
		OrderHudSources.Unregister(_source);
		yield return new WaitForSecondsRealtime(0.4f);
		Check("source.unregistered", OrderHudCollector.LastEntries.Count == 0 && (OrderHudView.State.Last == null || OrderHudView.State.Last.Entries.Count == 0), "cells=" + OrderHudCollector.LastEntries.Count);
	}

	private IEnumerator PictureChecks()
	{
		if (TestItem == 0)
		{
			Skip("picture.*", "no menu dish");
			yield break;
		}
		List<OrderHudEntry> three = new List<OrderHudEntry>
		{
			new OrderHudEntry { Id = "g", ItemId = TestItem, RemainSec = 80f, TotalSec = 100f },
			new OrderHudEntry { Id = "y", ItemId = TestItem, RemainSec = 40f, TotalSec = 100f, Kind = OrderHudKind.Takeout },
			new OrderHudEntry { Id = "r", ItemId = TestItem, RemainSec = 10f, TotalSec = 100f }
		};
		OrderHudRules.Sort(three);
		yield return WaitIcons(three);
		Check("picture.icon-rendered", OrderHudView.IconReady(OrderHudRules.IconKey(TestItem, null)), "item " + TestItem + " icons cached " + OrderHudView.IconCount);
		Texture2D pic = null;
		List<HudRect> cells = null;
		try
		{
			pic = OrderHudView.Picture(1280, 720, three, 3, 12, null, out cells);
			Save(pic, "orderhud_bands");
			OrderHudBand[] want = { OrderHudBand.Red, OrderHudBand.Yellow, OrderHudBand.Green };
			List<string> got = new List<string>();
			bool ok = cells.Count == 3;
			for (int i = 0; i < cells.Count && i < 3; i++)
			{
				Color c = Pixel(pic, cells[i].X + 2f, cells[i].Y + 2f);
				OrderHudBand? b = Classify(c);
				got.Add(want[i] + "=" + (b?.ToString() ?? "?") + Hex(c));
				ok &= b == want[i];
			}
			Check("picture.bands red / yellow / green, most urgent left", ok, string.Join(" ", got) + " cells " + string.Join(" ", cells));
			// Past the end of the red cell's bar (10 %): the dark cell background, not red.
			Color past = Pixel(pic, cells[0].Right - 3f, cells[0].Y + 2f);
			Check("picture.bar-length", Classify(past) == null && past.r < 0.45f, Hex(past));
			HudRect icon = new HudRect(cells[2].X + cells[2].W * 0.25f, cells[2].Y + cells[2].H * 0.25f, cells[2].W * 0.5f, cells[2].H * 0.5f);
			float iconShare = Differs(pic, icon, Pixel(pic, cells[2].X + 2f, cells[2].Y + 2f));
			Check("picture.icon-drawn", iconShare > 0.1f, (iconShare * 100f).ToString("0", CultureInfo.InvariantCulture) + "% of the icon area differs from the bar");
		}
		catch (Exception ex)
		{
			Check("picture.bands", ok: false, ex.ToString());
		}
		finally
		{
			Destroy(pic);
		}
		List<OrderHudEntry> lots = Enumerable.Range(0, 30).Select(i => new OrderHudEntry { Id = "e" + i.ToString("00", CultureInfo.InvariantCulture), ItemId = TestItem, RemainSec = 3f + i * 3f, TotalSec = 100f }).ToList();
		Texture2D over = null;
		try
		{
			over = OrderHudView.Picture(1280, 720, lots.Take(OrderHudRules.MaxPushed).ToList(), 30, 6, null, out List<HudRect> oc);
			Save(over, "orderhud_overflow");
			Color more = oc.Count == 6 ? Pixel(over, oc[5].X + oc[5].W / 2f, oc[5].Y + 3f) : Color.black;
			Check("picture.overflow-cell", oc.Count == 6 && more.b > more.r + 0.08f && more.b > more.g + 0.08f, "cells " + oc.Count + " +N colour " + Hex(more));
		}
		catch (Exception ex)
		{
			Check("picture.overflow-cell", ok: false, ex.ToString());
		}
		finally
		{
			Destroy(over);
		}
	}

	private IEnumerator WaitIcons(IEnumerable<OrderHudEntry> entries)
	{
		float until = Time.realtimeSinceStartup + 8f;
		while (Time.realtimeSinceStartup < until)
		{
			bool all = true;
			foreach (OrderHudEntry e in entries)
			{
				if (OrderHudView.IconFor(OrderHudRules.IconKey(e.ItemId, e.Components), e.ItemId, e.Components, out bool failed) == null && !failed)
				{
					all = false;
				}
			}
			if (all)
			{
				yield break;
			}
			yield return null;
		}
	}

	private IEnumerator DayChecks()
	{
		// Night 0 of a fresh run has no dining table yet (vanilla grants it as a parcel once the starting card is picked, so
		// it stood only from the day start on, after the day's table update): picked and opened now as a player would, else a
		// vanilla table is placed (round 3: 2 groups, none ordered in 240 s).
		yield return Core.QolSelfTestDay.SettleNightZero(_world, _world.GetExistingSystem<TileManager>(), Info);
		int day = Day();
		// Night 0 has the starting parcels at the door (CPreventStartDayPost) and may show popups (cards): the trigger alone
		// does not start the day then (batch test: day 0 -> 0). Same loop as the extras / desks self-tests.
		float until = Time.realtimeSinceStartup + 60f;
		while (!(Count(typeof(SIsDayTime)) > 0 && Day() == day + 1) && Time.realtimeSinceStartup < until)
		{
			using (EntityQuery prevent = _em.CreateEntityQuery(ComponentType.ReadOnly<CPreventStartDayPost>()))
			{
				_em.RemoveComponent<CPreventStartDayPost>(prevent);
			}
			if (Count(typeof(StartNewDay.STriggerStartDay)) == 0)
			{
				_em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
			}
			AcceptPopups();
			yield return new WaitForSecondsRealtime(0.5f);
		}
		yield return new WaitForSecondsRealtime(1f);
		Check("day.started", Count(typeof(SIsDayTime)) > 0 && !GameInfo.IsPreparationTime, "day " + day + " -> " + Day());
		if (Count(typeof(SIsDayTime)) == 0)
		{
			yield break;
		}
		Entity group = Entity.Null;
		until = Time.realtimeSinceStartup + 240f;
		while (group == Entity.Null && Time.realtimeSinceStartup < until)
		{
			TakeReadyOrders();
			group = OrderingGroup();
			if (group == Entity.Null)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		Check("day.group-ordered", group != Entity.Null, "groups " + Count(typeof(CCustomerGroup)) + ", seated " + Count(typeof(CAssignedTable)) + ", ready to order " + Count(typeof(CGroupReadyToOrder))
			+ ", waiting for food " + Count(typeof(CWaitingForItem)) + ", queued " + Count(typeof(CQueuePosition)) + ", tables " + Count(typeof(CApplianceTable)) + ", table sets " + Count(typeof(CTableSet)));
		if (group == Entity.Null)
		{
			yield break;
		}
		yield return new WaitForSecondsRealtime(0.6f);
		if (!_em.Exists(group) || !_em.HasComponent<CWaitingForItem>(group))
		{
			Skip("collect.*", "the group left before the checks");
			yield break;
		}
		// Independent count: vanilla's own equivalence and sharers, leader-first like SatisfySimilarOrders.
		List<int> expected = ExpectedCells(group, out string how);
		string prefix = "d" + OrderHudCollector.Key(group) + ".";
		List<OrderHudEntry> mine = OrderHudCollector.LastEntries.Where(e => e.Id.StartsWith(prefix, StringComparison.Ordinal)).ToList();
		List<int> gotItems = mine.Select(e => e.ItemId).OrderBy(i => i).ToList();
		Check("collect.group-cells", gotItems.SequenceEqual(expected.OrderBy(i => i)), "expected " + string.Join(",", expected) + " (" + how + ") got " + string.Join(" ", mine));
		CPatience p = _em.GetComponentData<CPatience>(group);
		CCustomerSettings settings = _em.GetComponentData<CCustomerSettings>(group);
		float per = settings.Patience[p.Reason];
		float remain = p.Active ? settings.RemainingSeconds(p) : per;
		float total = p.Active ? p.StartTime * per : per;
		Check("collect.patience-seconds", mine.Count > 0 && mine.All(e => Math.Abs(e.RemainSec - remain) < 2.5f && Math.Abs(e.TotalSec - total) < 0.05f),
			"vanilla remain " + remain.ToString("0.0", CultureInfo.InvariantCulture) + " / " + total.ToString("0.0", CultureInfo.InvariantCulture) + " (" + p.Reason + ", active " + p.Active + ") cells " + string.Join(" ", mine));
		// Independent of OrderHudRules.Compare: the host order must be non-decreasing in seconds left, and each dine-in cell's seconds
		// must match its own group's vanilla RemainingSeconds (so the order is the vanilla urgency order, not just self-consistent).
		List<OrderHudEntry> all = OrderHudCollector.LastEntries;
		List<string> badOrder = new List<string>();
		for (int i = 1; i < all.Count; i++)
		{
			if (all[i - 1].RemainSec > all[i].RemainSec + 0.001f)
			{
				badOrder.Add(all[i - 1].Id + ">" + all[i].Id);
			}
		}
		int vanillaChecked = 0;
		foreach (OrderHudEntry e in all.Where(e => e.Kind == OrderHudKind.DineIn))
		{
			float? v = VanillaRemain(e.Id);
			if (!v.HasValue)
			{
				continue;
			}
			vanillaChecked++;
			if (Math.Abs(v.Value - e.RemainSec) > 2.5f)
			{
				badOrder.Add(e.Id + " " + e.RemainSec.ToString("0.0", CultureInfo.InvariantCulture) + "≠vanilla " + v.Value.ToString("0.0", CultureInfo.InvariantCulture));
			}
		}
		Check("collect.sorted-by-urgency", all.Count > 0 && vanillaChecked > 0 && badOrder.Count == 0, "vanilla-checked " + vanillaChecked + " bad [" + string.Join(" ", badOrder) + "] " + string.Join(" ", all));
		yield return null;
		OrderHudSnapshot last = OrderHudView.State.Last;
		List<string> pushedIds = last?.Entries.Select(e => e.Id).ToList() ?? new List<string>();
		List<string> hostIds = OrderHudCollector.LastEntries.Take(OrderHudRules.MaxPushed).Select(e => e.Id).ToList();
		Check("push.local-delivery", last != null && pushedIds.SequenceEqual(hostIds) && last.Total == OrderHudCollector.LastEntries.Count && Time.realtimeSinceStartup - OrderHudView.State.ReceivedAt < 1f,
			"pushed " + string.Join(",", pushedIds) + " host " + string.Join(",", hostIds) + " age " + (Time.realtimeSinceStartup - OrderHudView.State.ReceivedAt).ToString("0.00", CultureInfo.InvariantCulture));
		int pushes = OrderHudCollector.Pushes;
		yield return new WaitForSecondsRealtime(2.1f);
		int delta = OrderHudCollector.Pushes - pushes;
		Check("push.period-0.5s", delta >= 3 && delta <= 15, delta + " pushes in 2.1 s");
		Core.QolOnGuiProbe.Ensure();
		yield return null;
		int drawn = OrderHudView.DrawnFrames;
		int repaints = OrderHudView.Repaints;
		int probe = Core.QolOnGuiProbe.Repaints;
		bool show = OrderHudView.ShouldShow();
		float drawUntil = Time.realtimeSinceStartup + 3f;
		do
		{
			yield return new WaitForSecondsRealtime(0.25f);
		}
		while (OrderHudView.DrawnFrames == drawn && Time.realtimeSinceStartup < drawUntil);
		int probeDelta = Core.QolOnGuiProbe.Repaints - probe;
		string viewDetail = "show=" + show + " drawn frames +" + (OrderHudView.DrawnFrames - drawn) + " bar repaints +" + (OrderHudView.Repaints - repaints) + " engine repaints (probe) +" + probeDelta
			+ " last skip '" + OrderHudView.LastSkip + "' view " + (OrderHudView.Instance != null ? OrderHudView.Instance.isActiveAndEnabled.ToString() : "none");
		if (OrderHudView.DrawnFrames == drawn && probeDelta == 0)
		{
			// Not a bar fault: no script got an IMGUI repaint in 3 s (the game window is not presented in this session).
			Skip("view.shows-during-day", "the engine painted no IMGUI at all in 3 s (window not presented): " + viewDetail);
		}
		else
		{
			Check("view.shows-during-day", show && OrderHudView.ShouldShow() && OrderHudView.DrawnFrames > drawn, viewDetail);
		}
		yield return CountdownCheck();
		List<OrderHudEntry> visible = OrderHudView.State.Current(Time.realtimeSinceStartup).Take(OrderHudView.MaxCells).ToList();
		yield return WaitIcons(visible);
		List<string> missing = visible.Where(e => !OrderHudView.IconReady(OrderHudRules.IconKey(e.ItemId, e.Components))).Select(e => e.ItemId + "[" + string.Join(",", e.Components) + "]").ToList();
		Check("view.icons-rendered", visible.Count > 0 && missing.Count == 0, "missing " + string.Join(" ", missing));
		yield return DayShot();
		// Differential checks on the gate itself (Allowed(), independent of the order count): on before, off after the switch/window,
		// on again after. Orders must still be open while hidden (Total > 0), else the hide proves nothing.
		bool allowedBefore = OrderHudView.Allowed();
		GeneralSettings.OrderHud?.Set(false);
		yield return null;
		yield return null;
		drawn = OrderHudView.DrawnFrames;
		yield return new WaitForSecondsRealtime(0.3f);
		int openWhileOff = OrderHudView.State.Total(Time.realtimeSinceStartup);
		bool allowedOff = OrderHudView.Allowed();
		int drawnOff = OrderHudView.DrawnFrames - drawn;
		Check("switch.off-hides", allowedBefore && !allowedOff && openWhileOff > 0 && drawnOff == 0, "allowed before=" + allowedBefore + " off=" + allowedOff + " open orders=" + openWhileOff + " drawn +" + drawnOff);
		GeneralSettings.OrderHud?.Set(true);
		yield return null;
		bool back = OrderHudView.Allowed();
		bool opened = false;
		try
		{
			QolUiHost.Settings?.Open();
			opened = QolUiHost.Settings != null && QolUiHost.Settings.IsOpen;
		}
		catch (Exception ex)
		{
			Info("F1 open failed: " + ex.Message);
		}
		yield return null;
		int openWhileWindow = OrderHudView.State.Total(Time.realtimeSinceStartup);
		bool hiddenByWindow = !OrderHudView.Allowed() && OrderHudView.Enabled;
		try
		{
			QolUiHost.Settings?.Close();
		}
		catch (Exception)
		{
		}
		yield return null;
		bool allowedAfter = OrderHudView.Allowed();
		Check("window.open-hides", back && opened && hiddenByWindow && openWhileWindow > 0 && !QolWindowStack.AnyOpen && allowedAfter,
			"back=" + back + " opened=" + opened + " hidden=" + hiddenByWindow + " open orders=" + openWhileWindow + " allowed after close=" + allowedAfter);
	}

	private IEnumerator CountdownCheck()
	{
		OrderHudEntry first = OrderHudView.State.Current(Time.realtimeSinceStartup).FirstOrDefault(e => e.Kind == OrderHudKind.DineIn);
		if (first == null || first.Rate <= 0f)
		{
			Skip("view.countdown", "no dine-in cell losing patience (rate " + (first?.Rate.ToString(CultureInfo.InvariantCulture) ?? "-") + ")");
			yield break;
		}
		float t0 = Time.realtimeSinceStartup;
		float r0 = first.RemainSec;
		yield return new WaitForSecondsRealtime(1.2f);
		OrderHudEntry again = OrderHudView.State.Current(Time.realtimeSinceStartup).FirstOrDefault(e => e.Id == first.Id);
		if (again == null)
		{
			Skip("view.countdown", "the cell went away");
			yield break;
		}
		float dt = Time.realtimeSinceStartup - t0;
		Check("view.countdown", again.RemainSec < r0 && r0 - again.RemainSec <= dt * Math.Max(first.Rate, again.Rate) * 2.5f + 1f, r0.ToString("0.00", CultureInfo.InvariantCulture) + " -> " + again.RemainSec.ToString("0.00", CultureInfo.InvariantCulture) + " in " + dt.ToString("0.00", CultureInfo.InvariantCulture) + " s at rate " + first.Rate.ToString("0.00", CultureInfo.InvariantCulture));
	}

	private IEnumerator DayShot()
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		RenderTexture world = null;
		GameObject go = null;
		Texture2D pic = null;
		try
		{
			if (main != null)
			{
				world = new RenderTexture(1280, 720, 24);
				go = new GameObject("order bar self-test camera");
				Camera camera = go.AddComponent<Camera>();
				camera.CopyFrom(main);
				camera.rect = new Rect(0f, 0f, 1f, 1f);
				camera.aspect = 1280f / 720f;
				camera.targetTexture = world;
				camera.Render();
				camera.targetTexture = null;
			}
			float now = Time.realtimeSinceStartup;
			List<OrderHudEntry> entries = OrderHudView.State.Current(now);
			pic = OrderHudView.Picture(1280, 720, entries, OrderHudView.State.Total(now), OrderHudView.MaxCells, world, out List<HudRect> cells);
			Save(pic, "orderhud_day");
			if (cells.Count == 0 || entries.Count == 0)
			{
				Check("view.day-picture", ok: false, "no cells");
			}
			else
			{
				OrderHudBand want = OrderHudRules.Band(entries[0].Ratio);
				Color c = Pixel(pic, cells[0].X + 2f, cells[0].Y + 2f);
				Check("view.day-picture", entries[0].Ratio < 0.03f || Classify(c) == want, "first cell " + entries[0] + " band " + want + " pixel " + Hex(c) + " (" + (Classify(c)?.ToString() ?? "?") + ")");
			}
		}
		catch (Exception ex)
		{
			Check("view.day-picture", ok: false, ex.ToString());
		}
		finally
		{
			if (world != null)
			{
				world.Release();
				Destroy(world);
			}
			if (go != null)
			{
				Destroy(go);
			}
			Destroy(pic);
		}
	}

	// ---------------------------------------------------------------- helpers

	/// <summary>A group that ordered and waits for food (not leaving), else Null.</summary>
	private Entity OrderingGroup()
	{
		using EntityQuery q = _em.CreateEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { ComponentType.ReadOnly<CCustomerGroup>(), ComponentType.ReadOnly<CWaitingForItem>(), ComponentType.ReadOnly<CPatience>(), ComponentType.ReadOnly<CCustomerSettings>() },
			None = new ComponentType[] { ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CGroupStartLeaving>() }
		});
		using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
		foreach (Entity g in groups)
		{
			if (!OrderHudCollector.WaitingForFood(_em.GetComponentData<CPatience>(g).Reason))
			{
				continue;
			}
			DynamicBuffer<CWaitingForItem> b = _em.GetBuffer<CWaitingForItem>(g);
			for (int i = 0; i < b.Length; i++)
			{
				if (!b[i].Satisfied)
				{
					return g;
				}
			}
		}
		return Entity.Null;
	}

	private List<int> ExpectedCells(Entity group, out string how)
	{
		DynamicBuffer<CWaitingForItem> b = _em.GetBuffer<CWaitingForItem>(group);
		List<CWaitingForItem> rows = new List<CWaitingForItem>();
		for (int i = 0; i < b.Length; i++)
		{
			rows.Add(b[i]);
		}
		int minimumShare = _em.GetComponentData<CCustomerSettings>(group).Ordering.MinimumShare;
		EntityContext ctx = new EntityContext(_em);
		bool[] used = new bool[rows.Count];
		List<int> cells = new List<int>();
		List<string> notes = new List<string>();
		for (int i = 0; i < rows.Count; i++)
		{
			if (rows[i].Satisfied || used[i])
			{
				continue;
			}
			used[i] = true;
			int max = GameData.Main.TryGet<Item>(rows[i].ItemID, out Item item, warn_if_fail: false) ? item.MaxOrderSharers : 0;
			int sharers = Math.Max(max, minimumShare);
			int taken = 0;
			for (int j = i + 1; j < rows.Count && taken < sharers; j++)
			{
				if (used[j] || rows[j].Satisfied || rows[j].MemberIndex == rows[i].MemberIndex || !OrderingHelpers.IsEquivalentRequest(ctx, ShareKey(rows[i]), ShareKey(rows[j])))
				{
					continue;
				}
				used[j] = true;
				taken++;
			}
			int id = _em.Exists(rows[i].Item) && _em.HasComponent<CItem>(rows[i].Item) && _em.GetComponentData<CItem>(rows[i].Item).ID != 0 ? _em.GetComponentData<CItem>(rows[i].Item).ID : rows[i].ItemID;
			cells.Add(id);
			notes.Add(id + (taken > 0 ? " shared by " + (taken + 1) : "") + " (S=" + sharers + ")");
		}
		how = rows.Count + " requests: " + string.Join("; ", notes);
		return cells;
	}

	/// <summary>What vanilla SatisfySimilarOrders compares: the original order of a partly served piecemeal dish, else the request item.</summary>
	private CItem ShareKey(CWaitingForItem w)
	{
		if (w.Item != Entity.Null && _em.Exists(w.Item))
		{
			if (_em.HasComponent<COriginalOrderBeforePiecemeal>(w.Item))
			{
				COriginalOrderBeforePiecemeal o = _em.GetComponentData<COriginalOrderBeforePiecemeal>(w.Item);
				return new CItem { ID = o.ItemID, Items = o.OriginalItems };
			}
			if (_em.HasComponent<CItem>(w.Item))
			{
				return _em.GetComponentData<CItem>(w.Item);
			}
		}
		return new CItem { ID = -1 - w.MemberIndex };
	}

	/// <summary>Vanilla RemainingSeconds of the group a dine-in cell id ("d&lt;index&gt;v&lt;version&gt;.…") belongs to, null if gone.</summary>
	private float? VanillaRemain(string id)
	{
		if (id == null || id.Length < 2 || id[0] != 'd')
		{
			return null;
		}
		int dot = id.IndexOf('.');
		int v = id.IndexOf('v');
		if (dot < 0 || v < 0 || v > dot
			|| !int.TryParse(id.Substring(1, v - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
			|| !int.TryParse(id.Substring(v + 1, dot - v - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version))
		{
			return null;
		}
		Entity g = new Entity { Index = index, Version = version };
		if (!_em.Exists(g) || !_em.HasComponent<CPatience>(g) || !_em.HasComponent<CCustomerSettings>(g))
		{
			return null;
		}
		CPatience p = _em.GetComponentData<CPatience>(g);
		CCustomerSettings s = _em.GetComponentData<CCustomerSettings>(g);
		return p.Active ? s.RemainingSeconds(p) : s.Patience[p.Reason];
	}

	private int MenuDish()
	{
		try
		{
			using EntityQuery q = _em.CreateEntityQuery(typeof(CMenuItem));
			using NativeArray<CMenuItem> menu = q.ToComponentDataArray<CMenuItem>(Allocator.Temp);
			foreach (CMenuItem m in menu)
			{
				if (m.Phase == MenuPhase.Main && GameData.Main.TryGet(m.Item, out Item item, warn_if_fail: false) && item.Prefab != null)
				{
					return m.Item;
				}
			}
			foreach (CMenuItem m in menu)
			{
				if (GameData.Main.TryGet(m.Item, out Item item, warn_if_fail: false) && item.Prefab != null)
				{
					return m.Item;
				}
			}
		}
		catch (Exception ex)
		{
			Info("menu read failed: " + ex.Message);
		}
		return 0;
	}

	/// <summary>Pixel at GUI coordinates (y down); the texture is bottom-up.</summary>
	private static Color Pixel(Texture2D t, float x, float y) => t.GetPixel(Mathf.Clamp((int)x, 0, t.width - 1), Mathf.Clamp(t.height - 1 - (int)y, 0, t.height - 1));

	/// <summary>
	/// Takes the order of every seated group that is ready to order, as a player pressing interact at its table does
	/// (vanilla GroupPromptForOrder adds CGroupPromptedForOrder). Without it nobody orders and the group's patience runs
	/// out (batch test: no group ordered, then a life was lost and the day restarted).
	/// </summary>
	private int TakeReadyOrders()
	{
		int n = 0;
		try
		{
			using (EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<CGroupReadyToOrder>(), ComponentType.Exclude<CGroupPromptedForOrder>()))
			using (NativeArray<Entity> ready = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity g in ready)
				{
					_em.AddComponent<CGroupPromptedForOrder>(g);
					n++;
				}
			}
		}
		catch (Exception)
		{
		}
		return n;
	}

	/// <summary>Accepts generic choice popups and picks the first card of a card popup, so the day can start.</summary>
	private void AcceptPopups()
	{
		try
		{
			using (EntityQuery q = _em.CreateEntityQuery(typeof(CPopup)))
			using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in all)
				{
					if (_em.HasComponent<CGenericChoicePopup>(e))
					{
						CGenericChoicePopup c = _em.GetComponentData<CGenericChoicePopup>(e);
						if (c.Decision == GenericChoiceDecision.None)
						{
							c.Decision = GenericChoiceDecision.Accept;
							_em.SetComponentData(e, c);
						}
					}
				}
			}
			using (EntityQuery cards = _em.CreateEntityQuery(typeof(CUnlockSelectPopup)))
			using (NativeArray<Entity> popups = cards.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in popups)
				{
					if (!_em.HasComponent<CUnlockSelectPopupResult>(e) && _em.HasComponent<CUnlockSelectPopupOption>(e))
					{
						DynamicBuffer<CUnlockSelectPopupOption> options = _em.GetBuffer<CUnlockSelectPopupOption>(e);
						if (options.Length > 0)
						{
							_em.AddComponentData(e, new CUnlockSelectPopupResult { Selection = options[0].Entity });
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Info("popups not closed: " + ex.Message);
		}
	}

	private static OrderHudBand? Classify(Color c)
	{
		if (c.g > 0.5f && c.r < 0.55f && c.b < 0.5f && c.g > c.r + 0.15f)
		{
			return OrderHudBand.Green;
		}
		if (c.r > 0.65f && c.g > 0.55f && c.b < 0.4f)
		{
			return OrderHudBand.Yellow;
		}
		if (c.r > 0.6f && c.g < 0.45f && c.b < 0.45f)
		{
			return OrderHudBand.Red;
		}
		return null;
	}

	/// <summary>Share of pixels in <paramref name="r"/> (GUI coordinates) whose colour differs from <paramref name="bar"/> noticeably.</summary>
	private static float Differs(Texture2D t, HudRect r, Color bar)
	{
		int all = 0;
		int diff = 0;
		for (int y = (int)r.Y; y < (int)r.Bottom; y += 2)
		{
			for (int x = (int)r.X; x < (int)r.Right; x += 2)
			{
				Color c = Pixel(t, x, y);
				all++;
				if (Mathf.Abs(c.r - bar.r) + Mathf.Abs(c.g - bar.g) + Mathf.Abs(c.b - bar.b) > 0.25f)
				{
					diff++;
				}
			}
		}
		return all == 0 ? 0f : (float)diff / all;
	}

	private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

	private void Save(Texture2D t, string name)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), t.EncodeToPNG());
			Info("screenshot " + name + ".png");
		}
		catch (Exception ex)
		{
			Info("saving " + name + " failed: " + ex.Message);
		}
	}

	private int Count(Type component)
	{
		using EntityQuery q = _em.CreateEntityQuery(component);
		return q.CalculateEntityCount();
	}

	private int Day()
	{
		try
		{
			using EntityQuery q = _em.CreateEntityQuery(ComponentType.ReadOnly<SDay>());
			return q.GetSingleton<SDay>().Day;
		}
		catch (Exception)
		{
			return -1;
		}
	}

	private static World FindWorld()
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

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3, as the tables / sushi self-tests)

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
