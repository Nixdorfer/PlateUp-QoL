using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using RestaurantFreeBuild.Crane;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RestaurantFreeBuild.DayEnd;

/// <summary>
/// "End the day manually" part of the FreeBuild self-test (results in <see cref="SelfTest"/>'s result.txt).
/// <see cref="PureChecks"/> runs in every self-test. <see cref="Run"/> needs the host / single player in a
/// restaurant at night; it plays three short days (the day timer is moved to closing time, the day's
/// scheduled customers are removed first):
/// 1) on: one last group is scheduled just before closing time, arrives and stays past it (overtime,
///    vanilla); once it has left the day becomes "closed" (no night, clock frozen so a customer scheduled
///    just after it never arrives, banner, chef moves), the real K readies up, the night starts with
///    vanilla's end-of-day popup and build mode, the banner's late answers are not left in vanilla's list;
/// 2) on, then the option is switched off in PreferenceSystem (as the menu does) while closed: the night
///    starts at once (hot toggle);
/// 3) off: vanilla, the night starts at once and no closed state appears.
/// <c>--freebuild-dayend-selftest</c> (+ <c>--freebuild-selftest-startrun</c>) runs only this phase.
/// </summary>
public static class DayEndSelfTest
{
	public const string Argument = "--freebuild-dayend-selftest";

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("dayend." + name, ok, detail);

	private static World GameWorld => PointerNet.GameWorld;

	public static void PureChecks()
	{
		Check("patches-applied", DayEndMode.Patched.Count == DayEndMode.PatchCount, string.Join(",", DayEndMode.Patched));
		// The default PreferenceSystem really holds for the key (registered on the options page), not the mod's own constant.
		object registered = PointerOptions.PreferenceSystemDefault(DayEndRules.Key);
		bool registeredOn = PointerOptions.PreferenceSystemAvailable ? registered is bool b && b : DayEndRules.Default;
		Check("default-on", DayEndRules.Default && registeredOn, "PreferenceSystem default=" + (registered ?? "none") + " available=" + PointerOptions.PreferenceSystemAvailable + " current=" + DayEndMode.LocalOption);
		bool l10n = true;
		foreach (PointerL10n.Lang lang in Enum.GetValues(typeof(PointerL10n.Lang)))
		{
			foreach (string key in new string[4] { "dayFlow", "dayEnd", "dayEndInfo", "dayEndInfo2" })
			{
				l10n &= PointerL10n.Has(key) && PointerL10n.T(key, lang) != key;
			}
		}
		l10n &= UiText.Has("dayend.closed") && UiText.Has("dayend.hint") && UiText.GetIn("dayend.closed", 3) == "今天已打烊" && UiText.GetIn("dayend.hint", 3).Contains("{0}") && UiText.GetIn("dayend.hint", 0).Contains("{0}");
		Check("l10n", l10n, "title=" + DayEndBanner.Title() + " hint=" + UiText.Get("dayend.hint"));
		Check("rules", DayEndRules.Decide(true, true, false, false, false, false, false, true) == DayEndStep.Enter && DayEndRules.Decide(false, true, false, false, false, true, false, true) == DayEndStep.Drop && DayEndRules.Decide(true, true, true, false, false, false, false, true) == DayEndStep.Vanilla);
	}

