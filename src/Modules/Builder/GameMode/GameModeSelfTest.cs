using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder.GameMode;

/// <summary>
/// Game mode part of the FreeBuild self-test (results in <see cref="SelfTest"/>'s result.txt, names "gamemode.*").
/// <see cref="PureChecks"/> runs in every Builder self-test. The in-game phase runs only with <c>--qol-gamemode-selftest</c>
/// (old name <c>--freebuild-softcore-selftest</c>; add <c>--freebuild-selftest-startrun</c> for a fresh run) because it ENDS THE RUN:
/// host / single player, restaurant at night.
/// 1) vanilla, real early day: a loss offers vanilla's retry (vanilla text); accepting reloads the night.
/// 2) softcore, day 5: a loss offers the same retry with the mod's text (zh-Hans, glyphs); accepting reloads the night of day 4.
/// 3) long run, day 5: life events are swallowed, 0 lives are refilled (no game over, no retry), a real group whose patience runs out
///    leaves and pays ceil(meal × 1.5) (money popup "-N"), is charged once, a not-ordered group charged on the queue path pays
///    ceil(members × average main × 1.5), <see cref="LongRunPenalty.Charge"/> floors at 0 coins and is 0 for k = 0,
///    the queue's front group leaves and is charged when the queue runs out (only when a queue forms by itself; otherwise INFO skip).
/// 4) switched to vanilla in the middle of that day: a loss is a normal game over (hot switch; ends the run).
/// </summary>
public sealed class GameModeSelfTest
{
	public const string Argument = "--qol-gamemode-selftest";

	public const string OldArgument = "--freebuild-softcore-selftest";

	private const float WaitForGameSeconds = 3600f;

	private const float TestFactor = 1.5f;

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("gamemode." + name, ok, detail);

	public static void PureChecks()
	{
		Check("rules.vanilla-limit", GameModeRules.LastRetryDay(GameModeKind.Vanilla) == 3 && GameModeRules.OffersRetry(3, GameModeKind.Vanilla) && !GameModeRules.OffersRetry(4, GameModeKind.Vanilla));
		Check("rules.softcore-every-day", GameModeRules.OffersRetry(4, GameModeKind.Softcore) && GameModeRules.OffersRetry(100000, GameModeKind.Softcore));
		Check("rules.longrun-keeps-lives", GameModeRules.KeepsLives(GameModeKind.LongRun) && !GameModeRules.OffersRetry(1, GameModeKind.LongRun) && !GameModeRules.KeepsLives(GameModeKind.Softcore));
		Check("rules.penalty", GameModeRules.Penalty(10, 1.5f) == 15 && GameModeRules.Penalty(7, 0.25f) == 2 && GameModeRules.Penalty(50, 0f) == 0 && GameModeRules.Penalty(3, 99f) == 30
			&& GameModeRules.Pay(5, 10, out int c) == 0 && c == 5);
		SettingDescriptor mode = QolSettings.Find(GameModeRules.SettingKey);
		SettingDescriptor k = QolSettings.Find(GameModeRules.PenaltyKey);
		Check("setting.registered", mode != null && mode.Scope == SettingScope.Host && mode.Choices.SequenceEqual(GameModeRules.Ids) && (string)mode.Default == GameModeRules.VanillaId
			&& k != null && k.Scope == SettingScope.Host && k.Requires == GameModeRules.SettingKey + "=" + GameModeRules.LongRunId && Math.Abs(k.Max - 10) < 1e-6 && Math.Abs(k.Step - 0.25) < 1e-6
			&& QolSettings.Find(GameModeRules.OldSoftcoreKey) == null && QolSettings.Migrations.ContainsKey(GameModeRules.OldSoftcoreKey),
			"mode=" + (mode == null ? "<none>" : string.Join("/", mode.Choices)) + " requires=" + k?.Requires);
		GameModeKind? before = GameModeRuntime.TestOverride;
		bool gate = QolGate.Builder;
		try
		{
			GameModeRuntime.TestOverride = GameModeKind.Softcore;
			bool on = GameModeRules.Current == GameModeKind.Softcore && GameModeRuntime.LastRetryDay() == int.MaxValue;
			QolGate.Builder = false;
			bool off = GameModeRules.Current == GameModeKind.Vanilla && GameModeRuntime.LastRetryDay() == 3 && GameModeRules.CurrentPenaltyFactor == 0f;
			Check("gate-off-is-vanilla", on && off, "on=" + on + " off=" + off);
		}
		finally
		{
			QolGate.Builder = gate;
			GameModeRuntime.TestOverride = before;
		}
		Check("patch-applied", GameModeRuntime.PatchSites == 1, "patched comparisons=" + GameModeRuntime.PatchSites);
		Check("longrun-patches", LongRunPatches.Installed.Count == LongRunPatches.PatchCount && LongRunPatches.ImpatienceHooked, "installed=[" + string.Join(", ", LongRunPatches.Installed) + "] failed=[" + string.Join(", ", LongRunPatches.Failed) + "]");
		bool l10n = true;
		foreach (QolLang lang in Enum.GetValues(typeof(QolLang)))
		{
			foreach (string key in new[] { "set.builder.gameMode", "set.builder.gameMode.info", "set.builder.gameMode.longrun", "set.builder.gameMode.longRunPenalty", "gameMode.retry.title", "gameMode.retry.body" })
			{
				l10n &= QolText.Has(key) && !string.IsNullOrEmpty(QolText.T(key, lang)) && QolText.T(key, lang) != key;
			}
		}
		Check("l10n", l10n, "zh=" + QolText.T("set.builder.gameMode.longrun", QolLang.ZhHans) + " de=" + QolText.T("set.builder.gameMode.longrun", QolLang.De));
		bool noDays = true;
		foreach (QolLang lang in Enum.GetValues(typeof(QolLang)))
		{
			PopupDetails mod = RetryPopupText.ModText(lang);
			noDays &= !(mod.Title + mod.Description).Any(char.IsDigit);
		}
		Check("popup-text.no-day-numbers", noDays, "zh=" + RetryPopupText.ModText(QolLang.ZhHans).Title);
		RetryPopupText.Update(GameModeRules.ModPopupText(GameModeRules.Current));
		Check("popup-text.hook", RetryPopupText.Working, "vanilla title=" + (RetryPopupText.VanillaText?.Title ?? "<none>"));
	}

