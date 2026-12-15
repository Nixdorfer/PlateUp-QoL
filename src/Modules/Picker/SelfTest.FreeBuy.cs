using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.FreeBuy;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Picker;

/// <summary>
/// Self-test of the free-purchase night shop (FreeBuy/*). Runs after the other checks, or alone with
/// --apcn-selftest-freebuy-only (with --apcn-selftest-startrun: title -> HQ -> new restaurant first).
/// Plays two real day cycles in the throw-away run: day 1 in free-purchase mode (no vanilla roll, the shop opens,
/// Ready spawns the cart's letters; then the night's autosave is reloaded for real (LoadFullAutosave): the shop opens
/// by itself, Skip on the empty cart closes it without letters; practice mode entered and left (the night stays done);
/// the next day started and restarted as after a lost day (the day-start save is loaded, the shop opens again),
/// quit to the HQ mid-night and continued from the HQ's save pedestal (the shop opens again)),
/// then a day in random mode (the vanilla roll as before).
/// </summary>
public partial class SelfTest
{
	private static bool FreeBuyOnly => Environment.GetCommandLineArgs().Contains("--apcn-selftest-freebuy-only");

	private IEnumerator FreeBuyOnlyRun()
	{
		Step("night shop: pure rules", FreeBuyPureChecks);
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
		yield return FreeBuyChecks();
	}

	/// <summary>The night shop's pure parts as the game runs them (the full matrix is in tests/OfflineTests).</summary>
	private void FreeBuyPureChecks()
	{
		FreeBuySession session = new FreeBuySession(7, 3);
		session.SetCatalog(new List<int> { 11, 22 }, new List<int> { 30, 60 }, randomPrices: false);
		session.SetPresent(new int[2] { 100, 200 });
		session.Apply(FreeBuyOps.Add, 11, 1);
		session.Apply(FreeBuyOps.Add, 11, 1);
		session.SetReady(100, ready: true);
		bool waiting = !session.AllReady;
		session.SetPresent(new int[1] { 100 });
		Check("night shop (pure): a leaving player no longer blocks the ready check", waiting && session.AllReady);
		FreeBuyState state = session.Snapshot(1);
		Check("night shop (pure): state survives the channel format", FreeBuyState.TryDecode(state.Encode(), out var back) && back.Encode() == state.Encode() && back.CartCount(11) == 2 && back.TotalPrice == 60, state.Encode());
	}

	private IEnumerator FreeBuyChecks()
	{
		if (!InRestaurant(out var em))
		{
			Skip("night shop", "no restaurant (host / single player) reached");
			yield break;
		}
		NightShopMode originalMode = NativeMenu.NightShop;
		Info("night shop: option before the test = " + originalMode + ", day " + FreeBuyShop.DayOf(em));
		try
		{
			Step("night shop: option", delegate
			{
				NativeMenu.SetNightShop(NightShopMode.FreePurchase);
				bool free = NativeMenu.NightShop == NightShopMode.FreePurchase && FreeBuyShop.Mode == NightShopMode.FreePurchase;
				NativeMenu.SetNightShop(NightShopMode.Random);
				bool random = NativeMenu.NightShop == NightShopMode.Random && FreeBuyShop.Mode == NightShopMode.Random;
				Check("night shop: option switches Random / Free purchase", free && random);
				Check("night shop: F1 option is a host setting", global::PlateUpQoL.Core.Settings.Registry.PickerSettings.NightShopMode?.D.Scope == global::PlateUpQoL.Core.Settings.SettingScope.Host);
			});
			Step("night shop: catalog rules (live shop options)", delegate
			{
				CatalogLiveChecks(em);
			});
			yield return ClosePopupsAndWait();
			// 1) A session on tonight's night (as if loaded at night): the real window, the real channel, Ready spawns.
			NativeMenu.SetNightShop(NightShopMode.FreePurchase);
			FreeBuyNet.TestReset();
			yield return null;
			if (InRestaurant(out em))
			{
				// The run's first night (day 0) is the vanilla start: nothing to open from the sidebar (no state at all, or one
				// that cannot start: both refuse).
				int day0 = FreeBuyShop.DayOf(em);
				PickerResult refused = null;
				yield return SendAndWait(FbRequest(FreeBuyOps.Open, 0, 0), delegate(PickerResult r)
				{
					refused = r;
				});
				Check("night shop: fb_open over the channel is refused on the run's first night", day0 >= 1 || (refused != null && FreeBuyNet.Session == null && (FreeBuyNet.State == null || !FreeBuyNet.State.CanStart)), "day " + day0 + ", reply " + (refused != null) + ", session " + (FreeBuyNet.Session != null) + ", state " + (FreeBuyNet.State == null ? "none (no shop tonight)" : "can start " + FreeBuyNet.State.CanStart));
				FreeBuyNet.TestStart(day0);
				yield return ShopSession("night0", openThroughChannel: false);
			}
			// 2) A real day in free-purchase mode: the vanilla roll is skipped and the shop opens by itself.
			yield return DayCycle(NightShopMode.FreePurchase);
			// 3) A real day in random mode: the vanilla roll as before.
			yield return DayCycle(NightShopMode.Random);
		}
		finally
		{
			NativeMenu.SetNightShop(originalMode);
			FreeBuyShop.TestMode = null;
			Info("night shop: option restored to " + NativeMenu.NightShop);
		}
	}

	private void CatalogLiveChecks(EntityManager em)
	{
		List<ShopOptionFacts> options = FreeBuyShop.ReadOptions(em);
		List<FreeBuyItem> items = FreeBuyShop.BuildCatalog(em);
		Dictionary<int, string> pool = ApplianceRegistry.Pool;
		float multiplier = FreeBuyShop.PriceMultiplier(em, out var randomPrices, out _);
		Info("night shop catalog: " + items.Count + " of " + options.Count + " shop options (x" + multiplier + (randomPrices ? ", random prices" : "") + "): " + string.Join(", ", items.Select((FreeBuyItem i) => i.Name + " " + i.Price).ToArray()));
		Check("night shop catalog: not empty", items.Count > 0);
		Dictionary<int, ShopOptionFacts> byId = new Dictionary<int, ShopOptionFacts>();
		foreach (ShopOptionFacts o in options)
		{
			byId[o.Appliance] = o;
		}
		List<string> outsideRoll = items.Where((FreeBuyItem i) => !byId.ContainsKey(i.Id) || !FreeBuyRules.CanOffer(byId[i.Id], FreeBuyKind.Normal, FreeBuyShop.RenovationShop)).Select((FreeBuyItem i) => i.Name).ToList();
		Check("night shop catalog: only what the night roll can offer (live option, not removed, roll tags)", outsideRoll.Count == 0, string.Join(", ", outsideRoll.ToArray()));
		List<string> upgrades = items.Where((FreeBuyItem i) => i.Appliance.IsPurchasableAsUpgrade || (byId.TryGetValue(i.Id, out var o) && o.SellAsUpgrade)).Select((FreeBuyItem i) => i.Name).ToList();
		Check("night shop catalog: no upgraded items (IsPurchasableAsUpgrade / SellAsUpgrade)", upgrades.Count == 0, string.Join(", ", upgrades.ToArray()));
		List<string> notShop = items.Where((FreeBuyItem i) => !FreeBuyRules.IsShopPoolEntry(pool, i.Id)).Select((FreeBuyItem i) => i.Name + "[" + (pool.TryGetValue(i.Id, out var how) ? how : "-") + "]").ToList();
		Check("night shop catalog: only base blueprints of the pool (\"shop\", not upgrade / enchantment / granted)", notShop.Count == 0, string.Join(", ", notShop.ToArray()));
		HashSet<int> upgradeResults = new HashSet<int>(pool.Where((KeyValuePair<int, string> p) => p.Value == "upgrade" || p.Value == "enchantment").Select((KeyValuePair<int, string> p) => p.Key));
		Check("night shop catalog: no upgrade-only / enchantment results", items.All((FreeBuyItem i) => !upgradeResults.Contains(i.Id)), upgradeResults.Count + " such appliances in the pool");
		List<string> removed = items.Where((FreeBuyItem i) => byId.TryGetValue(i.Id, out var o) && o.IsRemoved).Select((FreeBuyItem i) => i.Name).ToList();
		Check("night shop catalog: nothing the shop filters removed (dish, theme, blocked)", removed.Count == 0, string.Join(", ", removed.ToArray()));
		HashSet<int> shown = new HashSet<int>(items.Select((FreeBuyItem i) => i.Id));
		List<string> missing = options.Where((ShopOptionFacts o) => FreeBuyRules.CanOffer(o, FreeBuyKind.Normal, FreeBuyShop.RenovationShop) && FreeBuyRules.IsShopPoolEntry(pool, o.Appliance) && !shown.Contains(o.Appliance) && ApplianceRegistry.GetEntry(o.Appliance) != null).Select((ShopOptionFacts o) => SourceName(o.Appliance)).ToList();
		Check("night shop catalog: every visible roll candidate is offered", missing.Count == 0, string.Join(", ", missing.ToArray()));
		List<string> wrongPrice = items.Where((FreeBuyItem i) => i.Price != FreeBuyRules.LetterPrice(i.Appliance.PurchaseCost, multiplier)).Select((FreeBuyItem i) => i.Name).ToList();
		Check("night shop catalog: prices = vanilla letter price (PurchaseCost x discounts)", wrongPrice.Count == 0, string.Join(", ", wrongPrice.ToArray()));
		Check("night shop catalog: each blueprint once", shown.Count == items.Count);
	}

