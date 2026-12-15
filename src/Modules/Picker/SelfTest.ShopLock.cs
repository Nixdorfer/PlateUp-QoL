using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.FreeBuy;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Picker;

/// <summary>
/// Self-test of the locked night shop window (--apcn-selftest-shoplock, with --apcn-selftest-startrun: title -> HQ ->
/// new restaurant first): no Cancel / close (no button, a real Esc key and the controller's B do nothing), the window
/// reports itself to the host, the category sidebar (F6 categories; a category click while searching clears the
/// search), the hover card under a simulated mouse shows the game's appliance description, Ready closes the window and
/// spawns the letters, and the fallbacks: a window closed unexpectedly / a window that stops reporting counts as ready.
/// Then the host's "Finish now" with a fake second player that is not ready (FinishNowChecks).
/// </summary>
public partial class SelfTest
{
	private static bool ShopLockOnly => Environment.GetCommandLineArgs().Contains("--apcn-selftest-shoplock");

	private IEnumerator ShopLockRun()
	{
		Step("shop lock: pure rules", FreeBuyPureChecks);
		if (Environment.GetCommandLineArgs().Contains("--apcn-selftest-startrun"))
		{
			yield return StartRun();
		}
		float deadline = Time.realtimeSinceStartup + 600f;
		while (Time.realtimeSinceStartup < deadline && !InRestaurant(out _))
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(5f);
		ApplianceRegistry.Build();
		if (!NativeMenu.IsBuilt)
		{
			NativeMenu.Build();
		}
		if (!InRestaurant(out var em))
		{
			Skip("shop lock", "no restaurant (host / single player) reached");
			yield break;
		}
		NightShopMode originalMode = NativeMenu.NightShop;
		Locale originalLocale = Localisation.CurrentLocale;
		try
		{
			NativeMenu.SetNightShop(NightShopMode.FreePurchase);
			yield return ClosePopupsAndWait();
			FreeBuyNet.TestReset();
			yield return null;
			if (!InRestaurant(out em))
			{
				yield break;
			}
			int day = FreeBuyShop.DayOf(em);
			Info("shop lock: day " + day + ", locale " + Localisation.CurrentLocale + ", app focused " + Application.isFocused);
			// 1) The window: locked, reporting, sidebar, hover, Ready.
			FreeBuyNet.TestStart(day);
			yield return WaitShopWindow("lock", 20f);
			FreeBuySession session = FreeBuyNet.Session;
			FreeBuyWindow window = FreeBuyWindow.Instance;
			if (session == null || window == null || !FreeBuyWindow.IsOpen || session.Catalog.Count == 0)
			{
				yield break;
			}
			int machine = FreeBuyNet.LocalMachine;
			yield return new WaitForSecondsRealtime(0.5f);
			Check("shop lock: the window reports itself to the host (heartbeat)", session.HasShown(machine) && FreeBuyWindow.ShownReports > 0 && session.Lost.Count == 0, "reports " + FreeBuyWindow.ShownReports + ", lost " + session.Lost.Count);
			yield return LockChecks(session, window, machine);
			yield return SidebarChecks(window);
			yield return HoverChecks(window);
			yield return ReadyCloses(session, window);
			// 2) A window closed unexpectedly counts as ready (single player: the shop finishes).
			yield return UnexpectedClose(day);
			// 3) A window that stops reporting counts as ready after LostTimeout.
			yield return SilentWindow(day);
			// 4) The host's "Finish now" while another (fake) player is not ready.
			yield return FinishNowChecks(day);
		}
		finally
		{
			FreeBuyNet.TestExtraMachines.Clear();
			SetLocale(originalLocale);
			NativeMenu.SetNightShop(originalMode);
			FreeBuyShop.TestMode = null;
			Info("shop lock: option restored to " + NativeMenu.NightShop);
		}
	}