	private static bool GameWorldHas<T>() where T : ComponentSystemBase
	{
		try
		{
			for (int i = 0; i < World.All.Count; i++)
			{
				if (World.All[i].GetExistingSystem<T>() != null)
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public static IEnumerator Run()
	{
		SelfTest.Line("PHASE day end (closed state, K, hot toggle, off)");
		float deadline = Time.realtimeSinceStartup + 600f;
		while (!ReadyAtNight() && Time.realtimeSinceStartup < deadline)
		{
			yield return Wait(1f);
		}
		if (!ReadyAtNight())
		{
			Check("game-state-ready", ok: false, "no restaurant at night on the host");
			yield break;
		}
		Check("game-state-ready", ok: true, "day=" + Day() + " option=" + DayEndMode.LocalOption);
		Check("systems-exist", GameWorldHas<DayEndHoldSystem>() && GameWorldHas<DayEndViewSystem>(), "world=" + (GameWorld?.Name ?? "-"));
		StoredOption = DayEndMode.LocalOption;
		try
		{
			yield return NightViewReference();
			yield return DayOn();
			yield return DayHotToggle();
			yield return DayOff();
		}
		finally
		{
			DayEndMode.TestOverride = null;
			if (PointerOptions.PreferenceSystemAvailable)
			{
				PointerOptions.SetOption(DayEndRules.Key, StoredOption);
			}
		}
	}

	/// <summary>The player's stored option before the test (written back afterwards).</summary>
	private static bool StoredOption = DayEndRules.Default;

	/// <summary>
	/// Sets the option the way the options menu does (PreferenceSystem's stored value, read live by
	/// <see cref="DayEndMode.Enabled"/>); without PreferenceSystem the test override stands in.
	/// </summary>
	private static bool SetRealOption(bool value)
	{
		if (!PointerOptions.PreferenceSystemAvailable)
		{
			DayEndMode.TestOverride = value;
			return false;
		}
		DayEndMode.TestOverride = null;
		PointerOptions.SetOption(DayEndRules.Key, value);
		return true;
	}

	// ---- 0) reference: vanilla's start-day view at night ----

	private static IEnumerator NightViewReference()
	{
		yield return ClosePopups();
		yield return Wait(1f);
		StartDayWarningView night = Views().FirstOrDefault(v => v.gameObject.activeInHierarchy);
		VanillaTitle = night != null ? DayEndBanner.TitleText(night)?.text : null;
		NightKeySize = night != null && DayEndBanner.PromptLabel(night) != null ? DayEndBanner.PromptLabel(night).fontSize : 0f;
		Check("night-view-layout-known", night != null && !string.IsNullOrEmpty(VanillaTitle) && DayEndBanner.PromptLabel(night) != null, "title=" + (VanillaTitle ?? "-"));
		SelfTest.Line("INFO night start-day view: " + (night != null ? night.name : "-"));
		if (night != null)
		{
			File.WriteAllText(Path.Combine(SelfTest.Folder, "dayend-view-night.txt"), Dump(night.gameObject));
		}
		yield return Shot("dayend-00-night-vanilla-banner");
	}

	// ---- 1) option on: closed, K, night ----

	private static IEnumerator DayOn()
	{
		DayEndMode.TestOverride = true;
		yield return StartDay("on");
		if (!Has<SIsDayTime>())
		{
			Check("on.day-started", ok: false, Warnings());
			yield break;
		}
		int entered = DayEndMode.Entered;
		int released = DayEndMode.ReleasedCount;
		int autoCrane = CraneHost.AutoEntered;
		int day = Day();
		// A real last group: scheduled just before closing time, it arrives, the clock runs past closing
		// time while it is there (overtime, vanilla), the day closes only once it has left.
		yield return ToClosingTime(0.985f);
		Entity lastGroup = Schedule(0.988f);
		yield return WaitUntil(() => Count<CCustomerGroup>() > 0 || DayEndMode.Entered > entered || Has<SIsNightTime>(), 10f);
		int arrived = Count<CCustomerGroup>();
		Check("on.last-group-arrives", arrived > 0 && !Exists(lastGroup), "groups=" + arrived + " scheduled left=" + Exists(lastGroup) + " type=" + CustomerTypeId);
		yield return WaitUntil(() => TimeNow() >= 1.003f || DayEndMode.Entered > entered || Has<SIsNightTime>(), 15f);
		Check("on.overtime-not-closed", arrived > 0 && Count<CCustomerGroup>() > 0 && TimeNow() >= 1f && !Has<SDayEndClosed>() && !Has<SIsNightTime>() && DayEndMode.Entered == entered && DayEndMode.LastStep == DayEndStep.Vanilla, "time=" + TimeNow().ToString("0.0000") + " groups=" + Count<CCustomerGroup>() + " step=" + DayEndMode.LastStep + " entered=" + (DayEndMode.Entered - entered));
		SelfTest.Line("INFO the last group leaves (removed) at time " + TimeNow().ToString("0.0000"));
		RemoveCustomers();
		yield return WaitUntil(() => DayEndMode.Entered > entered || Has<SIsNightTime>(), 15f);
		Check("on.closed-instead-of-night", DayEndMode.Entered == entered + 1 && Has<SDayEndClosed>() && Has<SIsDayTime>() && !Has<SIsNightTime>(), "entered=" + (DayEndMode.Entered - entered) + " day=" + Has<SIsDayTime>() + " night=" + Has<SIsNightTime>() + " step=" + DayEndMode.LastStep);
		if (!Has<SDayEndClosed>())
		{
			yield break;
		}
		STime t0 = Get<STime>();
		// A customer scheduled just after the frozen time: with a running clock it would arrive within ~0.2 s.
		Entity late = Schedule(t0.TimeOfDayUnbounded + 0.002f);
		yield return Wait(3f);
		STime t1 = Get<STime>();
		Check("on.stays-closed-without-k", Has<SDayEndClosed>() && Has<SIsDayTime>() && !Has<SIsNightTime>() && Day() == day, "step=" + DayEndMode.LastStep);
		Check("on.time-frozen-no-customers", Mathf.Approximately(t0.TimeOfDayUnbounded, t1.TimeOfDayUnbounded) && Count<CCustomerGroup>() == 0 && Exists(late) && t1.TimeOfDay >= 0.99f, t0.TimeOfDayUnbounded + " -> " + t1.TimeOfDayUnbounded + " groups=" + Count<CCustomerGroup>() + " late customer still scheduled=" + Exists(late));
		Destroy(late);
		Check("on.no-prep-yet", !CraneHost.Preparation && !GameInfo.IsPreparationTime && CraneHost.AutoEntered == autoCrane, "prep=" + CraneHost.Preparation + " auto=" + (CraneHost.AutoEntered - autoCrane));
		// The banner: vanilla's start-day view, active, with the closed texts.
		StartDayWarningView view = Views().FirstOrDefault(v => DayEndBanner.IsClosed(v));
		bool visible = view != null && view.gameObject.activeInHierarchy;
		Check("on.banner-view-shown", visible && DayEndBanner.Applied > 0 && DayEndMode.BannerUpdates > 0, "view=" + (view != null) + " active=" + visible + " applied=" + DayEndBanner.Applied + " updates=" + DayEndMode.BannerUpdates + " inputs=" + DayEndMode.LastInputs);
		if (view != null)
		{
			File.WriteAllText(Path.Combine(SelfTest.Folder, "dayend-view-closed.txt"), Dump(view.gameObject));
			List<string> texts = ShownTexts(view);
			string key = DayEndBanner.ReadyKey(view) ?? "";
			Check("on.banner-texts", texts.Contains(DayEndBanner.Title()) && texts.Contains(DayEndBanner.Hint(view)) && !texts.Contains(VanillaTitle) && key.Contains("sprite"), "shown=[" + string.Join(" | ", texts) + "] key=" + key);
			Check("on.banner-is-vanilla-ready-state", ReadyState(view), "ready bar and key row visible, warning texts hidden");
			TextMeshPro hint = DayEndBanner.PromptLabel(view);
			Transform row = hint != null ? hint.transform.parent : null;
			Check("on.banner-hint-row-level", row != null && Quaternion.Angle(row.localRotation, Quaternion.identity) < 0.5f && row.localScale.x > 0.25f && row.localScale.x < 0.75f, "rotation=" + (row != null ? row.localEulerAngles.ToString() : "-") + " scale=" + (row != null ? row.localScale.ToString() : "-"));
			Check("on.banner-hint-icon-size", hint != null && hint.fontSize >= NightKeySize * 0.8f && hint.textInfo.lineCount == 1, "hint size=" + (hint != null ? hint.fontSize.ToString("0.00") : "-") + " night key size=" + NightKeySize.ToString("0.00") + " lines=" + (hint != null ? hint.textInfo.lineCount : -1) + " min/max=" + (hint != null ? hint.fontSizeMin + "/" + hint.fontSizeMax + " auto=" + hint.enableAutoSizing + " rect=" + hint.rectTransform.sizeDelta : "-"));
		}
		yield return Shot("dayend-01-closed");
		yield return LanguageShot(view);
		// Players keep moving and working.
		yield return MoveCheck();
		Check("on.still-closed-after-moving", Has<SDayEndClosed>() && !Has<SIsNightTime>());
		yield return Shot("dayend-03-closed-after-moving");
		// The real ready key: K ticks the player, the bar fills, the night begins.
		LocalPlayer(out int id);
		InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.K));
		yield return null;
		yield return null;
		yield return null;
		InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
		bool ticked = false;
		float until = Time.realtimeSinceStartup + 1f;
		while (Time.realtimeSinceStartup < until && !ticked)
		{
			ticked = CraneFeature.IsReady(view, id);
			yield return null;
		}
		Check("on.k-ticks-ready", ticked, "player=" + id);
		if (ticked)
		{
			yield return Shot("dayend-04-k-ready-bar");
		}
		yield return WaitUntil(() => Has<SIsNightTime>(), 6f);
		Check("on.k-ends-day", DayEndMode.ReleasedCount == released + 1 && Has<SIsNightTime>() && !Has<SIsDayTime>() && Day() == day, "released=" + (DayEndMode.ReleasedCount - released) + " night=" + Has<SIsNightTime>() + " day=" + Day() + "/" + day + " answers=" + DayEndMode.Answers);
		yield return WaitUntil(() => Has<CPopupEndDayData>(), 3f);
		Check("on.vanilla-end-of-day-popup", Has<CPopupEndDayData>(), "popups=" + Count<CPopup>());
		Check("on.closed-state-gone", !Has<SDayEndClosed>() && !Has<SDayEndReleased>());
		// The gone banner's late answers do not stay in vanilla's answer list.
		yield return Wait(1.5f);
		ViewIdentifier closedId = DayEndViewSystem.LastClosedView;
		List<KeyValuePair<ViewIdentifier, StartDayWarningView.ResponseData>> answers = DayEndViewSystem.VanillaAnswers(GameWorld);
		int stale = answers == null ? -1 : answers.Count(a => a.Key == closedId);
		Check("on.no-late-answers-left", !closedId.IsNullEntity && stale == 0, "view=" + closedId.Identifier + " left=" + stale + " vanilla list=" + (answers?.Count ?? -1) + " late removed=" + DayEndViewSystem.LateAnswersRemoved);
		// A late "complete" answer of the gone banner (what a client's view sends until its destruction arrives) is removed.
		int removedBefore = DayEndViewSystem.LateAnswersRemoved;
		answers?.Add(new KeyValuePair<ViewIdentifier, StartDayWarningView.ResponseData>(closedId, new StartDayWarningView.ResponseData
		{
			IsComplete = true
		}));
		yield return Wait(0.5f);
		int injectedLeft = answers == null ? -1 : answers.Count(a => a.Key == closedId);
		Check("on.late-answer-removed", answers != null && injectedLeft == 0 && DayEndViewSystem.LateAnswersRemoved > removedBefore && Has<SIsNightTime>(), "left=" + injectedLeft + " removed=" + (DayEndViewSystem.LateAnswersRemoved - removedBefore));
		yield return WaitUntil(() => Views().Any(v => v.gameObject.activeInHierarchy && !DayEndBanner.IsClosed(v)), 3f);
		StartDayWarningView nightView = Views().FirstOrDefault(v => v.gameObject.activeInHierarchy && !DayEndBanner.IsClosed(v));
		string nightTitle = nightView != null ? DayEndBanner.TitleText(nightView)?.text : null;
		Check("on.night-banner-vanilla-again", nightView != null && nightTitle == VanillaTitle && DayEndBanner.PromptLabel(nightView)?.text != DayEndBanner.Hint(view), "title=" + (nightTitle ?? "-") + " restored=" + DayEndBanner.Restored);
		yield return WaitUntil(() => CraneHost.Preparation, 3f);
		Check("on.prep-and-build-mode-after-night", CraneHost.Preparation && CraneHost.AutoEntered > autoCrane, "prep=" + CraneHost.Preparation + " auto=" + (CraneHost.AutoEntered - autoCrane));
		yield return Shot("dayend-05-night-after-k");
		yield return Wait(1f);
	}

	// ---- 2) option switched off while closed ----

	private static IEnumerator DayHotToggle()
	{
		bool real = SetRealOption(true);
		Check("hot.option-on-read-live", real ? DayEndMode.LocalOption && DayEndMode.Enabled : DayEndMode.Enabled, "real option=" + real + " local=" + DayEndMode.LocalOption);
		yield return StartDay("hot");
		if (!Has<SIsDayTime>())
		{
			Check("hot.day-started", ok: false, Warnings());
			yield break;
		}
		int entered = DayEndMode.Entered;
		int dropped = DayEndMode.Dropped;
		yield return ToClosingTime();
		yield return WaitUntil(() => DayEndMode.Entered > entered || Has<SIsNightTime>(), 15f);
		yield return Wait(1f);
		Check("hot.closed", Has<SDayEndClosed>() && !Has<SIsNightTime>());
		// Switched off like in the options menu (the stored PreferenceSystem value).
		SetRealOption(false);
		Check("hot.option-off-read-live", !DayEndMode.Enabled && (!real || !DayEndMode.LocalOption), "real option=" + real + " local=" + DayEndMode.LocalOption);
		float t = Time.realtimeSinceStartup;
		yield return WaitUntil(() => Has<SIsNightTime>(), 3f);
		Check("hot.off-ends-day-at-once", Has<SIsNightTime>() && !Has<SDayEndClosed>() && DayEndMode.Dropped == dropped + 1, "after " + (Time.realtimeSinceStartup - t).ToString("0.00") + " s dropped=" + (DayEndMode.Dropped - dropped));
		yield return WaitUntil(() => Has<CPopupEndDayData>(), 3f);
		Check("hot.vanilla-end-of-day-popup", Has<CPopupEndDayData>());
		yield return Wait(1f);
	}

	// ---- 3) option off: vanilla ----

	private static IEnumerator DayOff()
	{
		SetRealOption(false);
		yield return StartDay("off");
		if (!Has<SIsDayTime>())
		{
			Check("off.day-started", ok: false, Warnings());
			yield break;
		}
		int entered = DayEndMode.Entered;
		yield return ToClosingTime();
		yield return WaitUntil(() => Has<SIsNightTime>(), 15f);
		Check("off.vanilla-night-at-once", Has<SIsNightTime>() && DayEndMode.Entered == entered && !Has<SDayEndClosed>(), "entered=" + (DayEndMode.Entered - entered));
		yield return WaitUntil(() => Has<CPopupEndDayData>(), 3f);
		Check("off.vanilla-end-of-day-popup", Has<CPopupEndDayData>());
		yield return Wait(1f);
		yield return ClosePopups();
	}

	// ---- helpers ----

	/// <summary>Starts the day like vanilla's ready (autosave + BecomeDay), skipping the warnings.</summary>
	private static IEnumerator StartDay(string label)
	{
		int before = Day();
		yield return ClosePopups();
		float until = Time.realtimeSinceStartup + 60f;
		while (!Has<SIsDayTime>() && Time.realtimeSinceStartup < until)
		{
			PickCards();
			RemoveAll<CPreventStartDayPost>();
			if (!Has<StartNewDay.STriggerStartDay>())
			{
				GameWorld.EntityManager.CreateEntity(typeof(StartNewDay.STriggerStartDay));
			}
			yield return ClosePopups();
			yield return Wait(0.5f);
		}
		SelfTest.Line("INFO " + label + ": start day " + before + " -> " + Day() + " daytime=" + Has<SIsDayTime>());
		yield return Wait(2f);
		yield return ClosePopups();
	}

	/// <summary>Removes the day's scheduled customers, then moves the timer just before closing time.</summary>
	private static IEnumerator ToClosingTime(float at = 0.995f)
	{
		RememberCustomerType();
		int removed = 0;
		for (int i = 0; i < 3; i++)
		{
			removed += DestroyAll<CScheduledCustomer>();
			yield return null;
		}
		int groups = Count<CCustomerGroup>();
		if (groups > 0)
		{
			SelfTest.Line("INFO " + groups + " customer group(s) already arrived; removing them");
			RemoveCustomers();
		}
		STime time = Get<STime>();
		time.TimeOfDayUnbounded = at;
		time.TimeOfDay = at;
		time.SecondsSinceDayBegan = at * time.DayLength;
		Put(time);
		SelfTest.Line("INFO closing time: scheduled customers removed=" + removed + " day length=" + time.DayLength);
	}

	/// <summary>Customer type of the day's schedule (for <see cref="Schedule"/>).</summary>
	private static int CustomerTypeId;

	private static void RememberCustomerType()
	{
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CScheduledCustomer>(), ComponentType.ReadOnly<CCustomerType>());
			using NativeArray<CCustomerType> types = q.ToComponentDataArray<CCustomerType>(Allocator.Temp);
			foreach (CCustomerType t in types)
			{
				if (GameData.Main.TryGet<CustomerType>(t.Type, out CustomerType _))
				{
					CustomerTypeId = t.Type;
					return;
				}
			}
			if (CustomerTypeId == 0)
			{
				CustomerTypeId = GameData.Main.Get<CustomerType>().FirstOrDefault()?.ID ?? 0;
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO customer type lookup failed: " + ex.Message);
		}
	}