	public IEnumerator Run()
	{
		SelfTest.Line("PHASE gamemode (WARNING: ends the loaded run)");
		SelfTest.Line("INFO waiting for: host/single player, restaurant at night, not practice mode");
		float deadline = Time.realtimeSinceStartup + WaitForGameSeconds;
		while (!ReadyAtNight() && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!ReadyAtNight())
		{
			Check("game-state-ready", ok: false, "timed out waiting for a restaurant at night on the host");
			yield break;
		}
		yield return new WaitForSecondsRealtime(3f);
		Check("game-state-ready", ok: true, "day=" + Day() + " lives=" + Lives());
		try
		{
			// 1) vanilla control, the real (early) day.
			GameModeRuntime.TestOverride = GameModeKind.Vanilla;
			yield return ClosePopups();
			int night = Day();
			if (night <= 2)
			{
				yield return StartDay();
				if (Has<SIsDayTime>() && Day() <= GameModeRules.VanillaLastRetryDay)
				{
					yield return Lose();
					Check("vanilla.early-day-offers-retry", RetryOffered() && !Has<SGameOver>(), "day=" + Day());
					yield return CheckPopupText(softcore: false, "vanilla.early-day-popup-vanilla-text");
					yield return AcceptRetry(night, "vanilla-early");
				}
				else
				{
					Check("vanilla.early-day-started", ok: false, "day=" + Day() + " " + StartWarnings());
				}
			}
			else
			{
				SelfTest.Line("INFO skipped vanilla early-day control (night of day " + night + ")");
			}
			// 2) softcore, day 5.
			GameModeRuntime.TestOverride = GameModeKind.Softcore;
			yield return ClosePopups();
			SetDay(4);
			yield return StartDay();
			Check("softcore.day5-started", Has<SIsDayTime>() && Day() == 5, "day=" + Day() + " " + StartWarnings());
			if (Has<SIsDayTime>() && Day() >= 4)
			{
				// Shown in Chinese (switched like the options menu does) to check the CJK glyphs too.
				Locale previous = Localisation.CurrentLocale;
				SetLocale(Locale.ChineseSimplified);
				yield return new WaitForSecondsRealtime(1f);
				try
				{
					yield return Lose();
					Check("softcore.day5-loss-offers-retry", RetryOffered() && !Has<SGameOver>(), "day=" + Day() + " gameOver=" + Has<SGameOver>());
					Check("softcore.lives-refilled", Lives() > 0, "lives=" + Lives());
					yield return CheckPopupText(softcore: true, "softcore.popup-mod-text");
					Check("softcore.popup-zh", QolText.Current == QolLang.ZhHans && PopupTexts().Contains(RetryPopupText.ModText(QolLang.ZhHans).Title), "lang=" + QolText.Current);
					Check("softcore.popup-zh-glyphs", AllGlyphsPresent(out string glyphs), glyphs);
					yield return SelfTest.Shot("gamemode-01-softcore-retry-popup");
				}
				finally
				{
					SetLocale(previous);
				}
				yield return AcceptRetry(4, "softcore-day5");
			}
			// 3) long run, day 5.
			if (!ReadyAtNight())
			{
				Check("longrun.ready", ok: false, "not back at night after the restart");
				yield break;
			}
			GameModeRuntime.TestOverride = GameModeKind.LongRun;
			GameModeRuntime.TestPenalty = TestFactor;
			yield return ClosePopups();
			SetDay(4);
			yield return StartDay();
			Check("longrun.day5-started", Has<SIsDayTime>() && Day() == 5 && GameModeRules.Current == GameModeKind.LongRun && Math.Abs(GameModeRules.CurrentPenaltyFactor - TestFactor) < 1e-6, "day=" + Day() + " " + StartWarnings());
			if (!(Has<SIsDayTime>() && Day() >= 4))
			{
				yield break;
			}
			yield return LongRunLifeChecks();
			yield return LongRunPenaltyChecks();
			yield return LongRunUnorderedQueueCharge();
			yield return LongRunApiChecks();
			yield return LongRunQueueCheck();
			// 4) hot switch back to vanilla during the same day: a loss on day 5 ends the run.
			GameModeRuntime.TestOverride = GameModeKind.Vanilla;
			GameModeRuntime.TestPenalty = null;
			yield return null;
			yield return Lose();
			// Vanilla leaves the restaurant right after the game over ("Restaurant Over" = scene Postgame); the check uses what Lose() saw.
			Check("vanilla.day5-loss-game-over", SawGameOver && !SawRetry, "day=" + Day() + " sawGameOver=" + SawGameOver + " sawRetry=" + SawRetry + " scene=" + GameInfo.CurrentScene);
			yield return SelfTest.Shot("gamemode-04-vanilla-game-over");
			float until = Time.realtimeSinceStartup + 90f;
			while (GameInfo.CurrentScene != SceneType.Postgame && GameInfo.CurrentScene != SceneType.Franchise && Time.realtimeSinceStartup < until)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
			yield return new WaitForSecondsRealtime(3f);
			Check("vanilla.day5-run-ended-postgame", (GameInfo.CurrentScene == SceneType.Postgame || GameInfo.CurrentScene == SceneType.Franchise) && !RetryOffered(), "scene=" + GameInfo.CurrentScene);
		}
		finally
		{
			GameModeRuntime.TestOverride = null;
			GameModeRuntime.TestPenalty = null;
		}
	}