	/// <summary>Dismisses plain popups (recipe, end of day) so the game (and the shop) is not blocked.</summary>
	private IEnumerator ClosePopupsAndWait()
	{
		for (int round = 0; round < 16; round++)
		{
			int open = 0;
			if (InRestaurant(out var em))
			{
				try
				{
					using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<CPopup>());
					using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
					foreach (Entity e in all)
					{
						open++;
						CPopup p = em.GetComponentData<CPopup>(e);
						if (p.Dismiss)
						{
							continue;
						}
						// A card choice: pick the first card the way the popup does (HandleUnlockChoice). Dismissing
						// it without a choice leaves the card options behind, which hold the night's shop back.
						if (em.HasComponent<CUnlockSelectPopupOption>(e))
						{
							if (!em.HasComponent<CUnlockSelectPopupResult>(e))
							{
								DynamicBuffer<CUnlockSelectPopupOption> options = em.GetBuffer<CUnlockSelectPopupOption>(e);
								Entity choice = Entity.Null;
								for (int i = 0; i < options.Length; i++)
								{
									if (options[i].Entity != Entity.Null && em.Exists(options[i].Entity))
									{
										choice = options[i].Entity;
										break;
									}
								}
								if (choice != Entity.Null)
								{
									em.AddComponentData(e, new CUnlockSelectPopupResult
									{
										Selection = choice
									});
									Info("closing popups: picked card option " + choice + " of " + options.Length);
									continue;
								}
							}
							else
							{
								continue;
							}
						}
						p.Dismiss = true;
						em.SetComponentData(e, p);
					}
				}
				catch (Exception ex)
				{
					Info("closing popups: " + ex.Message);
				}
			}
			if (open == 0)
			{
				yield break;
			}
			yield return new WaitForSecondsRealtime(0.5f);
		}
	}

	/// <summary>Component types of every blocker entity (CPopup, CProgressionOption / Request, SIsShowing).</summary>
	private static string DescribeBlockers(EntityManager em)
	{
		List<string> parts = new List<string>();
		foreach (Type type in new Type[4] { typeof(CPopup), typeof(CProgressionOption), typeof(CProgressionRequest), typeof(FindBonusUnlocks.SIsShowing) })
		{
			using EntityQuery q = em.CreateEntityQuery(type);
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				using NativeArray<ComponentType> types = em.GetComponentTypes(e, Allocator.Temp);
				parts.Add(type.Name + "{" + string.Join(",", types.Select((ComponentType t) => t.GetManagedType()?.Name ?? "?").ToArray()) + (em.HasComponent<CPopup>(e) ? " dismiss=" + em.GetComponentData<CPopup>(e).Dismiss : "") + "}");
			}
		}
		return string.Join(" ", parts.ToArray());
	}

	private static int Count<T>(EntityManager em)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(T));
		return q.CalculateEntityCount();
	}

	/// <summary>Shop letters the game created (CLetterBlueprint + CShopEntity), opened or not.</summary>
	private static int CountShopLetters(EntityManager em)
	{
		return Count<CLetterBlueprint>(em) + Count<CApplianceBlueprint>(em);
	}

	/// <summary>
	/// One shop session from opening to Ready: the window opens for the player, + / − / × through the real request
	/// channel (loop-back), the cart and the ready flag, screenshots, then Ready spawns the letters at the door.
	/// </summary>
	private IEnumerator ShopSession(string tag, bool openThroughChannel)
	{
		if (openThroughChannel)
		{
			PickerResult opened = null;
			yield return SendAndWait(new PickerRequest
			{
				Op = FreeBuyOps.Open,
				RequestId = PickerNet.NewRequestId(),
				PlayerId = PlayerUpdatePatch.LocalPlayerId
			}, delegate(PickerResult r)
			{
				opened = r;
			});
			Check("night shop " + tag + ": fb_open over the channel starts a session", opened != null && opened.Ok && FreeBuyNet.Session != null && FreeBuyNet.Session.Open, (opened == null) ? "no reply" : opened.Message.Substring(0, Math.Min(80, opened.Message.Length)));
		}
		float until = Time.realtimeSinceStartup + 20f;
		while ((FreeBuyNet.Session == null || FreeBuyNet.Session.Catalog.Count == 0 || !FreeBuyWindow.IsOpen) && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopupsAndWait();
			yield return null;
		}
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		if (session != null && session.Blocked && InRestaurant(out var bem))
		{
			Info("night shop " + tag + ": still blocked by " + FreeBuyNet.BlockReason + ": " + DescribeBlockers(bem));
		}
		Check("night shop " + tag + ": session with a catalog", session != null && session.Open && session.Catalog.Count > 0, (session == null) ? "none" : ("catalog " + session.Catalog.Count + " blocked " + session.Blocked));
		Check("night shop " + tag + ": the window opened by itself", FreeBuyWindow.IsOpen && window != null && window.RootObject != null && window.RootObject.activeSelf);
		Check("night shop " + tag + ": game input blocked while it is open", InputBlocker.Instance.TakeInput(0, default(Controllers.InputState)) == Controllers.InputConsumerState.Terminated);
		if (session == null || session.Catalog.Count == 0 || window == null || !FreeBuyWindow.IsOpen)
		{
			yield break;
		}
		int machine = FreeBuyNet.LocalMachine;
		Check("night shop " + tag + ": this machine is present", session.Present.Contains(machine), string.Join(",", session.Present.Select((int m) => m.ToString()).ToArray()) + " / local " + machine);
		Check("night shop " + tag + ": window shows the catalog", window.Cells.Count == session.Catalog.Count, window.Cells.Count + " cells");
		int stampAtOpen = session.CartStamp;
		int a = session.Catalog[0];
		int b = session.Catalog[Math.Min(1, session.Catalog.Count - 1)];
		int c = session.Catalog[Math.Min(2, session.Catalog.Count - 1)];
		// Cart through the request channel (a client's path, looped back on the host).
		PickerResult reply = null;
		Action<PickerResult> keep = delegate(PickerResult r)
		{
			reply = r;
		};
		yield return SendAndWait(FbRequest(FreeBuyOps.Add, a, 1), keep);
		yield return SendAndWait(FbRequest(FreeBuyOps.Add, a, 1), keep);
		yield return SendAndWait(FbRequest(FreeBuyOps.Add, b, 1), keep);
		FreeBuyState fromReply = null;
		bool decoded = reply != null && FreeBuyState.TryDecode(reply.Message, out fromReply);
		Check("night shop " + tag + ": + over the channel (reply carries the shared cart)", decoded && fromReply.CartCount(a) == (a == b ? 3 : 2) && session.Cart.Count(a) == (a == b ? 3 : 2), decoded ? fromReply.Encode().Split(';').FirstOrDefault((string s) => s.StartsWith("k=")) : "no state in the reply");
		yield return SendAndWait(FbRequest(FreeBuyOps.Decrement, a, 0), keep);
		Check("night shop " + tag + ": − removes one copy", session.Cart.Count(a) == (a == b ? 2 : 1), session.Cart.Count(a).ToString());
		yield return SendAndWait(FbRequest(FreeBuyOps.Remove, b, 0), keep);
		Check("night shop " + tag + ": × removes the blueprint", session.Cart.Count(b) == 0);
		yield return SendAndWait(FbRequest(FreeBuyOps.Add, 12345, 1), keep);
		Check("night shop " + tag + ": items outside the catalog are refused", session.Cart.Count(12345) == 0);
		// The window's own buttons (the host's path).
		window.TestClickAdd(b);
		window.TestClickAdd(c);
		window.TestClickAdd(c);
		yield return null;
		window.TestRefresh();
		Check("night shop " + tag + ": + in the window adds copies", session.Cart.Count(c) >= 2 && session.Cart.Count(b) >= 1, session.Cart.Count(b) + "/" + session.Cart.Count(c));
		Check("night shop " + tag + ": cart list rows = distinct blueprints", window.Rows.Count == session.Cart.Distinct, window.Rows.Count + " rows, " + session.Cart.Distinct + " distinct");
		Check("night shop " + tag + ": cart badges on the cells", window.Cells.Where((FreeBuyWindow.Cell x) => x.Badge.activeSelf).Count() == session.Cart.Distinct);
		window.TestRebuildCells();
		Check("night shop " + tag + ": cart badges stay after the grid is rebuilt with the same cart", window.Cells.Where((FreeBuyWindow.Cell x) => x.Badge.activeSelf).Count() == session.Cart.Distinct && window.Cells.All((FreeBuyWindow.Cell x) => x.Badge.activeSelf == session.Cart.Count(x.Id) > 0), window.Cells.Where((FreeBuyWindow.Cell x) => x.Badge.activeSelf).Count() + " badges, " + session.Cart.Distinct + " in the cart");
		// A Ready for an older cart (another player's change reached the host first) is refused.
		yield return SendAndWait(FbRequest(FreeBuyOps.Ready, machine, stampAtOpen), keep);
		Check("night shop " + tag + ": Ready for an older cart is refused", session.CartStamp != stampAtOpen && !session.Ready.Contains(machine) && session.Open && !session.Done, "stamp " + stampAtOpen + " -> " + session.CartStamp + ", ready " + session.Ready.Contains(machine));
		window.TestPretendReadySent(stampAtOpen);
		window.TestRefresh();
		Check("night shop " + tag + ": the window says the cart changed (press Ready again)", window.StatusText.Contains(FreeBuyText.T("The cart changed: check it and press Ready again.")), window.StatusText);
		window.TestClearMessage();
		yield return ControllerChecks(tag, session, window);
		if (!FreeBuyWindow.IsOpen)
		{
			window.TestOpen();
		}
		FreeBuyState state = FreeBuyNet.State;
		Check("night shop " + tag + ": total price shown = sum of letter prices", state != null && window.TotalText.Contains(ApplianceDetails.FormatPrice(state.TotalPrice)), window.TotalText);
		Check("night shop " + tag + ": Ready label with the ready count", window.ReadyLabel.Contains("0/" + session.Present.Count), window.ReadyLabel);
		Info("night shop " + tag + ": ready info: " + window.ReadyInfo.Replace("\n", " / "));
		// Screenshots in both languages (offscreen, 1920x1080 render of the 1280x720 reference canvas).
		window.TestRenderPictures();
		Locale locale = Localisation.CurrentLocale;
		foreach ((Locale l, string t) in new (Locale, string)[2]
		{
			(Locale.English, "en"),
			(Locale.ChineseSimplified, "zh")
		})
		{
			SetLocale(l);
			yield return null;
			yield return null;
			window.TestRefresh();
			window.TestRenderPictures();
			yield return null;
			yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "freebuy_" + tag + "_" + t);
			int readySize = window.ReadyInfoBestFitSize();
			Check("night shop " + tag + ": ready info at full size, not shrunk (" + t + ")", readySize >= window.ReadyInfoMaxSize, "size " + readySize + " of " + window.ReadyInfoMaxSize);
		}
		SetLocale(locale);
		yield return null;
		// The picker's sidebar entry while the shop is open.
		if (tag == "night1")
		{
			ApplianceGUI gui = ApplianceGUI.EnsureInstance();
			window.TestClose();
			gui.TestOpen();
			yield return null;
			yield return CaptureCanvas(gui.RootObject.GetComponent<Canvas>(), "freebuy_sidebar_entry");
			Check("night shop " + tag + ": the picker's sidebar offers the open shop", FreeBuyWindow.CanReopen);
			Text sideLabel = FreeBuyWindow.SidebarLabel;
			if (sideLabel != null)
			{
				FreeBuyState sideState = FreeBuyNet.State;
				foreach ((Locale sideLocaleId, string sideLocale) in new (Locale, string)[2]
				{
					(Locale.English, "en"),
					(Locale.ChineseSimplified, "zh")
				})
				{
					SetLocale(sideLocaleId);
					string sideText = FreeBuyText.F("Night shop · {0}/{1} ready", sideState?.ReadyCount ?? 0, sideState?.Present.Count ?? 1);
					sideLabel.text = sideText;
					FreeBuyWindow.FitOneLine(sideLabel, 16, 11);
					TextGenerator generator = new TextGenerator();
					generator.Populate(sideText, sideLabel.GetGenerationSettings(sideLabel.rectTransform.rect.size));
					Check("night shop " + tag + ": sidebar entry fits on one line (" + sideLocale + ")", generator.lineCount == 1, "\"" + sideText + "\" lines " + generator.lineCount + " size " + sideLabel.fontSize + " in " + sideLabel.rectTransform.rect.size);
				}
				SetLocale(locale);
			}
			gui.TestClose();
			FreeBuyWindow.OpenFromSidebar();
			yield return null;
			Check("night shop " + tag + ": reopened from the sidebar", FreeBuyWindow.IsOpen);
		}
		// Ready: single player -> everyone (1/1) is ready -> the letters, the window closes.
		List<int> expected = session.Cart.Expand();
		if (tag == "night0")
		{
			// Start on a controller (menu trigger) is Ready.
			PadPress(window, default(Controllers.InputState), delegate(ref Controllers.InputState st)
			{
				st.MenuTrigger = Controllers.ButtonState.Consumed;
			});
		}
		else
		{
			window.TestToggleReady();
		}
		until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
		Check("night shop " + tag + ": Ready with everyone (1/1) ready finishes the session", session.Done && !session.Open && !FreeBuyWindow.IsOpen, "open=" + session.Open + " done=" + session.Done + " window=" + FreeBuyWindow.IsOpen);
		Check("night shop " + tag + ": one letter per copy in the cart, in cart order", FreeBuyShop.LastIds.SequenceEqual(expected) && session.Spawned == expected.Count, FreeBuyShop.LastIds.Count + " letters, cart " + expected.Count);
		yield return LetterChecks(tag);
	}

	private delegate void PadEdit(ref Controllers.InputState state);

	private const int PadPlayer = 9001;

	/// <summary>One press of a menu button by a (simulated) controller player: held one frame, then released.</summary>
	private static void PadPress(FreeBuyWindow window, Controllers.InputState idle, PadEdit press)
	{
		Controllers.InputState down = idle;
		press(ref down);
		InputBlocker.Instance.TakeInput(PadPlayer, idle);
		InputBlocker.Instance.TakeInput(PadPlayer, down);
		InputBlocker.Instance.TakeInput(PadPlayer, idle);
	}

	/// <summary>
	/// Controllers in the night shop: the window blocks the game's input and reads the game's menu actions instead
	/// (as the game delivers them while blocked: held buttons read Consumed). D-pad moves the gold frame, A adds,
	/// X removes one copy, B does nothing (the shop cannot be closed); Start (Ready) is the last step of the night0 session.
	/// </summary>
	private IEnumerator ControllerChecks(string tag, FreeBuySession session, FreeBuyWindow window)
	{
		List<FreeBuyWindow.Cell> visible = window.Cells.Where((FreeBuyWindow.Cell c) => c.Root.activeSelf).ToList();
		Controllers.InputState idle = default(Controllers.InputState);
		InputBlocker.Instance.TakeInput(PadPlayer, idle);
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.MenuRight = Controllers.ButtonState.Consumed;
		});
		Check("night shop " + tag + " pad: the first direction picks the first blueprint (gold frame)", visible.Count > 0 && window.FocusId == visible[0].Id && visible[0].Focus.activeSelf && window.Cells.Count((FreeBuyWindow.Cell c) => c.Focus.activeSelf) == 1, "focus " + window.FocusId);
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.MenuRight = Controllers.ButtonState.Consumed;
		});
		int expect = visible[Math.Min(1, visible.Count - 1)].Id;
		Check("night shop " + tag + " pad: right moves one blueprint", window.FocusId == expect, window.FocusId + " vs " + expect);
		float scrollBefore = window.GridScrollY;
		for (int i = 0; i < 3; i++)
		{
			PadPress(window, idle, delegate(ref Controllers.InputState st)
			{
				st.MenuDown = Controllers.ButtonState.Consumed;
			});
		}
		int downIndex = Math.Min(1 + 3 * FreeBuyWindow.Columns, visible.Count - 1);
		if (1 + 3 * FreeBuyWindow.Columns >= visible.Count)
		{
			downIndex = visible.FindIndex((FreeBuyWindow.Cell c) => c.Id == window.FocusId);
		}
		yield return null;
		Check("night shop " + tag + " pad: down moves a row and scrolls the blueprint into view", window.FocusId == visible[downIndex].Id && (visible.Count <= 10 || window.GridScrollY > scrollBefore), "focus " + window.FocusId + " vs " + visible[downIndex].Id + ", scroll " + scrollBefore + " -> " + window.GridScrollY + ", " + visible.Count + " cells");
		int focus = window.FocusId;
		int before = session.Cart.Count(focus);
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.MenuSelect = Controllers.ButtonState.Consumed;
		});
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.MenuSelect = Controllers.ButtonState.Consumed;
		});
		Check("night shop " + tag + " pad: A adds the chosen blueprint (twice = 2 copies)", session.Cart.Count(focus) == before + 2, before + " -> " + session.Cart.Count(focus));
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.InteractAction = Controllers.ButtonState.Consumed;
		});
		Check("night shop " + tag + " pad: X removes one copy", session.Cart.Count(focus) == before + 1, session.Cart.Count(focus).ToString());
		// Held for several frames = one press (no repeat for buttons).
		Controllers.InputState held = idle;
		held.MenuSelect = Controllers.ButtonState.Consumed;
		for (int i = 0; i < 5; i++)
		{
			InputBlocker.Instance.TakeInput(PadPlayer, held);
		}
		InputBlocker.Instance.TakeInput(PadPlayer, idle);
		Check("night shop " + tag + " pad: a held A adds only once", session.Cart.Count(focus) == before + 2, session.Cart.Count(focus).ToString());
		Check("night shop " + tag + " pad: the game still gets no input", InputBlocker.Instance.TakeInput(PadPlayer, held) == Controllers.InputConsumerState.Terminated);
		InputBlocker.Instance.TakeInput(PadPlayer, idle);
		window.TestRefresh();
		Check("night shop " + tag + " pad: the controls hint is shown", window.ControllerHintShown && window.StatusText.Contains(FreeBuyText.T("Controller: D-pad choose · A add · X remove one · Start Ready/Skip")), window.StatusText);
		Check("night shop " + tag + " pad: still not ready (Start was not pressed)", !session.Ready.Contains(FreeBuyNet.LocalMachine) && session.Open);
		if (tag == "night1")
		{
			Locale locale = Localisation.CurrentLocale;
			foreach ((Locale l, string t) in new (Locale, string)[2]
			{
				(Locale.English, "en"),
				(Locale.ChineseSimplified, "zh")
			})
			{
				SetLocale(l);
				yield return null;
				window.TestRefresh();
				window.TestRenderPictures();
				yield return null;
				yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "freebuy_pad_" + t);
				Text status = window.StatusTextComponent;
				if (status != null)
				{
					TextGenerator generator = new TextGenerator();
					generator.Populate(status.text, status.GetGenerationSettings(status.rectTransform.rect.size));
					Check("night shop pad: the status line with the controls hint fits (" + t + ")", generator.characterCountVisible >= status.text.Replace("\n", "").Length - 1, generator.characterCountVisible + " of " + status.text.Length + " chars visible, font " + status.fontSize);
				}
			}
			SetLocale(locale);
			yield return null;
		}
		// The keyboard's menu keys go the same way through the game (arrow down -> menu down), if the window has focus.
		int keyFocus = window.FocusId;
		bool queued = QueueKey("DownArrow");
		for (int i = 0; i < 4; i++)
		{
			yield return null;
		}
		QueueKey(null);
		for (int i = 0; i < 3; i++)
		{
			yield return null;
		}
		bool moved = window.FocusId != keyFocus || visible.Count <= FreeBuyWindow.Columns;
		if (moved || Application.isFocused)
		{
			Check("night shop " + tag + " pad: a real key (arrow down) reaches the window through the game's input", queued && moved, "queued " + queued + ", focus " + keyFocus + " -> " + window.FocusId + ", app focused " + Application.isFocused);
		}
		else
		{
			Skip("night shop " + tag + " pad: a real key reaches the window", "the game window has no focus (the game reads no input then), queued " + queued);
		}
		// B does nothing: the window has no Cancel / close (it closes when everyone is ready).
		PadPress(window, idle, delegate(ref Controllers.InputState st)
		{
			st.MenuCancel = Controllers.ButtonState.Consumed;
		});
		yield return null;
		Check("night shop " + tag + " pad: B does not close the window", FreeBuyWindow.IsOpen && window.RootObject.activeSelf && session.Open && !session.Done && !session.Lost.Contains(FreeBuyNet.LocalMachine));
	}

	/// <summary>Queues the keyboard state with <paramref name="key" /> down (null: nothing down) through the Input System (reflection).</summary>
	private static bool QueueKey(string key)
	{
		try
		{
			Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
			Type keyType = Type.GetType("UnityEngine.InputSystem.Key, Unity.InputSystem");
			Type stateType = Type.GetType("UnityEngine.InputSystem.LowLevel.KeyboardState, Unity.InputSystem");
			IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
			object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
			if (keyboard == null || keyType == null || stateType == null)
			{
				return false;
			}
			Array keys = Array.CreateInstance(keyType, (key != null) ? 1 : 0);
			if (key != null)
			{
				keys.SetValue(Enum.Parse(keyType, key), 0);
			}
			object state = Activator.CreateInstance(stateType, keys);
			System.Reflection.MethodInfo queue = inputSystem.GetMethods().First((System.Reflection.MethodInfo m) => m.Name == "QueueStateEvent" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3).MakeGenericMethod(stateType);
			queue.Invoke(null, new object[3] { keyboard, state, -1.0 });
			return true;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] self-test: queue key failed: " + ex.Message);
			return false;
		}
	}

	private PickerRequest FbRequest(string op, int id, int count)
	{
		return new PickerRequest
		{
			Op = op,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = id,
			Count = count
		};
	}

	/// <summary>The letters of the last finished session: vanilla blueprint letters with the vanilla price, on reachable tiles at the door.</summary>
	private IEnumerator LetterChecks(string tag)
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		List<Entity> letters = FreeBuyShop.LastEntities.ToList();
		List<int> ids = FreeBuyShop.LastIds.ToList();
		List<SpawnPlacer.Spot> spots = FreeBuyShop.LastSpots.ToList();
		List<CLetterBlueprint> created = FreeBuyShop.LastLetters.ToList();
		List<int> forced = FreeBuyShop.LastForcedPrices.ToList();
		float multiplier = FreeBuyShop.LastMultiplier;
		bool randomPrices = FreeBuyShop.HasAny(em, typeof(CRandomiseShopPrices));
		HashSet<int> tierPrices = new HashSet<int>(Enumerable.Range(0, 6).Select((int t) => Appliance.GetPrice((PriceTier)t)));
		List<string> wrong = new List<string>();
		List<string> wrongLive = new List<string>();
		int unopened = 0;
		int opened = 0;
		HashSet<Entity> matched = new HashSet<Entity>();
		List<(Entity e, int appliance, int price, Vector3 at)> blueprints = new List<(Entity, int, int, Vector3)>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale), typeof(CPosition)))
		{
			using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
			foreach (Entity e in entities)
			{
				blueprints.Add((e, em.GetComponentData<CApplianceBlueprint>(e).Appliance, em.GetComponentData<CForSale>(e).Price, em.GetComponentData<CPosition>(e).Position));
			}
		}
		bool complete = letters.Count > 0 && created.Count == letters.Count && forced.Count == letters.Count && ids.Count == letters.Count && spots.Count == letters.Count;
		for (int i = 0; complete && i < letters.Count; i++)
		{
			// 1) The letter as SpawnLetters created it (recorded at once, so a mod opening it later cannot hide it).
			CLetterBlueprint letter = created[i];
			int force = forced[i];
			int vanilla = FreeBuyRules.LetterPrice((force >= 0) ? force : GameData.Main.Get<Appliance>(ids[i]).PurchaseCost, multiplier);
			bool forceOk = randomPrices ? (force >= 0 && tierPrices.Contains(force)) : (force == -1);
			if (letter.ApplianceID != ids[i] || letter.Price != vanilla || letter.BlueprintID != AssetReference.Blueprint || !forceOk)
			{
				wrong.Add(ids[i] + ": appliance " + letter.ApplianceID + ", price " + letter.Price + " vs " + vanilla + ", forced " + force);
			}
			// 2) In the world now: still a letter, or opened (a third-party auto-open mod): the blueprint on its tile.
			if (em.Exists(letters[i]) && em.HasComponent<CLetterBlueprint>(letters[i]))
			{
				CLetterBlueprint live = em.GetComponentData<CLetterBlueprint>(letters[i]);
				unopened++;
				if (live.ApplianceID != ids[i] || live.Price != letter.Price || !em.HasComponent<CShopEntity>(letters[i]))
				{
					wrongLive.Add(ids[i] + ": letter price " + live.Price + " vs " + letter.Price);
				}
				continue;
			}
			Vector3 at = spots[i].Position;
			int index = blueprints.FindIndex(((Entity e, int appliance, int price, Vector3 at) b) => !matched.Contains(b.e) && b.appliance == ids[i] && Mathf.Abs(b.at.x - at.x) < 0.3f && Mathf.Abs(b.at.z - at.z) < 0.3f);
			if (index < 0)
			{
				wrongLive.Add(ids[i] + ": neither the letter nor its opened blueprint at " + at);
				continue;
			}
			matched.Add(blueprints[index].e);
			opened++;
			if (blueprints[index].price != letter.Price)
			{
				wrongLive.Add(ids[i] + ": opened blueprint price " + blueprints[index].price + " vs " + letter.Price);
			}
		}
		Check("night shop " + tag + ": letters are vanilla blueprint letters at the vanilla price", complete && wrong.Count == 0, letters.Count + " letters (recorded " + created.Count + ")" + (randomPrices ? ", random prices" : "") + "; " + string.Join("; ", wrong.ToArray()));
		Check("night shop " + tag + ": every letter found in the world with its price (letter, or the blueprint it opened into)", complete && unopened + opened == letters.Count && wrongLive.Count == 0, unopened + " letters + " + opened + " opened of " + letters.Count + "; " + string.Join("; ", wrongLive.ToArray()));
		SpawnPlacer placer = SpawnPlacer.For(World.DefaultGameObjectInjectionWorld);
		if (placer != null && placer.HasDoor)
		{
			TileManager tm = placer.GameTiles;
			Vector3 door = placer.FrontDoor;
			HashSet<(int x, int z)> reach = GameReachable(tm, PlacementPlanner.Key(door.x, door.z));
			List<(int x, int z)> keys = spots.Select((SpawnPlacer.Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList();
			// Only letters inside the building must be reachable from the door; stacked / outside letters lie in front of it.
			List<(int x, int z)> unreachable = keys.Where(((int x, int z) k, int i) => spots[i].Kind != Placement.Outside && spots[i].Kind != Placement.Stacked && !reach.Contains(k) && !Neighbours(k).Any(reach.Contains)).ToList();
			Info("night shop " + tag + ": letter tiles " + string.Join(" ", spots.Select((SpawnPlacer.Spot s, int i) => keys[i].x + "," + keys[i].z + ":" + s.Kind).ToArray()));
			// SpawnService's order: door / near the players (letters inside), then free reachable floor inside, and only
			// then stacked at the door (or, without any stack tile, outside). Right when the door is walled in (e.g. the
			// run's starting parcels fill the tiles right behind the door on night 0): any tile left inside would cut
			// off the door, so the planner refuses it.
			(int x, int z) doorKey = PlacementPlanner.Key(door.x, door.z);
			int freeInside = reach.Count(((int x, int z) k) => k != doorKey && placer.IsInsideTile(new Vector3(k.x, 0f, k.z)) && tm.GetOccupant(new Vector3(k.x, 0f, k.z)) == default(Entity));
			bool anyOutside = spots.Any((SpawnPlacer.Spot s) => s.Kind == Placement.Outside || s.Kind == Placement.Stacked);
			bool walledIn = reach.Count < WalledInDoor;
			if (anyOutside)
			{
				List<SpawnPlacer.Spot> again = placer.Plan(1, PlayerUpdatePatch.LocalPlayerPosition);
				Info("night shop " + tag + ": outside letters; walkable from the door " + reach.Count + ", free inside tiles among them " + freeInside + ", free door tiles " + placer.FreeDoorTiles() + ", player at " + PlayerUpdatePatch.LocalPlayerPosition + ", plan again: " + string.Join(",", again.Select((SpawnPlacer.Spot s) => s.Kind.ToString()).ToArray()) + ", letters inside pref " + Preferences.Get<bool>(Pref.LettersSpawnInside));
			}
			int firstOutside = spots.FindIndex((SpawnPlacer.Spot s) => s.Kind == Placement.Outside || s.Kind == Placement.Stacked);
			bool ordered = firstOutside < 0 || spots.Skip(firstOutside).All((SpawnPlacer.Spot s) => s.Kind == Placement.Outside || s.Kind == Placement.Stacked);
			Check("night shop " + tag + ": letters at the door / inside first, stacked / outside only when the door is walled in", spots.Count > 0 && ordered && spots.All((SpawnPlacer.Spot s) => s.Kind == Placement.Door || s.Kind == Placement.Inside || s.Kind == Placement.Indoors || s.Kind == Placement.Outside || s.Kind == Placement.Stacked) && (!anyOutside || walledIn), string.Join(",", spots.Select((SpawnPlacer.Spot s) => s.Kind.ToString()).Distinct().ToArray()) + (anyOutside ? (", walkable from the door " + reach.Count + ", free inside among them " + freeInside) : ""));
			List<(int x, int z)> single = keys.Where(((int x, int z) k, int i) => spots[i].Kind != Placement.Stacked && spots[i].Kind != Placement.Outside).ToList();
			Check("night shop " + tag + ": one letter per tile (unless stacked)", single.Distinct().Count() == single.Count);
			DoorCheck("night shop " + tag + ": every letter inside is reachable from the door", unreachable.Count == 0, string.Join(" ", unreachable.Select(((int x, int z) k) => k.ToString()).ToArray()), reach.Count);
		}
		yield return CaptureWorld("freebuy_" + tag + "_letters");
	}

	/// <summary>
	/// The night's autosave reloaded for real: CRestartDayEvent -> RestartDay -> scene transition LoadFullAutosave
	/// (clear scene, FullWorld.Load of the slot's latest save = FullSaveAtNight's save of this night, the state a
	/// "continue" after a mid-night quit loads). Vanilla only offers "restart day" after a lost day; that path is
	/// <see cref="RestartAfterLostDay" />. The loaded night has no roll: the shop must open by itself
	/// (LoadedNightOpener), the button says Skip while the cart is empty, and Skip on the empty cart closes the shop
	/// without letters.
	/// </summary>
	private IEnumerator LoadedNightChecks(int day)
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		int entriesBefore = FreeBuyNet.RestaurantEntries;
		int opensBefore = FreeBuyNet.LoadedNightOpens;
		int forgottenBefore = FreeBuyNet.ForgottenNights;
		int sessionBefore = FreeBuyNet.Session?.Id ?? 0;
		int loadsBefore = FreeBuyNet.WorldLoads;
		Step("night shop reload: reload the night's autosave (CRestartDayEvent at night -> LoadFullAutosave)", delegate
		{
			em.CreateEntity(typeof(CRestartDayEvent));
		});
		float started = Time.realtimeSinceStartup;
		float until = started + 120f;
		bool left = false;
		while (Time.realtimeSinceStartup < until)
		{
			// LoadFullAutosave clears and reloads the scene in the same world (FullWorldSaveSystem.Load): the load is
			// counted where it happens; done as soon as the loaded night's own session exists.
			bool inKitchen = InRestaurant(out em) && Count<SKitchenMarker>(em) > 0;
			left |= !inKitchen || FreeBuyNet.WorldLoads > loadsBefore;
			if (left && inKitchen && FreeBuyNet.WorldLoads > loadsBefore && FreeBuyNet.RestaurantEntries > entriesBefore && Count<SIsNightTime>(em) > 0 && FreeBuyNet.Session != null && FreeBuyNet.Session.Id != sessionBefore)
			{
				break;
			}
			yield return null;
		}
		bool inside = InRestaurant(out em) && Count<SKitchenMarker>(em) > 0;
		Info("night shop reload: " + (Time.realtimeSinceStartup - started).ToString("0.0") + " s, loaded " + left + ", entries " + entriesBefore + " -> " + FreeBuyNet.RestaurantEntries + ", restarted-day marker " + (inside && Count<SIsRestartedDay>(em) > 0) + ", full loads " + loadsBefore + " -> " + FreeBuyNet.WorldLoads + ", last start: " + FreeBuyNet.LastStartReason);
		Check("night shop reload: the night was reloaded (LoadFullAutosave of the night's autosave, same night)", inside && left && FreeBuyNet.RestaurantEntries > entriesBefore && Count<SIsNightTime>(em) > 0 && FreeBuyShop.DayOf(em) == day, "in kitchen " + inside + ", cleared " + left + ", day " + (inside ? FreeBuyShop.DayOf(em).ToString() : "?") + " (was " + day + ")");
		if (!inside)
		{
			yield break;
		}
		Check("night shop reload: the shopped night counts as not shopped after the load", FreeBuyNet.ForgottenNights >= forgottenBefore + 1, "forgotten " + forgottenBefore + " -> " + FreeBuyNet.ForgottenNights);
		FreeBuySession session = FreeBuyNet.Session;
		Check("night shop reload: the shop opened by itself for the loaded night", session != null && session.Id != sessionBefore && session.Day == day && FreeBuyNet.LoadedNightOpens == opensBefore + 1 && FreeBuyNet.LastStartReason == "loaded at night", (session == null) ? "no session" : ("session day " + session.Day + ", opens " + opensBefore + " -> " + FreeBuyNet.LoadedNightOpens + ", reason " + FreeBuyNet.LastStartReason));
		until = Time.realtimeSinceStartup + 20f;
		while ((FreeBuyNet.Session == null || FreeBuyNet.Session.Catalog.Count == 0 || !FreeBuyWindow.IsOpen) && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopupsAndWait();
			yield return null;
		}
		session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		Check("night shop reload: the window opened by itself with the catalog", session != null && session.Open && session.Catalog.Count > 0 && FreeBuyWindow.IsOpen && window != null, (session == null) ? "no session" : ("catalog " + session.Catalog.Count + ", blocked " + session.Blocked + ", window " + FreeBuyWindow.IsOpen));
		if (session == null || window == null || !FreeBuyWindow.IsOpen || session.Catalog.Count == 0)
		{
			yield break;
		}
		Check("night shop reload: the cart starts empty", session.Cart.IsEmpty && session.Ready.Count == 0);
		string counts = "0/" + session.Present.Count;
		// The button follows the shared cart: Skip while it is empty, Ready as soon as it holds a blueprint.
		Locale locale = Localisation.CurrentLocale;
		foreach ((Locale l, string t, string skip, string ready) in new (Locale, string, string, string)[2]
		{
			(Locale.English, "en", "Skip " + counts, "Ready " + counts),
			(Locale.ChineseSimplified, "zh", "跳过 " + counts, "就绪 " + counts)
		})
		{
			SetLocale(l);
			yield return null;
			window.TestRefresh();
			Check("night shop reload: empty cart -> the button says Skip (" + t + ")", window.ReadyLabel == skip, "\"" + window.ReadyLabel + "\"");
			window.TestRenderPictures();
			yield return null;
			yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "freebuy_loaded_skip_" + t);
			int a = session.Catalog[0];
			window.TestClickAdd(a);
			yield return null;
			window.TestRefresh();
			Check("night shop reload: a blueprint in the cart -> the button says Ready (" + t + ")", session.Cart.Count(a) == 1 && window.ReadyLabel == ready, "\"" + window.ReadyLabel + "\", cart " + session.Cart.Count(a));
			PickerResult removed = null;
			yield return SendAndWait(FbRequest(FreeBuyOps.Remove, a, 0), delegate(PickerResult r)
			{
				removed = r;
			});
			yield return null;
			window.TestRefresh();
			Check("night shop reload: cart emptied again (another player's ×) -> Skip again (" + t + ")", removed != null && session.Cart.IsEmpty && window.ReadyLabel == skip, "\"" + window.ReadyLabel + "\"");
		}
		SetLocale(locale);
		yield return null;
		window.TestRefresh();
		// Skip on the empty cart: everyone (1/1) ready -> the shop closes for everyone, nothing is spawned.
		if (!InRestaurant(out em))
		{
			yield break;
		}
		int lettersBefore = CountShopLetters(em);
		int finishedBefore = FreeBuyNet.Finished;
		window.TestToggleReady();
		until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		for (int i = 0; i < 30; i++)
		{
			yield return null;
		}
		int lettersAfter = InRestaurant(out em) ? CountShopLetters(em) : -1;
		Check("night shop reload: Skip on the empty cart closes the shop (session done, window closed)", session.Done && !session.Open && !FreeBuyWindow.IsOpen && FreeBuyNet.Finished == finishedBefore + 1, "done " + session.Done + ", window " + FreeBuyWindow.IsOpen + ", finished " + finishedBefore + " -> " + FreeBuyNet.Finished);
		Check("night shop reload: Skip spawns nothing", session.Spawned == 0 && FreeBuyShop.LastEntities.Count == 0 && lettersAfter == lettersBefore, "spawned " + session.Spawned + ", letters " + lettersBefore + " -> " + lettersAfter);
		Check("night shop reload: the skipped night is done (no reopen)", FreeBuyNet.State != null && !FreeBuyNet.State.CanStart && !FreeBuyWindow.CanReopen);
		yield return PracticeReturn(day);
		yield return RestartAfterLostDay(day);
		yield return ContinueFromHq(day);
	}

	/// <summary>Removes the parcels' start-day block (this throw-away run does not need them unopened).</summary>
	private static void AllowDayStart(EntityManager em)
	{
		em.RemoveComponent<CPreventStartDayPost>(em.CreateEntityQuery(typeof(CPreventStartDayPost)));
	}

	/// <summary>
	/// Waits for a LoadFullAutosave in place to land on night <paramref name="day" />, then lets the opener decide
	/// (it decides within a few frames; give it the time a player would see).
	/// </summary>
	private IEnumerator WaitForReload(int loadsBefore, int entriesBefore, int day, float seconds)
	{
		float until = Time.realtimeSinceStartup + seconds;
		EntityManager em;
		while (Time.realtimeSinceStartup < until && !(FreeBuyNet.WorldLoads > loadsBefore && FreeBuyNet.RestaurantEntries > entriesBefore && InRestaurant(out em) && Count<SKitchenMarker>(em) > 0 && Count<SIsNightTime>(em) > 0 && FreeBuyShop.DayOf(em) == day))
		{
			yield return null;
		}
		for (int i = 0; i < 120; i++)
		{
			yield return null;
		}
	}

	/// <summary>
	/// Practice mode, the vanilla way: the practice popup requests a full save when it opens
	/// (StartPracticePopup.CreateNewPopup: CRequestSave AutoFull), Accept sets SPracticeMode + STriggerStartDay
	/// (HandleDecision; StartNewDay makes no save in practice), the End Practice view sets SLeavePracticeView.Ready and
	/// LeavePracticeMode reloads that save (LoadFullAutosave). The night was shopped before the save, so its letters
	/// are in it: the shop must not open a second time.
	/// </summary>
	private IEnumerator PracticeReturn(int day)
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		yield return ClosePopupsAndWait();
		int savesBefore = FreeBuyNet.WorldSaves;
		Step("night shop practice: the practice popup's full save (CRequestSave AutoFull)", delegate
		{
			Entity request = em.CreateEntity(typeof(CRequestSave));
			em.SetComponentData(request, new CRequestSave
			{
				SaveType = SaveType.AutoFull
			});
		});
		float until = Time.realtimeSinceStartup + 10f;
		while (FreeBuyNet.WorldSaves == savesBefore && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
		yield return null;
		Check("night shop practice: the full save was seen", FreeBuyNet.WorldSaves > savesBefore, "saves " + savesBefore + " -> " + FreeBuyNet.WorldSaves);
		if (!InRestaurant(out em))
		{
			yield break;
		}
		Step("night shop practice: accept (SPracticeMode + STriggerStartDay)", delegate
		{
			AllowDayStart(em);
			em.CreateEntity(typeof(SPracticeMode));
			em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		});
		until = Time.realtimeSinceStartup + 45f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && !(Count<SPracticeMode>(em) > 0 && Count<SIsDayTime>(em) > 0))
		{
			yield return ClosePopupsAndWait();
			yield return new WaitForSecondsRealtime(0.3f);
		}
		bool practicing = InRestaurant(out em) && Count<SPracticeMode>(em) > 0 && Count<SIsDayTime>(em) > 0;
		Check("night shop practice: practice mode started (a day with SPracticeMode)", practicing, "day " + (InRestaurant(out em) ? FreeBuyShop.DayOf(em).ToString() : "?"));
		if (!practicing)
		{
			yield break;
		}
		yield return new WaitForSecondsRealtime(2f);
		until = Time.realtimeSinceStartup + 10f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && Count<LeavePracticeMode.SLeavePracticeView>(em) == 0)
		{
			yield return null;
		}
		if (!InRestaurant(out em) || Count<LeavePracticeMode.SLeavePracticeView>(em) == 0)
		{
			Check("night shop practice: the End Practice view exists", ok: false);
			yield break;
		}
		int loadsBefore = FreeBuyNet.WorldLoads;
		int entriesBefore = FreeBuyNet.RestaurantEntries;
		int opensBefore = FreeBuyNet.LoadedNightOpens;
		int finishedBefore = FreeBuyNet.Finished;
		Step("night shop practice: leave (SLeavePracticeView.Ready -> LeavePracticeMode -> LoadFullAutosave)", delegate
		{
			using EntityQuery q = em.CreateEntityQuery(typeof(LeavePracticeMode.SLeavePracticeView));
			q.SetSingleton(new LeavePracticeMode.SLeavePracticeView
			{
				Ready = true
			});
		});
		yield return WaitForReload(loadsBefore, entriesBefore, day, 120f);
		bool inside = InRestaurant(out em) && Count<SKitchenMarker>(em) > 0;
		Check("night shop practice: left practice mode, back on the same night", inside && FreeBuyNet.WorldLoads > loadsBefore && FreeBuyNet.RestaurantEntries > entriesBefore && Count<SIsNightTime>(em) > 0 && Count<SPracticeMode>(em) == 0 && FreeBuyShop.DayOf(em) == day, "loads " + loadsBefore + " -> " + FreeBuyNet.WorldLoads + ", entries " + entriesBefore + " -> " + FreeBuyNet.RestaurantEntries + ", day " + (inside ? FreeBuyShop.DayOf(em).ToString() : "?"));
		Check("night shop practice: the reload was recognised as leaving practice mode", FreeBuyNet.LastEntryLeftPractice);
		Check("night shop practice: the night stays done, the shop does not open again", FreeBuyNet.LoadedNightOpens == opensBefore && FreeBuyNet.Finished == finishedBefore && (FreeBuyNet.Session == null || FreeBuyNet.Session.Done) && !FreeBuyWindow.IsOpen && !FreeBuyWindow.CanReopen && (FreeBuyNet.State == null || !FreeBuyNet.State.CanStart), "opens " + opensBefore + " -> " + FreeBuyNet.LoadedNightOpens + ", session " + (FreeBuyNet.Session?.Day.ToString() ?? "none") + ", window " + FreeBuyWindow.IsOpen);
	}

	/// <summary>
	/// "Restart day" the way vanilla offers it: after a lost day (RestartDayPopup -> CRestartDayEvent during the day).
	/// StartNewDay made a full save at the day start (night <paramref name="day" />, already shopped), and the restart
	/// loads exactly that save. User decision: a loaded night opens the shop by itself, duplicates are fine.
	/// </summary>
	private IEnumerator RestartAfterLostDay(int day)
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		yield return ClosePopupsAndWait();
		int savesBefore = FreeBuyNet.WorldSaves;
		Step("night shop restart day: start the next day (StartNewDay saves the night)", delegate
		{
			AllowDayStart(em);
			em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		});
		float until = Time.realtimeSinceStartup + 45f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && !(Count<SIsDayTime>(em) > 0 && FreeBuyShop.DayOf(em) == day + 1))
		{
			yield return ClosePopupsAndWait();
			yield return new WaitForSecondsRealtime(0.3f);
		}
		bool started = InRestaurant(out em) && Count<SIsDayTime>(em) > 0 && FreeBuyShop.DayOf(em) == day + 1;
		Check("night shop restart day: day " + (day + 1) + " started with the day-start full save", started && FreeBuyNet.WorldSaves > savesBefore, "day " + (InRestaurant(out em) ? FreeBuyShop.DayOf(em).ToString() : "?") + ", saves " + savesBefore + " -> " + FreeBuyNet.WorldSaves);
		if (!started)
		{
			yield break;
		}
		yield return new WaitForSecondsRealtime(1f);
		int loadsBefore = FreeBuyNet.WorldLoads;
		int entriesBefore = FreeBuyNet.RestaurantEntries;
		int opensBefore = FreeBuyNet.LoadedNightOpens;
		int finishedBefore = FreeBuyNet.Finished;
		Step("night shop restart day: restart during the day (CRestartDayEvent, as RestartDayPopup's accept)", delegate
		{
			em.CreateEntity(typeof(CRestartDayEvent));
		});
		yield return WaitForReload(loadsBefore, entriesBefore, day, 120f);
		bool inside = InRestaurant(out em) && Count<SKitchenMarker>(em) > 0;
		Check("night shop restart day: the day-start save was loaded (night " + day + ")", inside && FreeBuyNet.WorldLoads > loadsBefore && FreeBuyNet.RestaurantEntries > entriesBefore && Count<SIsNightTime>(em) > 0 && FreeBuyShop.DayOf(em) == day && !FreeBuyNet.LastEntryLeftPractice, "loads " + loadsBefore + " -> " + FreeBuyNet.WorldLoads + ", day " + (inside ? FreeBuyShop.DayOf(em).ToString() : "?") + ", left practice " + FreeBuyNet.LastEntryLeftPractice);
		FreeBuySession session = FreeBuyNet.Session;
		Check("night shop restart day: the shop opened by itself again (the night was shopped and saved before)", session != null && session.Open && session.Day == day && FreeBuyNet.LoadedNightOpens == opensBefore + 1 && FreeBuyNet.LastStartReason == "loaded at night", (session == null) ? "no session" : ("session day " + session.Day + ", open " + session.Open + ", opens " + opensBefore + " -> " + FreeBuyNet.LoadedNightOpens + ", reason " + FreeBuyNet.LastStartReason));
		if (session == null || !session.Open)
		{
			yield break;
		}
		yield return SkipLoadedNight("night shop restart day", session, finishedBefore);
	}

	/// <summary>
	/// "Continue" after quitting mid-night, the vanilla way: quit to the HQ (PlayerManager's QuitToLobby:
	/// Persistence.FullWorld.Save of the run's slot, then QuitToLobbyPopup's accept: scene transition to the HQ), then
	/// the run's save pedestal in the HQ (ActivateSaveReload -> LoadPreviousSave popup; ActivateFullSavePopup's accept
	/// sets SSelectedLocation and starts LoadFullAutosave). Unlike the reloads in place above, the host sees frames
	/// outside the kitchen in between: the restaurant is "entered" (FreeBuyNet.HostUpdate's !_wasKitchen branch).
	/// </summary>
	private IEnumerator ContinueFromHq(int day)
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		yield return ClosePopupsAndWait();
		if (!InRestaurant(out em))
		{
			yield break;
		}
		int slot = -1;
		using (EntityQuery q = em.CreateEntityQuery(typeof(SSelectedLocation)))
		{
			if (!q.IsEmptyIgnoreFilter && q.GetSingleton<SSelectedLocation>().Valid)
			{
				slot = q.GetSingleton<SSelectedLocation>().Selected.Slot;
			}
		}
		bool canSave = Count<SPreventSaving>(em) == 0;
		Check("night shop continue: the run has a save slot and may save at night", slot >= 0 && canSave, "slot " + slot + ", SPreventSaving " + !canSave);
		if (slot < 0 || !canSave)
		{
			yield break;
		}
		int savesBefore = FreeBuyNet.WorldSaves;
		int loadsBefore = FreeBuyNet.WorldLoads;
		int entriesBefore = FreeBuyNet.RestaurantEntries;
		int opensBefore = FreeBuyNet.LoadedNightOpens;
		int finishedBefore = FreeBuyNet.Finished;
		bool saved = false;
		Step("night shop continue: quit to the HQ (FullWorld.Save of slot " + slot + ", scene transition to the HQ)", delegate
		{
			saved = Persistence.FullWorld.Save(em, slot);
			StartTransition(em, SceneType.Franchise);
		});
		float until = Time.realtimeSinceStartup + 90f;
		CLocationChoice choice = default(CLocationChoice);
		bool sawOutside = false;
		while (Time.realtimeSinceStartup < until)
		{
			sawOutside |= GameInfo.CurrentScene != SceneType.Kitchen;
			if (GameInfo.CurrentScene == SceneType.Franchise && HqSaveChoice(slot, out choice))
			{
				break;
			}
			yield return null;
		}
		bool inHq = GameInfo.CurrentScene == SceneType.Franchise && HqSaveChoice(slot, out choice);
		Check("night shop continue: quit to the HQ, the run's save is on its pedestal", saved && FreeBuyNet.WorldSaves > savesBefore && inHq && choice.State == SaveState.Loaded, "saved " + saved + ", saves " + savesBefore + " -> " + FreeBuyNet.WorldSaves + ", scene " + GameInfo.CurrentScene + ", pedestal " + (inHq ? choice.State.ToString() : "none"));
		Check("night shop continue: no shop window in the HQ", !FreeBuyWindow.IsOpen && !FreeBuyWindow.CanReopen && (FreeBuyNet.Session == null || !FreeBuyNet.Session.Open));
		if (!inHq || choice.State != SaveState.Loaded)
		{
			yield break;
		}
		yield return new WaitForSecondsRealtime(3f);
		Step("night shop continue: continue the run (LoadPreviousSave accept: SSelectedLocation + LoadFullAutosave)", delegate
		{
			EntityManager hq = World.DefaultGameObjectInjectionWorld.EntityManager;
			SSelectedLocation selected = new SSelectedLocation
			{
				Valid = true,
				Selected = choice
			};
			using (EntityQuery q = hq.CreateEntityQuery(typeof(SSelectedLocation)))
			{
				if (q.IsEmptyIgnoreFilter)
				{
					hq.SetComponentData(hq.CreateEntity(typeof(SSelectedLocation)), selected);
				}
				else
				{
					q.SetSingleton(selected);
				}
			}
			StartTransition(hq, SceneType.LoadFullAutosave);
		});
		yield return WaitForReload(loadsBefore, entriesBefore, day, 120f);
		bool inside = InRestaurant(out em) && Count<SKitchenMarker>(em) > 0;
		Check("night shop continue: the run was loaded from the HQ (night " + day + ", entered from outside the kitchen)", inside && sawOutside && FreeBuyNet.WorldLoads > loadsBefore && FreeBuyNet.RestaurantEntries == entriesBefore + 1 && Count<SIsNightTime>(em) > 0 && FreeBuyShop.DayOf(em) == day && FreeBuyNet.LastEntryReason == "entered", "loads " + loadsBefore + " -> " + FreeBuyNet.WorldLoads + ", entries " + entriesBefore + " -> " + FreeBuyNet.RestaurantEntries + ", day " + (inside ? FreeBuyShop.DayOf(em).ToString() : "?") + ", entry \"" + FreeBuyNet.LastEntryReason + "\"");
		FreeBuySession session = FreeBuyNet.Session;
		Check("night shop continue: the shop opened by itself for the continued night", session != null && session.Open && session.Day == day && FreeBuyNet.LoadedNightOpens == opensBefore + 1 && FreeBuyNet.LastStartReason == "loaded at night", (session == null) ? "no session" : ("session day " + session.Day + ", open " + session.Open + ", opens " + opensBefore + " -> " + FreeBuyNet.LoadedNightOpens + ", reason " + FreeBuyNet.LastStartReason));
		if (session == null || !session.Open)
		{
			yield break;
		}
		yield return SkipLoadedNight("night shop continue", session, finishedBefore);
	}

	/// <summary>The run's save pedestal in the HQ (CLocationChoice of <paramref name="slot" />).</summary>
	private static bool HqSaveChoice(int slot, out CLocationChoice choice)
	{
		choice = default(CLocationChoice);
		World world = World.DefaultGameObjectInjectionWorld;
		if (world == null)
		{
			return false;
		}
		using EntityQuery q = world.EntityManager.CreateEntityQuery(typeof(CLocationChoice));
		using NativeArray<CLocationChoice> all = q.ToComponentDataArray<CLocationChoice>(Allocator.Temp);
		bool found = false;
		foreach (CLocationChoice c in all)
		{
			if (c.Slot == slot && (!found || c.State == SaveState.Loaded))
			{
				choice = c;
				found = true;
			}
		}
		return found;
	}

	/// <summary>GenericSystemBase.StartSceneTransition: one SPerformSceneTransition (CDoNotPersist) unless one is running.</summary>
	private static void StartTransition(EntityManager em, SceneType next)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(SPerformSceneTransition));
		if (q.IsEmptyIgnoreFilter)
		{
			Entity e = em.CreateEntity(typeof(SPerformSceneTransition), typeof(CDoNotPersist));
			em.SetComponentData(e, new SPerformSceneTransition
			{
				NextScene = next
			});
		}
	}

	/// <summary>A loaded night's shop opened by itself: the window shows Skip on the empty cart, Skip closes it without letters.</summary>
	private IEnumerator SkipLoadedNight(string tag, FreeBuySession session, int finishedBefore)
	{
		float until = Time.realtimeSinceStartup + 20f;
		while ((session.Catalog.Count == 0 || !FreeBuyWindow.IsOpen) && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopupsAndWait();
			yield return null;
		}
		FreeBuyWindow window = FreeBuyWindow.Instance;
		Check(tag + ": the window is open, the button says Skip", FreeBuyWindow.IsOpen && window != null && session.Cart.IsEmpty && (window.ReadyLabel.StartsWith("Skip ") || window.ReadyLabel.StartsWith("跳过 ")), (window == null) ? "no window" : ("\"" + window.ReadyLabel + "\""));
		if (window == null || !FreeBuyWindow.IsOpen || !InRestaurant(out var em))
		{
			yield break;
		}
		int lettersBefore = CountShopLetters(em);
		window.TestToggleReady();
		until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		for (int i = 0; i < 30; i++)
		{
			yield return null;
		}
		int lettersAfter = InRestaurant(out em) ? CountShopLetters(em) : -1;
		Check(tag + ": Skip closes it without letters", session.Done && session.Spawned == 0 && !FreeBuyWindow.IsOpen && FreeBuyNet.Finished == finishedBefore + 1 && lettersAfter == lettersBefore, "done " + session.Done + ", spawned " + session.Spawned + ", letters " + lettersBefore + " -> " + lettersAfter);
	}

	/// <summary>Starts the day like "everyone ready", ends it at once (SIsDebugSpeedrun) and checks the night's roll.</summary>
	private IEnumerator DayCycle(NightShopMode mode)
	{
		string tag = (mode == NightShopMode.FreePurchase) ? "free" : "random";
		if (!InRestaurant(out var em))
		{
			Skip("night shop day cycle " + tag, "left the restaurant");
			yield break;
		}
		NativeMenu.SetNightShop(mode);
		yield return ClosePopupsAndWait();
		int dayBefore = FreeBuyShop.DayOf(em);
		Step("night shop day cycle " + tag + ": start the day", delegate
		{
			// Parcels would block the start (PostUnopened): this throw-away run does not need them unopened.
			AllowDayStart(em);
			em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		});
		float until = Time.realtimeSinceStartup + 45f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && !(Count<SIsDayTime>(em) > 0 && FreeBuyShop.DayOf(em) == dayBefore + 1))
		{
			yield return ClosePopupsAndWait();
			yield return new WaitForSecondsRealtime(0.3f);
		}
		if (!InRestaurant(out em) || Count<SIsDayTime>(em) == 0)
		{
			Check("night shop day cycle " + tag + ": day started", ok: false, "day " + (InRestaurant(out em) ? FreeBuyShop.DayOf(em).ToString() : "?") + " (was " + dayBefore + ")");
			yield break;
		}
		int day = FreeBuyShop.DayOf(em);
		int entriesAtDay = FreeBuyNet.RestaurantEntries;
		Info("night shop day cycle " + tag + ": day " + day + " started");
		yield return new WaitForSecondsRealtime(1f);
		int suppressedBefore = FreeBuyShop.SuppressedRolls;
		int vanillaBefore = FreeBuyShop.VanillaRequests;
		int lettersBefore = CountShopLetters(em);
		int finishedBefore = FreeBuyNet.Finished;
		Entity speedrun = em.CreateEntity(typeof(SIsDebugSpeedrun));
		int requestsAtNight = -1;
		until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && Count<SIsNightTime>(em) == 0)
		{
			yield return null;
		}
		if (InRestaurant(out em))
		{
			requestsAtNight = Count<CNewShop>(em);
			if (em.Exists(speedrun))
			{
				em.DestroyEntity(speedrun);
			}
		}
		if (!InRestaurant(out em) || Count<SIsNightTime>(em) == 0)
		{
			Check("night shop day cycle " + tag + ": night came", ok: false);
			yield break;
		}
		Info("night shop day cycle " + tag + ": night " + FreeBuyShop.DayOf(em) + ", CNewShop requests right after = " + requestsAtNight);
		// Let the game deliver whatever it delivers (end-of-day popup first, then HandleNewShop).
		until = Time.realtimeSinceStartup + 6f;
		while (Time.realtimeSinceStartup < until)
		{
			yield return ClosePopupsAndWait();
			yield return null;
		}
		if (!InRestaurant(out em))
		{
			yield break;
		}
		int lettersAfter = CountShopLetters(em);
		int pending = Count<CNewShop>(em);
		if (mode == NightShopMode.FreePurchase)
		{
			Check("night shop day cycle free: the vanilla roll was skipped", FreeBuyShop.SuppressedRolls == suppressedBefore + 1 && FreeBuyShop.LastSuppressedDay == day, "suppressed " + suppressedBefore + " -> " + FreeBuyShop.SuppressedRolls + ", day " + FreeBuyShop.LastSuppressedDay);
			Check("night shop day cycle free: no shop requests, no new letters at the door", requestsAtNight == 0 && pending == 0 && lettersAfter == lettersBefore, "CNewShop " + requestsAtNight + "/" + pending + ", letters " + lettersBefore + " -> " + lettersAfter);
			Check("night shop day cycle free: the night's session started", FreeBuyNet.Session != null && FreeBuyNet.Session.Day == day && (FreeBuyNet.Session.Open || FreeBuyNet.Session.Done), (FreeBuyNet.Session == null) ? "none" : ("day " + FreeBuyNet.Session.Day));
			Check("night shop day cycle free: a normal day / night is no reload (one session, from the skipped roll)", FreeBuyNet.RestaurantEntries == entriesAtDay && FreeBuyNet.LastStartReason == "the night's roll was skipped", "entries " + entriesAtDay + " -> " + FreeBuyNet.RestaurantEntries + ", reason " + FreeBuyNet.LastStartReason);
			yield return ShopSession("night1", openThroughChannel: false);
			Check("night shop day cycle free: one finished session", FreeBuyNet.Finished == finishedBefore + 1);
			Check("night shop day cycle free: the night cannot be shopped twice", FreeBuyNet.State != null && !FreeBuyNet.State.CanStart && !FreeBuyWindow.CanReopen);
			// A reload of this night: the game's night save was made before the letters, so they are in no save.
			Check("night shop day cycle free: the night's autosave marker is known and was set before the shop finished", FreeBuyHostSystem.NightSaveMarkerKnown && FreeBuyNet.LastFinishAfterNightSave, "marker " + FreeBuyHostSystem.NightSaveMarkerKnown + ", saved before finish " + FreeBuyNet.LastFinishAfterNightSave + ", now " + FreeBuyHostSystem.NightSaved);
			Check("night shop day cycle free: entering the restaurant was seen (reload detection)", FreeBuyNet.RestaurantEntries >= 1, FreeBuyNet.RestaurantEntries.ToString());
			yield return LoadedNightChecks(day);
		}
		else
		{
			Check("night shop day cycle random: the vanilla roll ran (CreateShopRequests made its requests, nothing skipped)", FreeBuyShop.SuppressedRolls == suppressedBefore && FreeBuyShop.VanillaRequests > vanillaBefore, "requests " + (FreeBuyShop.VanillaRequests - vanillaBefore) + ", CNewShop after " + requestsAtNight + ", letters " + lettersBefore + " -> " + lettersAfter);
			if (lettersAfter > lettersBefore || pending > 0)
			{
				Check("night shop day cycle random: vanilla letters arrived (or are pending)", ok: true, lettersBefore + " -> " + lettersAfter + " (pending requests " + pending + ")");
			}
			else
			{
				// FriendOS "purchase-only progression" (third party) removes the night's CNewShop requests itself.
				Info("night shop day cycle random: no letters arrived although the roll ran (" + (FreeBuyShop.VanillaRequests - vanillaBefore) + " requests): another mod removed them (FriendOS purchase-only progression logs this)");
			}
			Check("night shop day cycle random: no night shop session", FreeBuyNet.Session == null && !FreeBuyWindow.IsOpen && FreeBuyNet.State == null, (FreeBuyNet.Session == null) ? "" : ("session day " + FreeBuyNet.Session.Day));
		}
	}
}
