using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Kitchen;
using PlateUpQoL.Cards.Helpers;
using PlateUpQoL.Cards.Net;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Cards;

/// <summary>
/// In-game self-test, only active when the game is started with <c>--cardsmgr-selftest</c>.
/// Once card data is loaded (HQ is enough; a restaurant additionally covers "In this run"),
/// it drives the cards window programmatically, writes one PASS / FAIL / SKIP line per check to
/// D:/Proj/PlateUp/_test/CardsManager/result.txt, saves offscreen screenshots next to it and
/// ends with "SELFTEST DONE". Every preference it changes is put back.
/// </summary>
internal sealed class SelfTest : MonoBehaviour
{
	internal const string Argument = "--cardsmgr-selftest";

	/// <summary>Leave the title screen, enter the HQ and start a random restaurant before testing.</summary>
	internal const string StartRunArgument = "--cardsmgr-selftest-startrun";

	/// <summary>Quit the game once the self-test is done.</summary>
	internal const string QuitArgument = "--cardsmgr-selftest-quit";

	private const string OutputDirectory = "D:/Proj/PlateUp/_test/CardsManager";

	private string _resultPath;

	private int _passed;

	private int _failed;

	private static bool _armed;

	private static SelfTest _runner;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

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

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		// A MonoBehaviour created during mod activation is destroyed by the boot sequence before Start()
		// runs, so the runner is created lazily from a render callback once the game is ticking.
		Application.onBeforeRender += EnsureRunner;
		CardsModule.LogInfo("[selftest] armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		// Wait until the boot sequence is over (title screen or later); it destroys earlier objects.
		if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		if (_runnerStarted)
		{
			CardsModule.LogWarning("[selftest] runner was destroyed, restarting it");
		}
		GameObject gameObject = new GameObject("Cards Manager self-test");
		UnityEngine.Object.DontDestroyOnLoad(gameObject);
		_runner = gameObject.AddComponent<SelfTest>();
	}

	private float _nextHeartbeat;

	private void Update()
	{
		if (_finished || Time.realtimeSinceStartup < _nextHeartbeat)
		{
			return;
		}
		_nextHeartbeat = Time.realtimeSinceStartup + 15f;
		CardsModule.LogInfo("[selftest] heartbeat t=" + (int)Time.realtimeSinceStartup + " frame=" + Time.frameCount + " scene=" + GameInfo.CurrentScene + " menu=" + (UnityEngine.Object.FindObjectOfType<MainMenuView>() != null) + " play=" + Session.NetworkedPlayState);
	}

	private void OnDestroy()
	{
		CardsModule.LogInfo("[selftest] runner destroyed");
	}