	private IEnumerator WaitShopWindow(string tag, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while ((FreeBuyNet.Session == null || FreeBuyNet.Session.Catalog.Count == 0 || !FreeBuyWindow.IsOpen) && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopupsAndWait();
			yield return null;
		}
		FreeBuySession session = FreeBuyNet.Session;
		if (session != null && session.Blocked && InRestaurant(out var em))
		{
			Info("shop lock " + tag + ": still blocked by " + FreeBuyNet.BlockReason + ": " + DescribeBlockers(em));
		}
		Check("shop lock " + tag + ": session with a catalog, the window opened by itself", session != null && session.Open && session.Catalog.Count > 0 && FreeBuyWindow.IsOpen && FreeBuyWindow.Instance != null && FreeBuyWindow.Instance.RootObject.activeSelf, (session == null) ? "no session" : ("catalog " + session.Catalog.Count + ", blocked " + session.Blocked + ", window " + FreeBuyWindow.IsOpen));
	}

	/// <summary>No Cancel / close button; a real Esc key and the controller's B leave the window open, the player not ready.</summary>
	private IEnumerator LockChecks(FreeBuySession session, FreeBuyWindow window, int machine)
	{
		List<string> texts = window.RootObject.GetComponentsInChildren<Text>(includeInactive: true).Select((Text t) => t.text ?? "").ToList();
		string[] closeWords = new string[6] { "×", "Cancel", "取消", "Abbrechen", "Close", "Schließen" };
		List<string> found = texts.Where((string t) => closeWords.Contains(t.Trim())).ToList();
		Check("shop lock: no Cancel / close button in the window", !window.HasCloseControls && found.Count == 0 && session.Cart.IsEmpty, string.Join(", ", found.ToArray()));
		Check("shop lock: the Ready button is the only bottom button", window.RootObject.transform.Find("Window/Ready") != null && window.RootObject.transform.Find("Window/Cancel") == null);
		// A real Esc key press through the Input System (as the keyboard delivers it).
		bool queued = QueueKey("Escape");
		bool seen = false;
		for (int i = 0; i < 5; i++)
		{
			yield return null;
			seen |= UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.isPressed;
		}
		QueueKey(null);
		for (int i = 0; i < 5; i++)
		{
			yield return null;
		}
		bool stays = FreeBuyWindow.IsOpen && window.RootObject.activeSelf && session.Open && !session.Done && !session.Ready.Contains(machine) && !session.Lost.Contains(machine);
		if (seen)
		{
			Check("shop lock: a real Esc key does not close the window (nor makes the player ready)", stays, "open " + FreeBuyWindow.IsOpen + ", ready " + session.Ready.Contains(machine) + ", lost " + session.Lost.Contains(machine));
		}
		else
		{
			Check("shop lock: Esc (not delivered: the game window has no focus) leaves the window open", stays);
			Skip("shop lock: a real Esc key reaches the game", "queued " + queued + ", app focused " + Application.isFocused);
		}
		// The controller's B (menu back).
		Controllers.InputState idle = default(Controllers.InputState);
		InputBlocker.Instance.TakeInput(PadPlayer, idle);
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.MenuCancel = Controllers.ButtonState.Consumed;
		});
		yield return null;
		Check("shop lock: the controller's B does not close the window", FreeBuyWindow.IsOpen && window.RootObject.activeSelf && session.Open && !session.Done);
		// The game's own input stays blocked (Esc cannot reach the pause menu).
		Check("shop lock: game input blocked while open", InputBlocker.Instance.TakeInput(0, default(Controllers.InputState)) == Controllers.InputConsumerState.Terminated);
		window.TestRefresh();
		Check("shop lock: the controls hint no longer offers B close", !window.StatusText.Contains("B close") && !window.StatusText.Contains("B 关闭"), window.StatusText.Replace("\n", " / "));
	}

	private static List<FreeBuyWindow.Cell> VisibleShopCells(FreeBuyWindow window)
	{
		return window.Cells.Where((FreeBuyWindow.Cell c) => c.Root != null && c.Root.activeSelf).ToList();
	}

	/// <summary>The F6 categories filter the grid; a category click while searching clears the search and opens the category.</summary>
	private IEnumerator SidebarChecks(FreeBuyWindow window)
	{
		List<FreeBuyWindow.SideItem> items = window.SideItems.ToList();
		Info("shop lock sidebar: " + string.Join(" | ", items.Where((FreeBuyWindow.SideItem i) => i.Button.gameObject.activeSelf).Select((FreeBuyWindow.SideItem i) => i.Key + "=" + i.Count).ToArray()));
		List<string> f6 = new List<string> { PickerCategories.All, PickerCategories.Favourites };
		f6.AddRange(PickerCategories.Build(includeAllAndFavourites: false).Select((SidebarCategory c) => c.Key));
		// Batch 3 E1: the renovation shop's wallpaper / floor categories follow (hidden while empty).
		f6.Add(FreeBuyShop.WallpaperCategory);
		f6.Add(FreeBuyShop.FloorCategory);
		Check("shop lock sidebar: the F6 categories (All, Favourites, Ingredients, ...) in F6 order", items.Select((FreeBuyWindow.SideItem i) => i.Key).SequenceEqual(f6), string.Join(",", items.Select((FreeBuyWindow.SideItem i) => i.Key).ToArray()));
		Check("shop lock sidebar: All is selected and shows every blueprint", window.SelectedCategory == PickerCategories.All && VisibleShopCells(window).Count == window.Cells.Count && items[0].Count == window.Cells.Count);
		Check("shop lock sidebar: empty categories are hidden, the counts add up", items.All((FreeBuyWindow.SideItem i) => i.Key == PickerCategories.All || i.Button.gameObject.activeSelf == i.Count > 0) && items.Where((FreeBuyWindow.SideItem i) => i.Key != PickerCategories.All && i.Key != PickerCategories.Favourites).Sum((FreeBuyWindow.SideItem i) => i.Count) == window.Cells.Count);
		List<FreeBuyWindow.SideItem> real = items.Where((FreeBuyWindow.SideItem i) => i.Key != PickerCategories.All && i.Key != PickerCategories.Favourites && i.Count > 0).OrderBy((FreeBuyWindow.SideItem i) => i.Count).ToList();
		if (real.Count < 2)
		{
			Skip("shop lock sidebar: category filter", "fewer than two categories tonight (" + real.Count + ")");
			yield break;
		}
		FreeBuyWindow.SideItem k = real[0];
		window.TestSelectCategory(k.Key);
		yield return null;
		List<FreeBuyWindow.Cell> visible = VisibleShopCells(window);
		Check("shop lock sidebar: clicking " + k.Key + " shows only its blueprints", window.SelectedCategory == k.Key && visible.Count == k.Count && visible.All((FreeBuyWindow.Cell c) => c.Item.CategoryKey == k.Key), visible.Count + " visible of " + k.Count + ": " + string.Join(", ", visible.Select((FreeBuyWindow.Cell c) => c.Item.Name + "[" + c.Item.CategoryKey + "]").ToArray()));
		window.TestRenderPictures();
		yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shoplock_sidebar_" + k.Key.Replace(":", "_"));
		// Search for a blueprint of another category: the search spans every category.
		FreeBuyWindow.SideItem l = real[real.Count - 1];
		FreeBuyWindow.Cell other = window.Cells.First((FreeBuyWindow.Cell c) => c.Item.CategoryKey == l.Key);
		window.TestSearch(other.Item.Name);
		yield return null;
		bool muted = window.SideItems.Where((FreeBuyWindow.SideItem i) => i.Key != PickerCategories.All && i.Button.gameObject.activeSelf).All((FreeBuyWindow.SideItem i) => i.Text.color.a < 0.5f && i.Button.interactable);
		Check("shop lock sidebar: a search spans every category (All highlighted, the others muted but clickable)", window.SelectedCategory == PickerCategories.All && other.Root.activeSelf && muted, "selected " + window.SelectedCategory + ", \"" + other.Item.Name + "\" visible " + other.Root.activeSelf + ", muted " + muted);
		yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shoplock_sidebar_search");
		// Clicking a (muted) category while searching clears the search and opens it.
		window.TestSelectCategory(l.Key);
		yield return null;
		visible = VisibleShopCells(window);
		Check("shop lock sidebar: clicking a category while searching clears the search and opens the category", window.SearchText == "" && window.SelectedCategory == l.Key && visible.Count == l.Count && visible.All((FreeBuyWindow.Cell c) => c.Item.CategoryKey == l.Key) && other.Root.activeSelf, "search \"" + window.SearchText + "\", selected " + window.SelectedCategory + ", " + visible.Count + " visible of " + l.Count);
		window.TestSelectCategory(PickerCategories.All);
		yield return null;
		Check("shop lock sidebar: All shows everything again", VisibleShopCells(window).Count == window.Cells.Count);
	}

	/// <summary>The pointer resting on a blueprint (a simulated Input System mouse) shows the game's appliance description.</summary>
	private IEnumerator HoverChecks(FreeBuyWindow window)
	{
		foreach ((Locale locale, string tag) in new (Locale, string)[2]
		{
			(Locale.ChineseSimplified, "zh"),
			(Locale.English, "en")
		})
		{
			SetLocale(locale);
			// The window rebuilds itself for the new language on its next frame.
			for (int i = 0; i < 3; i++)
			{
				yield return null;
			}
			window.TestRefresh();
			window.TestRenderPictures();
			FreeBuyWindow.Cell cell = VisibleShopCells(window).Skip(Math.Min(1, VisibleShopCells(window).Count - 1)).FirstOrDefault((FreeBuyWindow.Cell c) => !string.IsNullOrWhiteSpace(c.Item.Appliance?.Description)) ?? VisibleShopCells(window).FirstOrDefault((FreeBuyWindow.Cell c) => !string.IsNullOrWhiteSpace(c.Item.Appliance?.Description));
			if (cell == null)
			{
				Skip("shop lock hover (" + tag + ")", "no blueprint with a description tonight");
				continue;
			}
			string description = cell.Item.Appliance.Description;
			Vector2 point = window.CellScreenCentre(cell.Id);
			window.TestPointer = null;
			bool queued = QueueMouseScreen(point);
			for (int i = 0; i < 4; i++)
			{
				yield return null;
			}
			Vector2 mouse = UnityEngine.InputSystem.Mouse.current?.position.ReadValue() ?? Vector2.zero;
			bool realMouse = window.HoverId == cell.Id;
			if (!realMouse)
			{
				Skip("shop lock hover (" + tag + "): the simulated Input System mouse reaches the window", "queued " + queued + ", mouse at " + mouse + " vs cell " + point + ", app focused " + Application.isFocused + "; using the window's test pointer");
				window.TestPointer = point;
				yield return null;
				yield return null;
			}
			else
			{
				Check("shop lock hover (" + tag + "): a simulated mouse over a blueprint shows its hover card", true, "mouse " + mouse + ", cell " + point);
			}
			List<DetailRow> rows = FreeBuyWindow.HoverRows(cell.Item, FreeBuyNet.State?.RandomPrices ?? false);
			string expected = RichText.Compose(rows, window.HoverUsesTextMeshPro, L10n.IsChinese);
			string shown = window.HoverText;
			Info("shop lock hover (" + tag + "): " + cell.Item.Name + ": " + shown.Replace("\n", " / "));
			Check("shop lock hover (" + tag + "): the card shows the game's description of the hovered blueprint", window.HoverId == cell.Id && shown == expected && rows.Any((DetailRow r) => r.Kind == DetailKind.Description && r.Body == description) && rows.Any((DetailRow r) => r.Kind == DetailKind.Title), "hover " + window.HoverId + " vs " + cell.Id + ", description \"" + description + "\"");
			Check("shop lock hover (" + tag + "): with tonight's letter price, not the F6 spawn price", rows.Count((DetailRow r) => r.Kind == DetailKind.Price) == 1 && shown.Contains(ApplianceDetails.FormatPrice(cell.Item.Price)));
			yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shoplock_hover_" + tag);
			// Pointer away from the grid: the card hides.
			if (realMouse)
			{
				QueueMouseScreen(new Vector2(3f, 3f));
			}
			else
			{
				window.TestPointer = new Vector2(3f, 3f);
			}
			for (int i = 0; i < 4; i++)
			{
				yield return null;
			}
			Check("shop lock hover (" + tag + "): the card hides when the pointer leaves the blueprints", window.HoverText == "" && window.HoverId == 0);
			window.TestPointer = null;
		}
		yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shoplock_en");
	}

	/// <summary>Everyone (1/1) Ready: the window closes and the cart's letters spawn.</summary>
	private IEnumerator ReadyCloses(FreeBuySession session, FreeBuyWindow window)
	{
		List<FreeBuyWindow.Cell> visible = VisibleShopCells(window);
		int a = visible[0].Id;
		int b = visible[Math.Min(1, visible.Count - 1)].Id;
		window.TestClickAdd(a);
		window.TestClickAdd(b);
		yield return null;
		window.TestRefresh();
		List<int> expected = session.Cart.Expand();
		Check("shop lock: the cart holds the clicked blueprints", expected.Count == 2, string.Join(",", expected.Select((int i) => i.ToString()).ToArray()));
		window.TestRenderPictures();
		yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shoplock_cart");
		int finished = FreeBuyNet.Finished;
		window.TestToggleReady();
		float until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
		Check("shop lock: Ready (1/1) closes the window for everyone", session.Done && !session.Open && !FreeBuyWindow.IsOpen && FreeBuyNet.Finished == finished + 1, "done " + session.Done + ", window " + FreeBuyWindow.IsOpen);
		Check("shop lock: ... and generates the cart's letters", session.Spawned == expected.Count && FreeBuyShop.LastIds.SequenceEqual(expected), session.Spawned + " letters, cart " + expected.Count);
		yield return LetterChecks("shoplock");
	}

	/// <summary>The window is hidden by something else: this machine counts as ready, the (single-player) shop finishes.</summary>
	private IEnumerator UnexpectedClose(int day)
	{
		FreeBuyNet.TestStart(day);
		yield return WaitShopWindow("unexpected", 20f);
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		if (session == null || window == null || !FreeBuyWindow.IsOpen)
		{
			yield break;
		}
		yield return new WaitForSecondsRealtime(0.3f);
		window.TestClickAdd(session.Catalog[0]);
		yield return null;
		int lostBefore = FreeBuyWindow.LostReports;
		int finished = FreeBuyNet.Finished;
		window.TestHideUnexpectedly();
		float until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("shop lock unexpected: a window closed unexpectedly reports itself lost", FreeBuyWindow.LostReports == lostBefore + 1 && !FreeBuyWindow.IsOpen, "reports " + lostBefore + " -> " + FreeBuyWindow.LostReports);
		Check("shop lock unexpected: ... and counts as ready (single player: the shop finishes with the cart)", session.Lost.Contains(FreeBuyNet.LocalMachine) && session.Done && session.Spawned == 1 && FreeBuyNet.Finished == finished + 1, "lost " + session.Lost.Count + ", done " + session.Done + ", spawned " + session.Spawned + " (" + session.LastLostReason + ")");
	}

	/// <summary>A window that stops reporting (its Update no longer runs) counts as ready after LostTimeout.</summary>
	private IEnumerator SilentWindow(int day)
	{
		FreeBuyNet.TestStart(day);
		yield return WaitShopWindow("silent", 20f);
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		if (session == null || window == null || !FreeBuyWindow.IsOpen)
		{
			yield break;
		}
		yield return new WaitForSecondsRealtime(0.3f);
		Check("shop lock silent: the window reported itself", session.HasShown(FreeBuyNet.LocalMachine));
		float stopped = Time.realtimeSinceStartup;
		window.enabled = false;
		float until = stopped + FreeBuySession.LostTimeout + 8f;
		bool earlyLost = false;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			earlyLost |= session.Lost.Count > 0 && Time.realtimeSinceStartup - stopped < FreeBuySession.LostTimeout - 1f;
			yield return null;
		}
		float took = Time.realtimeSinceStartup - stopped;
		window.enabled = true;
		yield return null;
		yield return null;
		Check("shop lock silent: no report for LostTimeout -> counts as ready, the shop finishes (empty cart: no letters)", session.Done && session.Lost.Contains(FreeBuyNet.LocalMachine) && session.Spawned == 0 && !earlyLost && session.LastLostReason.Contains("no report"), "done " + session.Done + " after " + took.ToString("0.0") + " s (" + session.LastLostReason + ")");
		Check("shop lock silent: the window closes once the shop is done", !FreeBuyWindow.IsOpen);
	}

	/// <summary>A fake second machine (never a real InputSourceIdentifier of this test).</summary>
	private const int FakeShopMachine = 7770001;

	/// <summary>Frames during which the fake machine's window "heartbeats" (so it stays a not-ready, shown player).</summary>
	private static IEnumerator FakeShopFrames(FreeBuySession session, int frames)
	{
		for (int i = 0; i < frames; i++)
		{
			if (session.Open && !session.Done)
			{
				FreeBuyNet.Send(FreeBuyOps.Shown, FakeShopMachine, session.Id);
			}
			yield return null;
		}
	}

	private static IEnumerator FakeShopSeconds(FreeBuySession session, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < until)
		{
			yield return FakeShopFrames(session, 1);
		}
	}

	/// <summary>
	/// The host's "Finish now" (user decision: an idle player must not hold everyone in the shop): hidden alone; with a
	/// fake second machine that never readies the host sees it with the not-ready count; that machine's FinishNow request
	/// through the host's channel handler is ignored; a pointer click arms it (confirmation names who is not ready), the
	/// arming expires, a second click within the time ends the shop for everyone and spawns the cart's letters.
	/// </summary>
	private IEnumerator FinishNowChecks(int day)
	{
		FreeBuyNet.TestExtraMachines.Clear();
		SetLocale(Locale.ChineseSimplified);
		FreeBuyNet.TestStart(day);
		yield return WaitShopWindow("finish", 20f);
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		if (session == null || window == null || !FreeBuyWindow.IsOpen)
		{
			yield break;
		}
		for (int i = 0; i < 3; i++)
		{
			yield return null;
		}
		window.TestRefresh();
		int machine = FreeBuyNet.LocalMachine;
		Check("shop finish: single player: no Finish now button (Ready ends it)", !window.FinishShown && session.Present.Count == 1);
		FreeBuyNet.TestExtraMachines.Add(FakeShopMachine);
		yield return FakeShopFrames(session, 3);
		Check("shop finish: the fake second player is in the session (window shown)", session.Present.Contains(FakeShopMachine) && session.HasShown(FakeShopMachine) && session.Present.Count == 2, string.Join(",", session.Present.Select((int m) => m.ToString()).ToArray()));
		List<FreeBuyWindow.Cell> visible = VisibleShopCells(window);
		window.TestClickAdd(visible[0].Id);
		window.TestClickAdd(visible[0].Id);
		window.TestClickAdd(visible[visible.Count - 1].Id);
		yield return FakeShopFrames(session, 2);
		window.TestToggleReady();
		yield return FakeShopFrames(session, 3);
		window.TestRefresh();
		List<int> expected = session.Cart.Expand();
		Check("shop finish: host ready, the other player not -> the shop stays open (1/2)", session.Ready.Contains(machine) && !session.Ready.Contains(FakeShopMachine) && !session.Lost.Contains(FakeShopMachine) && session.Open && !session.Done && FreeBuyWindow.IsOpen && expected.Count == 3, "ready " + string.Join(",", session.Ready.Select((int m) => m.ToString()).ToArray()) + ", cart " + expected.Count);
		string idle = FreeBuyText.F(FreeBuyLabels.FinishNowButton(armed: false), 1);
		Check("shop finish: the host sees Finish now with the not-ready count", window.FinishShown && window.FinishButton.interactable && window.FinishLabel == idle, "\"" + window.FinishLabel + "\" vs \"" + idle + "\"");
		// The other player asks for it over the channel: the host's handler ignores it.
		int finished = FreeBuyNet.Finished;
		int byHost = FreeBuyNet.FinishedByHost;
		string reply = FreeBuyNet.HostExecute(new PickerRequest
		{
			Op = FreeBuyOps.FinishNow,
			RequestId = "selftest-finish",
			Id = FakeShopMachine,
			Count = session.Id
		});
		yield return FakeShopFrames(session, 5);
		Check("shop finish: a client's FinishNow request is ignored by the host", session.Open && !session.Done && !session.FinishRequested && FreeBuyWindow.IsOpen && FreeBuyNet.Finished == finished && FreeBuyState.TryDecode(reply, out var replyState) && replyState.Open && !replyState.Done, "open " + session.Open + ", requested " + session.FinishRequested);
		// First click: only arms (the confirmation names who is not ready).
		bool clicked = window.TestPointerClickFinish();
		yield return FakeShopFrames(session, 3);
		string armed = FreeBuyText.T(FreeBuyLabels.FinishNowButton(armed: true));
		Check("shop finish: the first click (pointer) only asks for confirmation", clicked && session.Open && !session.Done && !session.FinishRequested && window.FinishLabel == armed && window.StatusText.Contains(FreeBuyText.T("Player")), "clicked " + clicked + ", label \"" + window.FinishLabel + "\", status \"" + window.StatusText.Replace("\n", " / ") + "\"");
		window.TestRenderPictures();
		yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shopfinish_confirm_zh");
		// The confirmation expires: the label returns, the next click arms again.
		yield return FakeShopSeconds(session, FinishNowConfirm.Seconds + 0.6f);
		Check("shop finish: the confirmation expires", window.FinishLabel == idle && session.Open && !session.FinishRequested, "\"" + window.FinishLabel + "\"");
		window.TestPointerClickFinish();
		yield return FakeShopFrames(session, 3);
		Check("shop finish: a click after the expiry arms again (no finish)", session.Open && !session.FinishRequested && window.FinishLabel == armed);
		// Confirm.
		bool confirmed = window.TestPointerClickFinish();
		float until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
		Check("shop finish: the second click ends the shop for everyone (the other player still not ready)", confirmed && session.Done && !session.Open && session.EndedByHost && !session.Ready.Contains(FakeShopMachine) && !session.Lost.Contains(FakeShopMachine) && FreeBuyNet.Finished == finished + 1 && FreeBuyNet.FinishedByHost == byHost + 1, "done " + session.Done + ", ended by host " + session.EndedByHost);
		Check("shop finish: every window closes (state Done, ended by the host)", !FreeBuyWindow.IsOpen && FreeBuyNet.State != null && FreeBuyNet.State.Done && FreeBuyNet.State.EndedByHost);
		Check("shop finish: ... and generates the cart's letters (same as all ready)", session.Spawned == expected.Count && FreeBuyShop.LastIds.SequenceEqual(expected), session.Spawned + " letters, cart " + expected.Count);
		yield return LetterChecks("shopfinish");
		FreeBuyNet.TestExtraMachines.Clear();
	}

	/// <summary>Moves the Input System mouse to a screen point (pixels), as a real mouse move.</summary>
	private static bool QueueMouseScreen(Vector2 screen)
	{
		try
		{
			UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
			if (mouse == null)
			{
				return false;
			}
			UnityEngine.InputSystem.LowLevel.MouseState state = new UnityEngine.InputSystem.LowLevel.MouseState
			{
				position = screen
			};
			UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, state);
			return true;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] self-test: queue mouse failed: " + ex.Message);
			return false;
		}
	}
}
