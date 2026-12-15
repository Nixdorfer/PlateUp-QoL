using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Picker.FreeBuy;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker;

/// <summary>
/// Batch 3 WP08 self-test (--apcn-selftest-shopb3, with --apcn-selftest-startrun: title -> HQ -> new restaurant first).
/// Every check is named "shopb3.*" (screenshots: "screenshot shopb3_*.png").
/// <list type="number">
/// <item>Pure rules as the game runs them, the three settings (host scope, defaults, requirement).</item>
/// <item>Night 0: normal catalog with / without the renovation shop (no Decoration-tagged blueprint with it on).</item>
/// <item>Night 0, a test session: the right column (not ready / coins / blueprint cost), the coins follow SMoney,
/// red when the cart costs more than the coins; offscreen shots en / zh.</item>
/// <item>SDay set to 4, the day played (debug speedrun) in RANDOM mode: night 5 is the renovation night: the vanilla roll
/// is skipped entirely (no wallpaper / floor rolls inside), the renovation session opens by itself; its catalog = decoration /
/// special event blueprints + every visible wallpaper and floor; title, categories, shots en / zh.</item>
/// <item>Blueprint desk (a test entity CApplianceDeskIterate + CGrantsExtraBlueprint at night 5, HandleNewShop hands out
/// its letter): half price with the rule on; full price with the setting off, with the module off, and on a night without
/// the shop window; two half-price letters with a duplicator.</item>
/// <item>The renovation session finished with a wallpaper, a floor and a decoration blueprint: rolls without CShopEntity,
/// one letter. Then a paid session (decorFree off) whose coins cover one roll of two.</item>
/// </list>
/// Restores the night shop option, the three settings, the locale, SMoney and removes the test entities / deliveries.
/// </summary>
public partial class SelfTest
{
	private static bool ShopB3Only => Environment.GetCommandLineArgs().Contains("--apcn-selftest-shopb3");