	/// <summary>Schedules one customer (group of 1) like vanilla's schedule does; vanilla spawns it once the clock passes it.</summary>
	private static Entity Schedule(float timeOfDay)
	{
		EntityManager em = GameWorld.EntityManager;
		Entity e = em.CreateEntity(typeof(CScheduledCustomer), typeof(CCustomerType));
		em.SetComponentData(e, new CScheduledCustomer
		{
			GroupSize = 1,
			TimeOfDay = timeOfDay
		});
		em.SetComponentData(e, new CCustomerType
		{
			Type = CustomerTypeId
		});
		return e;
	}

	private static bool Exists(Entity e)
	{
		try
		{
			return GameWorld.EntityManager.Exists(e);
		}
		catch
		{
			return false;
		}
	}

	private static void Destroy(Entity e)
	{
		if (Exists(e))
		{
			GameWorld.EntityManager.DestroyEntity(e);
		}
	}

	private static float TimeNow()
	{
		try
		{
			return Get<STime>().TimeOfDayUnbounded;
		}
		catch
		{
			return -1f;
		}
	}

	private static void RemoveCustomers()
	{
		EntityManager em = GameWorld.EntityManager;
		using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CCustomerGroup>());
		using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
		foreach (Entity g in all)
		{
			if (em.HasComponent<CGroupMember>(g))
			{
				foreach (CGroupMember m in em.GetBuffer<CGroupMember>(g).ToNativeArray(Allocator.Temp))
				{
					if (em.Exists(m.Customer))
					{
						em.DestroyEntity(m.Customer);
					}
				}
			}
			em.DestroyEntity(g);
		}
	}

	private static IEnumerator MoveCheck()
	{
		PlayerView view = LocalPlayer(out int id);
		if (view == null)
		{
			Check("on.player-moves-while-closed", ok: false, "no local player");
			yield break;
		}
		Vector3 start = LocalPlayers.Position(view);
		float[] best = new float[1];
		yield return WalkAround(view, best);
		string again = "";
		// Random layouts can box the chef in between appliances and walls (moved 0.30 in a ship run):
		// walk again from the nearest open floor tile, then put the chef back for the later phases.
		if (best[0] <= 0.5f && OpenTile(start, out Vector2Int open))
		{
			again = " boxed in (" + best[0].ToString("0.00") + "), again from open tile " + open;
			yield return PointerSelfTest.Teleport(view, open);
			yield return WalkAround(view, best);
			yield return PointerSelfTest.Teleport(view, PointerSelfTest.Tile(start));
		}
		Check("on.player-moves-while-closed", best[0] > 0.5f, "moved " + best[0].ToString("0.00") + " from " + start + " player=" + id + again);
	}

	/// <summary>Real WASD presses (D, A, W, S) until the chef moved more than half a tile; best[0] = farthest move.</summary>
	private static IEnumerator WalkAround(PlayerView view, float[] best)
	{
		best[0] = 0f;
		foreach (Key k in new Key[4] { Key.D, Key.A, Key.W, Key.S })
		{
			Vector3 from = LocalPlayers.Position(view);
			InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(k));
			yield return Wait(0.6f);
			InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
			yield return Wait(0.3f);
			best[0] = Mathf.Max(best[0], Vector3.Distance(from, LocalPlayers.Position(view)));
			if (best[0] > 0.5f)
			{
				yield break;
			}
		}
	}

	/// <summary>Nearest floor tile inside the restaurant with open, reachable floor on both sides along x.</summary>
	private static bool OpenTile(Vector3 near, out Vector2Int tile)
	{
		tile = default(Vector2Int);
		TileManager tiles = GameWorld?.GetExistingSystem<TileManager>();
		if (tiles == null)
		{
			return false;
		}
		Vector2Int c = PointerSelfTest.Tile(near);
		for (int r = 0; r <= 16; r++)
		{
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dz = -r; dz <= r; dz++)
				{
					if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r)
					{
						continue;
					}
					Vector2Int a = new Vector2Int(c.x + dx, c.y + dz);
					Vector2Int left = new Vector2Int(a.x - 1, a.y);
					Vector2Int right = new Vector2Int(a.x + 1, a.y);
					if (OpenFloor(tiles, a) && OpenFloor(tiles, left) && OpenFloor(tiles, right) && PointerReach.VanillaCanReach(tiles, a.x, a.y, left.x, left.y) && PointerReach.VanillaCanReach(tiles, a.x, a.y, right.x, right.y))
					{
						tile = a;
						return true;
					}
				}
			}
		}
		return false;
	}

	private static bool OpenFloor(TileManager tiles, Vector2Int t)
	{
		return PointerSelfTest.Free(tiles, t) && tiles.IsSuitableEmptyTile(new IntVector3(t.x, 0, t.y), allow_oob: false, allow_outside: false, allow_features: true);
	}

	private static IEnumerator LanguageShot(StartDayWarningView view)
	{
		if (view == null)
		{
			yield break;
		}
		Locale previous = Localisation.CurrentLocale;
		Locale[] locales = new Locale[3] { Locale.ChineseSimplified, Locale.Russian, Locale.German };
		try
		{
			foreach (Locale locale in locales)
			{
				SetLocale(locale);
				yield return Wait(0.6f);
				List<string> texts = ShownTexts(view);
				Check("on.banner-follows-language." + locale, texts.Contains(DayEndBanner.Title()) && texts.Contains(DayEndBanner.Hint(view)) && DayEndBanner.Title() == UiText.GetIn("dayend.closed", L10nColumn(locale)), "shown=[" + string.Join(" | ", texts) + "]");
				yield return Shot("dayend-02-closed-" + locale);
			}
		}
		finally
		{
			SetLocale(previous);
		}
		yield return Wait(0.6f);
	}

	private static int L10nColumn(Locale locale)
	{
		return locale switch
		{
			Locale.Russian => 1,
			Locale.German => 2,
			Locale.ChineseSimplified => 3,
			Locale.ChineseTraditional => 3,
			_ => 0,
		};
	}

	private static void SetLocale(Locale locale)
	{
		try
		{
			Localisation.CurrentLocale = locale;
			GameData.Main?.ReLocalise(locale);
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO language switch failed: " + ex.Message);
		}
	}

	/// <summary>Texts actually drawn: active, enabled, renderer on, not scaled to 0 by the view's animation.</summary>
	private static List<string> ShownTexts(StartDayWarningView view)
	{
		return view.GetComponentsInChildren<TMP_Text>(includeInactive: false).Where(t => Drawn(t.transform) && t.enabled && !string.IsNullOrEmpty(t.text)).Select(t => t.text).ToList();
	}

	private static bool Drawn(Transform t)
	{
		Renderer r = t.GetComponent<Renderer>();
		return t.gameObject.activeInHierarchy && (r == null || r.enabled) && Mathf.Abs(t.lossyScale.x) > 1e-5f && Mathf.Abs(t.lossyScale.y) > 1e-5f;
	}

	/// <summary>Vanilla's ready presentation: the ready group and the bar drawn, the warning texts not.</summary>
	private static bool ReadyState(StartDayWarningView view)
	{
		Transform ready = view.transform.Find("No Warning");
		Transform warning = view.transform.Find("Warning/Title");
		Transform bar = view.transform.Find("Consent/Bar");
		return ready != null && Drawn(ready) && bar != null && Drawn(bar) && (warning == null || !Drawn(warning));
	}

	/// <summary>Vanilla's ready title in the current language ("Start day"), read from the night view.</summary>
	private static string VanillaTitle;

	/// <summary>Font size of the key icon in vanilla's night view (the hint must not be smaller).</summary>
	private static float NightKeySize;

	private static PlayerView LocalPlayer(out int id)
	{
		PlayerView view = LocalPlayers.Local().OrderByDescending(v => LocalPointer.IsKeyboard(LocalPlayers.PlayerId(v))).FirstOrDefault();
		id = view != null ? LocalPlayers.PlayerId(view) : 0;
		return view;
	}

	private static IEnumerable<StartDayWarningView> Views() => UnityEngine.Object.FindObjectsOfType<StartDayWarningView>(includeInactive: true);

	/// <summary>Hierarchy of a view: active flags, components, texts, animator parameters.</summary>
	private static string Dump(GameObject root)
	{
		StringBuilder sb = new StringBuilder();
		void Walk(Transform t, string path)
		{
			string p = path + "/" + t.name;
			sb.Append(p).Append(" active=").Append(t.gameObject.activeSelf).Append(t.gameObject.activeInHierarchy ? "" : "(hidden)").Append(" pos=").Append(t.localPosition).Append(" scale=").Append(t.localScale);
			foreach (Component c in t.GetComponents<Component>())
			{
				if (c == null)
				{
					continue;
				}
				sb.Append(" [").Append(c.GetType().Name);
				if (c is TMP_Text tmp)
				{
					sb.Append(" text=\"").Append(tmp.text?.Replace("\n", "\\n")).Append("\" size=").Append(tmp.fontSize).Append(" enabled=").Append(tmp.enabled).Append(" alpha=").Append(tmp.color.a.ToString("0.00")).Append(" auto=").Append(tmp.enableAutoSizing).Append(" min/max=").Append(tmp.fontSizeMin).Append("/").Append(tmp.fontSizeMax).Append(" align=").Append(tmp.alignment).Append(" rect=").Append(tmp.rectTransform.sizeDelta);
				}
				if (c is AutoLocal al)
				{
					sb.Append(" type=").Append(al.Type);
				}
				if (c is Renderer r)
				{
					sb.Append(" enabled=").Append(r.enabled);
				}
				if (c is Animator an && an.runtimeAnimatorController != null)
				{
					sb.Append(" controller=").Append(an.runtimeAnimatorController.name);
					foreach (AnimatorControllerParameter param in an.parameters)
					{
						sb.Append(" ").Append(param.name).Append("=").Append(param.type == AnimatorControllerParameterType.Bool ? an.GetBool(param.name).ToString() : param.type.ToString());
					}
					for (int l = 0; l < an.layerCount; l++)
					{
						sb.Append(" layer").Append(l).Append("state=").Append(an.GetCurrentAnimatorStateInfo(l).shortNameHash);
					}
					foreach (AnimationClip clip in an.runtimeAnimatorController.animationClips)
					{
						sb.Append(" clip:").Append(clip.name);
					}
				}
				sb.Append("]");
			}
			sb.AppendLine();
			foreach (Transform child in t)
			{
				Walk(child, p);
			}
		}
		Walk(root.transform, "");
		return sb.ToString();
	}

	private static IEnumerator Shot(string name)
	{
		yield return null;
		yield return new WaitForEndOfFrame();
		bool ok = RenderAll(Path.Combine(SelfTest.Folder, name + ".png"), out string cams);
		SelfTest.Line("SHOT " + name + " offscreen=" + ok + " cameras=" + cams);
	}

	/// <summary>Every screen camera in depth order into one texture (scene + UI camera, what the window shows).</summary>
	private static bool RenderAll(string path, out string cams)
	{
		int w = Mathf.Max(640, Screen.width);
		int h = Mathf.Max(360, Screen.height);
		List<Camera> list = Camera.allCameras.Where(c => c != null && c.enabled && c.targetTexture == null).OrderBy(c => c.depth).ToList();
		cams = string.Join(",", list.Select(c => c.name + "@" + c.depth));
		if (list.Count == 0)
		{
			return false;
		}
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		Texture2D tex = null;
		try
		{
			foreach (Camera c in list)
			{
				c.targetTexture = rt;
				try
				{
					c.Render();
				}
				finally
				{
					c.targetTexture = null;
				}
			}
			RenderTexture.active = rt;
			tex = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
			tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			tex.Apply();
			RenderTexture.active = null;
			File.WriteAllBytes(path, tex.EncodeToPNG());
			return true;
		}
		catch (Exception ex)
		{
			SelfTest.Line("WARN day end render failed: " + ex.Message);
			return false;
		}
		finally
		{
			RenderTexture.active = null;
			RenderTexture.ReleaseTemporary(rt);
			if (tex != null)
			{
				UnityEngine.Object.Destroy(tex);
			}
		}
	}

	private static IEnumerator Wait(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private static IEnumerator WaitUntil(Func<bool> done, float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end && !done())
		{
			yield return null;
		}
	}

	private static bool ReadyAtNight()
	{
		try
		{
			return NetChannel.IsAuthority && GameInfo.CurrentScene == SceneType.Kitchen && GameWorld != null && Has<SIsNightTime>() && !Has<SIsDayTime>() && !Has<SGameOver>() && !Has<SPracticeMode>() && Count<SDay>() == 1;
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

	private static int DestroyAll<T>() where T : struct, IComponentData
	{
		using EntityQuery q = GameWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
		int n = q.CalculateEntityCount();
		GameWorld.EntityManager.DestroyEntity(q);
		return n;
	}

	private static void RemoveAll<T>() where T : struct, IComponentData
	{
		using EntityQuery q = GameWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
		GameWorld.EntityManager.RemoveComponent<T>(q);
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

	private static string Warnings()
	{
		try
		{
			if (Count<SStartDayWarnings>() != 1)
			{
				return "warnings=none";
			}
			SStartDayWarnings w = Get<SStartDayWarnings>();
			return "warnings=" + string.Join(",", typeof(SStartDayWarnings).GetFields().Where(f => !f.IsStatic).Select(f => f.Name + ":" + f.GetValue(w)));
		}
		catch (Exception ex)
		{
			return "warnings=? " + ex.Message;
		}
	}

	/// <summary>Picks the first card of a pending card choice (it blocks the day start).</summary>
	private static void PickCards()
	{
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CUnlockSelectPopup>());
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				if (em.HasComponent<CUnlockSelectPopupResult>(e) || !em.HasComponent<CUnlockSelectPopupOption>(e))
				{
					continue;
				}
				DynamicBuffer<CUnlockSelectPopupOption> options = em.GetBuffer<CUnlockSelectPopupOption>(e);
				if (options.Length > 0)
				{
					em.AddComponentData(e, new CUnlockSelectPopupResult
					{
						Selection = options[0].Entity
					});
					SelfTest.Line("INFO picked a card (" + options.Length + " offered)");
				}
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO card pick failed: " + ex.Message);
		}
	}

	/// <summary>Closes vanilla popups (end-of-day, recipe cards) like a player would.</summary>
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
			yield return Wait(1.5f);
		}
	}
}