	private void Log(string line)
	{
		CardsModule.LogInfo("[selftest] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception ex)
		{
			CardsModule.LogError("Self-test log failed: " + ex.Message);
		}
	}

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
		Log((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" — " + detail)));
	}

	private void Skip(string name, string reason)
	{
		Log("SKIP " + name + " — " + reason);
	}

	private void Run(string name, Func<string> test)
	{
		try
		{
			string detail = test();
			Check(name, ok: true, detail);
		}
		catch (Exception ex)
		{
			Check(name, ok: false, ex.GetType().Name + ": " + ex.Message);
		}
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
		{
			throw new Exception(message);
		}
	}

	private static IEnumerator Frames(int count)
	{
		for (int i = 0; i < count; i++)
		{
			yield return null;
		}
	}

	private static IEnumerator Seconds(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutputDirectory);
		_resultPath = Path.Combine(OutputDirectory, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("Cards Manager " + CardsModule.MOD_VERSION + " self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		if (HasArgument(StartRunArgument))
		{
			yield return StartRun();
		}
		float deadline = Time.realtimeSinceStartup + 900f;
		while (Time.realtimeSinceStartup < deadline && !DataReady())
		{
			yield return null;
		}
		if (!DataReady())
		{
			Check("ready", ok: false, "card data / preferences never became available");
			Log("SELFTEST DONE");
			yield break;
		}
		// Let the scene settle (menus, KitchenLib registration, other mods).
		float settle = Time.realtimeSinceStartup + 8f;
		while (Time.realtimeSinceStartup < settle)
		{
			yield return null;
		}
		Log("Scene: " + GameInfo.CurrentScene + ", locale: " + Localisation.CurrentLocale + ", host: " + NetworkHelper.IsHost());
		Locale originalLocale = Localisation.CurrentLocale;
		// Run the test body, flattening nested enumerators here so an exception anywhere is
		// reported as a FAIL line instead of silently stopping the coroutine.
		Stack<IEnumerator> stack = new Stack<IEnumerator>();
		stack.Push(Body());
		while (stack.Count > 0)
		{
			IEnumerator top = stack.Peek();
			bool moved;
			try
			{
				moved = top.MoveNext();
			}
			catch (Exception ex)
			{
				Check("selftest", ok: false, "aborted: " + ex);
				break;
			}
			if (!moved)
			{
				stack.Pop();
			}
			else if (top.Current is IEnumerator nested)
			{
				stack.Push(nested);
			}
			else
			{
				yield return top.Current;
			}
		}
		Localisation.CurrentLocale = originalLocale;
		CardsModal.Close();
		Log("Summary: " + _passed + " passed, " + _failed + " failed");
		Log("SELFTEST DONE");
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			Application.Quit();
		}
	}

	private static bool DataReady()
	{
		try
		{
			return GameData.Main != null && CardsModule.PrefManager != null && GameInfo.CurrentScene != SceneType.Null && UnlockHelpers.GetDisplayUnlocksEnumerable().Any();
		}
		catch (Exception)
		{
			return false;
		}
	}

	private IEnumerator Body()
	{
		PureChecks();
		yield return SelfHealChecks();
		Localisation.CurrentLocale = Locale.English;
		CardsModal.Open(CardsModal.CategoryAll);
		yield return Frames(3);
		CardsModal modal = CardsModal.Instance;
		Check("modal.open", CardsModal.IsOpen && modal != null && modal.CellCount > 0, "cells=" + (modal?.CellCount ?? 0));
		if (modal == null || modal.CellCount == 0)
		{
			yield break;
		}
		Run("window.fit", delegate
		{
			Vector2 canvas = modal.CanvasSize;
			Vector2 window = CardsModal.WindowSize * modal.WindowScale;
			Assert(modal.WindowScale > 0f && window.x <= canvas.x + 0.5f && window.y <= canvas.y + 0.5f, "window " + window + " does not fit canvas " + canvas);
			return "screen " + Screen.width + "x" + Screen.height + ", canvas " + canvas.x.ToString("0") + "x" + canvas.y.ToString("0") + ", scale " + modal.WindowScale.ToString("0.000");
		});
		List<Unlock> display = UnlockHelpers.GetDisplayUnlocksEnumerable().ToList();
		Check("catalog.count", modal.CellCount == display.Count, "window=" + modal.CellCount + ", catalog=" + display.Count);
		// Options moved from PreferenceSystem to F1 (Core registry); F1 over F7, Esc closes F1 only.
		global::PlateUpQoL.Core.UI.QolCoreSelfTest.Registry("cards", Check, "cards.mode", "cards.resetMode", "cards.groups", "cards.dayInterval", "cards.preventInvalidCombos");
		global::PlateUpQoL.Core.UI.QolCoreSelfTest.Gate("cards", Check);
		yield return global::PlateUpQoL.Core.UI.QolCoreSelfTest.Window("cards", Check, () => CardsModal.IsOpen);
		CategoryChecks(modal);
		yield return SearchChecks(modal);
		yield return ToggleChecks(modal);
		SnapshotWindowChecks(modal);
		FavouriteChecks(modal);
		HoverChecks(modal);
		ButtonChecks(modal);
		ModeChecks(modal);
		yield return ExternalModeCheck(modal);
		yield return UndoChecks(modal);
		RunChecks(modal);
		NetworkChecks();
		yield return ChannelChecks();
		yield return EssentialsChecks();
		yield return PictureChecks(modal);
		yield return DisabledLookChecks(modal);
		yield return SnapshotScreenshots(CardsModal.Instance);
		yield return Screenshots(CardsModal.Instance);
		CardsModal.Close();
		yield return Frames(2);
		Check("modal.close", !CardsModal.IsOpen);
	}

	private void PureChecks()
	{
		Run("pure.classify", delegate
		{
			Assert(CardRules.Classify(CardRules.DishMain, 0, isTheme: false, isCustomer: false) == CardKind.Main, "main");
			Assert(CardRules.Classify(CardRules.DishBase, 0, isTheme: false, isCustomer: false) == CardKind.Main, "base counts as main");
			Assert(CardRules.Classify(CardRules.DishSide, 0, isTheme: false, isCustomer: false) == CardKind.Side, "side");
			Assert(CardRules.Classify(CardRules.DishStarter, 0, isTheme: false, isCustomer: false) == CardKind.Starter, "starter");
			Assert(CardRules.Classify(CardRules.DishDessert, 0, isTheme: false, isCustomer: false) == CardKind.Dessert, "dessert");
			Assert(CardRules.Classify(CardRules.DishExtra, 0, isTheme: false, isCustomer: false) == CardKind.Extra, "extra");
			Assert(CardRules.Classify(6, 0, isTheme: false, isCustomer: false) == CardKind.OtherDish, "null dish");
			Assert(CardRules.Classify(-1, CardRules.CardFranchiseTier, isTheme: false, isCustomer: false) == CardKind.Franchise, "franchise");
			Assert(CardRules.Classify(-1, CardRules.CardThemeUnlock, isTheme: true, isCustomer: false) == CardKind.Themes, "theme");
			Assert(CardRules.Classify(-1, CardRules.CardHeat, isTheme: false, isCustomer: false) == CardKind.HeatChill, "heat");
			Assert(CardRules.Classify(-1, CardRules.CardChill, isTheme: false, isCustomer: false) == CardKind.HeatChill, "chill");
			Assert(CardRules.Classify(-1, CardRules.CardHalloweenTrick, isTheme: false, isCustomer: false) == CardKind.Halloween, "halloween");
			Assert(CardRules.Classify(-1, CardRules.CardSetting, isTheme: false, isCustomer: false) == CardKind.Settings, "setting");
			Assert(CardRules.Classify(-1, CardRules.CardDefault, isTheme: false, isCustomer: true) == CardKind.Customers, "customers");
			Assert(CardRules.Classify(-1, CardRules.CardDefault, isTheme: false, isCustomer: false) == CardKind.Effects, "effects");
			Assert(CardRules.Classify(-1, CardRules.CardContract, isTheme: false, isCustomer: false) == CardKind.Other, "contract");
			return "";
		});
		Run("pure.search", delegate
		{
			string[] fields = new string[3] { "Burgers", "汉堡", "Serve burgers" };
			Assert(CardRules.MatchesSearch("", fields, 5), "empty query");
			Assert(CardRules.MatchesSearch("burg", fields, 5), "prefix");
			Assert(CardRules.MatchesSearch("BURGERS serve", fields, 5), "two words, case");
			Assert(CardRules.MatchesSearch("汉堡", fields, 5), "chinese");
			Assert(!CardRules.MatchesSearch("pizza", fields, 5), "no match");
			Assert(CardRules.MatchesSearch("12345", fields, 12345), "id");
			Assert(!CardRules.MatchesSearch("burg pizza", fields, 5), "all words required");
			return "";
		});
		Run("pure.favourites", delegate
		{
			HashSet<int> ids = CardRules.ParseIds(" 3, -7,abc,,3;12 ");
			Assert(ids.SetEquals(new int[3] { 3, -7, 12 }), "parse: " + string.Join(",", ids));
			Assert(CardRules.FormatIds(new int[4] { 12, 3, -7, 3 }) == "-7,3,12", "format");
			Assert(CardRules.ParseIds(CardRules.FormatIds(ids)).SetEquals(ids), "round trip");
			return "";
		});
		Run("pure.richtext", delegate
		{
			string text = CardRules.StripRichText("<sprite name=\"coin\"> Gain <b>5</b><br>more <style=desc>x</style>");
			Assert(text == "Gain 5\nmore x", "got '" + text + "'");
			return "";
		});
		Run("pure.snapshot", delegate
		{
			CategorySnapshot snapshot = new CategorySnapshot();
			snapshot.Take(CardsModal.CategoryEnabled, "", new int[3] { 1, 2, 3 });
			Assert(!snapshot.NeedsRetake(CardsModal.CategoryEnabled, "", reenter: false) && snapshot.Contains(2), "kept while the category stays selected");
			Assert(snapshot.NeedsRetake(CardsModal.CategoryEnabled, "", reenter: true) && snapshot.NeedsRetake(CardsModal.CategoryEnabled, "x", reenter: false) && snapshot.NeedsRetake(CardsModal.CategoryDisabled, "", reenter: false), "retaken on re-entry / search / other category");
			Assert(CategorySnapshot.IsStateCategory(CardsModal.CategoryDisabled) && !CategorySnapshot.IsStateCategory(CardsModal.CategoryAll), "state categories");
			return "";
		});
		Run("pure.greyscale", delegate
		{
			byte[] rgba = new byte[16] { 128, 64, 200, 255, 220, 30, 30, 255, 240, 240, 240, 255, 0, 0, 0, 0 };
			CardGreyscale.ToHsv(128, 64, 200, out var purple, out var _, out var _);
			byte[] grey = CardGreyscale.Greyscale(rgba, purple);
			Assert(grey[0] == 128 && grey[1] == 64 && grey[2] == 200, "kind colour kept");
			Assert(grey[4] == grey[5] && grey[5] == grey[6] && grey[8] == grey[9] && grey[15] == 0, "others grey, alpha kept");
			return "";
		});
		Run("pure.essentials", delegate
		{
			EssentialsPlanner.Needs needs = new EssentialsPlanner.Needs();
			needs.Processes.Add(new EssentialsPlanner.ProcessNeed(1, 100, 1));
			needs.Ingredients.Add(new EssentialsPlanner.ItemNeed(10, 200, dedicated: true));
			EssentialsPlanner.KitchenState kitchen = new EssentialsPlanner.KitchenState();
			Assert(EssentialsPlanner.Plan(needs, kitchen).Count == 2, "empty kitchen");
			kitchen.Processes.Add(1);
			kitchen.Items.Add(10);
			Assert(EssentialsPlanner.Plan(needs, kitchen).Count == 0, "nothing twice");
			return "";
		});
		Run("lang.resolve", delegate
		{
			Assert(CMText.ResolveChinese(Locale.ChineseSimplified), "simplified");
			Assert(CMText.ResolveChinese(Locale.ChineseTraditional), "traditional");
			Assert(!CMText.ResolveChinese(Locale.English), "english");
			return "";
		});
	}

	private void CategoryChecks(CardsModal modal)
	{
		List<string> keys = modal.CategoryKeys();
		Log("Categories: " + string.Join(", ", keys.Select((string k) => k + "=" + modal.CategoryCount(k) + (modal.IsCategoryShown(k) ? "" : "(hidden)"))));
		Run("categories.partition", delegate
		{
			int all = modal.CategoryCount(CardsModal.CategoryAll);
			int kinds = keys.Where((string k) => k.StartsWith("kind:", StringComparison.Ordinal)).Sum((string k) => modal.CategoryCount(k));
			Assert(all == modal.CellCount, "all=" + all + " cells=" + modal.CellCount);
			Assert(kinds == all, "kind categories sum " + kinds + " != all " + all);
			int enabled = modal.CategoryCount(CardsModal.CategoryEnabled);
			int disabled = modal.CategoryCount(CardsModal.CategoryDisabled);
			Assert(enabled + disabled == all, "enabled " + enabled + " + disabled " + disabled + " != " + all);
			return "all=" + all + ", enabled=" + enabled + ", disabled=" + disabled;
		});
		Run("categories.required", delegate
		{
			foreach (string key in new string[3] { CardsModal.CategoryEnabled, CardsModal.CategoryAll, CardsModal.CategoryFavourites })
			{
				Assert(modal.IsCategoryShown(key), key + " hidden");
			}
			Assert(modal.CategoryCount("kind:Main") > 0, "no mains");
			Assert(modal.CategoryCount("kind:Side") > 0, "no sides");
			Assert(modal.CategoryCount("kind:Themes") > 0, "no themes");
			Assert(modal.CategoryCount("kind:Effects") > 0, "no effects");
			foreach (string key2 in keys)
			{
				if (key2.StartsWith("kind:", StringComparison.Ordinal) && modal.CategoryCount(key2) == 0)
				{
					Assert(!modal.IsCategoryShown(key2), "empty " + key2 + " is shown");
				}
			}
			return "";
		});
		Run("categories.select", delegate
		{
			modal.TestSelectCategory("kind:Main");
			Assert(modal.SelectedCategory == "kind:Main", "selection");
			Assert(modal.VisibleCount == modal.CategoryCount("kind:Main"), "visible " + modal.VisibleCount + " != " + modal.CategoryCount("kind:Main"));
			foreach (int id in modal.VisibleIds())
			{
				UnlockHelpers.TryGetUnlock(id, out var unlock);
				Assert(unlock is Dish, id + " is not a dish");
			}
			modal.TestSelectCategory(CardsModal.CategoryAll);
			Assert(modal.VisibleCount == modal.CellCount, "all visible");
			return "mains=" + modal.CategoryCount("kind:Main");
		});
	}

	private IEnumerator SearchChecks(CardsModal modal)
	{
		Unlock dish = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is Dish && !string.IsNullOrWhiteSpace(u.Info?.Get(Locale.English)?.Name));
		if (dish == null)
		{
			Skip("search.name", "no dish with an English name");
		}
		else
		{
			string name = dish.Info.Get(Locale.English).Name;
			Run("search.name", delegate
			{
				modal.TestSelectCategory("kind:Side");
				modal.TestSetSearch(name);
				Assert(modal.SelectedCategory == CardsModal.CategoryAll, "searching should switch to All");
				Assert(modal.VisibleIds().Contains(dish.ID), "'" + name + "' not found");
				return "'" + name + "' -> " + modal.VisibleCount + " result(s)";
			});
			Run("search.id", delegate
			{
				modal.TestSetSearch(dish.ID.ToString(CultureInfo.InvariantCulture));
				Assert(modal.VisibleIds().Contains(dish.ID), "id not found");
				return modal.VisibleCount + " result(s)";
			});
		}
		Run("search.none", delegate
		{
			modal.TestSetSearch("zzqxj no such card");
			Assert(modal.VisibleCount == 0, modal.VisibleCount + " results");
			return "";
		});
		modal.TestSetSearch("");
		Check("search.clear", modal.VisibleCount == modal.CellCount, modal.VisibleCount + "/" + modal.CellCount);
		yield return null;
	}

	private IEnumerator ToggleChecks(CardsModal modal)
	{
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is UnlockCard && u.IsUnlockable) ?? UnlockHelpers.GetDisplayUnlocksEnumerable().First();
		string key = card.ID.ToString(CultureInfo.InvariantCulture);
		bool before = UnlockHelpers.GetEnabledState(card);
		DateTime started = DateTime.Now.AddSeconds(-1.0);
		bool clicked = false;
		Run("toggle.enabled", delegate
		{
			Assert(modal.TestClick(card.ID), "cell not found");
			clicked = true;
			bool after = UnlockHelpers.GetEnabledState(card);
			Assert(after == !before, "state did not change");
			Assert(CardsModule.PrefManager.Get<bool>(key) == after, "preference \"" + key + "\" not updated");
			string badges = modal.CellBadges(card.ID);
			Assert(badges != null && badges.StartsWith(after ? "√" : "×", StringComparison.Ordinal), "badge " + badges);
			return "\"" + key + "\": " + before + " -> " + after + ", badges " + badges;
		});
		yield return Seconds(0.5f);
		Run("toggle.persisted", delegate
		{
			string file = FindPreferenceFile(started);
			Assert(file != null, "cards.json was not written after the toggle (" + global::PlateUpQoL.Core.Settings.Registry.CardsSettings.Data.Path + ")");
			return file;
		});
		if (clicked)
		{
			modal.TestClick(card.ID);
		}
		Check("toggle.restored", UnlockHelpers.GetEnabledState(card) == before);
		List<Unlock> pair = (from u in UnlockHelpers.GetDisplayUnlocksEnumerable()
			where UnlockHelpers.GetEnabledState(u) == before
			select u).Take(2).ToList();
		Run("batch.set", delegate
		{
			Assert(pair.Count == 2, "need two cards");
			int changed = CardPreferenceBatch.Set(pair, autoAdd: false, !before);
			bool ok = pair.All((Unlock u) => UnlockHelpers.GetEnabledState(u) == !before);
			int restored = CardPreferenceBatch.Set(pair, autoAdd: false, before);
			CardsModule.BumpSettingsRevision();
			Assert(changed == 2 && ok, "changed=" + changed);
			Assert(restored == 2 && pair.All((Unlock u) => UnlockHelpers.GetEnabledState(u) == before), "restore failed");
			return "2 cards toggled and restored";
		});
	}

	/// <summary>cards.json (Core side file that replaced the PreferenceSystem CardsManager file) when written since <paramref name="since"/>.</summary>
	private static string FindPreferenceFile(DateTime since)
	{
		string file = global::PlateUpQoL.Core.Settings.Registry.CardsSettings.Data.Path;
		return File.Exists(file) && File.GetLastWriteTime(file) >= since ? file : null;
	}

	private void FavouriteChecks(CardsModal modal)
	{
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => !CardCatalog.IsFavourite(u.ID));
		if (card == null)
		{
			Skip("favourite", "every card is already a favourite");
			return;
		}
		int before = modal.CategoryCount(CardsModal.CategoryFavourites);
		Run("favourite.toggle", delegate
		{
			Assert(modal.TestToggleFavourite(card.ID), "cell not found");
			Assert(CardCatalog.IsFavourite(card.ID), "not a favourite");
			Assert(modal.CategoryCount(CardsModal.CategoryFavourites) == before + 1, "count " + modal.CategoryCount(CardsModal.CategoryFavourites));
			string stored = CardsModule.PrefManager.Get<string>("Favourites");
			Assert(CardRules.ParseIds(stored).Contains(card.ID), "preference \"Favourites\" = " + stored);
			modal.TestSelectCategory(CardsModal.CategoryFavourites);
			Assert(modal.VisibleIds().Contains(card.ID), "not listed under Favourites");
			modal.TestSelectCategory(CardsModal.CategoryAll);
			return "Favourites=" + stored;
		});
		modal.TestToggleFavourite(card.ID);
		Check("favourite.restored", !CardCatalog.IsFavourite(card.ID) && modal.CategoryCount(CardsModal.CategoryFavourites) == before);
	}

	private void HoverChecks(CardsModal modal)
	{
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u.Requires != null && u.Requires.Any((Unlock r) => r != null)) ?? UnlockHelpers.GetDisplayUnlocksEnumerable().First();
		Run("hover.tooltip", delegate
		{
			modal.TestSelectCategory(CardsModal.CategoryAll);
			Assert(modal.TestHover(card.ID), "tooltip not shown");
			string text = modal.TooltipText;
			Assert(text.Contains(CMText.Escape(CardRules.StripRichText(UnlockHelpers.GetDisplayName(card)))), "name missing");
			Assert(text.Contains(CMText.Get("autoadd") + ":"), "auto-add status missing");
			if (card.Requires != null && card.Requires.Any((Unlock r) => r != null))
			{
				Assert(text.Contains(CMText.Get("requires") + ":"), "requires missing");
			}
			modal.TestHideTooltip();
			Assert(!modal.TooltipVisible, "tooltip did not hide");
			return "card " + card.ID + ", " + text.Length + " chars";
		});
	}

	/// <summary>
	/// F7 is read in the window object's Update. That object is created lazily by a render callback and
	/// recreated when it disappears, so F7 works before the window was ever opened from a menu.
	/// </summary>
	private IEnumerator SelfHealChecks()
	{
		float end = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < end && (CardsModal.Instance == null || Time.frameCount - CardsModal.LastUpdateFrame > 2))
		{
			yield return null;
		}
		Check("f7.listener", CardsModal.Instance != null && Time.frameCount - CardsModal.LastUpdateFrame <= 2, "window object exists and updates before any menu opened it (heals so far: " + CardsModal.HealCount + ")");
		if (CardsModal.IsOpen || CardsModal.Instance == null)
		{
			yield break;
		}
		int heals = CardsModal.HealCount;
		UnityEngine.Object.Destroy(CardsModal.Instance.gameObject);
		yield return null;
		end = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < end && (CardsModal.Instance == null || Time.frameCount - CardsModal.LastUpdateFrame > 2))
		{
			yield return null;
		}
		Check("f7.selfheal", CardsModal.Instance != null && CardsModal.HealCount > heals && Time.frameCount - CardsModal.LastUpdateFrame <= 2, "destroyed window object was recreated (heals " + heals + " -> " + CardsModal.HealCount + ")");
	}

	private void ButtonChecks(CardsModal modal)
	{
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u.IsUnlockable && !UnlockHelpers.GetAutoAddState(u));
		if (card == null)
		{
			Skip("autoadd.label", "no card with auto-add off");
			return;
		}
		modal.TestSelectCategory(CardsModal.CategoryAll);
		string key = card.ID.ToString(CultureInfo.InvariantCulture) + "_AutoAdd";
		bool toggled = false;
		Run("autoadd.label", delegate
		{
			string off = modal.AutoLabel(card.ID);
			Assert(off != null && !off.StartsWith("√", StringComparison.Ordinal), "label while off: " + off);
			Assert(modal.TestToggleAutoAdd(card.ID), "cell not found");
			toggled = true;
			string on = modal.AutoLabel(card.ID);
			Assert(CardsModule.PrefManager.Get<bool>(key), "preference \"" + key + "\" not set");
			Assert(on != null && on.StartsWith("√", StringComparison.Ordinal), "label while on: " + on);
			return "'" + off + "' -> '" + on + "'";
		});
		if (toggled)
		{
			modal.TestToggleAutoAdd(card.ID);
		}
		Check("autoadd.restored", !UnlockHelpers.GetAutoAddState(card) && !CardsModule.PrefManager.Get<bool>(key) && modal.AutoLabel(card.ID) != null && !modal.AutoLabel(card.ID).StartsWith("√", StringComparison.Ordinal));
		Run("hover.buttons", delegate
		{
			Assert(modal.TestHoverPart(card.ID, autoButton: true) && modal.TooltipText.Contains(CMText.Get("tip.autoadd.button")), "auto-add button tooltip: " + modal.TooltipText);
			Assert(modal.TestHoverPart(card.ID, autoButton: false) && (modal.TooltipText.Contains(CMText.Get("tip.run.add")) || modal.TooltipText.Contains(CMText.Get("tip.run.remove"))), "run button tooltip: " + modal.TooltipText);
			Assert(modal.TestHoverMode(2) && modal.TooltipText.Contains(CMText.Get("tip.mode")) && modal.TooltipText.Contains(CMText.Get("mode.whitelist.help")), "mode button tooltip: " + modal.TooltipText);
			modal.TestHideTooltip();
			return "auto-add, run and mode buttons explain themselves";
		});
	}

	/// <summary>The mode can be reset by the game (new run / entering HQ) while the window is open.</summary>
	private IEnumerator ExternalModeCheck(CardsModal modal)
	{
		int original = CardsModule.PrefManager.Get<int>("Mode");
		int other = (original + 2) % 3;
		CardsModule.PrefManager.Set("Mode", other);
		CardsModule.NotifyPreferencesChanged();
		yield return Frames(3);
		int shown = modal.HighlightedMode();
		bool infoOk = modal.InfoText.Contains(CMText.Get(other switch
		{
			2 => "mode.whitelist",
			1 => "mode.blacklist",
			_ => "mode.vanilla",
		} + ".help"));
		CardsModule.PrefManager.Set("Mode", original);
		CardsModule.NotifyPreferencesChanged();
		yield return Frames(3);
		Check("mode.external", shown == other && infoOk, "mode set outside the window " + original + " -> " + other + ", button shown " + shown + ", info " + (infoOk ? "updated" : "stale"));
		Check("mode.external.restored", CardsModule.PrefManager.Get<int>("Mode") == original && modal.HighlightedMode() == original);
	}

	private void ModeChecks(CardsModal modal)
	{
		int original = CardsModule.PrefManager.Get<int>("Mode");
		int other = (original + 1) % 3;
		Run("mode.switch", delegate
		{
			modal.TestSetMode(other);
			Assert(CardsModule.PrefManager.Get<int>("Mode") == other, "mode not stored");
			Assert(CardsModule.WhitelistModeEnabled == (other == 2), "whitelist flag");
			return original + " -> " + other;
		});
		modal.TestSetMode(original);
		Check("mode.restored", CardsModule.PrefManager.Get<int>("Mode") == original);
	}

	private void RunChecks(CardsModal modal)
	{
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			Skip("run.category", "not in a restaurant (scene " + GameInfo.CurrentScene + ")");
			return;
		}
		Run("run.category", delegate
		{
			HashSet<int> active = CardCatalog.ReadActiveIds();
			int expected = UnlockHelpers.GetDisplayUnlocksEnumerable().Count((Unlock u) => active.Contains(u.ID));
			Assert(modal.IsCategoryShown(CardsModal.CategoryRun), "In this run hidden");
			Assert(modal.CategoryCount(CardsModal.CategoryRun) == expected, "count " + modal.CategoryCount(CardsModal.CategoryRun) + " != " + expected);
			return expected + " card(s) in this run";
		});
	}

	/// <summary>
	/// Enabled / Disabled keep the list taken when they were entered: a card toggled there stays in place
	/// until the category is entered again.
	/// </summary>
	private void SnapshotWindowChecks(CardsModal modal)
	{
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is UnlockCard && u.IsUnlockable && UnlockHelpers.GetEnabledState(u));
		if (card == null)
		{
			Skip("snapshot.enabled", "no enabled card");
			return;
		}
		bool changed = false;
		Run("snapshot.enabled", delegate
		{
			modal.TestSetSearch("");
			modal.TestSelectCategory(CardsModal.CategoryEnabled);
			Assert(modal.SnapshotActive && modal.VisibleIds().Contains(card.ID), "card not listed under Enabled");
			int visible = modal.VisibleCount;
			Assert(modal.TestClick(card.ID), "cell not found");
			changed = true;
			Assert(!UnlockHelpers.GetEnabledState(card), "card was not disabled");
			Assert(modal.VisibleIds().Contains(card.ID) && modal.VisibleCount == visible, "disabled card vanished from Enabled at once");
			Assert(modal.CellBadges(card.ID).StartsWith("×", StringComparison.Ordinal), "badge " + modal.CellBadges(card.ID));
			// Toggling back (symmetric) keeps it in place too.
			modal.TestClick(card.ID);
			modal.TestClick(card.ID);
			Assert(modal.VisibleIds().Contains(card.ID), "card moved while toggling");
			modal.TestSelectCategory(CardsModal.CategoryAll);
			modal.TestSelectCategory(CardsModal.CategoryEnabled);
			Assert(!modal.VisibleIds().Contains(card.ID), "still listed after re-entering Enabled");
			return visible + " shown while toggling; gone after re-entering";
		});
		Run("snapshot.disabled", delegate
		{
			modal.TestSelectCategory(CardsModal.CategoryDisabled);
			Assert(modal.VisibleIds().Contains(card.ID), "disabled card not listed under Disabled");
			Assert(modal.TestClick(card.ID) && UnlockHelpers.GetEnabledState(card), "could not enable");
			changed = false;
			Assert(modal.VisibleIds().Contains(card.ID), "enabled card vanished from Disabled at once");
			modal.TestSelectCategory(CardsModal.CategoryDisabled);
			Assert(!modal.VisibleIds().Contains(card.ID), "still listed after re-entering Disabled");
			return "";
		});
		if (changed)
		{
			modal.TestClick(card.ID);
		}
		modal.TestSelectCategory(CardsModal.CategoryAll);
		Check("snapshot.restored", UnlockHelpers.GetEnabledState(card));
	}

	/// <summary>
	/// Screenshots for the stable Enabled list: a card disabled in Enabled keeps its cell (× badge, grey
	/// picture) until Enabled is entered again. Uses the first card of the grid so it is on screen.
	/// </summary>
	private IEnumerator SnapshotScreenshots(CardsModal modal)
	{
		Localisation.CurrentLocale = Locale.ChineseSimplified;
		yield return Frames(3);
		modal = CardsModal.Instance;
		modal.TestSetSearch("");
		modal.TestSelectCategory(CardsModal.CategoryEnabled);
		// The first cell of the grid, so the screenshot shows it.
		int id = modal.VisibleIds().FirstOrDefault((int i) => UnlockHelpers.TryGetUnlock(i, out var u) && u.IsUnlockable && UnlockHelpers.GetEnabledState(u));
		if (id == 0 || !UnlockHelpers.TryGetUnlock(id, out var card))
		{
			Skip("snapshot.screenshot", "no enabled card at the top of Enabled");
			yield break;
		}
		int visible = modal.VisibleCount;
		bool changed = modal.TestClick(id);
		float end = Time.realtimeSinceStartup + 15f;
		while (Time.realtimeSinceStartup < end && (modal.GreyPicturesQueued > 0 || modal.PicturesQueued > 0))
		{
			yield return null;
		}
		yield return Frames(2);
		bool ok = false;
		string message = "";
		string kept = "modal_enabled_disabled_kept.png";
		yield return modal.CaptureTo(Path.Combine(OutputDirectory, kept), delegate(bool success, string result)
		{
			ok = success;
			message = result;
		});
		modal.TestCellLook(id, out var grey, out var _, out var _, out var _, out var _, out var _, out var _);
		bool stillListed = modal.SnapshotActive && modal.VisibleIds().Contains(id) && modal.VisibleCount == visible;
		Check("snapshot.screenshot.kept", changed && ok && stillListed && !UnlockHelpers.GetEnabledState(card) && grey && modal.CellBadges(id).StartsWith("×", StringComparison.Ordinal), "card " + id + " (" + CardRules.StripRichText(UnlockHelpers.GetDisplayName(card)) + ") disabled in Enabled: listed=" + stillListed + ", grey=" + grey + ", badges " + modal.CellBadges(id) + ", " + visible + " cells; " + message);
		modal.TestSelectCategory(CardsModal.CategoryAll);
		modal.TestSelectCategory(CardsModal.CategoryEnabled);
		yield return Frames(2);
		ok = false;
		string gone = "modal_enabled_reentered.png";
		yield return modal.CaptureTo(Path.Combine(OutputDirectory, gone), delegate(bool success, string result)
		{
			ok = success;
			message = result;
		});
		Check("snapshot.screenshot.reentered", ok && !modal.VisibleIds().Contains(id) && modal.VisibleCount == visible - 1, "after re-entering Enabled: " + modal.VisibleCount + " cells, card listed=" + modal.VisibleIds().Contains(id) + "; " + message);
		if (changed && !UnlockHelpers.GetEnabledState(card))
		{
			CardPreferenceBatch.Set(new Unlock[1] { card }, autoAdd: false, value: true);
			CardsModule.BumpSettingsRevision();
		}
		modal.TestSelectCategory(CardsModal.CategoryAll);
		Localisation.CurrentLocale = Locale.English;
		yield return Frames(3);
		Check("snapshot.screenshot.restored", UnlockHelpers.GetEnabledState(card));
	}

	/// <summary>
	/// Disabled cells: grey picture, but the kind colour stays (card face frame / title outline, frame
	/// around icon pictures, outline of the name).
	/// </summary>
	private IEnumerator DisabledLookChecks(CardsModal modal)
	{
		Unlock face = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => !(u is Dish) && CardPictures.TryGet(u, out var t, out var f) == CardPictures.Result.Ready && t != null && f);
		Unlock icon = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is Dish d && d.IconPrefab != null && CardPictures.TryGet(u, out var t2, out var f2) == CardPictures.Result.Ready && t2 != null && !f2);
		List<Unlock> samples = new Unlock[2] { face, icon }.Where((Unlock u) => u != null).ToList();
		if (samples.Count == 0)
		{
			Skip("look.disabled", "no rendered sample pictures");
			yield break;
		}
		Dictionary<Unlock, bool> before = samples.ToDictionary((Unlock u) => u, UnlockHelpers.GetEnabledState);
		CardPreferenceBatch.Set(samples, autoAdd: false, value: false);
		CardsModule.BumpSettingsRevision();
		modal.TestSetSearch("");
		modal.TestSelectCategory(CardsModal.CategoryDisabled);
		float end = Time.realtimeSinceStartup + 15f;
		while (Time.realtimeSinceStartup < end && (modal.GreyPicturesQueued > 0 || modal.PicturesQueued > 0))
		{
			yield return null;
		}
		yield return Frames(2);
		foreach (Unlock unlock in samples)
		{
			string name = (unlock == face) ? "look.disabled.face" : "look.disabled.icon";
			Run(name, delegate
			{
				Assert(modal.TestCellLook(unlock.ID, out var grey, out var cardFace, out var shown, out var frame, out var frameShown, out var outline, out var outlineOn), "cell not found");
				Assert(grey && shown != null, "picture is not the greyscale copy");
				Color kind = unlock.Colour;
				kind.a = 1f;
				Assert(outlineOn && Near(outline, kind), "name outline " + outline + " (on=" + outlineOn + ") is not the kind colour " + kind);
				Color32[] pixels = shown.GetPixels32();
				int coloured = pixels.Count((Color32 p) => p.a > 128 && (Math.Abs(p.r - p.g) > 12 || Math.Abs(p.g - p.b) > 12));
				if (cardFace)
				{
					Assert(!frameShown, "extra frame drawn over a card face");
					float hue = CardPictures.LastKeptHue;
					Assert(hue >= 0f && coloured > 0, "no kind colour left on the card face (hue " + hue + ")");
					int offHue = pixels.Count((Color32 p) => p.a > 128 && (Math.Abs(p.r - p.g) > 12 || Math.Abs(p.g - p.b) > 12) && !CardGreyscale.KeepsColour(p.r, p.g, p.b, hue));
					Assert(offHue == 0, offHue + " coloured pixels of another hue");
					return "card " + unlock.ID + ": " + coloured + "/" + pixels.Length + " pixels keep the kind hue " + hue.ToString("0");
				}
				Assert(frameShown && Near(frame, kind), "icon frame " + frame + " (shown=" + frameShown + ") is not the kind colour");
				Assert(coloured == 0, coloured + " coloured pixels left on the icon");
				return "dish " + unlock.ID + ": grey icon, kind-coloured frame";
			});
			try
			{
				modal.TestCellLook(unlock.ID, out var _, out var _, out var tex, out var _, out var _, out var _, out var _);
				if (tex != null)
				{
					string file = (unlock == face) ? "card_face_grey_sample.png" : "dish_icon_grey_sample.png";
					File.WriteAllBytes(Path.Combine(OutputDirectory, file), tex.EncodeToPNG());
					Log("INFO saved " + file);
				}
			}
			catch (Exception ex)
			{
				Log("INFO could not save the grey sample: " + ex.Message);
			}
		}
		yield return Capture(modal, Locale.English, CardsModal.CategoryDisabled, null, "modal_disabled.png");
		foreach (KeyValuePair<Unlock, bool> pair in before)
		{
			CardPreferenceBatch.Set(new Unlock[1] { pair.Key }, autoAdd: false, pair.Value);
		}
		CardsModule.BumpSettingsRevision();
		modal = CardsModal.Instance;
		modal.TestSelectCategory(CardsModal.CategoryAll);
		Check("look.restored", before.All((KeyValuePair<Unlock, bool> p) => UnlockHelpers.GetEnabledState(p.Key) == p.Value));
	}

	private static bool Near(Color a, Color b)
	{
		return Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f;
	}

	/// <summary>
	/// Essential appliances for "+ Run": the list for sample dishes, a parcel posted at the front door
	/// and, in a restaurant the self-test started itself, a dish added end to end (the self-test's own
	/// parcels and the dish are removed again).
	/// </summary>
	private IEnumerator EssentialsChecks()
	{
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			Skip("essentials", "not in a restaurant (scene " + GameInfo.CurrentScene + ")");
			yield break;
		}
		List<Dish> dishes = UnlockHelpers.GetDisplayUnlocksEnumerable().OfType<Dish>().ToList();
		Run("essentials.samples", delegate
		{
			int checkedDishes = 0;
			List<string> lines = new List<string>();
			foreach (Dish dish in dishes)
			{
				List<EssentialsPlanner.Delivery> plan = CardsManagerController.TestPlan(dish, emptyKitchen: true);
				Assert(plan != null, "no restaurant context: " + CardsManagerController.TestContextInfo());
				bool hasProcessAppliance = dish.RequiredProcesses != null && dish.RequiredProcesses.Any((Process p) => p != null && p.BasicEnablingAppliance != null);
				bool hasIngredients = dish.MinimumIngredients != null && dish.MinimumIngredients.Any((Item i) => i != null);
				if (hasProcessAppliance)
				{
					// Like the game's HandleNewDish, an appliance that is also an ingredient's provider arrives once,
					// as that ingredient's parcel.
					HashSet<int> enabling = new HashSet<int>(from p in dish.RequiredProcesses
						where p != null && p.BasicEnablingAppliance != null
						select p.BasicEnablingAppliance.ID);
					Assert(plan.Any((EssentialsPlanner.Delivery d) => d.Kind == EssentialsPlanner.DeliveryKind.Appliance || enabling.Contains(d.ApplianceId)), dish.Name + ": required processes but no appliance in an empty kitchen");
				}
				if (hasIngredients)
				{
					Assert(plan.Any((EssentialsPlanner.Delivery d) => d.Kind == EssentialsPlanner.DeliveryKind.Ingredient), dish.Name + ": minimum ingredients but no ingredient parcel in an empty kitchen");
				}
				checkedDishes++;
				if (lines.Count < 6 && plan.Count > 0)
				{
					lines.Add(CMText.Resolve(dish.Name + " -> " + string.Join(", ", plan.Select((EssentialsPlanner.Delivery d) => CardsManagerController.ApplianceName(d.ApplianceId)))));
				}
			}
			foreach (string line in lines)
			{
				Log("INFO essentials (empty kitchen): " + line);
			}
			return checkedDishes + " dishes";
		});
		Run("essentials.current", delegate
		{
			HashSet<int> active = CardCatalog.ReadActiveIds();
			List<string> lines = new List<string>();
			foreach (Dish dish in dishes.Where((Dish d) => active.Contains(d.ID)))
			{
				List<EssentialsPlanner.Delivery> plan = CardsManagerController.TestPlan(dish, emptyKitchen: false);
				lines.Add(dish.Name + ": " + ((plan.Count == 0) ? "complete" : CMText.Resolve(string.Join(", ", plan.Select((EssentialsPlanner.Delivery d) => CardsManagerController.ApplianceName(d.ApplianceId))))));
			}
			return (lines.Count == 0) ? "no dish in this run" : string.Join("; ", lines);
		});
		Entity posted = default(Entity);
		Vector3 postedAt = Vector3.zero;
		Run("essentials.post", delegate
		{
			List<Vector3> tiles = CardsManagerController.TestPostTiles();
			bool created = CardsManagerController.TestPost(AssetReference.Sink, out var entity, out var tile, out var door);
			posted = entity;
			postedAt = tile;
			Assert(created, "parcel not created");
			{
				bool onPostTile = tiles.Any((Vector3 t) => Mathf.RoundToInt(t.x) == Mathf.RoundToInt(tile.x) && Mathf.RoundToInt(t.z) == Mathf.RoundToInt(tile.z));
				Assert(onPostTile || (Mathf.Abs(tile.z - door.z) <= 3f && Mathf.Abs(tile.x - door.x) <= 1f), "parcel at " + tile + " is neither on a post tile nor by the door " + door);
				Assert(Mathf.RoundToInt(tile.x) != Mathf.RoundToInt(door.x) || Mathf.RoundToInt(tile.z) != Mathf.RoundToInt(door.z), "parcel blocks the door");
				return "parcel at " + tile + ", front door " + door + ", " + tiles.Count + " post tiles";
			}
		});
		if (posted != default(Entity))
		{
			yield return Seconds(1f);
			yield return CaptureWorld("essentials_post_door.png", Vector3.Lerp(postedAt, CardsManagerController.TestFrontDoor(), 0.5f));
			CardsManagerController.TestDestroy(new Entity[1] { posted });
			yield return Frames(2);
		}
		if (!HasArgument(StartRunArgument))
		{
			Skip("essentials.add", "adds a dish to the run: only in a restaurant the self-test started itself (" + StartRunArgument + ")");
			yield break;
		}
		// Preparation (night, the phase a run starts in): the game's own HandleNewDish already posts most of it.
		HashSet<int> current = CardCatalog.ReadActiveIds();
		List<Dish> candidates = dishes.Where((Dish d) => Addable(d, current)).ToList();
		Dish chosen = candidates.FirstOrDefault((Dish d) => CardsManagerController.TestPlan(d, emptyKitchen: false)?.Count > 0) ?? candidates.FirstOrDefault();
		if (chosen == null)
		{
			Skip("essentials.add", "no dish that can be both added and removed");
		}
		else
		{
			yield return AddWithEssentials("essentials.add", chosen, "essentials_door.png", "essentials_view.png", expectOwn: false);
		}
		yield return DayEssentialsChecks();
	}

	private static bool Addable(Unlock u, HashSet<int> current)
	{
		return u.IsUnlockable && !current.Contains(u.ID) && (u.Requires == null || u.Requires.All((Unlock r) => r != null && current.Contains(r.ID))) && CardsManagerController.CanUndoUnlock(u, out var _) && CardsManagerController.CanBeAddedToRun(u.ID, out var _);
	}

	/// <summary>
	/// What only this mod delivers for a card (the game posts process appliances and ingredients itself,
	/// but the sink, per-customer providers and a bigger table only at night).
	/// </summary>
	private static List<EssentialsPlanner.Delivery> ModOnly(Unlock unlock)
	{
		List<EssentialsPlanner.Delivery> plan = CardsManagerController.TestPlan(unlock, emptyKitchen: false) ?? new List<EssentialsPlanner.Delivery>();
		HashSet<int> vanilla = new HashSet<int>();
		if (unlock is Dish dish && dish.RequiredProcesses != null)
		{
			foreach (Process process in dish.RequiredProcesses)
			{
				GameDataObject enabling = process?.BasicEnablingAppliance;
				if (enabling != null)
				{
					vanilla.Add(enabling.ID);
					if (enabling is Appliance appliance && appliance.WeakVariant != null)
					{
						vanilla.Add(appliance.WeakVariant.ID);
					}
				}
			}
		}
		return plan.Where((EssentialsPlanner.Delivery d) => d.Kind == EssentialsPlanner.DeliveryKind.Appliance && !vanilla.Contains(d.Id)).ToList();
	}

	/// <summary>
	/// During the day the game does not grant the sink / plates / per-customer items / bigger table: a card
	/// added then gets them from this mod, at the front door.
	/// </summary>
	private IEnumerator DayEssentialsChecks()
	{
		if (!CardsManagerController.TestIsDay())
		{
			Log("INFO before starting the day: " + CardsManagerController.TestDayBlockers());
			CardsManagerController.TestTriggerStartDay();
			yield return WaitFor(CardsManagerController.TestIsDay, 30f);
		}
		bool day = CardsManagerController.TestIsDay();
		string prefix = "essentials.day";
		if (!day)
		{
			// The run's opening card popup (an unlock-select popup) keeps the game from starting the day
			// without a real player. Then the same card is added at night instead: the game's own
			// GrantNecessaryAppliances runs too, so this checks that the two never deliver the same thing twice.
			Skip("essentials.day", "the day did not start: " + CardsManagerController.TestDayBlockers() + "; testing the same at night (essentials.own)");
			prefix = "essentials.own";
		}
		else
		{
			Log("INFO day started (day " + CardsManagerController.TestDay() + ")");
			yield return Seconds(3f);
		}
		HashSet<int> current = CardCatalog.ReadActiveIds();
		List<Unlock> candidates = UnlockHelpers.GetDisplayUnlocksEnumerable().Where((Unlock u) => (u is Dish || u is UnlockCard) && Addable(u, current)).ToList();
		Unlock chosen = candidates.FirstOrDefault((Unlock u) => ModOnly(u).Count > 0);
		if (chosen == null && day)
		{
			// This kitchen already has everything the game grants at night. In this throw-away run, take the
			// sink away: a dish that needs washing up added now must get a new one from this mod.
			int removed = CardsManagerController.TestRemoveCleaning();
			yield return Frames(3);
			Log("INFO " + prefix + ": took " + removed + " sink(s) out of the kitchen");
			chosen = candidates.FirstOrDefault((Unlock u) => ModOnly(u).Count > 0);
		}
		Log("INFO " + prefix + ": " + candidates.Count + " addable card(s), " + candidates.Count((Unlock u) => ModOnly(u).Count > 0) + " need something only this mod delivers by day");
		if (chosen == null)
		{
			Skip(prefix, "no addable card needs a sink / plates / per-customer item / bigger table this kitchen lacks");
			yield break;
		}
		yield return AddWithEssentials(prefix, chosen, prefix.Replace('.', '_') + "_door.png", prefix.Replace('.', '_') + "_view.png", expectOwn: day);
	}

	/// <summary>
	/// Another player's "+ Run" for <paramref name="chosen" />: the request a client sends, handed to the host's
	/// request handler as the channel would deliver it, then everything missing must be at the front door.
	/// </summary>
	private IEnumerator AddWithEssentials(string prefix, Unlock chosen, string doorShot, string viewShot, bool expectOwn)
	{
		List<EssentialsPlanner.Delivery> expected = CardsManagerController.TestPlan(chosen, emptyKitchen: false) ?? new List<EssentialsPlanner.Delivery>();
		List<EssentialsPlanner.Delivery> own = ModOnly(chosen);
		Log("INFO " + prefix + ": " + chosen.Name + " (" + chosen.ID + "), missing now: " + CMText.Resolve(string.Join(", ", expected.Select((EssentialsPlanner.Delivery d) => CardsManagerController.ApplianceName(d.ApplianceId)))) + "; only this mod grants: " + CMText.Resolve(string.Join(", ", own.Select((EssentialsPlanner.Delivery d) => CardsManagerController.ApplianceName(d.ApplianceId)))));
		int id = chosen.ID;
		bool? completed = null;
		string completion = "";
		bool? completedLocal = null;
		Action<int, bool, string> rawListener = delegate(int doneId, bool ok, string message)
		{
			if (doneId == id)
			{
				completed = ok;
				completion = message;
			}
		};
		Action<int, bool, string> localListener = delegate(int doneId, bool ok, string message)
		{
			if (doneId == id)
			{
				completedLocal = ok;
			}
		};
		CardsManagerController.OperationCompletedRaw += rawListener;
		CardsManagerController.OperationCompleted += localListener;
		List<Entity> delivered = new List<Entity>();
		try
		{
			// World.All refuses LINQ (boxing guard): index it.
			CardsRequestHandler handler = null;
			for (int w = 0; w < World.All.Count && handler == null; w++)
			{
				if (CardsNet.Simulates(World.All[w]))
				{
					handler = World.All[w].GetExistingSystem<CardsRequestHandler>();
				}
			}
			if (handler == null)
			{
				Check(prefix + ".queued", ok: false, "no host request handler");
				yield break;
			}
			int handledBefore = CardsRequestHandler.Handled;
			handler.HandleStateUpdate(default(ViewIdentifier), new NameplateView.ResponseData
			{
				NewName = CardsChannelCodec.Encode(new CardsRequest
				{
					Op = CardsRequest.OpRunAdd,
					RequestId = "selftestclient:" + prefix,
					Sender = "selftestclient",
					Ids = { id }
				})
			});
			yield return WaitFor(() => CardsRequestHandler.Handled > handledBefore, 10f);
			bool queuedOk = CardsRequestHandler.IsRemoteOperation(id) || completed.HasValue;
			Check(prefix + ".queued", queuedOk, "a client's \"+ Run\" for " + chosen.Name + " (" + id + ") handled by the host, remote=" + CardsRequestHandler.IsRemoteOperation(id));
			if (!queuedOk)
			{
				yield break;
			}
			yield return WaitFor(() => completed.HasValue, 30f);
			delivered.AddRange(CardsManagerController.LastDeliveryEntities);
			Check(prefix + ".applied", completed == true && CardCatalog.ReadActiveIds().Contains(id), completed.HasValue ? Bilingual.Resolve(completion, chinese: false) : "no completion");
			Check(prefix + ".result-to-requester", completedLocal == null && !CardsRequestHandler.IsRemoteOperation(id), "the result goes to the requesting client only (host's own notice raised: " + completedLocal.HasValue + ")");
			yield return Frames(3);
			List<EssentialsPlanner.Delivery> after = CardsManagerController.TestPlan(chosen, emptyKitchen: false) ?? new List<EssentialsPlanner.Delivery>();
			Check(prefix + ".complete", after.Count == 0, "missing before: " + expected.Count + ", still missing: " + string.Join(", ", after.Select((EssentialsPlanner.Delivery d) => d.ToString())));
			Check(prefix + ".no-duplicates", delivered.Count <= expected.Count, "planned " + expected.Count + ", posted " + delivered.Count + " (" + CMText.Resolve(string.Join(", ", CardsManagerController.LastDeliveryNames)) + "), by this mod " + CardsManagerController.LastDeliveryOwnCount);
			if (expectOwn)
			{
				Check(prefix + ".own", CardsManagerController.LastDeliveryOwnCount >= own.Count && own.Count > 0, "this mod posted " + CardsManagerController.LastDeliveryOwnCount + ", expected at least " + own.Count);
			}
			string english = Bilingual.Resolve(completion, chinese: false);
			string chinese = Bilingual.Resolve(completion, chinese: true);
			Check(prefix + ".message", delivered.Count == 0 || (english.Contains("delivered to the front door") && chinese.Contains("已送到门口")), english + " / " + chinese);
			List<Vector3> postTiles = CardsManagerController.TestPostTiles();
			Vector3 door = CardsManagerController.TestFrontDoor();
			List<string> where = new List<string>();
			bool atDoor = true;
			Vector3 centre = door;
			int placed = 0;
			foreach (Entity parcel in delivered)
			{
				if (!CardsManagerController.TestPosition(parcel, out var p))
				{
					continue;
				}
				bool onPost = postTiles.Any((Vector3 t) => Mathf.RoundToInt(t.x) == Mathf.RoundToInt(p.x) && Mathf.RoundToInt(t.z) == Mathf.RoundToInt(p.z));
				bool near = Mathf.Abs(p.x - door.x) <= 4f && Mathf.Abs(p.z - door.z) <= 4f;
				atDoor &= onPost || near;
				centre = (placed == 0) ? p : (centre + p);
				placed++;
				where.Add("(" + p.x.ToString("0") + "," + p.z.ToString("0") + ")" + (onPost ? "" : "!"));
			}
			if (placed > 0)
			{
				centre /= placed;
			}
			string doorText = "front door (" + door.x.ToString("0") + "," + door.z.ToString("0") + "), parcels still unopened " + placed + "/" + delivered.Count + " at " + string.Join(" ", where);
			if (delivered.Count > 0 && placed == 0 && !expectOwn)
			{
				// At night the game itself opens / places the parcels it posts (and AutoOpenEnvelopes opens ingredient parcels).
				Skip(prefix + ".at-door", doorText + " (already opened)");
			}
			else
			{
				Check(prefix + ".at-door", delivered.Count == 0 || (placed > 0 && atDoor), doorText);
			}
			if (delivered.Count > 0)
			{
				yield return Seconds(1.5f);
				yield return CaptureWorld(doorShot, Vector3.Lerp(centre, door, 0.5f));
				yield return CaptureWorld(viewShot, null);
			}
			yield return Seconds(1f);
			completed = null;
			string queued2;
			if (CardsManagerController.RemoveProgressionUnlock(id, out queued2))
			{
				yield return WaitFor(() => completed.HasValue, 30f);
			}
			Check(prefix + ".removed", !CardCatalog.ReadActiveIds().Contains(id), completed.HasValue ? Bilingual.Resolve(completion, chinese: false) : CMText.Resolve(queued2));
		}
		finally
		{
			CardsManagerController.OperationCompletedRaw -= rawListener;
			CardsManagerController.OperationCompleted -= localListener;
			int removed = CardsManagerController.TestDestroy(delivered);
			Log("INFO removed " + removed + " parcel(s) the self-test caused");
		}
	}

	// ---------------------------------------------------------------- request channel (multiplayer editing)

	/// <summary>Channel ids, codec and the game's network serializer (no second game instance needed).</summary>
	private void NetworkChecks()
	{
		Run("net.channel-id", delegate
		{
			int id = (int)CardsNet.ChannelViewType;
			int[] siblings = global::PlateUpQoL.Core.Net.QolChannels.All.Where(c => c.Module != global::PlateUpQoL.Core.ModuleIds.Cards).Select(c => c.Id).ToArray();
			Assert(id == global::PlateUpQoL.Core.Net.QolChannels.StableId(CardsNet.Key) && (id & 0x40000000) != 0 && id > 0, "id " + id);
			Assert(!siblings.Contains(id), "collides with another module's channel");
			Assert(typeof(CardsRequestChannel).FullName != "PlateUpQoL.Picker.Net.PickerRequestChannel" && typeof(CardsRequestChannel).FullName != "PlateUpQoL.Builder.FreeBuildRequestChannel", "HandleType name");
			return "view type " + id + ", siblings " + string.Join(",", siblings);
		});
		Run("net.serializer.request", delegate
		{
			CardsRequest request = new CardsRequest
			{
				Op = CardsRequest.OpEnable,
				RequestId = "selftest:1",
				Sender = "selftest",
				Ids = { 3, -7, 123456789 },
				Value = true
			};
			string payload = CardsChannelCodec.Encode(request);
			Kitchen.Serializers.MessagePackSerializer<List<INetworkData>> serializer = new Kitchen.Serializers.MessagePackSerializer<List<INetworkData>>();
			List<INetworkData> back = serializer.Deserialize(serializer.Serialize(new List<INetworkData>
			{
				new CommandUpdate
				{
					Command = new ResponseUpdateCommand(new NameplateView.ResponseData
					{
						NewName = payload
					}, typeof(CardsRequestChannel), new ViewIdentifier
					{
						Identifier = 1
					})
				}
			}));
			Assert(back != null && back.Count == 1 && back[0] is CommandUpdate, "no command after the round trip");
			ResponseUpdateCommand command = (ResponseUpdateCommand)((CommandUpdate)back[0]).Command;
			Assert(command.HandleType == typeof(CardsRequestChannel), "HandleType " + command.HandleType?.AssemblyQualifiedName);
			Assert(command.Data is NameplateView.ResponseData data && data.NewName == payload, "payload lost");
			Assert(CardsChannelCodec.TryDecodeRequest(((NameplateView.ResponseData)command.Data).NewName, out var decoded) && decoded.Ids.Count == 3 && decoded.Value && CardsChannelCodec.Validate(decoded) == null, "decode / validate");
			return payload.Length + " chars";
		});
		Run("net.serializer.state", delegate
		{
			CardsState state = CardsNet.BuildHostState();
			string payload = CardsChannelCodec.Encode(state);
			Kitchen.Serializers.MessagePackSerializer<List<INetworkData>> serializer = new Kitchen.Serializers.MessagePackSerializer<List<INetworkData>>();
			List<INetworkData> back = serializer.Deserialize(serializer.Serialize(new List<INetworkData>
			{
				new EntityUpdate
				{
					Identifier = new ViewIdentifier
					{
						Identifier = 1
					},
					Type = MessageType.ViewUpdate,
					Data = new AchievementDistributionView.ViewData
					{
						Achievement = payload
					}
				}
			}));
			Assert(back != null && back.Count == 1 && back[0] is EntityUpdate update && update.Data is AchievementDistributionView.ViewData view && view.Achievement == payload, "state lost by the serializer");
			Assert(CardsChannelCodec.TryDecodeState(((AchievementDistributionView.ViewData)((EntityUpdate)back[0]).Data).Achievement, out var decoded), "decode");
			Assert(decoded.Enabled.SetEquals(state.Enabled) && decoded.AutoAdd.SetEquals(state.AutoAdd) && decoded.Run.SetEquals(state.Run) && decoded.InKitchen == state.InKitchen, "sets differ");
			int enabled = UnlockHelpers.GetAllUnlocksEnumerable().Count(UnlockHelpers.GetEnabledState);
			Assert(decoded.Enabled.Count == enabled, "enabled " + decoded.Enabled.Count + " != " + enabled);
			CardsMirror mirror = new CardsMirror();
			mirror.Apply(decoded);
			Assert(mirror.TryGet<int>("Mode", out var mode) && mode == CardsModule.PrefManager.Get<int>("Mode"), "mirrored mode");
			Assert(mirror.TryGet<bool>("AddRemoveValidityCheck", out var check) && check == CardsModule.PrefManager.Get<bool>("AddRemoveValidityCheck"), "mirrored rule");
			Unlock sample = UnlockHelpers.GetDisplayUnlocksEnumerable().First();
			Assert(mirror.TryGet<bool>(sample.ID.ToString(CultureInfo.InvariantCulture), out var on) && on == UnlockHelpers.GetEnabledState(sample), "mirrored card state");
			Assert(!CardsNet.TryReadMirror<int>("Mode", out var _), "host must never read the mirror");
			return payload.Length + " chars, " + decoded.Enabled.Count + " enabled, " + decoded.AutoAdd.Count + " auto-add, " + decoded.Run.Count + " in run";
		});
	}

	/// <summary>Host loop-back through the real channel view (the path a client's requests take on the host).</summary>
	private IEnumerator ChannelChecks()
	{
		float until = Time.realtimeSinceStartup + 10f;
		while (!CardsNet.Available && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		Check("net.channel.view", CardsNet.Available, CardsNet.Available ? "" : "no CardsChannelView (channel entity / prefab patch)");
		if (!CardsNet.Available)
		{
			yield break;
		}
		Check("net.role.host", CardsNet.Role == CardsChannelCodec.RoleLocal && !CardsNet.Connecting && !CardsNet.ClientMode, "role " + CardsNet.Role);
		// A sync is answered by the state push only, so it must not wait for a reply (no false timeout after 15 s).
		int pendingBefore = CardsNet.PendingCount;
		int handledBefore = CardsRequestHandler.Handled;
		bool syncSent = CardsNet.Send(new CardsRequest
		{
			Op = CardsRequest.OpSync
		}, null);
		bool syncNotPending = CardsNet.PendingCount == pendingBefore;
		yield return WaitFor(() => CardsRequestHandler.Handled > handledBefore, 10f);
		Check("net.loopback.sync", syncSent && syncNotPending && CardsRequestHandler.Handled > handledBefore, "sent=" + syncSent + " pending " + pendingBefore + "->" + CardsNet.PendingCount + " handled=" + (CardsRequestHandler.Handled - handledBefore));
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u.IsUnlockable);
		if (card == null)
		{
			Skip("net.loopback.enable", "no card");
			yield break;
		}
		bool before = UnlockHelpers.GetEnabledState(card);
		int handled = CardsRequestHandler.Handled;
		CardsResult result = null;
		bool sent = CardsNet.Send(new CardsRequest
		{
			Op = CardsRequest.OpEnable,
			Ids = { card.ID },
			Value = !before
		}, delegate(CardsResult r)
		{
			result = r;
		});
		yield return WaitFor(() => result != null, 10f);
		Check("net.loopback.enable", sent && result != null && result.Ok && result.Changed == 1 && UnlockHelpers.GetEnabledState(card) == !before && CardsRequestHandler.Handled > handled, "sent=" + sent + " reply=" + Describe(result) + " state=" + UnlockHelpers.GetEnabledState(card));
		result = null;
		CardsNet.Send(new CardsRequest
		{
			Op = CardsRequest.OpEnable,
			Ids = { card.ID },
			Value = before
		}, delegate(CardsResult r)
		{
			result = r;
		});
		yield return WaitFor(() => result != null, 10f);
		Check("net.loopback.enable.restored", UnlockHelpers.GetEnabledState(card) == before, Describe(result));
		result = null;
		CardsNet.Send(new CardsRequest
		{
			Op = CardsRequest.OpPref,
			Key = "Mode",
			Text = "7"
		}, delegate(CardsResult r)
		{
			result = r;
		});
		yield return WaitFor(() => result != null, 10f);
		Check("net.loopback.invalid-rejected", result != null && !result.Ok && result.ErrorKey == "net.invalid", Describe(result));
		yield return RunLoopback();
	}

	private IEnumerator RunLoopback()
	{
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			Skip("net.loopback.run", "not in a restaurant (scene " + GameInfo.CurrentScene + ")");
			yield break;
		}
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is UnlockCard && u.IsUnlockable && (u.Requires == null || u.Requires.Count == 0) && CardsManagerController.CanUndoUnlock(u, out var _) && CardsManagerController.CanBeAddedToRun(u.ID, out var _));
		if (card == null)
		{
			Skip("net.loopback.run", "no card that can be both added and removed");
			yield break;
		}
		int id = card.ID;
		bool? completed = null;
		string completion = "";
		Action<int, bool, string> listener = delegate(int doneId, bool ok, string message)
		{
			if (doneId == id)
			{
				completed = ok;
				completion = message;
			}
		};
		CardsManagerController.OperationCompleted += listener;
		try
		{
			CardsResult result = null;
			CardsNet.Send(new CardsRequest
			{
				Op = CardsRequest.OpRunAdd,
				Ids = { id }
			}, delegate(CardsResult r)
			{
				result = r;
			});
			yield return WaitFor(() => result != null, 10f);
			Check("net.loopback.run.add.queued", result != null && result.Ok, card.Name + " (" + id + "): " + Describe(result));
			// The host's own request: its result is shown here (another player's would only be shown to them).
			Check("net.loopback.run.own-result", result == null || !result.Ok || !CardsRequestHandler.IsRemoteOperation(id), "own request treated as another player's");
			Check("net.loopback.bilingual", result != null && result.Message.IndexOf('\u0001') >= 0 && Bilingual.Resolve(result.Message, chinese: false) != Bilingual.Resolve(result.Message, chinese: true) && Describe(result).IndexOf('\u0001') < 0, (result == null) ? "no reply" : (Bilingual.Resolve(result.Message, chinese: false) + " / " + Bilingual.Resolve(result.Message, chinese: true)));
			if (result == null || !result.Ok)
			{
				yield break;
			}
			yield return WaitFor(() => completed.HasValue, 30f);
			bool added = completed == true && CardCatalog.ReadActiveIds().Contains(id);
			Check("net.loopback.run.add.applied", added, (completed.HasValue ? completion : "no completion") + "; pending=" + CardsNet.IsPending(id));
			if (!added)
			{
				yield break;
			}
			yield return Seconds(1f);
			completed = null;
			result = null;
			CardsNet.Send(new CardsRequest
			{
				Op = CardsRequest.OpRunRemove,
				Ids = { id }
			}, delegate(CardsResult r)
			{
				result = r;
			});
			yield return WaitFor(() => result != null, 10f);
			Check("net.loopback.run.remove.queued", result != null && result.Ok, Describe(result));
			if (result == null || !result.Ok)
			{
				yield break;
			}
			yield return WaitFor(() => completed.HasValue, 30f);
			Check("net.loopback.run.remove.applied", completed == true && !CardCatalog.ReadActiveIds().Contains(id), completed.HasValue ? completion : "no completion");
		}
		finally
		{
			CardsManagerController.OperationCompleted -= listener;
		}
	}

	/// <summary>
	/// Ctrl+Z / Ctrl+Y in the cards window: every kind of operation is undone and redone with its real
	/// effect (preferences, favourites, mode, the run), the notice says what was undone, a new operation
	/// clears redo, a filled search box keeps the keys, edits sent through the request channel are undone
	/// through it too. Everything ends in the state it started in.
	/// </summary>
	private IEnumerator UndoChecks(CardsModal modal)
	{
		modal.TestSelectCategory(CardsModal.CategoryAll);
		modal.TestSetSearch("");
		modal.TestClearUndo();
		Run("undo.hint", delegate
		{
			Assert(CMText.Get("status.hint").Contains("Ctrl+Z"), "status hint does not mention Ctrl+Z: " + CMText.Get("status.hint"));
			return CMText.Get("status.hint");
		});
		Run("undo.empty", delegate
		{
			modal.TestUndo();
			Assert(modal.NoticeText == CMText.Get("undo.none"), "notice '" + modal.NoticeText + "'");
			modal.TestRedo();
			Assert(modal.NoticeText == CMText.Get("redo.none"), "notice '" + modal.NoticeText + "'");
			return "";
		});
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is UnlockCard && u.IsUnlockable) ?? UnlockHelpers.GetDisplayUnlocksEnumerable().First();
		string key = card.ID.ToString(CultureInfo.InvariantCulture);
		bool before = UnlockHelpers.GetEnabledState(card);
		string undonePrefix = CMText.Get("undo.done", "");
		string redonePrefix = CMText.Get("redo.done", "");
		Run("undo.toggle", delegate
		{
			Assert(modal.TestClick(card.ID), "cell not found");
			Assert(UnlockHelpers.GetEnabledState(card) == !before, "click did not toggle");
			Assert(modal.UndoCount == 1 && modal.RedoCount == 0, "stacks " + modal.UndoCount + "/" + modal.RedoCount + " after the click");
			modal.TestUndo();
			Assert(UnlockHelpers.GetEnabledState(card) == before && CardsModule.PrefManager.Get<bool>(key) == before, "undo did not restore \"" + key + "\"");
			Assert(modal.NoticeText.StartsWith(undonePrefix, StringComparison.Ordinal), "notice '" + modal.NoticeText + "'");
			Assert(modal.UndoCount == 0 && modal.RedoCount == 1, "stacks " + modal.UndoCount + "/" + modal.RedoCount + " after undo");
			string undone = modal.NoticeText;
			modal.TestRedo();
			Assert(UnlockHelpers.GetEnabledState(card) == !before, "redo did not apply again");
			Assert(modal.NoticeText.StartsWith(redonePrefix, StringComparison.Ordinal), "notice '" + modal.NoticeText + "'");
			modal.TestUndo();
			Assert(UnlockHelpers.GetEnabledState(card) == before, "second undo");
			return undone;
		});
		// The undo notice in the status bar (shown for 4 s) as a picture.
		yield return CaptureNotice(modal, "undo_toast.png", undonePrefix);
		if (UnlockHelpers.GetEnabledState(card) != before)
		{
			modal.TestClick(card.ID);
		}
		Check("undo.toggle.restored", UnlockHelpers.GetEnabledState(card) == before);
		Unlock other = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u.ID != card.ID && !CardCatalog.IsFavourite(u.ID));
		Run("undo.redo-cleared", delegate
		{
			Assert(other != null, "no card that is not a favourite");
			modal.TestClick(card.ID);
			modal.TestUndo();
			Assert(modal.RedoCount == 1, "redo " + modal.RedoCount);
			modal.TestToggleFavourite(other.ID);
			Assert(CardCatalog.IsFavourite(other.ID), "favourite not set");
			Assert(modal.RedoCount == 0 && modal.UndoCount == 1, "a new operation should clear redo: " + modal.UndoCount + "/" + modal.RedoCount);
			modal.TestUndo();
			Assert(!CardCatalog.IsFavourite(other.ID), "favourite undo");
			Assert(modal.NoticeText == CMText.Get("undo.done", CMText.Get("notice.fav.off", other.Name)) || modal.NoticeText.StartsWith(undonePrefix, StringComparison.Ordinal), "notice '" + modal.NoticeText + "'");
			modal.TestRedo();
			Assert(CardCatalog.IsFavourite(other.ID), "favourite redo");
			modal.TestUndo();
			Assert(!CardCatalog.IsFavourite(other.ID), "favourite undo again");
			return modal.NoticeText;
		});
		if (other != null && CardCatalog.IsFavourite(other.ID))
		{
			CardCatalog.SetFavourite(other.ID, favourite: false);
		}
		Check("undo.state.restored", UnlockHelpers.GetEnabledState(card) == before && (other == null || !CardCatalog.IsFavourite(other.ID)));
		bool autoBefore = UnlockHelpers.GetAutoAddState(card);
		Run("undo.autoadd", delegate
		{
			Assert(modal.TestToggleAutoAdd(card.ID), "cell not found");
			Assert(UnlockHelpers.GetAutoAddState(card) == !autoBefore, "auto-add did not toggle");
			modal.TestUndo();
			Assert(UnlockHelpers.GetAutoAddState(card) == autoBefore && CardsModule.PrefManager.Get<bool>(key + "_AutoAdd") == autoBefore, "undo did not restore auto-add");
			modal.TestRedo();
			Assert(UnlockHelpers.GetAutoAddState(card) == !autoBefore, "redo");
			modal.TestUndo();
			return modal.NoticeText;
		});
		if (UnlockHelpers.GetAutoAddState(card) != autoBefore)
		{
			modal.TestToggleAutoAdd(card.ID);
		}
		Check("undo.autoadd.restored", UnlockHelpers.GetAutoAddState(card) == autoBefore);
		yield return UndoBatchCheck(modal);
		int mode = CardsModule.PrefManager.Get<int>("Mode");
		Run("undo.mode", delegate
		{
			int next = (mode + 1) % 3;
			modal.TestSetMode(next);
			Assert(CardsModule.PrefManager.Get<int>("Mode") == next, "mode not set");
			modal.TestUndo();
			Assert(CardsModule.PrefManager.Get<int>("Mode") == mode && modal.HighlightedMode() == mode, "undo did not restore the mode (highlight " + modal.HighlightedMode() + ")");
			modal.TestRedo();
			Assert(CardsModule.PrefManager.Get<int>("Mode") == next, "redo");
			modal.TestUndo();
			return mode + " -> " + next + " -> " + mode;
		});
		if (CardsModule.PrefManager.Get<int>("Mode") != mode)
		{
			modal.TestSetMode(mode);
		}
		Check("undo.mode.restored", CardsModule.PrefManager.Get<int>("Mode") == mode);
		// The search box (a legacy InputField without undo) never takes Ctrl+Z / Ctrl+Y away from the window.
		modal.TestFocusSearch("zz");
		yield return Frames(3);
		bool blockedWithText = modal.TestUndoKeysBlocked;
		modal.TestFocusSearch("");
		yield return Frames(3);
		bool blockedEmpty = modal.TestUndoKeysBlocked;
		modal.TestFocusSearch(null);
		yield return Frames(2);
		bool blockedNoFocus = modal.TestUndoKeysBlocked;
		Check("undo.keys.search", !blockedWithText && !blockedEmpty && !blockedNoFocus, "blocked with search text: " + blockedWithText + ", empty: " + blockedEmpty + ", not focused: " + blockedNoFocus);
		modal.TestSetSearch("");
		Run("undo.run.irreversible", delegate
		{
			Unlock fixedCard = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => !CardsManagerController.CanUndoUnlock(u, out var _));
			Unlock removable = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is UnlockCard && CardsManagerController.CanUndoUnlock(u, out var _));
			Assert(removable != null, "no removable card");
			UndoEntry add = new UndoEntry
			{
				Kind = UndoKind.Run,
				Value = true
			};
			add.Ids.Add(removable.ID);
			Assert(!CardsModal.CannotEverApply(add.Inverse()), "undo of + Run of a removable card should be retried, not dropped");
			if (fixedCard != null)
			{
				UndoEntry addFixed = new UndoEntry
				{
					Kind = UndoKind.Run,
					Value = true
				};
				addFixed.Ids.Add(fixedCard.ID);
				Assert(CardsModal.CannotEverApply(addFixed.Inverse()), "undo of + Run of " + fixedCard.Name + " can never work and should be dropped");
			}
			UndoEntry gone = new UndoEntry
			{
				Kind = UndoKind.Enable
			};
			gone.Ids.Add(int.MinValue + 7);
			Assert(CardsModal.CannotEverApply(gone), "unknown card");
			return (fixedCard == null) ? "no irreversible card in this game" : ("irreversible: " + fixedCard.Name);
		});
		yield return UndoChannelCheck(modal, card);
		yield return UndoRunCheck(modal);
		modal.TestClearUndo();
	}

	/// <summary>Undoing "Enable all" / "Disable all" restores each card's own previous state (mixed states included).</summary>
	private IEnumerator UndoBatchCheck(CardsModal modal)
	{
		List<Unlock> cards = UnlockHelpers.GetDisplayUnlocksEnumerable().Where((Unlock u) => u is Dish).ToList();
		// Search by id: the window shows that card (plus any card that has the number in its text).
		Unlock first = cards.FirstOrDefault();
		if (first == null)
		{
			Skip("undo.batch", "no dish");
			yield break;
		}
		modal.TestSetSearch(first.ID.ToString(CultureInfo.InvariantCulture));
		yield return null;
		List<int> shown = modal.VisibleIds();
		Dictionary<int, bool> states = new Dictionary<int, bool>();
		foreach (int id in shown)
		{
			if (UnlockHelpers.TryGetUnlock(id, out var unlock))
			{
				states[id] = UnlockHelpers.GetEnabledState(unlock);
			}
		}
		bool target = !UnlockHelpers.GetEnabledState(first);
		Run("undo.batch", delegate
		{
			Assert(shown.Contains(first.ID) && shown.Count <= 20, "search shows " + shown.Count + " cards");
			int undoBefore = modal.UndoCount;
			modal.TestBatch(target);
			Assert(states.Keys.All((int id) => UnlockHelpers.TryGetUnlock(id, out var u) && UnlockHelpers.GetEnabledState(u) == target), "batch did not apply");
			Assert(modal.UndoCount == undoBefore + 1, "batch not recorded");
			modal.TestUndo();
			List<int> wrong = states.Keys.Where((int id) => !UnlockHelpers.TryGetUnlock(id, out var u) || UnlockHelpers.GetEnabledState(u) != states[id]).ToList();
			Assert(wrong.Count == 0, "not restored: " + string.Join(",", wrong));
			modal.TestRedo();
			Assert(states.Keys.All((int id) => UnlockHelpers.TryGetUnlock(id, out var u) && UnlockHelpers.GetEnabledState(u) == target), "redo did not apply");
			modal.TestUndo();
			return shown.Count + " card(s), set to " + target + "; " + modal.NoticeText;
		});
		foreach (KeyValuePair<int, bool> pair in states)
		{
			if (UnlockHelpers.TryGetUnlock(pair.Key, out var unlock) && UnlockHelpers.GetEnabledState(unlock) != pair.Value)
			{
				CardPreferenceBatch.Set(new Unlock[1] { unlock }, autoAdd: false, pair.Value);
			}
		}
		CardsModule.BumpSettingsRevision();
		Check("undo.batch.restored", states.All((KeyValuePair<int, bool> p) => UnlockHelpers.TryGetUnlock(p.Key, out var u) && UnlockHelpers.GetEnabledState(u) == p.Value));
		// Enable all / Disable all that changes a single card still says it was the batch action.
		Run("undo.batch.single-notice", delegate
		{
			List<Unlock> others = shown.Where((int id) => id != first.ID).Select((int id) => UnlockHelpers.TryGetUnlock(id, out var u) ? u : null).Where((Unlock u) => u != null).ToList();
			CardPreferenceBatch.Set(others, autoAdd: false, target);
			CardPreferenceBatch.Set(new Unlock[1] { first }, autoAdd: false, !target);
			CardsModule.BumpSettingsRevision();
			modal.TestBatch(target);
			string doNotice = modal.NoticeText;
			Assert(doNotice == CMText.Get("batch.done", CMText.Get(target ? "batch.enable" : "batch.disable"), 1), "batch of one card: notice '" + doNotice + "'");
			modal.TestUndo();
			string undoNotice = modal.NoticeText;
			Assert(undoNotice == CMText.Get("undo.done", CMText.Get("undo.cards", CMText.Get("availability"), 1, CMText.Get(target ? "off" : "on"))), "undo of a batch of one card: notice '" + undoNotice + "'");
			return doNotice + " / " + undoNotice;
		});
		foreach (KeyValuePair<int, bool> pair in states)
		{
			if (UnlockHelpers.TryGetUnlock(pair.Key, out var unlock) && UnlockHelpers.GetEnabledState(unlock) != pair.Value)
			{
				CardPreferenceBatch.Set(new Unlock[1] { unlock }, autoAdd: false, pair.Value);
			}
		}
		CardsModule.BumpSettingsRevision();
		modal.TestSetSearch("");
	}

	/// <summary>
	/// A client's edits and their undo go through the host request channel. On the host this is checked by
	/// sending its own edits through the channel (loop-back): the undo entry is recorded only when the host
	/// answered, and the undo is applied by the host's request handler.
	/// </summary>
	private IEnumerator UndoChannelCheck(CardsModal modal, Unlock card)
	{
		if (!CardsNet.Available)
		{
			Skip("undo.channel", "no request channel");
			yield break;
		}
		modal.TestClearUndo();
		bool before = UnlockHelpers.GetEnabledState(card);
		int handled = CardsRequestHandler.Handled;
		modal.TestViaChannel = true;
		try
		{
			modal.TestClick(card.ID);
			// Ctrl+Z before the host answered: waits instead of undoing an older operation.
			bool running = modal.TestOperationRunning;
			modal.TestUndo();
			string busyNotice = modal.NoticeText;
			Check("undo.busy", !running || (busyNotice == CMText.Get("undo.busy") && modal.RedoCount == 0), "running=" + running + " notice '" + busyNotice + "'");
			yield return WaitFor(() => modal.UndoCount == 1, 10f);
			Check("undo.busy.released", !modal.TestOperationRunning, "operation still marked as running after the reply");
			bool applied = UnlockHelpers.GetEnabledState(card) == !before && modal.UndoCount == 1;
			modal.TestUndo();
			yield return WaitFor(() => modal.RedoCount == 1, 10f);
			bool undone = UnlockHelpers.GetEnabledState(card) == before && modal.RedoCount == 1;
			Check("undo.channel", applied && undone && CardsRequestHandler.Handled >= handled + 2, "applied=" + applied + " undone=" + undone + " handled=" + (CardsRequestHandler.Handled - handled) + " notice '" + modal.NoticeText + "'");
		}
		finally
		{
			modal.TestViaChannel = false;
		}
		if (UnlockHelpers.GetEnabledState(card) != before)
		{
			CardPreferenceBatch.Set(new Unlock[1] { card }, autoAdd: false, before);
			CardsModule.BumpSettingsRevision();
		}
		Check("undo.channel.restored", UnlockHelpers.GetEnabledState(card) == before);
		modal.TestClearUndo();
	}

	/// <summary>
	/// In a restaurant: "+ Run" from the window, Ctrl+Z takes the card out again ("delivered appliances
	/// stay"), Ctrl+Y adds it back, Ctrl+Z removes it (the run ends as it started).
	/// </summary>
	private IEnumerator UndoRunCheck(CardsModal modal)
	{
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			Skip("undo.run", "not in a restaurant (scene " + GameInfo.CurrentScene + ")");
			yield break;
		}
		Unlock card = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is UnlockCard && u.IsUnlockable && (u.Requires == null || u.Requires.Count == 0) && CardsManagerController.CanUndoUnlock(u, out var _) && CardsManagerController.CanBeAddedToRun(u.ID, out var _));
		if (card == null)
		{
			Skip("undo.run", "no card that can be both added and removed");
			yield break;
		}
		int id = card.ID;
		modal.TestClearUndo();
		modal.TestSelectCategory(CardsModal.CategoryAll);
		yield return Seconds(1f);
		modal.TestChangeRun(id);
		yield return WaitFor(() => modal.UndoCount == 1 && !CardsNet.IsPending(id), 30f);
		bool added = CardCatalog.ReadActiveIds().Contains(id);
		bool delivered = UndoEntry.MentionsDelivery(modal.NoticeText);
		Check("undo.run.add", added && modal.UndoCount == 1, card.Name + " (" + id + "): " + modal.NoticeText);
		if (!added)
		{
			yield break;
		}
		yield return Seconds(1f);
		modal.TestUndo();
		yield return WaitFor(() => modal.RedoCount == 1 && !CardsNet.IsPending(id), 30f);
		bool removed = !CardCatalog.ReadActiveIds().Contains(id);
		string notice = modal.NoticeText;
		Check("undo.run.undo", removed && modal.RedoCount == 1 && notice.StartsWith(CMText.Get("undo.done", ""), StringComparison.Ordinal) && notice.Contains(CMText.Get("undo.run.parcels")) == delivered, "delivered=" + delivered + " notice '" + notice + "'");
		yield return CaptureNotice(modal, "undo_toast_run.png", CMText.Get("undo.done", ""));
		if (!removed)
		{
			yield break;
		}
		yield return Seconds(1f);
		modal.TestRedo();
		yield return WaitFor(() => modal.UndoCount == 1 && !CardsNet.IsPending(id), 30f);
		bool readded = CardCatalog.ReadActiveIds().Contains(id);
		Check("undo.run.redo", readded && modal.UndoCount == 1, "notice '" + modal.NoticeText + "'");
		if (readded)
		{
			// Someone else takes the card out first (another player's "- Run"): Ctrl+Z finds it already
			// out and counts as done instead of failing again and again on top of the stack.
			yield return Seconds(1f);
			CardsManagerController.RemoveProgressionUnlock(id, out var _);
			yield return WaitFor(() => !CardCatalog.ReadActiveIds().Contains(id) && !CardsNet.IsPending(id), 30f);
			bool removedElsewhere = !CardCatalog.ReadActiveIds().Contains(id);
			modal.TestUndo();
			yield return WaitFor(() => modal.RedoCount == 1, 5f);
			Check("undo.run.already", removedElsewhere && modal.RedoCount == 1 && modal.UndoCount == 0 && !modal.TestOperationRunning && modal.NoticeText.StartsWith(CMText.Get("undo.done", ""), StringComparison.Ordinal), "removed elsewhere=" + removedElsewhere + " stacks " + modal.UndoCount + "/" + modal.RedoCount + " notice '" + modal.NoticeText + "'");
			if (CardCatalog.ReadActiveIds().Contains(id))
			{
				modal.TestUndo();
				yield return WaitFor(() => modal.RedoCount == 1 && !CardsNet.IsPending(id), 30f);
			}
		}
		Check("undo.run.restored", !CardCatalog.ReadActiveIds().Contains(id), "card still in the run");
		modal.TestClearUndo();
		yield return UndoRunDeliveredCheck(modal);
	}

	/// <summary>
	/// "+ Run" of a dish whose essentials are missing posts parcels; its undo then says the delivered
	/// appliances stay (the plain "+ Run" above posts nothing and must not say so).
	/// </summary>
	private IEnumerator UndoRunDeliveredCheck(CardsModal modal)
	{
		HashSet<int> current = CardCatalog.ReadActiveIds();
		Dish dish = UnlockHelpers.GetDisplayUnlocksEnumerable().OfType<Dish>().Where((Dish d) => Addable(d, current) && (CardsManagerController.TestPlan(d, emptyKitchen: false)?.Count ?? 0) > 0).LastOrDefault();
		if (dish == null)
		{
			Skip("undo.run.delivered", "no addable dish with missing essentials");
			yield break;
		}
		int id = dish.ID;
		List<Entity> delivered = new List<Entity>();
		modal.TestClearUndo();
		try
		{
			yield return Seconds(1f);
			modal.TestChangeRun(id);
			yield return WaitFor(() => modal.UndoCount == 1 && !CardsNet.IsPending(id), 30f);
			delivered.AddRange(CardsManagerController.LastDeliveryEntities);
			bool added = CardCatalog.ReadActiveIds().Contains(id);
			Check("undo.run.delivered.add", added && UndoEntry.MentionsDelivery(modal.NoticeText), dish.Name + " (" + id + "): " + modal.NoticeText);
			if (added)
			{
				yield return Seconds(1f);
				modal.TestUndo();
				yield return WaitFor(() => modal.RedoCount == 1 && !CardsNet.IsPending(id), 30f);
				string notice = modal.NoticeText;
				bool removed = !CardCatalog.ReadActiveIds().Contains(id);
				Check("undo.run.delivered.undo", removed && modal.RedoCount == 1 && notice.StartsWith(CMText.Get("undo.done", ""), StringComparison.Ordinal) && notice.Contains(CMText.Get("undo.run.parcels")), "notice '" + notice + "'");
				yield return CaptureNotice(modal, "undo_toast_parcels.png", CMText.Get("undo.done", ""));
				if (!removed && CardsManagerController.RemoveProgressionUnlock(id, out var _))
				{
					yield return WaitFor(() => !CardCatalog.ReadActiveIds().Contains(id) && !CardsNet.IsPending(id), 30f);
				}
			}
			Check("undo.run.delivered.restored", !CardCatalog.ReadActiveIds().Contains(id), "card still in the run");
		}
		finally
		{
			Log("INFO undo.run.delivered: removed " + CardsManagerController.TestDestroy(delivered) + " parcel(s) the self-test caused");
			modal.TestClearUndo();
		}
	}

	/// <summary>Offscreen picture of the window while the status bar still shows a notice starting with <paramref name="prefix" />.</summary>
	private IEnumerator CaptureNotice(CardsModal modal, string fileName, string prefix)
	{
		string notice = modal.NoticeText;
		bool ok = false;
		string message = "";
		yield return modal.CaptureTo(Path.Combine(OutputDirectory, fileName), delegate(bool success, string result)
		{
			ok = success;
			message = result;
		});
		Check("screenshot " + fileName, ok && notice.StartsWith(prefix, StringComparison.Ordinal) && modal.StatusText.Contains(CMText.Escape(notice)), message + " notice '" + notice + "'");
	}

	private static string Describe(CardsResult result)
	{
		return (result == null) ? "no reply" : ((result.Ok ? "ok: " : "failed: ") + CardsNet.Describe(result));
	}

	private static IEnumerator WaitFor(Func<bool> condition, float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (!condition() && Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private IEnumerator PictureChecks(CardsModal modal)
	{
		modal.TestSelectCategory(CardsModal.CategoryAll);
		float end = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < end && modal.PicturesQueued > 0)
		{
			yield return null;
		}
		Check("pictures.rendered", modal.RenderedPictureCount > 0, modal.RenderedPictureCount + "/" + modal.CellCount + " pictures (" + modal.CardFacePictureCount + " card faces), queue " + modal.PicturesQueued + (string.IsNullOrEmpty(CardPictures.LastError) ? "" : (", last error: " + CardPictures.LastError)));
		int noIcon = UnlockHelpers.GetDisplayUnlocksEnumerable().Count((Unlock u) => u is Dish d && d.IconPrefab == null);
		Check("pictures.dish-fallback", noIcon == 0 || CardPictures.MenuItemFallbackCount > 0, noIcon + " dish(es) without an icon prefab, " + CardPictures.MenuItemFallbackCount + " shown with their menu item instead of the card face");
		SampleTexture("dish_icon_sample.png", (Unlock u) => u is Dish d0 && d0.IconPrefab != null);
		SampleTexture("dish_menuitem_sample.png", (Unlock u) => u is Dish d && d.IconPrefab == null && d.UnlocksMenuItems != null && d.UnlocksMenuItems.Any((Dish.MenuItem m) => m.Item != null && m.Item.Prefab != null));
		SampleTexture("card_face_sample.png", (Unlock u) => !(u is Dish));
	}

	private void SampleTexture(string fileName, Func<Unlock, bool> filter)
	{
		try
		{
			Unlock unlock = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault(filter);
			if (unlock == null || CardPictures.TryGet(unlock, out var texture, out var _) != CardPictures.Result.Ready || texture == null)
			{
				Skip("sample " + fileName, "no picture");
				return;
			}
			File.WriteAllBytes(Path.Combine(OutputDirectory, fileName), texture.EncodeToPNG());
			Log("INFO saved " + fileName + " (" + texture.width + "x" + texture.height + ", card " + unlock.ID + ")");
		}
		catch (Exception ex)
		{
			Skip("sample " + fileName, ex.Message);
		}
	}

	private IEnumerator Screenshots(CardsModal modal)
	{
		Unlock hover = UnlockHelpers.GetDisplayUnlocksEnumerable().FirstOrDefault((Unlock u) => u is Dish);
		yield return Capture(modal, Locale.English, CardsModal.CategoryAll, hover, "modal_en.png");
		Check("lang.en.labels", modal.CategoryLabel(CardsModal.CategoryAll) == "All", modal.CategoryLabel(CardsModal.CategoryAll));
		yield return Capture(modal, Locale.ChineseSimplified, CardsModal.CategoryAll, hover, "modal_zh.png");
		modal = CardsModal.Instance;
		Check("lang.zh.labels", modal.CategoryLabel(CardsModal.CategoryAll) == "全部", modal.CategoryLabel(CardsModal.CategoryAll));
		Check("lang.zh.tooltip", modal.TooltipText.Contains("自动添加"), "");
		Check("lang.zh.cardnames", UnlockHelpers.GetDisplayUnlocksEnumerable().Any((Unlock u) => UnlockHelpers.GetDisplayName(u).Any((char c) => c >= '一' && c <= '鿿')), "card names come from the game's Chinese localisation");
		yield return Capture(modal, Locale.ChineseSimplified, "kind:Main", null, "modal_zh_mains.png");
		Localisation.CurrentLocale = Locale.ChineseTraditional;
		yield return Frames(3);
		modal = CardsModal.Instance;
		Check("lang.zh-tw.labels", modal.CategoryLabel(CardsModal.CategoryAll) == "全部", "Traditional Chinese uses the Chinese UI text");
		Localisation.CurrentLocale = Locale.English;
		yield return Frames(3);
	}

	private IEnumerator Capture(CardsModal modal, Locale locale, string category, Unlock hover, string fileName)
	{
		Localisation.CurrentLocale = locale;
		yield return Frames(3);
		modal = CardsModal.Instance;
		modal.TestSetSearch("");
		modal.TestSelectCategory(category);
		float end = Time.realtimeSinceStartup + 15f;
		while (Time.realtimeSinceStartup < end && modal.PicturesQueued > 0)
		{
			yield return null;
		}
		if (hover != null)
		{
			modal.TestHover(hover.ID);
		}
		bool ok = false;
		string message = "";
		yield return modal.CaptureTo(Path.Combine(OutputDirectory, fileName), delegate(bool success, string result)
		{
			ok = success;
			message = result;
		});
		Check("screenshot " + fileName, ok && File.Exists(Path.Combine(OutputDirectory, fileName)), message);
	}

	/// <summary>
	/// Offscreen render of the restaurant (ScreenCapture does not work over remote desktop): the game
	/// camera, or a camera looking down at <paramref name="focus" /> from close by.
	/// </summary>
	private IEnumerator CaptureWorld(string fileName, Vector3? focus)
	{
		yield return new WaitForEndOfFrame();
		Run("screenshot " + fileName, delegate
		{
			Camera main = Camera.main ?? UnityEngine.Object.FindObjectsOfType<Camera>().Where((Camera c) => c.enabled && c.targetTexture == null).OrderByDescending((Camera c) => c.depth).FirstOrDefault();
			Assert(main != null, "no camera");
			Camera camera = main;
			GameObject temporary = null;
			RenderTexture old = main.targetTexture;
			RenderTexture rt = new RenderTexture(1280, 720, 24);
			try
			{
				if (focus.HasValue)
				{
					temporary = new GameObject("Cards Manager self-test world camera");
					camera = temporary.AddComponent<Camera>();
					camera.CopyFrom(main);
					camera.enabled = false;
					camera.orthographic = false;
					camera.fieldOfView = 45f;
					camera.nearClipPlane = 0.3f;
					camera.farClipPlane = 200f;
					camera.transform.position = focus.Value + new Vector3(0f, 10f, -7f);
					camera.transform.LookAt(focus.Value);
				}
				camera.targetTexture = rt;
				camera.aspect = 1280f / 720f;
				camera.Render();
				RenderTexture.active = rt;
				Texture2D image = new Texture2D(1280, 720, TextureFormat.RGB24, mipChain: false);
				image.ReadPixels(new Rect(0f, 0f, 1280f, 720f), 0, 0);
				image.Apply();
				RenderTexture.active = null;
				File.WriteAllBytes(Path.Combine(OutputDirectory, fileName), image.EncodeToPNG());
				int distinct = image.GetPixels32().Where((Color32 p, int i) => i % 997 == 0).Select((Color32 p) => (p.r << 16) | (p.g << 8) | p.b).Distinct().Count();
				UnityEngine.Object.Destroy(image);
				Assert(distinct > 8, "blank image (" + distinct + " colours)");
				return "camera " + main.name + (focus.HasValue ? (", close-up at " + focus.Value) : "") + ", " + distinct + " sampled colours";
			}
			finally
			{
				camera.targetTexture = (camera == main) ? old : null;
				RenderTexture.active = null;
				if (temporary != null)
				{
					UnityEngine.Object.Destroy(temporary);
				}
				rt.Release();
				UnityEngine.Object.Destroy(rt);
			}
		});
	}

	// ---------------------------------------------------------------- reaching a restaurant

	/// <summary>
	/// The game boots into the title screen (scene Null) and waits for a key press. This does what the
	/// single-player menu does: pairs the keyboard as a local player, picks an existing profile that does
	/// not need the tutorial and calls Session.CreateGame without networking, which leads to the HQ.
	/// </summary>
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
		Log("INFO title screen reached, scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(3f);
		System.Collections.IDictionary players = null;
		try
		{
			const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
			Controllers.InputSource source = Controllers.InputSourceIdentifier.Default;
			players = typeof(Controllers.BaseInputSource).GetField("Players", flags)?.GetValue(source) as System.Collections.IDictionary;
			if (players != null && players.Count == 0)
			{
				Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
				IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
				object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
				Log("INFO pairing keyboard: " + (keyboard != null));
				typeof(Controllers.InputSource).GetMethod("AssignController", flags)?.Invoke(source, new object[1] { keyboard });
			}
		}
		catch (Exception ex)
		{
			Log("INFO pair keyboard failed: " + ex);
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
				Log("INFO create game: no local input player");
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
			Log("INFO create game: player=" + playerId + " profile=" + profile + " (existing=" + found + ")");
		}
		catch (Exception ex2)
		{
			Log("INFO create game failed: " + ex2);
		}
	}

	/// <summary>
	/// Starts a random new restaurant from the HQ through the game's own
	/// BeginRestaurant.InitialiseRandomRestaurant. Writes an autosave of the new run.
	/// </summary>
	private IEnumerator StartRun()
	{
		yield return StartGameFromMenu();
		float until = Time.realtimeSinceStartup + 180f;
		while (GameInfo.CurrentScene != SceneType.Franchise && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(5f);
		IEnumerator routine = null;
		try
		{
			Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
			object instance = type?.GetProperty("Instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.GetValue(null);
			routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
			Log("INFO start run: scene=" + GameInfo.CurrentScene + " BeginRestaurant=" + (instance != null) + " routine=" + (routine != null));
		}
		catch (Exception ex)
		{
			Log("INFO start run failed: " + ex);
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
		Log("INFO after start run: scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(8f);
	}
}