	private IEnumerator ShopB3Run()
	{
		Step("shopb3: pure rules", ShopB3PureChecks);
		Step("shopb3: settings", ShopB3SettingsChecks);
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
			Skip("shopb3", "no restaurant (host / single player) reached");
			yield break;
		}
		NightShopMode originalMode = NativeMenu.NightShop;
		Locale originalLocale = Localisation.CurrentLocale;
		bool deskBefore = PickerSettings.NightShopDeskHalfPrice.Value;
		string renovationBefore = PickerSettings.RenovationMode.Value;
		bool decorFreeBefore = PickerSettings.RenovationDecorFree.Value;
		try
		{
			PickerSettings.NightShopDeskHalfPrice.Set(true);
			PickerSettings.RenovationMode.Set(PickerSettings.RenovationShop);
			PickerSettings.RenovationDecorFree.Set(true);
			NativeMenu.SetNightShop(NightShopMode.FreePurchase);
			yield return ClosePopupsAndWait();
			FreeBuyNet.TestReset();
			yield return null;
			if (!InRestaurant(out em))
			{
				yield break;
			}
			Step("shopb3: catalogs", delegate
			{
				ShopB3Catalogs(em);
			});
			yield return ShopB3RightColumn();
			yield return ShopB3RenovationNight();
		}
		finally
		{
			FreeBuyNet.TestExtraMachines.Clear();
			FreeBuyNet.TestKind = null;
			FreeBuyShop.TestRenovationShop = null;
			FreeBuyShop.TestMode = null;
			global::PlateUpQoL.Core.QolGate.Picker = true;
			SetLocale(originalLocale);
			NativeMenu.SetNightShop(originalMode);
			PickerSettings.NightShopDeskHalfPrice.Set(deskBefore);
			PickerSettings.RenovationMode.Set(renovationBefore);
			PickerSettings.RenovationDecorFree.Set(decorFreeBefore);
			Info("shopb3: options restored (night shop " + NativeMenu.NightShop + ", renovation " + PickerSettings.RenovationMode.Value + ", decor free " + PickerSettings.RenovationDecorFree.Value + ", desk half price " + PickerSettings.NightShopDeskHalfPrice.Value + ")");
		}
	}

	// ---------------------------------------------------------------- pure / settings

	private void ShopB3PureChecks()
	{
		Check("shopb3.pure.roll", FreeBuyRules.Roll(NightShopMode.Random, 5, renovationShop: true) == RollDecision.Skip && FreeBuyRules.Roll(NightShopMode.FreePurchase, 5, renovationShop: false) == RollDecision.SkipKeepDecorRolls && FreeBuyRules.Roll(NightShopMode.Random, 4, renovationShop: true) == RollDecision.Vanilla && FreeBuyRules.Roll(NightShopMode.FreePurchase, 0, renovationShop: true) == RollDecision.Vanilla && FreeBuyRules.Roll(NightShopMode.FreePurchase, 3, renovationShop: true) == RollDecision.Skip);
		Check("shopb3.pure.kind", FreeBuyRules.KindOf(10, renovationShop: true) == FreeBuyKind.Renovation && FreeBuyRules.KindOf(10, renovationShop: false) == FreeBuyKind.Normal && FreeBuyRules.KindOf(0, renovationShop: true) == FreeBuyKind.Normal);
		DeskHalfPriceLedger ledger = new DeskHalfPriceLedger();
		ledger.Add(7, FreeBuyRules.DeskLetterCount(canBeDuplicated: true, 1));
		Check("shopb3.pure.desk-ledger", ledger.Take(7) && ledger.Take(7) && !ledger.Take(7) && !ledger.Take(8) && FreeBuyRules.LetterPrice(45, DeskHalfPriceLedger.Halve(1f)) == 23);
		FreeBuySession session = new FreeBuySession(3, 5, FreeBuyKind.Renovation);
		session.SetMoney(120);
		FreeBuyState state = session.Snapshot(0);
		Check("shopb3.pure.state-kind-money", FreeBuyState.TryDecode(state.Encode(), out var back) && back.IsRenovation && back.Money == 120 && FreeBuyState.TryDecode("fbs1;s=1;v=1", out var old) && old.Money == -1 && !old.IsRenovation, state.Encode());
	}

	private void ShopB3SettingsChecks()
	{
		global::PlateUpQoL.Core.UI.QolCoreSelfTest.Registry("picker", Check, "picker.nightShop.deskHalfPrice", "picker.renovation.mode", "picker.renovation.decorFree");
		SettingDescriptor desk = QolSettings.Find("picker.nightShop.deskHalfPrice");
		SettingDescriptor mode = QolSettings.Find("picker.renovation.mode");
		SettingDescriptor free = QolSettings.Find("picker.renovation.decorFree");
		Check("shopb3.settings.host-scope", desk?.Scope == SettingScope.Host && mode?.Scope == SettingScope.Host && free?.Scope == SettingScope.Host);
		Check("shopb3.settings.defaults", desk != null && (bool)desk.Default && mode != null && (string)mode.Default == PickerSettings.RenovationShop && free != null && (bool)free.Default, desk?.Default + " / " + mode?.Default + " / " + free?.Default);
		Check("shopb3.settings.decorFree-requires-shop", free?.Requires == "picker.renovation.mode=shop" && mode != null && global::PlateUpQoL.Core.Settings.SettingsLayout.SectionOf(mode) == "gameplay/renovation" && desk != null && global::PlateUpQoL.Core.Settings.SettingsLayout.SectionOf(desk) == "gameplay/nightShop", free?.Requires);
	}

	// ---------------------------------------------------------------- catalogs (night 0)

	private void ShopB3Catalogs(EntityManager em)
	{
		List<ShopOptionFacts> options = FreeBuyShop.ReadOptions(em);
		Dictionary<int, ShopOptionFacts> byId = new Dictionary<int, ShopOptionFacts>();
		foreach (ShopOptionFacts o in options)
		{
			byId[o.Appliance] = o;
		}
		FreeBuyShop.TestRenovationShop = true;
		List<FreeBuyItem> normal = FreeBuyShop.BuildCatalog(em, FreeBuyKind.Normal);
		FreeBuyShop.TestRenovationShop = false;
		List<FreeBuyItem> before = FreeBuyShop.BuildCatalog(em, FreeBuyKind.Normal);
		FreeBuyShop.TestRenovationShop = true;
		List<FreeBuyItem> renovation = FreeBuyShop.BuildCatalog(em, FreeBuyKind.Renovation);
		bool Decoration(FreeBuyItem i) => byId.TryGetValue(i.Id, out var o) && (o.Tags & FreeBuyRules.TagDecoration) != 0;
		Info("shopb3 catalogs: normal " + normal.Count + " (renovation shop on), " + before.Count + " (off), renovation " + renovation.Count + " (" + renovation.Count((FreeBuyItem i) => i.Decor != null) + " wallpapers / floors)");
		List<string> leaked = normal.Where((FreeBuyItem i) => Decoration(i) || i.Decor != null).Select((FreeBuyItem i) => i.Name).ToList();
		Check("shopb3.catalog.normal-no-decorations", normal.Count > 0 && leaked.Count == 0, string.Join(", ", leaked.ToArray()));
		int decorationsBefore = before.Count(Decoration);
		if (options.Any((ShopOptionFacts o) => !o.IsRemoved && !o.SellAsUpgrade && o.Staple == 0 && (o.Tags & FreeBuyRules.TagDecoration) != 0))
		{
			Check("shopb3.catalog.renovation-off-keeps-old-catalog", decorationsBefore > 0 && before.Count > normal.Count, decorationsBefore + " decoration blueprints, " + before.Count + " vs " + normal.Count);
		}
		else
		{
			Skip("shopb3.catalog.renovation-off-keeps-old-catalog", "no live decoration option tonight");
		}
		List<string> wrong = renovation.Where((FreeBuyItem i) => i.Decor == null && !(byId.TryGetValue(i.Id, out var o) && FreeBuyRules.CanOffer(o, FreeBuyKind.Renovation, renovationShop: true))).Select((FreeBuyItem i) => i.Name).ToList();
		int decors = renovation.Count((FreeBuyItem i) => i.Decor != null);
		Check("shopb3.catalog.renovation-content", wrong.Count == 0 && decors == ApplianceRegistry.Decors.Count && decors > 0 && renovation.Where((FreeBuyItem i) => i.Decor != null).All((FreeBuyItem i) => i.Price == 0 && (i.CategoryKey == FreeBuyShop.WallpaperCategory || i.CategoryKey == FreeBuyShop.FloorCategory)), "decors " + decors + "/" + ApplianceRegistry.Decors.Count + ", wrong " + string.Join(", ", wrong.ToArray()));
		FreeBuyShop.TestRenovationShop = null;
	}

	// ---------------------------------------------------------------- right column (night 0)

	private static int ReadMoney(EntityManager em)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(SMoney));
		return (q.CalculateEntityCount() == 1) ? q.GetSingleton<SMoney>().Amount : (-1);
	}

	private static void WriteMoney(EntityManager em, int amount)
	{
		using EntityQuery q = em.CreateEntityQuery(typeof(SMoney));
		if (q.CalculateEntityCount() == 1)
		{
			q.SetSingleton(new SMoney
			{
				Amount = amount
			});
		}
	}

	private IEnumerator ShopB3Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
	}

	private IEnumerator ShopB3RightColumn()
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		int day = FreeBuyShop.DayOf(em);
		int moneyBefore = ReadMoney(em);
		FreeBuyNet.TestKind = FreeBuyKind.Normal;
		FreeBuyNet.TestStart(day);
		yield return WaitShopWindow("shopb3 right column", 20f);
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		if (session == null || window == null || !FreeBuyWindow.IsOpen || session.Catalog.Count == 0)
		{
			Check("shopb3.right.session", ok: false, "no session / window");
			yield break;
		}
		try
		{
			WriteMoney(em, 1000);
		}
		catch (Exception ex)
		{
			Info("shopb3: SMoney not writable: " + ex.Message);
		}
		yield return ShopB3Frames(3);
		window.TestRefresh();
		FreeBuyState state = FreeBuyNet.State;
		Check("shopb3.right.coins-follow-smoney", state != null && state.Money == ReadMoney(em) && window.MoneyText.Contains("$" + ReadMoney(em)), (state?.Money ?? -2) + " / " + ReadMoney(em) + " \"" + window.MoneyText + "\"");
		string me = FreeBuyWindow.ReadyText(state);
		Check("shopb3.right.not-ready-lists-this-player", state != null && state.NotReady.Contains(FreeBuyNet.LocalMachine) && window.ReadyInfo == me && !me.EndsWith("–"), "\"" + window.ReadyInfo + "\"");
		int id = session.Catalog.OrderByDescending((int c) => session.Price(c)).First();
		int price = session.Price(id);
		window.TestClickAdd(id);
		WriteMoney(em, price * 3 + 10);
		yield return ShopB3Frames(3);
		window.TestRefresh();
		Check("shopb3.right.cost-line", window.TotalText.Contains(ApplianceDetails.FormatPrice(FreeBuyNet.State.TotalPrice)) && FreeBuyNet.State.TotalPrice == price && !window.TotalIsRed, "\"" + window.TotalText + "\" red " + window.TotalIsRed);
		WriteMoney(em, Math.Max(0, price - 1));
		yield return ShopB3Frames(3);
		window.TestRefresh();
		Check("shopb3.right.over-budget-red", price > 0 && window.TotalIsRed && FreeBuyPanel.OverBudget(FreeBuyNet.State), "price " + price + ", coins " + ReadMoney(em) + ", red " + window.TotalIsRed);
		window.TestRenderPictures();
		Locale locale = Localisation.CurrentLocale;
		foreach ((Locale l, string t) in new (Locale, string)[2]
		{
			(Locale.English, "en"),
			(Locale.ChineseSimplified, "zh")
		})
		{
			SetLocale(l);
			yield return ShopB3Frames(2);
			window.TestRefresh();
			yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shopb3_right_column_" + t);
			Check("shopb3.right.lines-" + t, window.ReadyInfo.StartsWith(FreeBuyText.T(FreeBuyPanel.NotReadyText).Split('{')[0]) && window.MoneyText.StartsWith(FreeBuyText.T(FreeBuyPanel.MoneyText).Split('{')[0]) && window.TotalText.StartsWith(FreeBuyText.T(FreeBuyPanel.CostText).Split('{')[0]), window.ReadyInfo + " | " + window.MoneyText + " | " + window.TotalText);
		}
		SetLocale(locale);
		WriteMoney(em, Math.Max(price, 1) * 3);
		yield return ShopB3Frames(3);
		window.TestRefresh();
		Check("shopb3.right.not-red-when-affordable", !window.TotalIsRed);
		// Leave with nothing bought: empty the cart, Skip (1/1 ready closes the shop).
		FreeBuyNet.Send(FreeBuyOps.Clear);
		yield return ShopB3Frames(2);
		window.TestRefresh();
		window.TestToggleReady();
		float until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("shopb3.right.skip-closes", session.Done && !FreeBuyWindow.IsOpen && session.Spawned == 0);
		FreeBuyNet.TestKind = null;
		if (moneyBefore >= 0)
		{
			WriteMoney(em, moneyBefore);
		}
	}

	// ---------------------------------------------------------------- renovation night (a real night 5)

	private IEnumerator ShopB3RenovationNight()
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		FreeBuyNet.TestReset();
		// Random mode on purpose: the renovation shop opens on its night whatever the night shop mode.
		NativeMenu.SetNightShop(NightShopMode.Random);
		yield return ClosePopupsAndWait();
		if (!InRestaurant(out em))
		{
			yield break;
		}
		Step("shopb3: day 4 -> 5", delegate
		{
			using EntityQuery q = em.CreateEntityQuery(typeof(SDay));
			q.SetSingleton(new SDay
			{
				Day = 4
			});
			AllowDayStart(em);
			em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		});
		float until = Time.realtimeSinceStartup + 45f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && !(Count<SIsDayTime>(em) > 0 && FreeBuyShop.DayOf(em) == 5))
		{
			yield return ClosePopupsAndWait();
			yield return new WaitForSecondsRealtime(0.3f);
		}
		if (!InRestaurant(out em) || Count<SIsDayTime>(em) == 0 || FreeBuyShop.DayOf(em) != 5)
		{
			Check("shopb3.night5.day-started", ok: false, "day " + (InRestaurant(out em) ? FreeBuyShop.DayOf(em).ToString() : "?"));
			yield break;
		}
		yield return new WaitForSecondsRealtime(1f);
		int suppressedBefore = FreeBuyShop.SuppressedRolls;
		int decorRollsBefore = CountDecorRolls(em, shopOnly: true);
		Entity speedrun = em.CreateEntity(typeof(SIsDebugSpeedrun));
		until = Time.realtimeSinceStartup + 25f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && Count<SIsNightTime>(em) == 0)
		{
			yield return null;
		}
		if (InRestaurant(out em))
		{
			if (em.Exists(speedrun))
			{
				em.DestroyEntity(speedrun);
			}
		}
		if (!InRestaurant(out em) || Count<SIsNightTime>(em) == 0)
		{
			Check("shopb3.night5.night-came", ok: false);
			yield break;
		}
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
		Check("shopb3.night5.roll-skipped-entirely", FreeBuyShop.SuppressedRolls == suppressedBefore + 1 && FreeBuyShop.LastSuppressedDay == 5 && FreeBuyShop.LastRollDecision == RollDecision.Skip && CountDecorRolls(em, shopOnly: true) == decorRollsBefore, "suppressed " + suppressedBefore + " -> " + FreeBuyShop.SuppressedRolls + " (" + FreeBuyShop.LastRollDecision + "), shop rolls " + decorRollsBefore + " -> " + CountDecorRolls(em, shopOnly: true));
		yield return WaitShopWindow("shopb3 renovation", 25f);
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		Check("shopb3.night5.renovation-session-in-random-mode", session != null && session.Kind == FreeBuyKind.Renovation && session.Day == 5 && FreeBuyNet.LastStartReason == "the night's roll was skipped" && NativeMenu.NightShop == NightShopMode.Random, (session == null) ? "none" : (session.Kind + " day " + session.Day + " (" + FreeBuyNet.LastStartReason + ")"));
		if (session == null || window == null || !FreeBuyWindow.IsOpen || session.Catalog.Count == 0)
		{
			yield break;
		}
		List<int> decors = session.Catalog.Where((int c) => FreeBuyShop.DecorOf(c) != null).ToList();
		List<int> blueprints = session.Catalog.Where((int c) => FreeBuyShop.DecorOf(c) == null).ToList();
		Check("shopb3.night5.catalog-has-rolls", decors.Count == ApplianceRegistry.Decors.Count && decors.Count > 0 && decors.All((int c) => session.Price(c) == 0), decors.Count + " rolls, " + blueprints.Count + " blueprints");
		window.TestRefresh();
		Check("shopb3.night5.title", window.TitleText == FreeBuyText.F("Renovation shop · day {0}", 5), window.TitleText);
		Check("shopb3.night5.wallpaper-floor-categories", window.SideItems.Any((FreeBuyWindow.SideItem i) => i.Key == FreeBuyShop.WallpaperCategory && i.Count > 0 && i.Button.gameObject.activeSelf) && window.SideItems.Any((FreeBuyWindow.SideItem i) => i.Key == FreeBuyShop.FloorCategory && i.Count > 0 && i.Button.gameObject.activeSelf), string.Join(",", window.SideItems.Where((FreeBuyWindow.SideItem i) => i.Count > 0).Select((FreeBuyWindow.SideItem i) => i.Key + "=" + i.Count).ToArray()));
		window.TestRenderPictures();
		for (int i = 0; i < 40 && window.PendingPictures > 0; i++)
		{
			window.TestRenderPictures();
			yield return null;
		}
		Check("shopb3.night5.roll-pictures", window.Cells.Where((FreeBuyWindow.Cell c) => c.Item.Decor != null).All((FreeBuyWindow.Cell c) => c.Rendered && c.Icon.texture != null), window.Cells.Count((FreeBuyWindow.Cell c) => c.Item.Decor != null && c.Icon.texture == null) + " rolls without a picture");
		Locale locale = Localisation.CurrentLocale;
		foreach ((Locale l, string t) in new (Locale, string)[2]
		{
			(Locale.English, "en"),
			(Locale.ChineseSimplified, "zh")
		})
		{
			SetLocale(l);
			yield return ShopB3Frames(2);
			window.TestRefresh();
			yield return CaptureCanvas(window.RootObject.GetComponent<Canvas>(), "shopb3_renovation_" + t);
		}
		SetLocale(locale);
		yield return ShopB3Frames(2);
		// The blueprint desk while the renovation shop is open (HandleNewShop keeps running at night).
		yield return ShopB3Desk();
		if (!InRestaurant(out em) || FreeBuyNet.Session != session || !session.Open)
		{
			Check("shopb3.night5.session-still-open", ok: false);
			yield break;
		}
		// Finish: a wallpaper, a floor, a decoration blueprint.
		int wallpaper = decors.FirstOrDefault((int c) => FreeBuyShop.DecorOf(c).Type == LayoutMaterialType.Wallpaper);
		int floor = decors.FirstOrDefault((int c) => FreeBuyShop.DecorOf(c).Type == LayoutMaterialType.Floor);
		int blueprint = blueprints.FirstOrDefault();
		foreach (int c in new int[3] { wallpaper, floor, blueprint })
		{
			if (c != 0)
			{
				window.TestClickAdd(c);
			}
		}
		yield return ShopB3Frames(3);
		window.TestRefresh();
		window.TestToggleReady();
		until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return ShopB3Frames(2);
		int expectedRolls = (wallpaper != 0 ? 1 : 0) + (floor != 0 ? 1 : 0);
		List<Entity> delivered = FreeBuyShop.LastEntities.ToList();
		bool rollsOk = FreeBuyShop.LastDecorIds.Count == expectedRolls && delivered.Where((Entity e, int i) => FreeBuyShop.DecorOf(FreeBuyShop.LastIds[i]) != null).All((Entity e) => em.Exists(e) && em.HasComponent<CApplyDecor>(e) && !em.HasComponent<CShopEntity>(e));
		Check("shopb3.night5.finish-rolls-kept-after-day", session.Done && rollsOk, "rolls " + FreeBuyShop.LastDecorIds.Count + "/" + expectedRolls + ", entities " + delivered.Count);
		Check("shopb3.night5.finish-blueprint-letter", blueprint == 0 || (FreeBuyShop.LastIds.Contains(blueprint) && FreeBuyShop.LastLetters.Any((CLetterBlueprint b) => b.ApplianceID == blueprint)), (blueprint == 0) ? "no decoration blueprint tonight" : ("letter for " + blueprint));
		DestroyAll(em, delivered);
		// Paid rolls: the coins cover one of two.
		yield return ShopB3PaidRolls(wallpaper != 0 ? wallpaper : floor);
	}

	/// <summary>Wallpaper / floor roll entities (CApplyDecor), only the shop's (CShopEntity) or all.</summary>
	private static int CountDecorRolls(EntityManager em, bool shopOnly)
	{
		using EntityQuery q = shopOnly ? em.CreateEntityQuery(typeof(CApplyDecor), typeof(CShopEntity)) : em.CreateEntityQuery(typeof(CApplyDecor));
		return q.CalculateEntityCount();
	}

	private static void DestroyAll(EntityManager em, IEnumerable<Entity> entities)
	{
		foreach (Entity e in entities)
		{
			if (e != Entity.Null && em.Exists(e))
			{
				em.DestroyEntity(e);
			}
		}
	}

	private IEnumerator ShopB3PaidRolls(int roll)
	{
		if (roll == 0 || !InRestaurant(out var em))
		{
			Skip("shopb3.paid.one-of-two", "no roll in the catalog");
			yield break;
		}
		int moneyBefore = ReadMoney(em);
		PickerSettings.RenovationDecorFree.Set(false);
		FreeBuyNet.TestReset();
		FreeBuyNet.TestKind = FreeBuyKind.Renovation;
		FreeBuyNet.TestStart(FreeBuyShop.DayOf(em));
		yield return WaitShopWindow("shopb3 paid rolls", 20f);
		FreeBuySession session = FreeBuyNet.Session;
		FreeBuyWindow window = FreeBuyWindow.Instance;
		if (session == null || window == null || !session.Offers(roll))
		{
			Check("shopb3.paid.one-of-two", ok: false, "no session / roll not offered");
			FreeBuyNet.TestKind = null;
			yield break;
		}
		int price = session.Price(roll);
		WriteMoney(em, price + Math.Max(1, price / 2));
		window.TestClickAdd(roll);
		window.TestClickAdd(roll);
		yield return ShopB3Frames(3);
		window.TestRefresh();
		Check("shopb3.paid.price-and-red", price == FreeBuyRules.DecorPrice(free: false, FreeBuyShop.PriceMultiplier(em, out _, out _)) && price > 0 && window.TotalIsRed, "price " + price + ", red " + window.TotalIsRed);
		int coins = ReadMoney(em);
		window.TestToggleReady();
		float until = Time.realtimeSinceStartup + 5f;
		while (!session.Done && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return ShopB3Frames(2);
		Check("shopb3.paid.one-of-two", session.Done && FreeBuyShop.LastDecorIds.Count == 1 && FreeBuyShop.LastDecorUnpaid == 1 && FreeBuyShop.LastDecorSpent == price && ReadMoney(em) == coins - price, "delivered " + FreeBuyShop.LastDecorIds.Count + ", unpaid " + FreeBuyShop.LastDecorUnpaid + ", spent " + FreeBuyShop.LastDecorSpent + ", coins " + coins + " -> " + ReadMoney(em));
		DestroyAll(em, FreeBuyShop.LastEntities);
		FreeBuyNet.TestKind = null;
		PickerSettings.RenovationDecorFree.Set(true);
		if (moneyBefore >= 0)
		{
			WriteMoney(em, moneyBefore);
		}
	}

	// ---------------------------------------------------------------- blueprint desk (night 5)

	/// <summary>Letters (CLetterBlueprint) of <paramref name="appliance" /> now.</summary>
	/// <summary>
	/// Unopened blueprint letters for the appliance, plus letters already opened at the door (a third-party "auto open
	/// envelopes" mod turns a CLetterBlueprint into a CApplianceBlueprint + CForSale + CShopEntity in the same night).
	/// </summary>
	private static List<Entity> LettersOf(EntityManager em, int appliance)
	{
		List<Entity> list = new List<Entity>();
		using (EntityQuery q = em.CreateEntityQuery(typeof(CLetterBlueprint)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in all)
			{
				if (em.GetComponentData<CLetterBlueprint>(e).ApplianceID == appliance)
				{
					list.Add(e);
				}
			}
		}
		using (EntityQuery q = em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale), typeof(CShopEntity)))
		using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in all)
			{
				if (em.GetComponentData<CApplianceBlueprint>(e).Appliance == appliance)
				{
					list.Add(e);
				}
			}
		}
		return list;
	}

	private static int LetterPrice(EntityManager em, Entity e)
	{
		return em.HasComponent<CLetterBlueprint>(e) ? em.GetComponentData<CLetterBlueprint>(e).Price : em.GetComponentData<CForSale>(e).Price;
	}

	/// <summary>
	/// Gives the test desk a grant and waits for HandleNewShop to hand it out. Returns the new letters' prices (empty:
	/// not handed out in time).
	/// </summary>
	private IEnumerator ShopB3DeskGrant(Entity desk, int appliance, bool duplicable, List<int> prices, List<Entity> created)
	{
		prices.Clear();
		if (!InRestaurant(out var em) || !em.Exists(desk))
		{
			yield break;
		}
		HashSet<Entity> before = new HashSet<Entity>(LettersOf(em, appliance));
		em.SetComponentData(desk, new CGrantsExtraBlueprint
		{
			ID = appliance,
			CanBeDuplicated = duplicable
		});
		float until = Time.realtimeSinceStartup + 8f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out em) && em.Exists(desk) && em.GetComponentData<CGrantsExtraBlueprint>(desk).ID != 0)
		{
			yield return ClosePopupsAndWait();
			yield return null;
		}
		yield return null;
		if (!InRestaurant(out em))
		{
			yield break;
		}
		foreach (Entity e in LettersOf(em, appliance).Where((Entity e) => !before.Contains(e)))
		{
			created.Add(e);
			prices.Add(LetterPrice(em, e));
		}
	}

	private IEnumerator ShopB3Desk()
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		Appliance target = ApplianceRegistry.All.Where((Appliance a) => a.PurchaseCost >= 25 && a.PurchaseCost % 2 == 1).FirstOrDefault() ?? ApplianceRegistry.All.FirstOrDefault((Appliance a) => a.PurchaseCost >= 20);
		if (target == null)
		{
			Skip("shopb3.desk", "no priced appliance");
			yield break;
		}
		bool randomPrices = Count<CRandomiseShopPrices>(em) > 0;
		Entity desk = em.CreateEntity(typeof(CApplianceDeskIterate), typeof(CGrantsExtraBlueprint));
		em.SetComponentData(desk, new CApplianceDeskIterate
		{
			IsLocked = true,
			NextUpdateTime = float.MaxValue
		});
		List<Entity> created = new List<Entity>();
		List<int> prices = new List<int>();
		Entity duplicator = Entity.Null;
		int halvedBefore = DeskHalfPrice.Halved;
		try
		{
			Info("shopb3 desk: " + target.name + " (cost " + target.PurchaseCost + ")" + (randomPrices ? ", random prices card" : ""));
			// 1) Setting off: the vanilla price.
			PickerSettings.NightShopDeskHalfPrice.Set(false);
			yield return ShopB3DeskGrant(desk, target.ID, duplicable: false, prices, created);
			int full = prices.FirstOrDefault();
			Check("shopb3.desk.setting-off-full-price", prices.Count == 1 && full > 0 && DeskHalfPrice.Halved == halvedBefore, string.Join(",", prices.Select((int p) => p.ToString()).ToArray()));
			PickerSettings.NightShopDeskHalfPrice.Set(true);
			// 2) Rule on (renovation night, random mode): half price.
			yield return ShopB3DeskGrant(desk, target.ID, duplicable: false, prices, created);
			int half = prices.FirstOrDefault();
			Check("shopb3.desk.half-price", prices.Count == 1 && DeskHalfPrice.Halved == halvedBefore + 1 && (randomPrices || half == (full + 1) / 2) && DeskHalfPrice.HalvedLetters.Last().Value == half, "half " + half + ", full " + full + ", halved " + (DeskHalfPrice.Halved - halvedBefore) + ", recorded " + DeskHalfPrice.HalvedLetters.LastOrDefault().Value);
			// 3) Module off: exact vanilla.
			global::PlateUpQoL.Core.QolGate.Picker = false;
			yield return ShopB3DeskGrant(desk, target.ID, duplicable: false, prices, created);
			global::PlateUpQoL.Core.QolGate.Picker = true;
			// The module switch closed the shop window (by design); reopen it from the sidebar path before its heartbeat lapses.
			yield return null;
			if (!FreeBuyWindow.IsOpen)
			{
				FreeBuyWindow.OpenFromSidebar();
			}
			Check("shopb3.desk.module-off-full-price", prices.Count == 1 && (randomPrices || prices[0] == full) && DeskHalfPrice.Halved == halvedBefore + 1, string.Join(",", prices.Select((int p) => p.ToString()).ToArray()));
			// 4) A roll night (renovation shop off, random mode: no shop window): still half price (user U6, every night).
			FreeBuyShop.TestRenovationShop = false;
			yield return ShopB3DeskGrant(desk, target.ID, duplicable: false, prices, created);
			FreeBuyShop.TestRenovationShop = null;
			Check("shopb3.desk.roll-night-half-price", prices.Count == 1 && (randomPrices || prices[0] == half) && DeskHalfPrice.Halved == halvedBefore + 2, string.Join(",", prices.Select((int p) => p.ToString()).ToArray()));
			// 5) A duplicator: both copies half price.
			duplicator = em.CreateEntity(typeof(CBlueprintGrantDuplicator));
			yield return ShopB3DeskGrant(desk, target.ID, duplicable: true, prices, created);
			Check("shopb3.desk.duplicator-copies-half", prices.Count == 2 && (randomPrices || prices.All((int p) => p == half)) && DeskHalfPrice.Halved == halvedBefore + 4, string.Join(",", prices.Select((int p) => p.ToString()).ToArray()));
		}
		finally
		{
			global::PlateUpQoL.Core.QolGate.Picker = true;
			FreeBuyShop.TestRenovationShop = null;
			PickerSettings.NightShopDeskHalfPrice.Set(true);
			if (InRestaurant(out em))
			{
				DestroyAll(em, created);
				DestroyAll(em, new Entity[2] { desk, duplicator });
			}
		}
	}
}