	// ------------------------------------------------------------------ long run

	private static IEnumerator LongRunLifeChecks()
	{
		int lives = Lives();
		int swallowed = LongRunPatches.LifeEventsSwallowed;
		EntityManager em = GameWorld.EntityManager;
		em.CreateEntity(typeof(CLoseLifeEvent));
		em.CreateEntity(typeof(CLoseLifeEvent));
		yield return new WaitForSecondsRealtime(1f);
		Check("longrun.life-events-swallowed", Lives() == lives && LongRunPatches.LifeEventsSwallowed >= swallowed + 2 && Count<CLoseLifeEvent>() == 0 && !Has<SGameOver>(),
			"lives " + lives + " -> " + Lives() + " swallowed +" + (LongRunPatches.LifeEventsSwallowed - swallowed));
		int refilled = LongRunPatches.LivesRefilled;
		SKitchenStatus status = Get<SKitchenStatus>();
		status.RemainingLives = 0;
		Put(status);
		bool sawRetry = false;
		bool sawOver = false;
		float until = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < until)
		{
			sawRetry |= RetryOffered();
			sawOver |= Has<SGameOver>();
			yield return null;
		}
		Check("longrun.zero-lives-refilled", !sawRetry && !sawOver && Lives() == Get<SKitchenStatus>().TotalLives && Lives() > 0 && LongRunPatches.LivesRefilled > refilled,
			"lives=" + Lives() + " retry=" + sawRetry + " gameOver=" + sawOver + " refilled +" + (LongRunPatches.LivesRefilled - refilled));
	}

	private static IEnumerator LongRunPenaltyChecks()
	{
		// A real group: wait until one has active patience (seated / waiting), then let it run out.
		Entity group = Entity.Null;
		float until = Time.realtimeSinceStartup + 180f;
		while (group == Entity.Null && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopups();
			group = FindPatientGroup();
			if (group == Entity.Null)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		Check("longrun.group-arrived", group != Entity.Null, "groups=" + Count<CCustomerGroup>());
		if (group == Entity.Null)
		{
			yield break;
		}
		EntityManager em = GameWorld.EntityManager;
		int expectedBase = ExpectedBase(em, group, out bool ordered, out string how);
		int expectedPenalty = GameModeRules.Penalty(expectedBase, TestFactor);
		const int startMoney = 1000;
		Put((SMoney)startMoney);
		int lives = Lives();
		LongRunPenaltySystem.ResetStats();
		CPatience p = em.GetComponentData<CPatience>(group);
		p.RemainingTime = -1f;
		em.SetComponentData(group, p);
		SelfTest.Line("INFO long run: group " + group + " patience set to -1 (" + how + ", expected base " + expectedBase + ", penalty " + expectedPenalty + ")");
		until = Time.realtimeSinceStartup + 5f;
		while (!LongRunPenaltySystem.ByGroup.ContainsKey(group) && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		// Per-group record: another group running out of patience in the same window never hides or changes this one.
		bool charged = LongRunPenaltySystem.ByGroup.TryGetValue(group, out LongRunCharge last);
		int money = Get<SMoney>().Amount;
		int groupCharged = LongRunPenaltySystem.GroupCharged;
		if (charged)
		{
			// Duplicate triggers for the same group (the next frame's system run must ignore them: charged once).
			LongRunPenaltySystem.Enqueue(group, LeaveReason.Impatient);
			LongRunPenaltySystem.Enqueue(group, LeaveReason.Queue);
		}
		Check("longrun.impatient-group-charged", charged && last.Reason == LeaveReason.Impatient && last.Ordered == ordered && last.Base == expectedBase && last.Penalty == expectedPenalty,
			"charged=" + charged + " ordered=" + last.Ordered + "/" + ordered + " base=" + last.Base + "/" + expectedBase + " penalty=" + last.Penalty + "/" + expectedPenalty);
		// Money: every group charge since the reset is accounted for (others may leave too); this group's own charge is exact.
		Check("longrun.money-reduced", charged && money == startMoney - groupCharged && last.Charged == Math.Min(last.MoneyBefore, expectedPenalty) && last.MoneyBefore - last.MoneyAfter == last.Charged && last.Charged > 0,
			"money " + startMoney + " -> " + money + " all groups charged=" + groupCharged + " this=" + last.Charged + " (" + last.MoneyBefore + " -> " + last.MoneyAfter + ")");
		Check("longrun.group-leaves", !em.Exists(group) || em.HasComponent<CGroupLeaving>(group) || em.HasComponent<CGroupStartLeaving>(group), "exists=" + em.Exists(group));
		yield return new WaitForSecondsRealtime(0.25f);
		Check("longrun.no-life-lost", Lives() == lives && !Has<SGameOver>() && !RetryOffered(), "lives " + lives + " -> " + Lives());
		if (expectedPenalty > 0)
		{
			string text = null;
			until = Time.realtimeSinceStartup + 2f;
			while (text == null && Time.realtimeSinceStartup < until)
			{
				text = NegativePopupText();
				if (text == null)
				{
					yield return null;
				}
			}
			yield return SelfTest.Shot("gamemode-03-longrun-penalty");
			// Any group's popup may be the one found: the check is the "-N" format (vanilla shows "--N") for an amount really charged.
			Check("longrun.popup-minus", text != null && LongRunPenaltySystem.ByGroup.Values.Any(c => c.Charged > 0 && text == "-" + c.Charged), "popup=" + (text ?? "<none>") + " this=-" + last.Charged + " fixed=" + LongRunPatches.PopupsFixed);
		}
		else
		{
			SelfTest.Line("INFO long run: expected penalty 0 (base " + expectedBase + "): no popup check");
		}
		// Charged once: the two duplicate triggers queued right after the charge reached the system (Pending drained) and were ignored.
		// (Re-arming the group's patience would not test this: vanilla's impatience query skips leaving groups.)
		int times = LongRunPenaltySystem.CountByGroup.TryGetValue(group, out int n) ? n : 0;
		Check("longrun.charged-once", charged && times == 1 && LongRunPenaltySystem.Pending == 0, "times=" + times + " pending=" + LongRunPenaltySystem.Pending);
	}

	/// <summary>
	/// Not-ordered estimate (members × average main Reward, design Q3/Q4) on the queue path: the menu's main dishes are found in-game,
	/// and a group that has not ordered, charged with <see cref="LeaveReason.Queue"/>, pays ceil(estimate × k). Deterministic (does not
	/// wait for a natural queue): the trigger is queued directly, as the queue patch does.
	/// </summary>
	private static IEnumerator LongRunUnorderedQueueCharge()
	{
		EntityManager em = GameWorld.EntityManager;
		List<int> mains = LongRunPenaltySystem.Current?.MainRewards() ?? new List<int>();
		Check("longrun.menu-mains-found", mains.Count > 0 && GameModeRules.UnorderedBase(2, mains) > 0, "mains=" + string.Join("/", mains));
		Entity group = Entity.Null;
		float until = Time.realtimeSinceStartup + 120f;
		while (group == Entity.Null && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopups();
			group = FindUnorderedGroup();
			if (group == Entity.Null)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		if (group == Entity.Null)
		{
			Check("longrun.queue-reason-charged", ok: false, "no group that has not ordered within 120 s (groups=" + Count<CCustomerGroup>() + ")");
			yield break;
		}
		int expectedBase = ExpectedBase(em, group, out bool ordered, out string how);
		int expectedPenalty = GameModeRules.Penalty(expectedBase, TestFactor);
		Put((SMoney)1000);
		LongRunPenaltySystem.Enqueue(group, LeaveReason.Queue);
		until = Time.realtimeSinceStartup + 5f;
		while (!LongRunPenaltySystem.ByGroup.ContainsKey(group) && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		bool charged = LongRunPenaltySystem.ByGroup.TryGetValue(group, out LongRunCharge c);
		Check("longrun.queue-reason-charged", charged && !ordered && c.Reason == LeaveReason.Queue && !c.Ordered && expectedBase > 0 && c.Base == expectedBase && c.Penalty == expectedPenalty && c.Charged == expectedPenalty,
			"charged=" + charged + " (" + how + ") reason=" + c.Reason + " base=" + c.Base + "/" + expectedBase + " penalty=" + c.Penalty + "/" + expectedPenalty + " charged=" + c.Charged);
	}

	/// <summary>A group that is not leaving, has not ordered and was not charged yet (queued groups first).</summary>
	private static Entity FindUnorderedGroup()
	{
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
			{
				All = new ComponentType[1] { ComponentType.ReadOnly<CCustomerGroup>() },
				None = new ComponentType[2] { ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CGroupStartLeaving>() }
			});
			using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
			Entity fallback = Entity.Null;
			foreach (Entity g in groups)
			{
				if (LongRunPenaltySystem.ByGroup.ContainsKey(g) || (em.HasComponent<CWaitingForItem>(g) && em.GetBuffer<CWaitingForItem>(g).Length > 0))
				{
					continue;
				}
				if (em.HasComponent<CQueuePosition>(g))
				{
					return g;
				}
				fallback = g;
			}
			return fallback;
		}
		catch
		{
			return Entity.Null;
		}
	}

	private static IEnumerator LongRunApiChecks()
	{
		// Each call is synchronous: money is read in the same frame, so a group leaving meanwhile cannot change it.
		Put((SMoney)3);
		int taken = LongRunPenalty.Charge(100, new Unity.Mathematics.float3(0f, 0f, 0f));
		int money = Get<SMoney>().Amount;
		Check("longrun.api-floor-0", taken == 3 && money == 0, "taken=" + taken + " money=" + money);
		yield return null;
		Put((SMoney)50);
		GameModeRuntime.TestPenalty = 0f;
		taken = LongRunPenalty.Charge(100, Vector3.zero);
		money = Get<SMoney>().Amount;
		Check("longrun.api-k0-free", taken == 0 && money == 50, "taken=" + taken + " money=" + money);
		GameModeRuntime.TestPenalty = TestFactor;
		GameModeRuntime.TestOverride = GameModeKind.Softcore;
		taken = LongRunPenalty.Charge(100, Vector3.zero);
		GameModeRuntime.TestOverride = GameModeKind.LongRun;
		money = Get<SMoney>().Amount;
		Check("longrun.api-other-mode-free", taken == 0 && money == 50, "taken=" + taken + " money=" + money);
		taken = LongRunPenalty.Charge(10, Vector3.zero);
		money = Get<SMoney>().Amount;
		Check("longrun.api-charges", taken == 15 && money == 35, "taken=" + taken + " money=" + money);
		yield return null;
	}

	/// <summary>Only when a queue forms by itself (the test does not block tables): the queue's patience runs out → front group leaves, no life lost.</summary>
	private static IEnumerator LongRunQueueCheck()
	{
		Entity front = Entity.Null;
		float until = Time.realtimeSinceStartup + 30f;
		while (front == Entity.Null && Time.realtimeSinceStartup < until)
		{
			front = QueueFront(out bool nearDoor);
			if (!nearDoor)
			{
				front = Entity.Null;
			}
			if (front == Entity.Null)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		if (front == Entity.Null)
		{
			SelfTest.Line("INFO SKIP gamemode.longrun.queue-front-leaves: no queue at the door within 30 s");
			yield break;
		}
		int lives = Lives();
		int leaves = LongRunPatches.QueueLeaves;
		EntityManager em = GameWorld.EntityManager;
		// Vanilla only runs the queue's patience down (and fires the life event) while a queued group stands within 3 tiles
		// of the outside door tile; otherwise it resets the patience every frame. The front group can still be walking up
		// the street (CQueuePosition already set), so keep the patience at -1 until vanilla fires (≤ 30 s).
		float fireUntil = Time.realtimeSinceStartup + 30f;
		while (LongRunPatches.QueueLeaves == leaves && Time.realtimeSinceStartup < fireUntil)
		{
			using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<SQueueMarker>()))
			{
				if (q.CalculateEntityCount() != 1)
				{
					break;
				}
				Entity marker = q.GetSingletonEntity();
				CPatience p = em.GetComponentData<CPatience>(marker);
				p.Active = true;
				p.RemainingTime = -1f;
				em.SetComponentData(marker, p);
			}
			yield return null;
		}
		if (LongRunPatches.QueueLeaves > leaves)
		{
			// The patch sends the first queued group that is not leaving yet away: that is the group to check.
			front = LongRunPatches.LastQueueLeaver != Entity.Null ? LongRunPatches.LastQueueLeaver : front;
		}
		yield return new WaitForSecondsRealtime(1f);
		bool frontCharged = LongRunPenaltySystem.ByGroup.TryGetValue(front, out LongRunCharge c) && c.Reason == LeaveReason.Queue && !c.Ordered;
		Check("longrun.queue-front-leaves", LongRunPatches.QueueLeaves > leaves && (!em.Exists(front) || em.HasComponent<CGroupLeaving>(front) || em.HasComponent<CGroupStartLeaving>(front)) && Lives() == lives && !Has<SGameOver>() && frontCharged,
			"leaves +" + (LongRunPatches.QueueLeaves - leaves) + " lives " + lives + " -> " + Lives() + " charged=" + frontCharged + " base=" + c.Base);
	}

	private static Entity FindPatientGroup()
	{
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
			{
				All = new ComponentType[2] { ComponentType.ReadOnly<CCustomerGroup>(), ComponentType.ReadOnly<CPatience>() },
				None = new ComponentType[2] { ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CGroupStartLeaving>() }
			});
			using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
			Entity fallback = Entity.Null;
			foreach (Entity g in groups)
			{
				CPatience p = em.GetComponentData<CPatience>(g);
				if (!p.Active || em.HasComponent<CQueuePosition>(g))
				{
					continue;
				}
				// Prefer a group that has ordered (meal base); otherwise one that is seated and not yet ordered.
				if (em.HasComponent<CWaitingForItem>(g) && em.GetBuffer<CWaitingForItem>(g).Length > 0)
				{
					return g;
				}
				fallback = g;
			}
			return fallback;
		}
		catch
		{
			return Entity.Null;
		}
	}

	/// <summary>Independent computation of the long-run base (same rule as the system, read here before the group leaves).</summary>
	private static int ExpectedBase(EntityManager em, Entity group, out bool ordered, out string how)
	{
		List<int> rewards = new List<int>();
		if (em.HasComponent<CWaitingForItem>(group))
		{
			DynamicBuffer<CWaitingForItem> items = em.GetBuffer<CWaitingForItem>(group);
			for (int i = 0; i < items.Length; i++)
			{
				rewards.Add(items[i].Reward);
			}
		}
		ordered = rewards.Count > 0;
		if (ordered)
		{
			how = "ordered, rewards " + string.Join("+", rewards);
			return rewards.Where(r => r > 0).Sum();
		}
		List<int> mains = new List<int>();
		using (EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc { All = new ComponentType[1] { ComponentType.ReadOnly<CMenuItem>() }, None = new ComponentType[1] { ComponentType.ReadOnly<CDisabledMenuItem>() } }))
		using (NativeArray<CMenuItem> menu = q.ToComponentDataArray<CMenuItem>(Allocator.Temp))
		{
			foreach (CMenuItem m in menu)
			{
				if (m.Phase == MenuPhase.Main && GameData.Main.TryGet(m.Item, out Item item))
				{
					mains.Add(item.Reward);
				}
			}
		}
		int members = em.HasComponent<CGroupMember>(group) ? em.GetBuffer<CGroupMember>(group).Length : 1;
		how = "not ordered, " + members + " members, mains " + string.Join("/", mains);
		return mains.Count == 0 ? 0 : (int)Math.Round(members * (double)mains.Sum() / mains.Count, MidpointRounding.AwayFromZero);
	}

	private static Entity QueueFront(out bool nearDoor)
	{
		nearDoor = false;
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SQueueMarker>());
			if (q.CalculateEntityCount() != 1)
			{
				return Entity.Null;
			}
			Entity marker = q.GetSingletonEntity();
			if (!em.HasComponent<CQueue>(marker))
			{
				return Entity.Null;
			}
			DynamicBuffer<CQueue> queue = em.GetBuffer<CQueue>(marker);
			if (queue.Length == 0)
			{
				return Entity.Null;
			}
			Entity front = queue[0].Member;
			// Vanilla only counts the queue's patience down while a queued group stands within 3 tiles of the door (CQueuePosition set by ManageQueue).
			nearDoor = em.HasComponent<CQueuePosition>(front) && em.GetComponentData<CQueuePosition>(front).QueuePosition <= 1;
			return front;
		}
		catch
		{
			return Entity.Null;
		}
	}

	private static readonly FieldInfo PopupValueField = typeof(MoneyPopupView).GetField("Value", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

	/// <summary>Text of a visible money popup that shows a negative amount, or null.</summary>
	private static string NegativePopupText()
	{
		try
		{
			foreach (MoneyPopupView view in UnityEngine.Object.FindObjectsOfType<MoneyPopupView>())
			{
				if (PopupValueField?.GetValue(view) is TextMeshPro t && t.text != null && t.text.StartsWith("-", StringComparison.Ordinal))
				{
					return t.text;
				}
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO reading money popups failed: " + ex.Message);
		}
		return null;
	}

	// ------------------------------------------------------------------ shared helpers (from the batch 1/2 softcore test)

	private static World GameWorld => PointerNet.GameWorld;

	/// <summary>Texts shown by the open choice popups (the retry popup's title, description and cancel button).</summary>
	private static List<string> PopupTexts()
	{
		List<string> texts = new List<string>();
		try
		{
			foreach (GenericChoiceView view in UnityEngine.Object.FindObjectsOfType<GenericChoiceView>())
			{
				foreach (TMP_Text t in view.GetComponentsInChildren<TMP_Text>(includeInactive: false))
				{
					if (!string.IsNullOrEmpty(t.text))
					{
						texts.Add(t.text);
					}
				}
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO reading popup texts failed: " + ex.Message);
		}
		return texts;
	}

	/// <summary>Game language switch the way the options menu applies it (locale + game data re-localised).</summary>
	private static void SetLocale(Locale locale)
	{
		try
		{
			Localisation.CurrentLocale = locale;
			GameData.Main?.ReLocalise(locale);
			SelfTest.Line("INFO game language -> " + locale + " (mod language " + QolText.Current + ")");
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO language switch failed: " + ex.Message);
		}
	}

	/// <summary>Every visible character of the open popups exists in its TMP font or a fallback (no tofu boxes).</summary>
	private static bool AllGlyphsPresent(out string detail)
	{
		List<string> missing = new List<string>();
		int texts = 0;
		try
		{
			foreach (GenericChoiceView view in UnityEngine.Object.FindObjectsOfType<GenericChoiceView>())
			{
				foreach (TMP_Text t in view.GetComponentsInChildren<TMP_Text>(includeInactive: false))
				{
					if (string.IsNullOrEmpty(t.text) || t.font == null)
					{
						continue;
					}
					texts++;
					string visible = new string(t.text.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray());
					if (!t.font.HasCharacters(visible, out uint[] absent, searchFallbacks: true, tryAddCharacter: true) && absent != null)
					{
						missing.Add(t.font.name + ":" + string.Join("", absent.Select(u => ((char)u).ToString())));
					}
				}
			}
		}
		catch (Exception ex)
		{
			missing.Add("error " + ex.Message);
		}
		detail = "texts=" + texts + " missing=[" + string.Join(" | ", missing) + "]";
		return texts > 0 && missing.Count == 0;
	}

	/// <summary>Softcore: the retry popup shows exactly the mod's title and description; otherwise vanilla's.</summary>
	private static IEnumerator CheckPopupText(bool softcore, string name)
	{
		PopupDetails mod = RetryPopupText.ModText(QolText.Current);
		PopupDetails? vanilla = RetryPopupText.VanillaText;
		List<string> texts = PopupTexts();
		float until = Time.realtimeSinceStartup + 8f;
		while (texts.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.25f);
			texts = PopupTexts();
		}
		bool ok = softcore
			? texts.Contains(mod.Title) && texts.Contains(mod.Description) && (!vanilla.HasValue || !texts.Contains(vanilla.Value.Title))
			: vanilla.HasValue && texts.Contains(vanilla.Value.Title) && !texts.Contains(mod.Title) && !texts.Contains(mod.Description);
		Check(name, ok, "mode=" + GameModeRules.Current + " texts=[" + string.Join(" | ", texts.Select(t => t.Replace("\n", " "))) + "]");
	}

	private static bool ReadyAtNight()
	{
		try
		{
			return NetChannel.IsAuthority && GameInfo.CurrentScene == SceneType.Kitchen && GameWorld != null && Has<SIsNightTime>() && !Has<SIsDayTime>() && !Has<SGameOver>() && !Has<SPracticeMode>() && Count<SDay>() == 1 && Count<SKitchenStatus>() == 1;
		}
		catch
		{
			return false;
		}
	}

	private static int Count<T>() where T : struct, IComponentData
	{
		World world = GameWorld;
		if (world == null)
		{
			return 0;
		}
		using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.CalculateEntityCount();
	}

	private static bool Has<T>() where T : struct, IComponentData
	{
		try
		{
			return Count<T>() > 0;
		}
		catch
		{
			return false;
		}
	}

	private static T Get<T>() where T : struct, IComponentData
	{
		using EntityQuery q = GameWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.GetSingleton<T>();
	}

	private static void Put<T>(T value) where T : struct, IComponentData
	{
		using EntityQuery q = GameWorld.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<T>());
		q.SetSingleton(value);
	}

	private static int Day()
	{
		try
		{
			return Get<SDay>().Day;
		}
		catch
		{
			return -1;
		}
	}

	private static int Lives()
	{
		try
		{
			return Get<SKitchenStatus>().RemainingLives;
		}
		catch
		{
			return -1;
		}
	}

	private static void SetDay(int day)
	{
		Put(new SDay
		{
			Day = day
		});
		SelfTest.Line("INFO night set to day " + day);
	}

	private static string StartWarnings()
	{
		try
		{
			if (Count<SStartDayWarnings>() != 1)
			{
				return "warnings=none";
			}
			SStartDayWarnings w = Get<SStartDayWarnings>();
			return "warnings=" + string.Join(",", typeof(SStartDayWarnings).GetFields(BindingFlags.Instance | BindingFlags.Public).Select(f => f.Name + ":" + f.GetValue(w)));
		}
		catch (Exception ex)
		{
			return "warnings=? " + ex.Message;
		}
	}

	/// <summary>Like a player pressing "ready": vanilla <c>StartNewDay</c> writes the full autosave and begins the day.</summary>
	private static IEnumerator StartDay()
	{
		int before = Day();
		GameWorld.EntityManager.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		float until = Time.realtimeSinceStartup + 45f;
		while (!(Has<SIsDayTime>() && Day() == before + 1) && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopups();
			yield return new WaitForSecondsRealtime(0.5f);
		}
		SelfTest.Line("INFO start day: " + before + " -> " + Day() + " daytime=" + Has<SIsDayTime>());
		yield return new WaitForSecondsRealtime(2f);
	}

	/// <summary>No lives left: the same state patience failures lead to (<c>HandleLifeLoseEvent</c>).</summary>
	private static IEnumerator Lose()
	{
		SKitchenStatus status = Get<SKitchenStatus>();
		SelfTest.Line("INFO forcing a loss on day " + Day() + " (lives " + status.RemainingLives + "/" + status.TotalLives + ", mode=" + GameModeRules.Current + ")");
		status.RemainingLives = 0;
		Put(status);
		SawGameOver = false;
		SawRetry = false;
		float until = Time.realtimeSinceStartup + 10f;
		while (!SawRetry && !SawGameOver && Time.realtimeSinceStartup < until)
		{
			SawRetry = RetryOffered();
			SawGameOver = Has<SGameOver>();
			yield return null;
		}
		SelfTest.Line("INFO loss outcome: retry=" + SawRetry + " gameOver=" + SawGameOver);
		if (!SawGameOver)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
	}

	/// <summary>What the last <see cref="Lose"/> observed (the game-over world may be gone right after).</summary>
	private static bool SawGameOver;

	private static bool SawRetry;

	private static bool RetryOffered()
	{
		return Has<RestartDayPopup.SPopup>() || Has<COfferRestartDay>();
	}

	/// <summary>Accepts vanilla's retry popup and waits until the night before the lost day is loaded.</summary>
	private static IEnumerator AcceptRetry(int expectedNight, string label)
	{
		bool accepted = false;
		float until = Time.realtimeSinceStartup + 10f;
		while (!accepted && Time.realtimeSinceStartup < until)
		{
			accepted = DecideRetryPopup();
			if (!accepted)
			{
				yield return new WaitForSecondsRealtime(0.2f);
			}
		}
		Check(label + ".retry-accepted", accepted);
		until = Time.realtimeSinceStartup + 120f;
		yield return new WaitForSecondsRealtime(2f);
		while (!(ReadyAtNight() && Day() == expectedNight) && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(3f);
		Check(label + ".restarted-from-day-start-save", ReadyAtNight() && Day() == expectedNight && !Has<SGameOver>() && Lives() > 0, "scene=" + GameInfo.CurrentScene + " day=" + Day() + " night=" + Has<SIsNightTime>() + " gameOver=" + Has<SGameOver>() + " lives=" + Lives());
	}

	private static bool DecideRetryPopup()
	{
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RestartDayPopup.SPopup>(), ComponentType.ReadWrite<CGenericChoicePopup>());
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				CGenericChoicePopup c = em.GetComponentData<CGenericChoicePopup>(e);
				c.Decision = GenericChoiceDecision.Accept;
				em.SetComponentData(e, c);
				return true;
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO accept retry popup failed: " + ex.Message);
		}
		return false;
	}

	/// <summary>Closes vanilla popups (day cards etc.) that pause the game; never the retry popup.</summary>
	private static IEnumerator ClosePopups()
	{
		for (int round = 0; round < 6; round++)
		{
			int closed = 0;
			try
			{
				EntityManager em = GameWorld.EntityManager;
				using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<CPopup>());
				using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
				foreach (Entity e in all)
				{
					if (em.HasComponent<RestartDayPopup.SPopup>(e))
					{
						continue;
					}
					if (em.HasComponent<CGenericChoicePopup>(e))
					{
						CGenericChoicePopup c = em.GetComponentData<CGenericChoicePopup>(e);
						if (c.Decision == GenericChoiceDecision.None)
						{
							c.Decision = GenericChoiceDecision.Accept;
							em.SetComponentData(e, c);
							closed++;
						}
						continue;
					}
					CPopup p = em.GetComponentData<CPopup>(e);
					if (!p.Dismiss)
					{
						p.Dismiss = true;
						em.SetComponentData(e, p);
						closed++;
					}
				}
			}
			catch (Exception ex)
			{
				SelfTest.Line("INFO close popups failed: " + ex.Message);
			}
			if (closed == 0)
			{
				yield break;
			}
			SelfTest.Line("INFO closed " + closed + " popup(s)");
			yield return new WaitForSecondsRealtime(1.5f);
		}
	}
}
