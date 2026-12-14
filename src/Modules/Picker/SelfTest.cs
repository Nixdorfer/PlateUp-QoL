using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using Controllers;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker;

/// <summary>
/// In-game self-test. Completely inert unless the game is started with --apcn-selftest.
/// Writes one PASS / FAIL / SKIP / INFO line per check to D:/Proj/PlateUp/_test/AppliancePicker/result.txt
/// (ending with "SELFTEST DONE") and saves offscreen screenshots of the window next to it.
/// Optional: --apcn-selftest-wait=SECONDS (how long to wait for a restaurant, default 900),
/// --apcn-selftest-quit (quit the game when done).
/// </summary>
public partial class SelfTest : MonoBehaviour
{
	public const string Argument = "--apcn-selftest";

	/// <summary>Result folder; --apcn-selftest-out=DIR overrides it (parallel branches keep their results apart).</summary>
	private static readonly string OutDir = ArgValue("--apcn-selftest-out") ?? "D:/Proj/PlateUp/_test/AppliancePicker";

	private readonly List<string> _lines = new List<string>();

	private int _pass;

	private int _fail;

	private ApplianceGUI _gui;

	/// <summary>The player's own starting loadout before the test changed it (restored at the end).</summary>
	private string _savedLoadout;

	/// <summary>The loadout the test configured for the new run: ID -> copies.</summary>
	private Dictionary<int, int> _expectedLoadout;

	private int _providedBefore;

	/// <summary>Toast history length when the run was started (the starting loadout's toasts come after it).</summary>
	private int _historyAtStart;

	public static bool Enabled
	{
		get
		{
			try
			{
				return Environment.GetCommandLineArgs().Any((string a) => a == Argument);
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private static string ArgValue(string prefix)
	{
		string arg = Environment.GetCommandLineArgs().FirstOrDefault((string a) => a.StartsWith(prefix + "="));
		return arg?.Substring(prefix.Length + 1);
	}

	private static SelfTest _runner;

	private static bool _started;

	private static float _nextTick;

	public static void StartIfRequested()
	{
		if (!Enabled || _started)
		{
			return;
		}
		_started = true;
		// A runner created during mod activation does not survive the boot sequence, so it is (re)created lazily
		// from a render callback once the game is actually ticking.
		Application.onBeforeRender += EnsureRunner;
		Debug.Log("[Dory's Appliance Picker] self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		GameObject gameObject = new GameObject("DorysAppliancePickerSelfTest");
		UnityEngine.Object.DontDestroyOnLoad(gameObject);
		_runner = gameObject.AddComponent<SelfTest>();
		Debug.Log("[Dory's Appliance Picker] self-test runner created");
	}

	private void OnDestroy()
	{
		Debug.Log("[Dory's Appliance Picker] self-test runner destroyed");
	}

	// ---------------------------------------------------------------- result file

	private void Write(string line)
	{
		_lines.Add(line);
		Debug.Log("[APCN SELFTEST] " + line);
		try
		{
			Directory.CreateDirectory(OutDir);
			File.WriteAllLines(Path.Combine(OutDir, "result.txt"), _lines.ToArray());
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[APCN SELFTEST] cannot write result: " + ex.Message);
		}
	}

	private void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_pass++;
		}
		else
		{
			_fail++;
		}
		Write((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" — " + detail)));
	}

	private void Skip(string name, string why)
	{
		Write("SKIP " + name + " — " + why);
	}

	/// <summary>Fewer tiles than this walkable from the front door (the game's own rules) = the door is walled in.</summary>
	private const int WalledInDoor = 10;

	/// <summary>
	/// A check that needs a reachable restaurant. On night 0 the run's own deliveries (ingredient parcels opened by
	/// AutoOpenEnvelopes around the chef on the door tile, the Booking Desk blueprint) can wall in a corner door; then
	/// nothing inside is reachable and every placement falls back to outside. A failure in that state is a SKIP.
	/// </summary>
	private void DoorCheck(string name, bool ok, string detail, int walkableFromDoor)
	{
		if (!ok && walkableFromDoor < WalledInDoor)
		{
			Skip(name, "the door is walled in by the run's own deliveries (" + walkableFromDoor + " tiles walkable from the door); " + detail);
			return;
		}
		Check(name, ok, detail);
	}

	private void Info(string text)
	{
		Write("INFO " + text);
	}

	private void Step(string name, Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			Check(name + " (no exception)", ok: false, ex.GetType().Name + ": " + ex.Message);
			Debug.LogException(ex);
		}
	}

	// ---------------------------------------------------------------- run

	private bool _ran;

	private IEnumerator Start()
	{
		if (_ran)
		{
			yield break;
		}
		_ran = true;
		try
		{
			Directory.CreateDirectory(OutDir);
			File.WriteAllText(Path.Combine(OutDir, "result.txt"), "");
		}
		catch (Exception)
		{
		}
		Info("self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " scene=" + GameInfo.CurrentScene);
		StartCoroutine(ScreenTicker());
		float deadline = Time.realtimeSinceStartup + 300f;
		while (GameData.Main == null && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(8f);
		if (GameData.Main == null)
		{
			Check("game data loaded", ok: false, "GameData.Main is still null after 300 s");
			Finish();
			yield break;
		}
		if (FreeBuyOnly)
		{
			yield return FreeBuyOnlyRun();
			Finish();
			yield break;
		}
		if (ShopLockOnly)
		{
			yield return ShopLockRun();
			Finish();
			yield break;
		}
		if (ShopB3Only)
		{
			yield return ShopB3Run();
			Finish();
			yield break;
		}
		if (StackOnly)
		{
			yield return StackOnlyRun();
			Finish();
			yield break;
		}
		Locale originalLocale = Localisation.CurrentLocale;
		bool originalPrice = NativeMenu.SpawnAtOriginalPrice;
		Step("pure rules", PureChecks);
		Step("catalog", CatalogChecks);
		Step("details", DetailChecks);
		Step("network codec", NetworkChecks);
		Step("open window", delegate
		{
			// Options moved from the PreferenceSystem pause menu to F1 (Core registry).
			global::PlateUpQoL.Core.UI.QolCoreSelfTest.Registry("picker", Check, "picker.window.enabled", "picker.spawn.originalPrice", "picker.deleter.enabled", "picker.loadout.enabled", "picker.nightShop.mode");
			global::PlateUpQoL.Core.UI.QolCoreSelfTest.Gate("picker", Check);
			_gui = ApplianceGUI.EnsureInstance();
			_gui.TestOpen();
			Check("window opens (ApplianceGUI.IsOpen)", ApplianceGUI.IsOpen && _gui.RootObject != null && _gui.RootObject.activeSelf);
			Check("game input blocked while open", InputBlocker.Instance.TakeInput(0, default(InputState)) == InputConsumerState.Terminated);
		});
		yield return null;
		if (_gui != null && ApplianceGUI.IsOpen)
		{
			// F1 over F6: F1 on top, Esc closes F1 only.
			yield return global::PlateUpQoL.Core.UI.QolCoreSelfTest.Window("picker", Check, () => ApplianceGUI.IsOpen);
			Step("window content", WindowChecks);
			Step("price labels", PriceChecks);
			Step("starting loadout", LoadoutChecks);
			NativeMenu.SetSpawnAtOriginalPrice(value: true);
			_gui.TestRefreshPrice();
			yield return ShotsFor(Locale.English, "en");
			yield return ShotsFor(Locale.ChineseSimplified, "zh");
			SetLocale(originalLocale);
			NativeMenu.SetSpawnAtOriginalPrice(originalPrice);
			yield return null;
			Step("close window", delegate
			{
				_gui.TestClose();
				Check("window closes", !ApplianceGUI.IsOpen && !_gui.RootObject.activeSelf);
				int version = ApplianceRegistry.Version;
				_gui.TestOpen();
				Check("reopening keeps the catalog (no rebuild)", ApplianceRegistry.Version == version && ApplianceRegistry.IsCurrent, version + " -> " + ApplianceRegistry.Version);
				_gui.TestClose();
			});

		}
		yield return RestaurantChecks();
		Step("night shop: pure rules", FreeBuyPureChecks);
		yield return FreeBuyChecks();
		Finish();
	}

	/// <summary>Diagnostics for unattended runs: a screen capture plus one state line every 20 seconds.</summary>
	private IEnumerator ScreenTicker()
	{
		while (true)
		{
			yield return new WaitForSecondsRealtime(20f);
			try
			{
				ScreenCapture.CaptureScreenshot(Path.Combine(OutDir, "tick.png"));
				Debug.Log("[APCN SELFTEST] tick scene=" + GameInfo.CurrentScene + " localPlayer=" + PlayerUpdatePatch.HasLocalPlayer + " t=" + (int)Time.realtimeSinceStartup);
			}
			catch (Exception)
			{
			}
		}
	}

	private void Finish()
	{
		if (_savedLoadout != null)
		{
			Step("restore starting loadout", delegate
			{
				StartingLoadout.RestoreSaved(_savedLoadout);
				Info("starting loadout restored: \"" + StartingLoadout.SavedText + "\"");
			});
		}
		Write("SUMMARY pass=" + _pass + " fail=" + _fail);
		Write("SELFTEST DONE");
		if (Environment.GetCommandLineArgs().Contains("--apcn-selftest-quit"))
		{
			Application.Quit();
		}
	}

	// ---------------------------------------------------------------- checks

	private void PureChecks()
	{
		PickerRequest request = new PickerRequest
		{
			Op = "spawn",
			RequestId = "1:2|3=4%",
			PlayerId = 7,
			Id = -123,
			Paid = true,
			X = 1.5f,
			Y = -2f,
			Z = 3.25f
		};
		Check("codec round trip", ChannelCodec.TryDecodeRequest(ChannelCodec.Encode(request), out var back) && back.RequestId == request.RequestId && back.Id == -123 && back.Paid && back.Z == 3.25f);
		Check("rich text sprite fallback", RichText.ToUiText("1x <sprite name=\"cook\"> <nobr>x</nobr>", chinese: false) == "1x [Cook] x");
		LoadoutList list = new LoadoutList();
		list.Add(5, 1);
		list.Add(5, 1);
		list.Add(-7, 3);
		list.Add(5, -1);
		Check("loadout list: add / remove / order", list.Encode() == "5:1,-7:3" && list.Total == 4, list.Encode());
		Check("loadout list: per-blueprint limit", list.Set(9, 999) == LoadoutList.MaxPerEntry && list.Add(9, 1) == 0);
		Check("loadout list: text round trip", LoadoutList.Parse(list.Encode()).SameAs(list) && LoadoutList.Parse("x,3:2,:1,4:-1").Encode() == "3:2");
		Check("codec: loadout fields", ChannelCodec.TryDecodeRequest(ChannelCodec.Encode(new PickerRequest { Op = PickerRequest.OpLoadoutAdd, Id = 5, Count = -1 }), out var lr) && lr.Count == -1 && PickerRequest.IsLoadoutOp(lr.Op)
			&& ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { HasLoadout = true, Loadout = "5:1,-7:3" }), out var lres) && lres.HasLoadout && lres.Loadout == "5:1,-7:3"
			&& ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { RequestId = "x" }), out var plain) && !plain.HasLoadout);
	}

	private void CatalogChecks()
	{
		ApplianceRegistry.Build();
		Check("registry builds", ApplianceRegistry.IsReady, ApplianceRegistry.LastError);
		List<PickerEntry> entries = ApplianceRegistry.Entries;
		Dictionary<string, int> counts = entries.GroupBy((PickerEntry e) => e.CategoryKey).ToDictionary((IGrouping<string, PickerEntry> g) => g.Key, (IGrouping<string, PickerEntry> g) => g.Count());
		Info("visible appliances=" + ApplianceRegistry.All.Count + " decors=" + ApplianceRegistry.Decors.Count + " entries=" + entries.Count);
		foreach (KeyValuePair<string, int> pair in counts.OrderBy((KeyValuePair<string, int> p) => p.Key))
		{
			Info("category " + pair.Key + " = " + pair.Value);
		}
		foreach (KeyValuePair<string, List<string>> pair2 in ApplianceRegistry.Hidden.OrderBy((KeyValuePair<string, List<string>> p) => p.Key))
		{
			Info("hidden[" + pair2.Key + "] " + pair2.Value.Count + ": " + string.Join(", ", pair2.Value.ToArray()));
		}
		List<string> sidebar = PickerCategories.Build().Select((SidebarCategory c) => c.Key).ToList();
		List<string> expectedHead = new List<string> { "All", "Favourites", PickerCategories.StartLoadout, "Ingredients", "Kitchen", "Automation", "Dining", "Research" };
		int head = expectedHead.Count;
		Check("sidebar order", sidebar.Take(head).SequenceEqual(expectedHead) && sidebar[sidebar.Count - 2] == "OtherDecor" && sidebar[sidebar.Count - 1] == "Beautify" && sidebar.Skip(head).Take(sidebar.Count - head - 2).All((string k) => k.StartsWith("Series:")), string.Join(",", sidebar.ToArray()));
		List<string> pauseMenu = PickerCategories.Build(includeAllAndFavourites: false).Select((SidebarCategory c) => c.Key).ToList();
		Check("pause menu categories: no All / Favourites / Starting loadout", pauseMenu.Count == sidebar.Count - 3 && pauseMenu.SequenceEqual(sidebar.Skip(3)), string.Join(",", pauseMenu.ToArray()));
		Check("no \"Other\" category", !sidebar.Contains("Other") && entries.All((PickerEntry e) => sidebar.Contains(e.CategoryKey)));
		foreach (string key in new string[7] { "Ingredients", "Kitchen", "Automation", "Dining", "Research", "OtherDecor", "Beautify" })
		{
			counts.TryGetValue(key, out var n);
			Check("category " + key + " not empty", n > 0, n.ToString());
		}
		int seriesCount = counts.Keys.Count((string k) => k.StartsWith("Series:"));
		Check("decoration series present (>= 5)", seriesCount >= 5, seriesCount.ToString());
		List<string> nameless = entries.Where(delegate(PickerEntry e)
		{
			string name = ApplianceRegistry.GetDisplayName(e);
			return string.IsNullOrWhiteSpace(name) || name == "Appliance" || name.StartsWith("Appliance #");
		}).Select((PickerEntry e) => e.Id.ToString()).ToList();
		Check("every visible item has a name", nameless.Count == 0, string.Join(",", nameless.ToArray()));
		Check("visible appliances: no Plant, no scenery", ApplianceRegistry.All.All((Appliance a) => !(a is Plant) && !a.IsNonInteractive && !a.PreventSale && a.Prefab != null));
		ExpectCategory("Hob", "Kitchen");
		ExpectCategory("Belt", "Automation");
		ExpectCategory("Painting", "OtherDecor");
		ExpectCategory("Formal Vase", "Series:Formal");
		ExpectCategory("Mixer", "Kitchen");
		Check("ingredients contain food crates", entries.Any((PickerEntry e) => e.CategoryKey == "Ingredients" && e.Appliance != null && new string[4] { "Flour", "Meat", "Apple", "Butter" }.Any((string w) => ApplianceRegistry.GetEnglishName(e.Appliance).Contains(w))));
		Check("research contains a blueprint cabinet", entries.Any((PickerEntry e) => e.CategoryKey == "Research" && e.Appliance != null && ApplianceRegistry.GetEnglishName(e.Appliance).IndexOf("Blueprint", StringComparison.OrdinalIgnoreCase) >= 0));
		List<string> cosmetic;
		ApplianceRegistry.Hidden.TryGetValue("cosmetic", out cosmetic);
		// Out of season the event decorations are not in the blueprint pool at all, so "cosmetic" may then be empty.
		Check("pure cosmetics hidden", (cosmetic != null && cosmetic.Count > 0) || ApplianceRegistry.CurrentSeason() == "Normal", (cosmetic == null) ? "none" : string.Join(", ", cosmetic.ToArray()));
		Dictionary<int, string> pool = ApplianceRegistry.BuildBlueprintPool(GameData.Main);
		List<string> visibleCosmetic = ApplianceRegistry.All.Where((Appliance a) => CatalogRules.IsPureCosmetic(ApplianceRegistry.FactsOf(a, pool.Keys))).Select(ApplianceRegistry.AssetName).ToList();
		Check("no visible item is purely cosmetic", visibleCosmetic.Count == 0, string.Join(", ", visibleCosmetic.ToArray()));
		BlueprintPoolChecks(pool);
		int wallpapers = ApplianceRegistry.Decors.Count((Decor d) => d.Type == LayoutMaterialType.Wallpaper);
		int floors = ApplianceRegistry.Decors.Count((Decor d) => d.Type == LayoutMaterialType.Floor);
		Check("wallpapers and floors spawnable (Beautify)", wallpapers > 0 && floors > 0, "wallpapers=" + wallpapers + " floors=" + floors);
		Check("unavailable decor hidden", GameData.Main.Get<Decor>().Where((Decor d) => !d.IsAvailable).All((Decor d) => ApplianceRegistry.GetEntry(d.ID) == null));
		Check("seasonal decorations not visible", !entries.Any((PickerEntry e) => e.Appliance != null && (e.Appliance.ShoppingTags & (ShoppingTags.SpecialEvent | ShoppingTags.Christmas | ShoppingTags.Halloween)) != 0 && e.Group != PickerGroup.Series && e.Group != PickerGroup.OtherDecor));
		foreach (IGrouping<string, PickerEntry> group in from e in entries
			group e by e.CategoryKey into g
			orderby g.Key
			select g)
		{
			Info("list " + group.Key + ": " + string.Join(", ", group.Select((PickerEntry e) => ApplianceRegistry.GetDisplayName(e) + ((e.Appliance != null) ? (" [" + ApplianceRegistry.AssetName(e.Appliance) + "]") : "")).ToArray()));
		}
	}

	/// <summary>The picker shows exactly the appliances the game can offer as a blueprint (CatalogRules.BlueprintPool).</summary>
	private void BlueprintPoolChecks(Dictionary<int, string> pool)
	{
		string season = ApplianceRegistry.CurrentSeason();
		Info("blueprint pool: season=" + season + " size=" + pool.Count + " | " + string.Join(", ", (from p in pool group p by p.Value into g orderby g.Key select g.Key + "=" + g.Count()).ToArray()));
		foreach (string how in new string[3] { "upgrade", "enchantment", "granted" })
		{
			Info("blueprint pool via " + how + ": " + string.Join(", ", (from p in pool where p.Value == how select ApplianceRegistry.AssetName(ApplianceRegistry.GetAnyByID(p.Key)) into n orderby n select n).ToArray()));
		}
		Info("blueprint pool, granted by: " + string.Join(", ", (from g in ApplianceRegistry.GrantedBy
			where pool.ContainsKey(g.Key)
			select ApplianceRegistry.AssetName(ApplianceRegistry.GetAnyByID(g.Key)) + " <- " + SourceName(g.Value) into s
			orderby s
			select s).ToArray()));
		CardGraph cards = ApplianceRegistry.BuildCardGraph(GameData.Main);
		Info("card graph: cards=" + cards.Cards.Count + " packs=" + cards.Packs.Count + " startPacks=" + string.Join(",", cards.StartPacks.Distinct().Select(SourceName).ToArray()) + " startCards=" + cards.StartCards.Distinct().Count());
		Check("card graph: every pack's card set was read", ApplianceRegistry.CardSetFailures.Count == 0, string.Join(" ; ", ApplianceRegistry.CardSetFailures.ToArray()));
		// Starting packs are mostly composites; follow SubPacks to the packs that hold cards.
		Dictionary<int, PackSource> packById = cards.Packs.GroupBy((PackSource p) => p.Id).ToDictionary((IGrouping<int, PackSource> g) => g.Key, (IGrouping<int, PackSource> g) => g.First());
		HashSet<int> reachedPacks = new HashSet<int>();
		Queue<int> packQueue = new Queue<int>(cards.StartPacks);
		HashSet<int> reachedCards = new HashSet<int>();
		while (packQueue.Count > 0)
		{
			int id = packQueue.Dequeue();
			if (!reachedPacks.Add(id) || !packById.TryGetValue(id, out var pack))
			{
				continue;
			}
			reachedCards.UnionWith(pack.Cards);
			foreach (int sub in pack.SubPacks)
			{
				packQueue.Enqueue(sub);
			}
		}
		Check("card graph: the starting packs offer cards", reachedCards.Count > 0, "packs=" + reachedPacks.Count + " cards=" + reachedCards.Count);
		try
		{
			SettingPlacedInfo(pool);
		}
		catch (Exception ex)
		{
			Info("source scan failed (info only): " + ex.GetType().Name + ": " + ex.Message);
		}
		Info("card graph: cards per pack: " + string.Join(", ", (from p in cards.Packs where p.Cards.Count > 0 || p.SubPacks.Count > 0 select SourceName(p.Id) + "=" + p.Cards.Count + (p.SubPacks.Count > 0 ? "+" + p.SubPacks.Count + " sub" : "")).ToArray()));
		List<string> nonUnlockableGrants = (from c in GameData.Main.Get<UnlockCard>()
			where c != null && !c.IsUnlockable && (c.Effects ?? new List<UnlockEffect>()).Any((UnlockEffect e) => e is StartBonusEffect b && b.Appliance != null)
			select c.name + (ApplianceRegistry.GrantedBy.ContainsValue(c.ID) ? " (counted: reachable through a pack / sub-option / heat)" : " (not counted)")).ToList();
		Info("non-unlockable cards with a blueprint bonus: " + string.Join(", ", nonUnlockableGrants.ToArray()));
		Info("all cards with a blueprint bonus (StartBonusEffect.Appliance): " + string.Join(", ", (from c in GameData.Main.Get<UnlockCard>() where c != null && (c.Effects ?? new List<UnlockEffect>()).Any((UnlockEffect e) => e is StartBonusEffect b && b.Appliance != null) select c.name).ToArray()));
		Check("pool matches the registry's", pool.Count == ApplianceRegistry.Pool.Count && pool.Keys.All(ApplianceRegistry.Pool.ContainsKey), pool.Count + " vs " + ApplianceRegistry.Pool.Count);
		List<string> outside = ApplianceRegistry.All.Where((Appliance a) => !pool.ContainsKey(a.ID)).Select(ApplianceRegistry.AssetName).ToList();
		Check("every visible appliance is in the blueprint pool", outside.Count == 0, string.Join(", ", outside.ToArray()));
		// The other direction: a pool appliance may only be hidden for being purely cosmetic.
		List<string> poolHidden = (from a in GameData.Main.Get<Appliance>()
			where a != null && pool.ContainsKey(a.ID)
			let reason = CatalogRules.PoolItemHiddenReason(ApplianceRegistry.FactsOf(a, pool.Keys))
			where reason != null
			select ApplianceRegistry.AssetName(a) + " [" + reason + ", " + pool[a.ID] + "]").ToList();
		Info("pool appliances hidden for a reason other than cosmetic (" + poolHidden.Count + "): " + string.Join(", ", poolHidden.ToArray()));
		Check("every pool appliance is visible (except pure cosmetics)", poolHidden.Count == 0, string.Join(", ", poolHidden.ToArray()));
		Season current = Seasons.GetSeason();
		List<string> shopMissing = GameData.Main.Get<Appliance>().Where((Appliance a) => a != null && (a.IsPurchasable || a.IsPurchasableAsUpgrade) && (a.RestrictedToSeason == Season.Normal || a.RestrictedToSeason == current) && !pool.ContainsKey(a.ID)).Select(ApplianceRegistry.AssetName).ToList();
		Check("every shop option (CreateShopOptions rule) is in the pool", shopMissing.Count == 0, string.Join(", ", shopMissing.ToArray()));
		List<string> upgradeMissing = (from a in GameData.Main.Get<Appliance>()
			where a != null && pool.ContainsKey(a.ID)
			from u in (a.Upgrades ?? new List<Appliance>()).Concat(a.Enchantments ?? new List<Appliance>())
			where u != null && !pool.ContainsKey(u.ID)
			select ApplianceRegistry.AssetName(u)).Distinct().ToList();
		Check("upgrades and enchantments of pool items are in the pool", upgradeMissing.Count == 0, string.Join(", ", upgradeMissing.ToArray()));
		List<string> notInPool;
		ApplianceRegistry.Hidden.TryGetValue(CatalogRules.NotInBlueprintPool, out notInPool);
		notInPool = notInPool ?? new List<string>();
		Info("hidden, reason \"not in blueprint pool\" (" + notInPool.Count + "): " + string.Join(", ", notInPool.ToArray()));
		List<string> wronglyHidden = notInPool.Where((string n) => GameData.Main.Get<Appliance>().Any((Appliance a) => a != null && pool.ContainsKey(a.ID) && ApplianceRegistry.AssetName(a) == n)).ToList();
		Check("\"not in blueprint pool\" only hides items outside the pool", wronglyHidden.Count == 0, string.Join(", ", wronglyHidden.ToArray()));
		foreach (string name in new string[9] { "Piano", "Rug", "Lantern", "Beer Tap", "Upgrade Kit", "Infinite Bin", "Oven - Weak", "Kneading Station X", "Source - Burger Patty" })
		{
			Appliance a = GameData.Main.Get<Appliance>().FirstOrDefault((Appliance x) => x != null && ApplianceRegistry.AssetName(x) == name);
			if (a == null)
			{
				Info("blueprint pool: \"" + name + "\" not in this game data");
				continue;
			}
			bool visible = ApplianceRegistry.GetEntry(a.ID) != null;
			if (pool.TryGetValue(a.ID, out var how))
			{
				Info("blueprint pool: \"" + name + "\" is in the pool (" + how + "), " + (visible ? "visible" : "hidden for another reason"));
				continue;
			}
			Check("\"" + name + "\" hidden (not in blueprint pool)", !visible, visible ? "visible" : "hidden");
		}
		List<string> parcelOnly = GameData.Main.Get<Item>().Where((Item i) => i?.DedicatedProvider != null && !pool.ContainsKey(i.DedicatedProvider.ID)).Select((Item i) => ApplianceRegistry.AssetName(i.DedicatedProvider)).Distinct().OrderBy((string n) => n).ToList();
		Info("parcel-only ingredient providers (Item.DedicatedProvider, never a blueprint): " + string.Join(", ", parcelOnly.ToArray()));
		Check("parcel-only providers not visible", parcelOnly.All((string n) => !ApplianceRegistry.All.Any((Appliance a) => ApplianceRegistry.AssetName(a) == n)), string.Join(", ", parcelOnly.ToArray()));
	}

	/// <summary>
	/// Info only: appliances that restaurant settings place in the map (Decorators, e.g. AppliancePlacerDecorator) and that
	/// are not in the blueprint pool. They exist in some runs but are never a blueprint, so the picker hides them.
	/// </summary>
	private void SettingPlacedInfo(Dictionary<int, string> pool)
	{
		List<string> placed = new List<string>();
		foreach (RestaurantSetting setting in GameData.Main.Get<RestaurantSetting>())
		{
			if (setting?.Decorators == null)
			{
				continue;
			}
			HashSet<int> ids = new HashSet<int>();
			foreach (IDecorationConfiguration config in setting.Decorators)
			{
				CollectAppliances(config, ids, 0);
			}
			foreach (int id in ids)
			{
				if (!pool.ContainsKey(id) && GameData.Main.TryGet<Appliance>(id, out var a) && a.Prefab != null && !a.IsNonInteractive && !a.PreventSale)
				{
					placed.Add(ApplianceRegistry.AssetName(a) + " <- setting " + setting.name);
				}
			}
		}
		Info("placed by restaurant settings, interactive, not a blueprint (" + placed.Count + "): " + string.Join(", ", placed.OrderBy((string s) => s).ToArray()));
		// HQ workshop: a Fixed recipe crafts a specific appliance that the player can take into a run as a starting item.
		List<string> crafted = new List<string>();
		foreach (WorkshopRecipe recipe in GameData.Main.Get<WorkshopRecipe>())
		{
			if (recipe?.Output is KitchenData.Workshop.Fixed fixedOutput)
			{
				foreach (Appliance a in fixedOutput.Results ?? new List<Appliance>())
				{
					if (a != null)
					{
						crafted.Add(ApplianceRegistry.AssetName(a) + (pool.ContainsKey(a.ID) ? "" : " [NOT in pool]") + " <- " + recipe.name);
					}
				}
			}
			else if (recipe?.Output is KitchenData.Workshop.Random random)
			{
				// Same candidate filter as Workshop.Random.GetResult (tags of the inputs ignored): what it can craft outside the pool.
				List<string> outside = (from a in GameData.Main.Get<Appliance>()
					where a != null && !pool.ContainsKey(a.ID) && (!random.RefuseDecorations || !a.ShoppingTags.HasFlag(ShoppingTags.Decoration)) && !a.ShoppingTags.HasFlag(ShoppingTags.SpecialEvent) && !a.SellOnlyAsDuplicate && !a.SellOnlyAsUnique && (a.RequiresForShop == null || a.RequiresForShop.Count == 0) && (a.RequiresProcessForShop == null || a.RequiresProcessForShop.Count == 0) && (!random.OnlyPurchasable || a.IsPurchasable)
					let reason = CatalogRules.HiddenReason(ApplianceRegistry.FactsOf(a, pool.Keys))
					where reason == CatalogRules.NotInBlueprintPool
					select ApplianceRegistry.AssetName(a)).OrderBy((string n) => n).ToList();
				crafted.Add("(Random onlyPurchasable=" + random.OnlyPurchasable + " matchTags=" + random.MatchTags + " refuseDeco=" + random.RefuseDecorations + "; can give outside the pool: " + string.Join("/", outside.ToArray()) + ") <- " + recipe.name);
			}
			else if (recipe != null)
			{
				crafted.Add("(" + (recipe.Output?.GetType().Name ?? "null") + ") <- " + recipe.name);
			}
		}
		Info("HQ workshop recipe outputs (" + crafted.Count + "): " + string.Join(", ", crafted.OrderBy((string s) => s).ToArray()));
		List<string> loadout = GameData.Main.Get<Appliance>().Where((Appliance a) => a != null && !pool.ContainsKey(a.ID) && (a.Properties ?? new List<IApplianceProperty>()).Any((IApplianceProperty p) => p != null && p.GetType().Name == "CProvidesLoadoutItem")).Select(ApplianceRegistry.AssetName).ToList();
		Info("appliances with CProvidesLoadoutItem outside the pool: " + string.Join(", ", loadout.ToArray()));
		// Reverse references: which game data objects mention each hidden "not in blueprint pool" appliance.
		List<string> hiddenNames;
		ApplianceRegistry.Hidden.TryGetValue(CatalogRules.NotInBlueprintPool, out hiddenNames);
		HashSet<int> hiddenIds = new HashSet<int>(GameData.Main.Get<Appliance>().Where((Appliance a) => a != null && !pool.ContainsKey(a.ID) && hiddenNames != null && hiddenNames.Contains(ApplianceRegistry.AssetName(a))).Select((Appliance a) => a.ID));
		Dictionary<int, HashSet<string>> refs = new Dictionary<int, HashSet<string>>();
		foreach (GameDataObject gdo in GameData.Main.Get<GameDataObject>())
		{
			if (gdo == null)
			{
				continue;
			}
			HashSet<int> found = new HashSet<int>();
			foreach (System.Reflection.FieldInfo field in gdo.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
			{
				try
				{
					CollectAppliances(field.GetValue(gdo), found, 1);
				}
				catch (Exception)
				{
				}
			}
			foreach (int id in found)
			{
				if (hiddenIds.Contains(id) && id != gdo.ID)
				{
					if (!refs.TryGetValue(id, out var set))
					{
						refs[id] = set = new HashSet<string>();
					}
					set.Add(gdo.GetType().Name + " " + gdo.name);
				}
			}
		}
		Info("hidden (not in pool) appliances referenced by game data: " + string.Join(" ; ", (from id in hiddenIds
			let n = ApplianceRegistry.AssetName(GameData.Main.Get<Appliance>(id))
			orderby n
			select n + " <- " + (refs.TryGetValue(id, out var r) ? string.Join(", ", r.OrderBy((string x) => x).ToArray()) : "(nothing)")).ToArray()));
	}

	private static void CollectAppliances(object value, HashSet<int> ids, int depth)
	{
		if (value == null || depth > 4)
		{
			return;
		}
		if (value is Appliance a)
		{
			ids.Add(a.ID);
			return;
		}
		if (value is UnityEngine.Object || value is string)
		{
			return;
		}
		try
		{
			if (value is System.Collections.IEnumerable list)
			{
				foreach (object item in list)
				{
					CollectAppliances(item, ids, depth + 1);
				}
				return;
			}
		}
		catch (Exception)
		{
			// Some game collections do not implement enumeration (NotImplementedException); skip them.
			return;
		}
		Type type = value.GetType();
		if (type.IsPrimitive || type.IsEnum)
		{
			return;
		}
		foreach (System.Reflection.FieldInfo field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
		{
			object fieldValue;
			try
			{
				fieldValue = field.GetValue(value);
			}
			catch (Exception)
			{
				continue;
			}
			CollectAppliances(fieldValue, ids, depth + 1);
		}
	}

	/// <summary>Readable name of a card, pack or appliance ID (0 = a fixed blueprint letter).</summary>
	private static string SourceName(int id)
	{
		if (id == 0)
		{
			return "fixed letter";
		}
		if (GameData.Main.TryGet<Unlock>(id, out var card))
		{
			return "card " + card.name;
		}
		if (GameData.Main.TryGet<UnlockPack>(id, out var pack))
		{
			return "pack " + pack.name;
		}
		if (GameData.Main.TryGet<Appliance>(id, out var appliance))
		{
			return ApplianceRegistry.AssetName(appliance);
		}
		return "#" + id;
	}

	/// <summary>
	/// Independent of the pool rule: the game's own shop options (CShopBuilderOption entities made by
	/// Kitchen.ShopBuilder.CreateShopOptions in this run) must all be in the pool, and every "shop" pool entry must be one.
	/// </summary>
	private void LiveShopChecks(EntityManager em)
	{
		HashSet<int> live = new HashSet<int>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CShopBuilderOption)))
		{
			using (NativeArray<CShopBuilderOption> options = query.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp))
			{
				foreach (CShopBuilderOption option in options)
				{
					live.Add(option.Appliance);
				}
			}
		}
		if (live.Count == 0)
		{
			Skip("live shop options", "no CShopBuilderOption entities in this world");
			return;
		}
		Dictionary<int, string> pool = ApplianceRegistry.Pool;
		List<string> missing = live.Where((int id) => !pool.ContainsKey(id)).Select(SourceName).ToList();
		Check("live shop options (CreateShopOptions) are all in the pool", missing.Count == 0, live.Count + " options; missing: " + string.Join(", ", missing.ToArray()));
		List<string> extra = pool.Where((KeyValuePair<int, string> p) => p.Value == "shop" && !live.Contains(p.Key)).Select((KeyValuePair<int, string> p) => SourceName(p.Key)).ToList();
		Check("every \"shop\" pool entry is a live shop option", extra.Count == 0, string.Join(", ", extra.ToArray()));
		List<string> hiddenOptions = new List<string>();
		foreach (int id in live)
		{
			if (ApplianceRegistry.GetEntry(id) == null && GameData.Main.TryGet<Appliance>(id, out var a))
			{
				hiddenOptions.Add(SourceName(id) + " [" + CatalogRules.HiddenReason(ApplianceRegistry.FactsOf(a, pool.Keys)) + "]");
			}
		}
		Info("live shop options not shown (" + hiddenOptions.Count + "): " + string.Join(", ", hiddenOptions.ToArray()));
		Check("live shop options are visible (except pure cosmetics)", hiddenOptions.All((string s) => s.EndsWith("[cosmetic]")), string.Join(", ", hiddenOptions.ToArray()));
	}

	private void ExpectCategory(string assetName, string key)
	{
		PickerEntry entry = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.Appliance != null && ApplianceRegistry.AssetName(e.Appliance) == assetName);
		Check("\"" + assetName + "\" is in " + key, entry != null && entry.CategoryKey == key, (entry == null) ? "not visible" : entry.CategoryKey);
	}

	private static PickerEntry Find(string assetName)
	{
		return ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.Appliance != null && ApplianceRegistry.AssetName(e.Appliance) == assetName);
	}

	private static string RowsText(PickerEntry entry, bool originalPrice)
	{
		return string.Join(" | ", ApplianceDetails.GetRows(entry, originalPrice).Select((DetailRow r) => r.ToString()).ToArray());
	}

	private void DetailChecks()
	{
		GlobalLocalisation gl = GameData.Main.GlobalLocalisation;
		PickerEntry hob = Find("Hob");
		if (hob != null)
		{
			List<DetailRow> rows = ApplianceDetails.GetRows(hob, originalPrice: true);
			Info("tooltip Hob: " + RowsText(hob, originalPrice: true));
			Check("tooltip Hob: title + description", rows[0].Kind == DetailKind.Title && rows[0].Body == ApplianceRegistry.GetDisplayName(hob) && rows[1].Kind == DetailKind.Description && rows[1].Body.Length > 0);
			Check("tooltip Hob: cook tag", rows.Any((DetailRow r) => r.Kind == DetailKind.Tag && r.Body.ToLowerInvariant().Contains("cook")), "tags=" + string.Join(";", hob.Appliance.Tags.ToArray()));
			Check("tooltip Hob: upgradable tag", rows.Any((DetailRow r) => r.Kind == DetailKind.Tag && r.Body == gl["Upgradable"]));
			Check("tooltip Hob: price row", rows.Any((DetailRow r) => r.Kind == DetailKind.Price && r.Body.Contains(hob.Appliance.PurchaseCost.ToString())));
			Check("tooltip Hob: price formatted like the card", rows.Any((DetailRow r) => r.Kind == DetailKind.Price && r.Body.Contains(ApplianceDetails.FormatPrice(hob.Appliance.PurchaseCost))) && ApplianceGUI.PriceLabel(hob, originalPrice: true) == ApplianceDetails.FormatPrice(hob.Appliance.PurchaseCost), RowsText(hob, originalPrice: true));
		}
		else
		{
			Check("tooltip Hob", ok: false, "Hob not visible");
		}
		PickerEntry belt = Find("Belt");
		if (belt != null)
		{
			List<DetailRow> rows2 = ApplianceDetails.GetRows(belt, originalPrice: false);
			Info("tooltip Conveyor: " + RowsText(belt, originalPrice: false));
			Check("tooltip Conveyor: title + description", rows2[0].Body == ApplianceRegistry.GetDisplayName(belt) && rows2[1].Body == belt.Appliance.Description && belt.Appliance.Description.Length > 0);
		}
		else
		{
			Check("tooltip Conveyor", ok: false, "Belt not visible");
		}
		PickerEntry formal = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.CategoryKey == "Series:Formal");
		if (formal != null)
		{
			List<DetailRow> rows3 = ApplianceDetails.GetRows(formal, originalPrice: false);
			Info("tooltip " + ApplianceRegistry.AssetName(formal.Appliance) + ": " + RowsText(formal, originalPrice: false));
			Check("tooltip Formal decoration: decoration section", rows3.Any((DetailRow r) => r.Kind == DetailKind.Section && r.Title == gl["ADDS_DECORATION"] && r.Body.Length > 0 && r.Centre), ApplianceRegistry.AssetName(formal.Appliance));
		}
		else
		{
			Check("tooltip Formal decoration", ok: false, "no Formal decoration visible");
		}
		PickerEntry painting = Find("Painting");
		if (painting != null)
		{
			Info("tooltip Calm Painting: " + RowsText(painting, originalPrice: false));
			Check("tooltip Calm Painting: effect section with range", ApplianceDetails.GetRows(painting, originalPrice: false).Any((DetailRow r) => r.Kind == DetailKind.Section && !string.IsNullOrEmpty(r.Range)));
		}
		PickerEntry decor = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.IsDecor);
		if (decor != null)
		{
			Info("tooltip decor: " + RowsText(decor, originalPrice: true));
			Check("tooltip wallpaper/floor: name + hint", ApplianceDetails.GetRows(decor, originalPrice: true).Any((DetailRow r) => r.Kind == DetailKind.Hint));
		}
		try
		{
			Info("substitutions: " + string.Join(" ; ", GameData.Main.Substitutions.Substitutions.Take(40).Select((KeyValuePair<string, string> p) => p.Key + " => " + p.Value).ToArray()));
		}
		catch (Exception ex)
		{
			Info("substitutions unavailable: " + ex.Message);
		}
	}

	private void NetworkChecks()
	{
		Check("channel view type id is stable and high", ((int)PickerNet.ChannelViewType & 0x40000000) != 0 && PickerNet.StableId(PickerNet.Key) == (int)PickerNet.ChannelViewType);
		PickerRequest request = new PickerRequest
		{
			Op = PickerRequest.OpSpawn,
			RequestId = "selftest:1",
			PlayerId = 3,
			Id = 862493270,
			Paid = true
		};
		string payload = ChannelCodec.Encode(request);
		Kitchen.Serializers.MessagePackSerializer<List<INetworkData>> serializer = new Kitchen.Serializers.MessagePackSerializer<List<INetworkData>>();
		List<INetworkData> message = new List<INetworkData>
		{
			new CommandUpdate
			{
				Command = new ResponseUpdateCommand(default(SourceIdentifier), new NameplateView.ResponseData
				{
					NewName = payload
				}, typeof(PickerRequestChannel), new ViewIdentifier
				{
					Identifier = 1
				})
			}
		};
		List<INetworkData> back = serializer.Deserialize(serializer.Serialize(message));
		ResponseUpdateCommand command = (back != null && back.Count == 1 && back[0] is CommandUpdate update && update.Command is ResponseUpdateCommand c) ? c : default(ResponseUpdateCommand);
		bool handleOk = command.HandleType == typeof(PickerRequestChannel);
		bool dataOk = command.Data is NameplateView.ResponseData data && data.NewName == payload && ChannelCodec.TryDecodeRequest(data.NewName, out var decoded) && decoded.Id == request.Id;
		Check("network: request survives the game's serializer (HandleType resolves)", handleOk && dataOk, "handle=" + command.HandleType?.AssemblyQualifiedName + " data=" + command.Data);
		string reply = ChannelCodec.Encode(new PickerResult
		{
			RequestId = "selftest:1",
			PlayerId = 3,
			Ok = true,
			Message = "x|y=z"
		});
		List<INetworkData> back2 = serializer.Deserialize(serializer.Serialize(new List<INetworkData>
		{
			new EntityUpdate
			{
				Identifier = new ViewIdentifier
				{
					Identifier = 1
				},
				Data = new AchievementDistributionView.ViewData
				{
					Achievement = reply
				},
				Type = MessageType.ViewUpdate
			}
		}));
		bool replyOk = back2 != null && back2.Count == 1 && back2[0] is EntityUpdate entityUpdate && entityUpdate.Data is AchievementDistributionView.ViewData viewData && ChannelCodec.TryDecodeResult(viewData.Achievement, out var result) && result.Ok && result.Message == "x|y=z";
		Check("network: reply survives the game's serializer", replyOk);
	}

	private void WindowChecks()
	{
		Check("one card per entry", _gui.Cards.Count == ApplianceRegistry.Entries.Count, _gui.Cards.Count + " / " + ApplianceRegistry.Entries.Count);
		List<string> labels = _gui.Sidebar.Where((ApplianceGUI.SideItem s) => s.Button.gameObject.activeSelf).Select((ApplianceGUI.SideItem s) => s.Text.text).ToList();
		Info("sidebar (" + Localisation.CurrentLocale + "): " + string.Join(" | ", labels.ToArray()));
		Check("sidebar: no \"Other\"", !_gui.Sidebar.Any((ApplianceGUI.SideItem s) => s.Key == "Other"));
		_gui.TestSelect("Series:Formal");
		int formal = _gui.Cards.Count((ApplianceGUI.Card c) => c.Root.activeSelf);
		Check("sidebar: Formal series shows only Formal decorations", formal > 0 && _gui.Cards.Where((ApplianceGUI.Card c) => c.Root.activeSelf).All((ApplianceGUI.Card c) => c.Entry.CategoryKey == "Series:Formal"), formal.ToString());
		_gui.TestSearch("belt");
		Check("search finds the conveyor", _gui.Cards.Any((ApplianceGUI.Card c) => c.Root.activeSelf && c.Entry.Appliance != null && ApplianceRegistry.AssetName(c.Entry.Appliance) == "Belt"));
		_gui.TestSearch("");
		_gui.TestSelect("All");
	}

	private void PriceChecks()
	{
		NativeMenu.SetSpawnAtOriginalPrice(value: true);
		_gui.TestRefreshPrice();
		ApplianceGUI.Card hob = _gui.Cards.FirstOrDefault((ApplianceGUI.Card c) => c.Entry.Appliance != null && ApplianceRegistry.AssetName(c.Entry.Appliance) == "Hob");
		ApplianceGUI.Card decor = _gui.Cards.FirstOrDefault((ApplianceGUI.Card c) => c.Entry.IsDecor);
		Check("original price: every card has a price label", _gui.Cards.All((ApplianceGUI.Card c) => c.PriceTag.activeSelf && c.Price.text.Length > 0));
		Check("original price: Hob shows its price", hob != null && hob.Price.text == ApplianceDetails.FormatPrice(hob.Entry.Appliance.PurchaseCost) && hob.Price.text.Contains(hob.Entry.Appliance.PurchaseCost.ToString()), (hob == null) ? "no card" : hob.Price.text);
		Check("original price: wallpaper/floor shows free", decor != null && decor.Price.text == L10n.T("Free"), (decor == null) ? "no card" : decor.Price.text);
		NativeMenu.SetSpawnAtOriginalPrice(value: false);
		_gui.TestRefreshPrice();
		Check("free mode: no price labels", _gui.Cards.All((ApplianceGUI.Card c) => !c.PriceTag.activeSelf));
	}

	/// <summary>
	/// "Add to start": counts, limits, PlayerPrefs persistence and the window's controls. Leaves Hob ×2, Belt ×1 and
	/// one wallpaper ×1 configured for the new-run check (the player's own loadout is restored in Finish).
	/// </summary>
	private void LoadoutChecks()
	{
		PickerEntry hob = Find("Hob");
		PickerEntry belt = Find("Belt");
		PickerEntry wallpaper = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.IsDecor && !e.IsFloor);
		if (hob == null || belt == null || wallpaper == null)
		{
			Skip("starting loadout", "Hob, Belt or a wallpaper not in the catalog");
			return;
		}
		if (PickerNet.IsClient)
		{
			Skip("starting loadout", "joined someone else's game; run the self-test as host / single player");
			return;
		}
		_savedLoadout = StartingLoadout.SavedText;
		_providedBefore = StartingLoadout.ProvidedRuns;
		Info("starting loadout before the test: \"" + _savedLoadout + "\"");
		// The original-furniture switch is a setting that Clear keeps. Switch it off first (as a player may have left
		// it), so the checks below never depend on the tester's saved state; on for the empty-text check, then back to the
		// default (off since 2026-12-14).
		StartingLoadout.SetOriginalFurniture(on: false);
		StartingLoadout.Clear();
		Check("loadout: clear keeps the original-furniture switch (a setting, not an entry)", StartingLoadout.Current.Total == 0 && !StartingLoadout.OriginalFurniture && StartingLoadout.SavedText == "orig:0", StartingLoadout.SavedText);
		StartingLoadout.SetOriginalFurniture(on: true);
		Check("loadout: clear", StartingLoadout.Current.Total == 0 && StartingLoadout.SavedText == "", StartingLoadout.SavedText);
		StartingLoadout.SetOriginalFurniture(on: false);
		StartingLoadout.Add(hob.Id, 1);
		StartingLoadout.Add(hob.Id, 1);
		StartingLoadout.Add(belt.Id, 1);
		StartingLoadout.Add(wallpaper.Id, 1);
		Check("loadout: +1 per click, same blueprint several times", StartingLoadout.Count(hob.Id) == 2 && StartingLoadout.Count(belt.Id) == 1 && StartingLoadout.Count(wallpaper.Id) == 1 && StartingLoadout.Current.Total == 4, StartingLoadout.Current.Encode());
		StartingLoadout.Add(belt.Id, -1);
		Check("loadout: −1 to zero removes the entry", StartingLoadout.Count(belt.Id) == 0 && StartingLoadout.Current.Distinct == 2, StartingLoadout.Current.Encode());
		StartingLoadout.Set(hob.Id, 999);
		Check("loadout: per-blueprint limit", StartingLoadout.Count(hob.Id) == LoadoutList.MaxPerEntry);
		StartingLoadout.Set(hob.Id, 2);
		StartingLoadout.Add(belt.Id, 1);
		string text = StartingLoadout.Current.Encode();
		Check("loadout: saved to PlayerPrefs", StartingLoadout.SavedText == text, StartingLoadout.SavedText + " vs " + text);
		StartingLoadout.ReloadFromPrefs();
		Check("loadout: survives reloading from PlayerPrefs", StartingLoadout.Current.Encode() == text && StartingLoadout.Count(hob.Id) == 2, StartingLoadout.Current.Encode());
		int unknownId = 1;
		while (GameData.Main.TryGet<Appliance>(unknownId, out var _, warn_if_fail: false) || GameData.Main.TryGet<Decor>(unknownId, out var _, warn_if_fail: false) || ApplianceRegistry.GetEntry(unknownId) != null)
		{
			unknownId++;
		}
		StartingLoadout.Add(unknownId, 2);
		List<KeyValuePair<int, int>> toProvide = StartingLoadout.ToProvide().ToList();
		Check("loadout: entries not in the catalog stay saved but are not counted or handed out", StartingLoadout.Count(unknownId) == 2 && StartingLoadout.HiddenTotal == 2 && StartingLoadout.ShownTotal == StartingLoadout.Current.Total - 2 && toProvide.All((KeyValuePair<int, int> p) => p.Key != unknownId) && toProvide.Sum((KeyValuePair<int, int> p) => p.Value) == StartingLoadout.ShownTotal, StartingLoadout.Current.Encode());
		StartingLoadout.Remove(unknownId);
		Check("loadout: removing the hidden entry restores the saved text", StartingLoadout.SavedText == text && StartingLoadout.HiddenTotal == 0, StartingLoadout.SavedText);
		if (_gui != null && ApplianceGUI.IsOpen)
		{
			_gui.TestSelect(PickerCategories.StartLoadout);
			List<ApplianceGUI.Card> shown = _gui.Cards.Where((ApplianceGUI.Card c) => c.Root.activeSelf).ToList();
			Check("window: Starting loadout shows exactly the configured cards", shown.Count == 3 && shown.All((ApplianceGUI.Card c) => StartingLoadout.Count(c.Entry.Id) > 0), shown.Count.ToString());
			Check("window: Starting loadout cards have − count + ×, no add button", shown.All((ApplianceGUI.Card c) => c.EditRow.activeSelf && !c.AddButton.gameObject.activeSelf));
			ApplianceGUI.SideItem side = _gui.Sidebar.FirstOrDefault((ApplianceGUI.SideItem i) => i.Key == PickerCategories.StartLoadout);
			Check("window: sidebar has Starting loadout after Favourites", side != null && _gui.Sidebar.ToList().IndexOf(side) == 2 && side.Count == 3, (side == null) ? "missing" : side.Text.text);
			ApplianceGUI.Card hobCard = shown.FirstOrDefault((ApplianceGUI.Card c) => c.Entry == hob);
			ApplianceGUI.Card beltCard = shown.FirstOrDefault((ApplianceGUI.Card c) => c.Entry == belt);
			if (hobCard != null && beltCard != null)
			{
				hobCard.PlusButton.onClick.Invoke();
				bool plusOk = StartingLoadout.Count(hob.Id) == 3 && hobCard.EditCount.text == "3";
				hobCard.MinusButton.onClick.Invoke();
				Check("window: + and − change the count", plusOk && StartingLoadout.Count(hob.Id) == 2 && hobCard.EditCount.text == "2");
				beltCard.RemoveButton.onClick.Invoke();
				Check("window: × removes the card from Starting loadout", StartingLoadout.Count(belt.Id) == 0 && !beltCard.Root.activeSelf);
				_gui.TestSelect("All");
				Check("window: other categories show \"+ Add to start\"", _gui.Cards.All((ApplianceGUI.Card c) => c.AddButton.gameObject.activeSelf && !c.EditRow.activeSelf));
				beltCard.AddButton.onClick.Invoke();
				Check("window: \"+ Add to start\" adds one copy and shows the badge", StartingLoadout.Count(belt.Id) == 1 && beltCard.Badge.activeSelf && beltCard.BadgeText.text == "×1" && hobCard.BadgeText.text == "×2");
				string before = StartingLoadout.Current.Encode();
				_gui.TestSelect(PickerCategories.StartLoadout);
				_gui.TestClickClear();
				bool firstClickKeeps = StartingLoadout.Current.Total > 0;
				_gui.TestClickClear();
				Check("window: clear-all needs a second click", firstClickKeeps && StartingLoadout.Current.Total == 0 && _gui.EmptyHintShown);
				StartingLoadout.RestoreSaved(before);
				_gui.TestSelect("All");
			}
			else
			{
				Check("window: Hob and Belt cards in Starting loadout", ok: false);
			}
		}
		LoadoutModeChecks(hob, belt);
		_expectedLoadout = StartingLoadout.Current.Items.ToDictionary((KeyValuePair<int, int> p) => p.Key, (KeyValuePair<int, int> p) => p.Value);
		Info("starting loadout for the new-run check: \"" + StartingLoadout.Current.Encode() + "\"");
	}

	private static void SetLocale(Locale locale)
	{
		Localisation.CurrentLocale = locale;
		GameData.Main?.ReLocalise(locale);
	}

	private IEnumerator ShotsFor(Locale locale, string tag)
	{
		Step("language " + tag, delegate
		{
			SetLocale(locale);
		});
		yield return null;
		yield return null;
		Step("labels " + tag, delegate
		{
			List<string> labels = _gui.Sidebar.Select((ApplianceGUI.SideItem s) => s.Label).ToList();
			Info("sidebar labels " + tag + ": " + string.Join(" | ", labels.ToArray()));
			if (tag == "zh")
			{
				string[] expected = new string[8] { "全部", "收藏", "开局配置", "食材", "厨房", "自动化", "餐厅", "研究" };
				Check("Chinese sidebar names", labels.Take(8).SequenceEqual(expected) && labels[labels.Count - 2] == "其他装饰" && labels[labels.Count - 1] == "美化" && labels.Skip(8).Take(labels.Count - 10).All((string l) => l.EndsWith("装饰")), string.Join(",", labels.ToArray()));
				Check("Chinese loadout texts", _gui.Cards.Count > 0 && _gui.Cards[0].AddButton.GetComponentInChildren<UnityEngine.UI.Text>().text == "+ 添至开局");
			}
			else
			{
				string[] expected2 = new string[8] { "All", "Favourites", "Starting Loadout", "Ingredients", "Kitchen", "Automation", "Dining", "Research" };
				Check("English sidebar names", labels.Take(8).SequenceEqual(expected2) && labels[labels.Count - 2] == "Other Decorations" && labels[labels.Count - 1] == "Beautify", string.Join(",", labels.ToArray()));
			}
			List<string> clashes = (from e in ApplianceRegistry.Entries
				group e by ApplianceRegistry.GetDisplayName(e) into g
				where g.Count() > 1
				select g.Key).ToList();
			Check("card names unique (" + tag + ")", clashes.Count == 0, string.Join(", ", clashes.ToArray()));
			Info("qualified names " + tag + ": " + string.Join(", ", (from e in ApplianceRegistry.Entries
				where ApplianceRegistry.GetDisplayName(e) != ApplianceRegistry.GetBaseDisplayName(e)
				select ApplianceRegistry.GetDisplayName(e)).ToArray()));
			if (L10n.IsChinese)
			{
				// A qualifier in Chinese (series, what it is for, a number): no English where the game has a Chinese name.
				List<string> mixed = (from e in ApplianceRegistry.Entries
					let label = ApplianceRegistry.GetDisplayName(e)
					let baseName = ApplianceRegistry.GetBaseDisplayName(e)
					where label != baseName && !baseName.Any(IsLatin) && label.Any(IsLatin)
					select label).ToList();
				Check("qualified names in Chinese, no English (zh)", mixed.Count == 0, string.Join(", ", mixed.ToArray()));
			}
			string f1Label = global::PlateUpQoL.Core.L10n.QolText.T("set.picker.window.enabled");
			Check("F1 picker labels follow the language (" + tag + ")", L10n.IsChinese == f1Label.Any(c => c >= '一' && c <= '鿿'), f1Label);
			_gui.TestSelect("All");
		});
		float until = Time.realtimeSinceStartup + 25f;
		while (_gui.PendingPictures > 0 && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
		Step("hover " + tag, delegate
		{
			PickerEntry hob = Find("Hob");
			_gui.TestHover(hob, new Vector2((float)Screen.width * 0.42f, (float)Screen.height * 0.7f));
			string text = _gui.TooltipText;
			Info("hover card " + tag + " (TMP=" + _gui.TooltipUsesTextMeshPro + "): " + RichText.Plain(text, tag == "zh").Replace("\n", " / "));
			string hobName = ApplianceRegistry.GetDisplayName(hob);
			Check("hover card shown (" + tag + ")", text.Contains(hobName) && text.Length > hobName.Length + 10);
		});
		yield return null;
		yield return Capture(tag + "_all_hover");
		Step("formal " + tag, delegate
		{
			_gui.TestSelect("Series:Formal");
			PickerEntry entry = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.CategoryKey == "Series:Formal");
			if (entry != null)
			{
				_gui.TestHover(entry, new Vector2((float)Screen.width * 0.3f, (float)Screen.height * 0.75f));
			}
		});
		yield return WaitPictures();
		yield return Capture(tag + "_formal_hover");
		Step("beautify " + tag, delegate
		{
			_gui.TestSelect("Beautify");
			PickerEntry entry2 = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.IsDecor);
			if (entry2 != null)
			{
				_gui.TestHover(entry2, new Vector2((float)Screen.width * 0.3f, (float)Screen.height * 0.75f));
			}
		});
		yield return WaitPictures();
		yield return Capture(tag + "_beautify");
		Step("loadout view " + tag, delegate
		{
			_gui.TestSelect(PickerCategories.StartLoadout);
			_gui.TestHideTooltip();
		});
		yield return WaitPictures();
		yield return Capture(tag + "_loadout");
		_gui.TestSelect("All");
	}

	private IEnumerator WaitPictures()
	{
		float until = Time.realtimeSinceStartup + 15f;
		while (_gui.PendingPictures > 0 && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		yield return null;
	}

	/// <summary>Offscreen render of the window (works without a visible screen), plus a normal screen capture when possible.</summary>
	private IEnumerator Capture(string name)
	{
		return CaptureCanvas(_gui.RootObject.GetComponent<Canvas>(), name);
	}

	/// <summary>Renders one overlay canvas offscreen to NAME.png, plus the real screen to NAME_screen.png.</summary>
	private IEnumerator CaptureCanvas(Canvas canvas, string name)
	{
		Step("capture " + name, delegate
		{
			int width = 1920;
			int height = 1080;
			RenderTexture rt = new RenderTexture(width, height, 24);
			GameObject cameraObject = new GameObject("APCN SelfTest Camera");
			cameraObject.transform.position = new Vector3(0f, -5000f, 0f);
			Camera camera = cameraObject.AddComponent<Camera>();
			camera.orthographic = true;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = new Color(0.16f, 0.2f, 0.17f, 1f);
			camera.cullingMask = 32;
			camera.targetTexture = rt;
			int layer = canvas.gameObject.layer;
			SetLayer(canvas.transform, 5);
			canvas.renderMode = RenderMode.ScreenSpaceCamera;
			canvas.worldCamera = camera;
			canvas.planeDistance = 1f;
			try
			{
				Canvas.ForceUpdateCanvases();
				camera.Render();
				RenderTexture.active = rt;
				Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
				texture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
				texture.Apply();
				RenderTexture.active = null;
				Directory.CreateDirectory(OutDir);
				string path = Path.Combine(OutDir, name + ".png");
				File.WriteAllBytes(path, texture.EncodeToPNG());
				Color32[] pixels = texture.GetPixels32();
				int distinct = pixels.Where((Color32 p, int i) => i % 31 == 0).Select((Color32 p) => p.r << 16 | p.g << 8 | p.b).Distinct().Count();
				Check("screenshot " + name + ".png", distinct > 8, "distinct colours " + distinct);
				UnityEngine.Object.Destroy(texture);
			}
			finally
			{
				canvas.renderMode = RenderMode.ScreenSpaceOverlay;
				canvas.worldCamera = null;
				SetLayer(canvas.transform, layer);
				camera.targetTexture = null;
				UnityEngine.Object.Destroy(cameraObject);
				rt.Release();
				UnityEngine.Object.Destroy(rt);
			}
		});
		yield return new WaitForEndOfFrame();
		try
		{
			Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
			if (screen != null)
			{
				File.WriteAllBytes(Path.Combine(OutDir, name + "_screen.png"), screen.EncodeToPNG());
				UnityEngine.Object.Destroy(screen);
			}
		}
		catch (Exception ex)
		{
			Info("screen capture " + name + " unavailable: " + ex.Message);
		}
	}

	private static void SetLayer(Transform transform, int layer)
	{
		transform.gameObject.layer = layer;
		foreach (Transform child in transform)
		{
			SetLayer(child, layer);
		}
	}

	// ---------------------------------------------------------------- restaurant

	private static bool InRestaurant(out EntityManager em)
	{
		em = default(EntityManager);
		World world = World.DefaultGameObjectInjectionWorld;
		if (!PickerNet.Simulates(world))
		{
			return false;
		}
		em = world.EntityManager;
		using (EntityQuery query = em.CreateEntityQuery(typeof(SKitchenMarker)))
		{
			return !query.IsEmptyIgnoreFilter && PlayerUpdatePatch.HasLocalPlayer;
		}
	}

	private static int CountLetters(EntityManager em, int applianceId)
	{
		using (EntityQuery query = em.CreateEntityQuery(typeof(CLetterBlueprint)))
		{
			using (NativeArray<CLetterBlueprint> letters = query.ToComponentDataArray<CLetterBlueprint>(Allocator.Temp))
			{
				int count = letters.Count((CLetterBlueprint l) => l.ApplianceID == applianceId);
				// Letters may already have been opened into blueprints (CApplianceBlueprint) by the game.
				using (EntityQuery opened = em.CreateEntityQuery(typeof(CApplianceBlueprint)))
				{
					using (NativeArray<CApplianceBlueprint> blueprints = opened.ToComponentDataArray<CApplianceBlueprint>(Allocator.Temp))
					{
						return count + blueprints.Count((CApplianceBlueprint b) => b.Appliance == applianceId);
					}
				}
			}
		}
	}

	/// <summary>Blueprints of one appliance that cost nothing: unopened letters plus opened blueprints.</summary>
	/// <summary>Loadout blueprints of an appliance: letters / opened blueprints at the loadout's price (original or free, F1 picker.loadout.paidBlueprints).</summary>
	private static int CountFreeBlueprints(EntityManager em, int applianceId)
	{
		int price = (ProvideStartingLoadout.Paid && GameData.Main.TryGet<Appliance>(applianceId, out var appliance, warn_if_fail: false) && appliance != null) ? appliance.PurchaseCost : 0;
		int count = 0;
		using (EntityQuery query = em.CreateEntityQuery(typeof(CLetterBlueprint)))
		{
			using (NativeArray<CLetterBlueprint> letters = query.ToComponentDataArray<CLetterBlueprint>(Allocator.Temp))
			{
				count += letters.Count((CLetterBlueprint l) => l.ApplianceID == applianceId && l.Price == price);
			}
		}
		using (EntityQuery opened = em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale)))
		{
			using (NativeArray<CApplianceBlueprint> blueprints = opened.ToComponentDataArray<CApplianceBlueprint>(Allocator.Temp))
			{
				using (NativeArray<CForSale> prices = opened.ToComponentDataArray<CForSale>(Allocator.Temp))
				{
					for (int i = 0; i < blueprints.Length; i++)
					{
						if (blueprints[i].Appliance == applianceId && prices[i].Price == price)
						{
							count++;
						}
					}
				}
			}
		}
		return count;
	}

	private void NewRunLoadoutChecks(EntityManager em)
	{
		Dictionary<int, int> got = StartingLoadout.LastProvided;
		string detail = string.Join(", ", got.Select((KeyValuePair<int, int> p) => SourceName(p.Key) + "x" + p.Value).ToArray());
		Check("starting loadout: supplied once for the new run", StartingLoadout.ProvidedRuns == _providedBefore + 1, (StartingLoadout.ProvidedRuns - _providedBefore) + " time(s)");
		Check("starting loadout: every configured blueprint spawned", got.Count == _expectedLoadout.Count && _expectedLoadout.All((KeyValuePair<int, int> p) => got.TryGetValue(p.Key, out var n) && n == p.Value), detail);
		foreach (KeyValuePair<int, int> item in _expectedLoadout)
		{
			PickerEntry entry = ApplianceRegistry.GetEntry(item.Key);
			string name = (entry == null) ? item.Key.ToString() : ApplianceRegistry.GetDisplayName(entry);
			if (entry != null && entry.IsDecor)
			{
				int rolls = CountDecor(em, item.Key);
				Check("starting loadout: " + name + " ×" + item.Value + " roll(s) in the restaurant", rolls >= item.Value, rolls.ToString());
			}
			else
			{
				int free = CountLoadoutItem(em, item.Key);
				Check("starting loadout: " + name + " ×" + item.Value + (StartingLoadout.Local.IsBlueprint(item.Key) ? " blueprint(s)" : " placed / blueprint(s)") + " in the restaurant", free == item.Value, free.ToString());
			}
		}
	}

	/// <summary>Letters, parcels, blueprints and decor rolls lying in the restaurant: one per tile, none in front of the door.</summary>
	private void LoadoutPlacementChecks(EntityManager em)
	{
		EntityQueryDesc desc = new EntityQueryDesc
		{
			All = new ComponentType[1] { ComponentType.ReadOnly<CPosition>() },
			Any = new ComponentType[3]
			{
				ComponentType.ReadOnly<CLetter>(),
				ComponentType.ReadOnly<CApplianceBlueprint>(),
				ComponentType.ReadOnly<CApplyDecor>()
			},
			None = new ComponentType[1] { ComponentType.ReadOnly<CHeldBy>() }
		};
		List<Vector2Int> tiles;
		using (EntityQuery query = em.CreateEntityQuery(desc))
		{
			using (NativeArray<CPosition> positions = query.ToComponentDataArray<CPosition>(Allocator.Temp))
			{
				tiles = positions.Select((CPosition p) => new Vector2Int(Mathf.RoundToInt(p.Position.x), Mathf.RoundToInt(p.Position.z))).ToList();
			}
		}
		List<string> stacked = (from t in tiles
			group t by t into g
			where g.Count() > 1
			select g.Key.ToString() + "x" + g.Count()).ToList();
		Check("starting loadout: one item per tile (" + tiles.Count + " items)", stacked.Count == 0, string.Join(" ", stacked.ToArray()));
		using (EntityQuery layout = em.CreateEntityQuery(typeof(SLayout), typeof(CFrontDoorMarker)))
		{
			if (layout.IsEmptyIgnoreFilter)
			{
				Skip("starting loadout: door lane kept free", "no front door marker");
				return;
			}
			Vector3 door = em.GetComponentData<CFrontDoorMarker>(layout.GetSingletonEntity()).Location;
			// Same lane SpawnPlacer keeps free (the starting loadout is placed by SpawnPlacer).
			(int x, int z) doorKey = PlacementPlanner.Key(door.x, door.z);
			List<Vector2Int> lane = tiles.Where((Vector2Int t) => PlacementPlanner.InDoorLane((t.x, t.y), doorKey)).ToList();
			Check("starting loadout: door lane kept free", lane.Count == 0, string.Join(" ", lane.Select((Vector2Int t) => t.ToString()).ToArray()));
		}
	}

	/// <summary>
	/// Restart the day (the game's own CRestartDayEvent: loads the first night's full autosave) and count again:
	/// the loadout must have been saved with the run, and must not be handed out a second time.
	/// </summary>
	private IEnumerator RestartDayLoadoutChecks()
	{
		if (!InRestaurant(out var em0))
		{
			yield break;
		}
		// A run started while every HQ save slot is taken has no slot (SSelectedLocation.Valid == false): the game
		// writes no full autosave, and restarting the day returns to the HQ ("Failed to load disc backup").
		using (EntityQuery slot = em0.CreateEntityQuery(typeof(SSelectedLocation)))
		{
			if (slot.IsEmptyIgnoreFilter || !em0.GetComponentData<SSelectedLocation>(slot.GetSingletonEntity()).Valid)
			{
				Skip("starting loadout after restarting the day", "this run has no save slot (all HQ save slots taken), so the game cannot restart the day; free a slot to run this check");
				yield break;
			}
		}
		Dictionary<int, int> before = _expectedLoadout.ToDictionary((KeyValuePair<int, int> p) => p.Key, (KeyValuePair<int, int> p) => CountLoadoutItem(em0, p.Key));
		int runsBefore = StartingLoadout.ProvidedRuns;
		// The first night's autosave: wait until no save request is pending (and a little longer).
		float until = Time.realtimeSinceStartup + 20f;
		yield return new WaitForSecondsRealtime(3f);
		while (Time.realtimeSinceStartup < until && InRestaurant(out var em1) && PendingSaves(em1) > 0)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(2f);
		if (!InRestaurant(out var em2))
		{
			Skip("starting loadout after restarting the day", "left the restaurant");
			yield break;
		}
		Step("restart day", delegate
		{
			em2.CreateEntity(typeof(CRestartDayEvent));
		});
		until = Time.realtimeSinceStartup + 60f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out var _))
		{
			yield return null;
		}
		until = Time.realtimeSinceStartup + 120f;
		while (Time.realtimeSinceStartup < until && !InRestaurant(out var _))
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		yield return new WaitForSecondsRealtime(3f);
		if (!InRestaurant(out var em3))
		{
			Check("starting loadout after restarting the day: restaurant reloaded", ok: false);
			yield break;
		}
		yield return CaptureWorld("world_after_restart_day");
		Step("starting loadout after restarting the day", delegate
		{
			Check("restart day: loadout not handed out again", StartingLoadout.ProvidedRuns == runsBefore, (StartingLoadout.ProvidedRuns - runsBefore) + " time(s)");
			foreach (KeyValuePair<int, int> item in before)
			{
				PickerEntry entry = ApplianceRegistry.GetEntry(item.Key);
				int now = CountLoadoutItem(em3, item.Key);
				string name = (entry == null) ? item.Key.ToString() : ApplianceRegistry.GetDisplayName(entry);
				Check("restart day: " + name + " still there (saved with the first night)", now == item.Value && now >= _expectedLoadout[item.Key], item.Value + " -> " + now);
			}
		});
	}

	/// <summary>Free blueprints of an appliance, or rolls of a wallpaper / floor.</summary>
	private static int CountLoadoutItem(EntityManager em, int id)
	{
		PickerEntry entry = ApplianceRegistry.GetEntry(id);
		if (entry != null && entry.IsDecor)
		{
			return CountDecor(em, id);
		}
		// Without blueprint mode: placed in the restaurant (where the loadout put them), plus any that came as a letter.
		return CountFreeBlueprints(em, id) + StartingLoadout.LastPlaced.Count(((int id, Vector3 position) p) => p.id == id && ApplianceAt(em, id, p.position));
	}

	private static int PendingSaves(EntityManager em)
	{
		using (EntityQuery query = em.CreateEntityQuery(typeof(CRequestSave)))
		{
			return query.CalculateEntityCount();
		}
	}

	private static int CountDecor(EntityManager em, int decorId)
	{
		using (EntityQuery query = em.CreateEntityQuery(typeof(CApplyDecor)))
		{
			using (NativeArray<CApplyDecor> rolls = query.ToComponentDataArray<CApplyDecor>(Allocator.Temp))
			{
				return rolls.Count((CApplyDecor d) => d.ID == decorId);
			}
		}
	}

	/// <summary>
	/// With --apcn-selftest-startrun: starts a random new restaurant from the HQ through the game's own
	/// BeginRestaurant.InitialiseRandomRestaurant (random layout + dish from the HQ pedestals). Reflection keeps
	/// the mod free of a Kitchen.FranchiseMode reference. Note: this writes an autosave of the new run.
	/// </summary>
	/// <summary>
	/// The game boots into the title screen (scene Null) and waits for a key press. This does what the single-player
	/// menu does: pairs the keyboard as a local player (the game's own InputSource.AssignController), picks an existing
	/// profile that does not need the tutorial and calls Session.CreateGame without networking. Leads to the HQ.
	/// </summary>
	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 60f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(3f);
		System.Collections.IDictionary players = null;
		Step("pair keyboard", delegate
		{
			const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
			InputSource source = InputSourceIdentifier.Default;
			players = typeof(BaseInputSource).GetField("Players", flags)?.GetValue(source) as System.Collections.IDictionary;
			if (players != null && players.Count == 0)
			{
				Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
				IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
				object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
				Info("pairing keyboard: " + (keyboard != null));
				typeof(InputSource).GetMethod("AssignController", flags)?.Invoke(source, new object[1] { keyboard });
			}
		});
		until = Time.realtimeSinceStartup + 15f;
		while (players != null && players.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		Step("create game", delegate
		{
			if (players == null || players.Count == 0)
			{
				Info("create game: no local input player");
				return;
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
				profile = ProfileAccessor.EnsureProfile(InputSourceIdentifier.Default.GetPlatformUser(playerId)).Identifier;
			}
			Session.RetainedPlayers.Clear();
			Session.RetainedPlayers.Add(new RetainedPlayer
			{
				PlayerProfile = profile,
				InputPlayerID = playerId
			});
			Session.CreateGame(allow_networking: false, retain_players: false);
			Info("create game: player=" + playerId + " profile=" + profile + " (existing=" + found + ")");
		});
	}

	private IEnumerator StartRun()
	{
		yield return StartGameFromMenu();
		float until = Time.realtimeSinceStartup + 180f;
		while (GameInfo.CurrentScene != SceneType.Franchise && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(5f);
		yield return HqPlacementChecks();
		IEnumerator routine = null;
		Step("start run", delegate
		{
			Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
			object instance = type?.GetProperty("Instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.GetValue(null);
			_historyAtStart = SpawnToast.History.Count;
			AddHqStorageItems();
			routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
			Info("start run: scene=" + GameInfo.CurrentScene + " BeginRestaurant=" + (instance != null) + " routine=" + (routine != null) + " localPlayer=" + PlayerUpdatePatch.HasLocalPlayer);
		});
		if (routine != null)
		{
			StartCoroutine(routine);
			StartCoroutine(WatchLoadoutToasts());
		}
	}

	private IEnumerator RestaurantChecks()
	{
		if (Environment.GetCommandLineArgs().Contains("--apcn-selftest-startrun"))
		{
			yield return StartRun();
		}
		float wait = 900f;
		if (float.TryParse(ArgValue("--apcn-selftest-wait"), out var seconds))
		{
			wait = seconds;
		}
		Info("waiting up to " + wait + " s for a restaurant (host / single player) for the spawn checks");
		float deadline = Time.realtimeSinceStartup + wait;
		EntityManager em = default(EntityManager);
		while (Time.realtimeSinceStartup < deadline && !InRestaurant(out em))
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!InRestaurant(out em))
		{
			Skip("spawn blueprint", "no restaurant reached (start or load a restaurant as host / single player)");
			Skip("spawn wallpaper", "no restaurant reached");
			Skip("request channel loop-back", "no restaurant reached");
			yield break;
		}
		yield return new WaitForSecondsRealtime(3f);
		if (!InRestaurant(out em))
		{
			Skip("spawn checks", "left the restaurant");
			yield break;
		}
		ApplianceRegistry.Build();
		if (_expectedLoadout != null && Environment.GetCommandLineArgs().Contains("--apcn-selftest-startrun"))
		{
			float loadoutUntil = Time.realtimeSinceStartup + 30f;
			while (StartingLoadout.ProvidedRuns == _providedBefore && Time.realtimeSinceStartup < loadoutUntil)
			{
				yield return null;
			}
			for (int f = 0; f < 60; f++)
			{
				yield return null;
			}
			if (InRestaurant(out em))
			{
				Step("starting loadout in the new run", delegate
				{
					NewRunLoadoutChecks(em);
					LoadoutPlacementChecks(em);
				});
				yield return LoadoutToastChecks();
				yield return LoadoutModeRunChecks();
				yield return CaptureWorld("world_new_run_loadout");
				yield return RestartDayLoadoutChecks();
				if (!InRestaurant(out em))
				{
					Skip("spawn checks", "no restaurant after restarting the day");
					yield break;
				}
			}
		}
		else if (_expectedLoadout != null)
		{
			Skip("starting loadout in a new run", "needs --apcn-selftest-startrun (runs supplied since the test began: " + (StartingLoadout.ProvidedRuns - _providedBefore) + ")");
		}
		Step("live shop options", delegate
		{
			LiveShopChecks(em);
		});
		PickerEntry hob = Find("Hob");
		PickerEntry wallpaper = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.IsDecor && !e.IsFloor);
		int lettersBefore = (hob != null) ? CountLetters(em, hob.Id) : 0;
		int decorBefore = (wallpaper != null) ? CountDecor(em, wallpaper.Id) : 0;
		Step("spawn", delegate
		{
			string error;
			if (hob != null)
			{
				Check("spawn blueprint (host path)", SpawnService.Spawn(hob, originalPrice: false, out error) == SpawnService.Outcome.Spawned, error);
			}
			if (wallpaper != null)
			{
				Check("spawn wallpaper (host path)", SpawnService.Spawn(wallpaper, originalPrice: false, out error) == SpawnService.Outcome.Spawned, error);
			}
		});
		for (int i = 0; i < 90; i++)
		{
			yield return null;
		}
		if (InRestaurant(out em))
		{
			if (hob != null)
			{
				int after = CountLetters(em, hob.Id);
				Check("blueprint letter exists", after > lettersBefore, lettersBefore + " -> " + after);
			}
			if (wallpaper != null)
			{
				int after2 = CountDecor(em, wallpaper.Id);
				Check("wallpaper roll exists", after2 > decorBefore, decorBefore + " -> " + after2);
			}
		}
		yield return DoorPlacementChecks();
		yield return StackChecks();
		if (!InRestaurant(out em))
		{
			Skip("request channel loop-back", "left the restaurant");
			yield break;
		}
		if (PickerChannelView.Current == null)
		{
			Check("request channel view exists", ok: false, "no PickerChannelView");
			yield break;
		}
		Check("request channel view exists", ok: true);
		PickerEntry belt = Find("Belt");
		if (belt == null)
		{
			yield break;
		}
		int beltBefore = CountLetters(em, belt.Id);
		int handledBefore = PickerRequestHandler.Handled;
		PickerResult received = null;
		PickerResult notice = null;
		string rid = PickerNet.NewRequestId();
		Action<PickerResult> listener = delegate(PickerResult r)
		{
			if (r.RequestId == rid)
			{
				received = r;
			}
			if (r.HasNotice && r.NoticeId == belt.Id)
			{
				notice = r;
			}
		};
		PickerChannelView.ResultReceived += listener;
		PickerChannelView.Send(new PickerRequest
		{
			Op = PickerRequest.OpSpawn,
			RequestId = rid,
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = belt.Id,
			Paid = true,
			X = PlayerUpdatePatch.LocalPlayerPosition.x,
			Y = PlayerUpdatePatch.LocalPlayerPosition.y,
			Z = PlayerUpdatePatch.LocalPlayerPosition.z
		});
		float until = Time.realtimeSinceStartup + 10f;
		while (received == null && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		PickerChannelView.ResultReceived -= listener;
		for (int j = 0; j < 90; j++)
		{
			yield return null;
		}
		Check("request channel loop-back: host handled the request", PickerRequestHandler.Handled > handledBefore);
		Check("request channel loop-back: reply received", received != null && received.Ok, (received == null) ? "no reply" : received.Message);
		Check("request channel loop-back: spawn notice broadcast (toast on every player)", notice != null && notice.NoticeCount == 1, (notice == null) ? "no notice" : ((Placement)notice.NoticePlace + " seq " + notice.NoticeSeq));
		if (InRestaurant(out em))
		{
			int beltAfter = CountLetters(em, belt.Id);
			Check("request channel loop-back: conveyor blueprint spawned", beltAfter > beltBefore, beltBefore + " -> " + beltAfter);
		}
		yield return LoadoutChannelChecks(belt);
		yield return LoadoutModeChannelChecks(belt);
	}

	/// <summary>
	/// The request a client sends to edit the host's loadout (lo_add / lo_get), looped back through the channel:
	/// the host applies it without anyone's approval and the reply carries the shared loadout.
	/// </summary>
	private IEnumerator LoadoutChannelChecks(PickerEntry belt)
	{
		if (PickerNet.IsClient)
		{
			yield break;
		}
		int countBefore = StartingLoadout.Count(belt.Id);
		PickerResult reply = null;
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutAdd,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = belt.Id,
			Count = 1
		}, delegate(PickerResult r)
		{
			reply = r;
		});
		Check("loadout over the request channel: lo_add applied by the host", StartingLoadout.Count(belt.Id) == countBefore + 1, countBefore + " -> " + StartingLoadout.Count(belt.Id));
		Check("loadout over the request channel: reply carries the shared loadout", reply != null && reply.Ok && reply.HasLoadout && reply.Loadout == StartingLoadout.Local.Encode(), (reply == null) ? "no reply" : reply.Loadout);
		PickerResult got = null;
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutGet,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId
		}, delegate(PickerResult r)
		{
			got = r;
		});
		Check("loadout over the request channel: lo_get returns the loadout unchanged", got != null && got.HasLoadout && got.Loadout == StartingLoadout.Local.Encode() && StartingLoadout.Count(belt.Id) == countBefore + 1, (got == null) ? "no reply" : got.Loadout);
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutAdd,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = belt.Id,
			Count = -1
		}, null);
		Check("loadout over the request channel: lo_add −1 undoes it", StartingLoadout.Count(belt.Id) == countBefore, StartingLoadout.Count(belt.Id).ToString());
	}

	private IEnumerator SendAndWait(PickerRequest request, Action<PickerResult> onReply)
	{
		PickerResult received = null;
		Action<PickerResult> listener = delegate(PickerResult r)
		{
			if (r.RequestId == request.RequestId)
			{
				received = r;
			}
		};
		PickerChannelView.ResultReceived += listener;
		PickerChannelView.Send(request);
		float until = Time.realtimeSinceStartup + 10f;
		while (received == null && Time.realtimeSinceStartup < until)
		{
			yield return null;
		}
		PickerChannelView.ResultReceived -= listener;
		onReply?.Invoke(received);
	}

	/// <summary>Offscreen render of the game camera (the restaurant itself), for visual inspection.</summary>
	private IEnumerator CaptureWorld(string name)
	{
		yield return new WaitForEndOfFrame();
		Step("capture " + name, delegate
		{
			Camera camera = Camera.main;
			if (camera == null)
			{
				camera = UnityEngine.Object.FindObjectsOfType<Camera>().Where((Camera c) => c.enabled && c.targetTexture == null).OrderByDescending((Camera c) => c.depth).FirstOrDefault();
			}
			if (camera == null)
			{
				Info("capture " + name + ": no camera");
				return;
			}
			int width = 1920;
			int height = 1080;
			RenderTexture rt = new RenderTexture(width, height, 24);
			RenderTexture old = camera.targetTexture;
			try
			{
				camera.targetTexture = rt;
				camera.Render();
				RenderTexture.active = rt;
				Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
				texture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
				texture.Apply();
				RenderTexture.active = null;
				Directory.CreateDirectory(OutDir);
				File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), texture.EncodeToPNG());
				Info("world screenshot " + name + ".png (camera " + camera.name + ")");
				UnityEngine.Object.Destroy(texture);
			}
			finally
			{
				camera.targetTexture = old;
				RenderTexture.active = null;
				rt.Release();
				UnityEngine.Object.Destroy(rt);
			}
		});
	}
	// ---------------------------------------------------------------- door placement and toasts

	/// <summary>
	/// Spawns 6 single Hob blueprints and one batch in the same frame (at least 12, enough to fill the door area and
	/// overflow inside): every item on its own tile, none on an occupied tile, nearest to the door first, the rest
	/// inside. Then the toasts: top-right, full opacity at once, fading, gone after 3 s, not overlapping, no input.
	/// The spawned letters are removed again at the end.
	/// </summary>
	private IEnumerator DoorPlacementChecks()
	{
		bool inside = Preferences.Get<bool>(Pref.LettersSpawnInside);
		Info("the game's \"letters spawn inside\" option is " + (inside ? "on" : "off") + "; door checks run with it off, then a plan with it on (in memory, not saved)");
		bool overridden = inside && SetLettersInside(value: false);
		if (inside && !overridden)
		{
			Info("could not switch \"letters spawn inside\" off for the door checks");
		}
		try
		{
			yield return DoorPlacementChecksCore();
		}
		finally
		{
			if (overridden)
			{
				SetLettersInside(value: true);
			}
		}
		yield return LettersInsidePlanChecks();
	}

	/// <summary>Sets the game's "letters spawn inside" option in memory only (no Preferences.Save, nothing written).</summary>
	private static bool SetLettersInside(bool value)
	{
		try
		{
			System.Reflection.FieldInfo field = typeof(Preferences).GetField("PreferenceMap", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
			if (field?.GetValue(null) is System.Collections.IDictionary map && map.Contains(Pref.LettersSpawnInside))
			{
				object pref = map[Pref.LettersSpawnInside];
				pref.GetType().GetProperty("Value")?.SetValue(pref, value);
				return Preferences.Get<bool>(Pref.LettersSpawnInside) == value;
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] self-test: letters-inside switch failed: " + ex.Message);
		}
		return false;
	}

	/// <summary>
	/// With the game's "letters spawn inside" option on, items go inside near the players (the game's own post tiles),
	/// then on other free floor inside: plans 10 (nothing spawned) and checks they are inside, one per tile, on free
	/// tiles the players can walk to.
	/// </summary>
	private IEnumerator LettersInsidePlanChecks()
	{
		World world = World.DefaultGameObjectInjectionWorld;
		SpawnPlacer placer = SpawnPlacer.For(world);
		if (placer == null || !InRestaurant(out _) || !placer.HasDoor)
		{
			Skip("letters inside", "no restaurant");
			yield break;
		}
		bool inside = Preferences.Get<bool>(Pref.LettersSpawnInside);
		bool overridden = !inside && SetLettersInside(value: true);
		if (!inside && !overridden)
		{
			Skip("letters inside", "could not switch the option on");
			yield break;
		}
		try
		{
			Step("letters inside: plan", delegate
			{
				TileManager tm = placer.GameTiles;
				Vector3 door = placer.FrontDoor;
				HashSet<(int x, int z)> reach = GameReachable(tm, PlacementPlanner.Key(door.x, door.z));
				List<SpawnPlacer.Spot> spots = placer.Plan(10, PlayerUpdatePatch.LocalPlayerPosition);
				List<(int x, int z)> keys = spots.Select((SpawnPlacer.Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList();
				Info("letters inside: " + string.Join(" ", spots.Select((SpawnPlacer.Spot s, int i) => keys[i].x + "," + keys[i].z + ":" + s.Kind).ToArray()));
				DoorCheck("letters inside: every item inside (Indoors, then Inside)", spots.Count == 10 && spots.All((SpawnPlacer.Spot s) => (s.Kind == Placement.Indoors || s.Kind == Placement.Inside) && placer.IsInsideTile(s.Position)), string.Join(",", spots.Select((SpawnPlacer.Spot s) => s.Kind.ToString()).ToArray()), reach.Count);
				Check("letters inside: one item per tile", keys.Distinct().Count() == keys.Count);
				Check("letters inside: never on an occupied tile (TileManager)", keys.All(((int x, int z) k) => tm.GetOccupant(new Vector3(k.x, 0f, k.z)) == default(Entity)));
				DoorCheck("letters inside: only floor the players can walk to from the door (TileManager)", reach.Count > 1 && keys.All(reach.Contains), reach.Count + " walkable; not: " + string.Join(" ", keys.Where(((int x, int z) k) => !reach.Contains(k)).Select(((int x, int z) k) => k.ToString()).ToArray()), reach.Count);
			});
			// With letters outside, the two delivery rows in front ARE the door tiles: with letters inside the
			// overflow after the door / inside stages lands on them (stacked), so it is checked here.
			Step("overflow fallback", delegate
			{
				OutsideFallbackChecks(placer);
			});
		}
		finally
		{
			if (overridden)
			{
				SetLettersInside(value: false);
			}
		}
	}

	private IEnumerator DoorPlacementChecksCore()
	{
		World world = World.DefaultGameObjectInjectionWorld;
		SpawnPlacer placer = SpawnPlacer.For(world);
		PickerEntry hob = Find("Hob");
		if (placer == null || hob == null || !InRestaurant(out var em))
		{
			Check("door placement: placer and Hob available", ok: false, "placer " + (placer != null) + ", hob " + (hob != null));
			yield break;
		}
		bool hasDoor = placer.HasDoor;
		Check("door placement: restaurant has a front door", hasDoor);
		if (!hasDoor)
		{
			yield break;
		}
		Vector3 door = placer.FrontDoor;
		Vector3 outsideDoor = door - new Vector3(0f, 0f, 1f);
		// Toasts of earlier checks would push these into the queue: start with an empty list.
		float clearUntil = Time.unscaledTime + ToastTiming.Lifetime + 1f;
		while ((SpawnToast.Active.Count > 0 || SpawnToast.Waiting > 0) && Time.unscaledTime < clearUntil)
		{
			yield return null;
		}
		HashSet<(int x, int z)> before = placer.OccupiedTiles();
		int freeDoor = placer.FreeDoorTiles();
		const int singles = 6;
		int batch = Mathf.Clamp(freeDoor + 3 - singles, 6, 90);
		int total = singles + batch;
		int shownBefore = SpawnToast.Shown;
		float spawnedAt = Time.unscaledTime;
		List<SpawnPlacer.Spot> spots = new List<SpawnPlacer.Spot>();
		List<Entity> created = new List<Entity>();
		int batchKinds = 0;
		Info("door placement: door " + door + ", " + freeDoor + " free door tiles, spawning " + singles + " + " + batch + " in one frame");
		TileManager tm = placer.GameTiles;
		(int x, int z) entrance = PlacementPlanner.Key(door.x, door.z);
		HashSet<(int x, int z)> gameBefore = new HashSet<(int x, int z)>();
		HashSet<(int x, int z)> reachBefore = new HashSet<(int x, int z)>();
		Step("door placement: spawn", delegate
		{
			// The game's own view right before spawning (same frame): occupied tiles and the floor walkable from the door.
			gameBefore = GameOccupiedTiles(tm, placer.LotBounds);
			reachBefore = GameReachable(tm, entrance);
			string error;
			for (int i = 0; i < singles; i++)
			{
				Check("door placement: single spawn " + (i + 1), SpawnService.Spawn(hob, originalPrice: false, out error) == SpawnService.Outcome.Spawned, error);
				spots.AddRange(SpawnService.LastSpots);
				created.AddRange(SpawnService.LastEntities);
			}
			Check("door placement: batch spawn ×" + batch, SpawnService.Spawn(hob, originalPrice: false, batch, out error) == SpawnService.Outcome.Spawned, error);
			spots.AddRange(SpawnService.LastSpots);
			created.AddRange(SpawnService.LastEntities);
			batchKinds = PlacementPlanner.Summarise(SpawnService.LastSpots.Select((SpawnPlacer.Spot s) => s.Kind)).Count;
		});
		List<(int x, int z)> keys = spots.Select((SpawnPlacer.Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList();
		string where = string.Join(" ", spots.Select((SpawnPlacer.Spot s, int i) => keys[i].x + "," + keys[i].z + ":" + s.Kind.ToString().Substring(0, 3)).ToArray());
		Info("door placement: walkable from the door before spawning (TileManager): " + reachBefore.Count + " tiles; door area: " + DescribeTiles(tm, new (int x, int z)[1] { entrance }.Concat(Neighbours(entrance))));
		Info("door placement: " + where);
		Check("door placement: " + total + " items placed", spots.Count == total && created.Count == total, spots.Count + " spots, " + created.Count + " entities");
		List<string> stacked = keys.GroupBy(((int x, int z) k) => k).Where((IGrouping<(int x, int z), (int x, int z)> g) => g.Count() > 1).Select((IGrouping<(int x, int z), (int x, int z)> g) => g.Key + "x" + g.Count()).ToList();
		DoorCheck("door placement: every item on its own tile", stacked.Count == 0, string.Join(" ", stacked.ToArray()), reachBefore.Count);
		List<(int x, int z)> onOccupied = keys.Where(((int x, int z) k) => before.Contains(k)).ToList();
		Check("door placement: never on a tile that already had furniture / a letter", onOccupied.Count == 0, string.Join(" ", onOccupied.Select(((int x, int z) k) => k.ToString()).ToArray()));
		List<(int x, int z)> onGameOccupied = keys.Where(((int x, int z) k) => gameBefore.Contains(k)).ToList();
		Check("door placement: never on a tile the game's TileManager had occupied (" + gameBefore.Count + " occupied before)", gameBefore.Count > 0 && onGameOccupied.Count == 0, string.Join(" ", onGameOccupied.Select(((int x, int z) k) => k.ToString()).ToArray()));
		int doorCount = Math.Min(freeDoor, total);
		// The game's "letters spawn inside" option: the post tiles are inside near the players, in the game's order.
		bool lettersInside = Preferences.Get<bool>(Pref.LettersSpawnInside);
		Placement postKind = lettersInside ? Placement.Indoors : Placement.Door;
		Check("door placement: the first " + doorCount + " on the post tiles (" + postKind + ")", spots.Take(doorCount).All((SpawnPlacer.Spot s) => s.Kind == postKind), where);
		if (lettersInside)
		{
			Info("door placement: the game's \"letters spawn inside\" option is on; door distance checks skipped");
		}
		List<float> doorDistances = spots.Where((SpawnPlacer.Spot s) => s.Kind == Placement.Door).Select((SpawnPlacer.Spot s) => PlacementPlanner.DistanceSq(PlacementPlanner.Key(s.Position.x, s.Position.z), outsideDoor.x, outsideDoor.z)).ToList();
		bool nearestFirst = doorDistances.Count > 0 && doorDistances.Zip(doorDistances.Skip(1), (float a, float b) => a <= b + 0.01f).All((bool ok) => ok);
		Check("door placement: nearest to the door first", lettersInside || nearestFirst, (doorDistances.Count > 0) ? ("first " + Mathf.Sqrt(doorDistances[0]).ToString("0.0") + " tiles from the door") : "no door tile");
		List<SpawnPlacer.Spot> overflow = spots.Skip(doorCount).ToList();
		DoorCheck("door placement: overflow (" + overflow.Count + ") on free floor inside", overflow.Count >= 3 && overflow.All((SpawnPlacer.Spot s) => s.Kind == Placement.Inside && placer.IsInsideTile(s.Position)), string.Join(" ", overflow.Select((SpawnPlacer.Spot s) => s.Kind + "@" + s.Position).ToArray()), reachBefore.Count);
		// Only when the door area had room: the first item must be right in front of the door (where the player is
		// does not matter).
		Check("door placement: first item right at the door (not at the player)", freeDoor == 0 || lettersInside || (spots.Count > 0 && spots[0].Kind == Placement.Door && Vector3.Distance(spots[0].Position, outsideDoor) <= 3f), (spots.Count == 0) ? "none" : (spots[0].Kind + "@" + spots[0].Position + ", player " + PlayerUpdatePatch.LocalPlayerPosition));
		// Toasts: one per single spawn, one per kind of place for the batch.
		IReadOnlyList<SpawnToast.Toast> toasts = SpawnToast.Active;
		Check("toast: one per spawn (batch: one per place, ×N)", SpawnToast.Shown - shownBefore == singles + batchKinds, (SpawnToast.Shown - shownBefore) + " shown");
		SpawnToast.Toast newest = (toasts.Count > 0) ? toasts[toasts.Count - 1] : null;
		Check("toast: full opacity at once (no fade-in)", newest != null && newest.Group.alpha == 1f, (newest == null) ? "no toast" : newest.Group.alpha.ToString());
		Check("toast: localised text", newest != null && newest.Label.text.Contains(ApplianceRegistry.GetDisplayName(hob)) && newest.Label.text.Contains("×"), (newest == null) ? "" : newest.Label.text);
		Canvas toastCanvas = SpawnToast.Canvas;
		Check("toast: never takes input (no raycaster, no raycast targets)", toastCanvas != null && toastCanvas.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null && toastCanvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(includeInactive: true).All((UnityEngine.UI.Graphic g) => !g.raycastTarget));
		yield return new WaitForSecondsRealtime(1f);
		toasts = SpawnToast.Active;
		List<Rect> rects = toasts.Select((SpawnToast.Toast t) => ScreenRect(t.Rect)).ToList();
		if (rects.Count > 0)
		{
			Rect top = rects[0];
			Check("toast: top-right corner", top.xMax >= Screen.width * 0.97f && top.yMax >= Screen.height * 0.93f && top.xMin > Screen.width * 0.5f, top.ToString() + " screen " + Screen.width + "x" + Screen.height);
		}
		bool overlap = false;
		for (int i = 0; i < rects.Count; i++)
		{
			for (int j = i + 1; j < rects.Count; j++)
			{
				overlap |= rects[i].Overlaps(rects[j]);
			}
		}
		Check("toast: " + rects.Count + " stacked toasts never overlap", rects.Count > 1 && !overlap, string.Join(" ", rects.Select((Rect r) => r.yMin.ToString("0")).ToArray()));
		if (toastCanvas != null)
		{
			yield return CaptureCanvas(toastCanvas, "toast");
		}
		// Toast time does not count stalls (SpawnToast moves Born on by every frame over MaxFrame, e.g. the offscreen
		// captures above), so wait by the toast's own clock, not by the wall clock since the spawn.
		List<SpawnToast.Toast> batchToasts = SpawnToast.Active.ToList();
		float cap = Time.unscaledTime + 30f;
		while (newest != null && newest.Root != null && Time.unscaledTime < newest.Born + ToastTiming.Lifetime - ToastTiming.Fade * 0.6f && Time.unscaledTime < cap)
		{
			yield return null;
		}
		float alpha = (newest != null && newest.Root != null) ? newest.Group.alpha : -1f;
		Check("toast: fading out near the end", alpha > 0f && alpha < 1f, alpha.ToString("0.00") + ((newest == null) ? "" : (" at toast age " + (Time.unscaledTime - newest.Born).ToString("0.00") + " s, " + (Time.unscaledTime - spawnedAt).ToString("0.00") + " s after the spawn")));
		while (batchToasts.Any((SpawnToast.Toast t) => t.Root != null && Time.unscaledTime < t.Born + ToastTiming.Lifetime + 0.3f) && Time.unscaledTime < cap)
		{
			yield return null;
		}
		int left = batchToasts.Count((SpawnToast.Toast t) => t.Root != null);
		Check("toast: gone after 3 s", left == 0 && (newest == null || newest.Root == null), left + " left, " + (Time.unscaledTime - spawnedAt).ToString("0.00") + " s after the spawn");
		if (InRestaurant(out em))
		{
			// Third-party AutoOpenEnvelopes opens letters at night: the letter is replaced by its blueprint on the same tile.
			List<Entity> onTiles = HobItemsOn(em, hob.Id, new HashSet<(int x, int z)>(keys), before);
			HashSet<(int x, int z)> covered = new HashSet<(int x, int z)>(onTiles.Select((Entity e) => PlacementPlanner.Key(em.GetComponentData<CPosition>(e).Position.x, em.GetComponentData<CPosition>(e).Position.z)));
			int letters = created.Count((Entity e) => em.Exists(e));
			Check("door placement: a letter (or its opened blueprint) on every placed tile", keys.All(covered.Contains), covered.Count + " / " + keys.Count + " tiles (" + letters + " still letters)");
			// The game's own tile manager (rebuilt every frame) must have every letter registered on its tile.
			List<(int x, int z)> unregistered = keys.Where(((int x, int z) k) => placer.GameOccupant(new Vector3(k.x, 0f, k.z)) == default(Entity)).ToList();
			Check("door placement: the game's TileManager sees every tile as taken", unregistered.Count == 0, unregistered.Count + " not registered: " + string.Join(" ", unregistered.Select(((int x, int z) k) => k.ToString()).ToArray()));
			Check("door placement: door area used up by exactly these items", placer.FreeDoorTiles() == Math.Max(0, freeDoor - doorCount), placer.FreeDoorTiles() + " free, expected " + Math.Max(0, freeDoor - doorCount));
			// Reachability by the game's own rules (TileManager.CanReach + occupancy), independent of SpawnPlacer's graph.
			HashSet<(int x, int z)> reachAfter = GameReachable(tm, entrance);
			List<(int x, int z)> insideKeys = spots.Where((SpawnPlacer.Spot s) => s.Kind == Placement.Inside || s.Kind == Placement.Indoors).Select((SpawnPlacer.Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList();
			List<(int x, int z)> notReachableBefore = insideKeys.Where(((int x, int z) k) => !reachBefore.Contains(k)).ToList();
			DoorCheck("door placement: overflow only on floor the players could reach from the door (TileManager)", insideKeys.Count > 0 && notReachableBefore.Count == 0, insideKeys.Count + " inside, not reachable: " + string.Join(" ", notReachableBefore.Select(((int x, int z) k) => k.ToString()).ToArray()), reachBefore.Count);
			List<(int x, int z)> noAccess = insideKeys.Where(((int x, int z) k) => !Neighbours(k).Any(((int x, int z) n) => reachAfter.Contains(n) && tm.CanReach(new Vector3(n.x, 0f, n.z), new Vector3(k.x, 0f, k.z)))).ToList();
			Check("door placement: every overflow letter can still be picked up from a walkable tile", noAccess.Count == 0, string.Join(" ", noAccess.Select(((int x, int z) k) => k.ToString()).ToArray()));
			List<(int x, int z)> cutOff = reachBefore.Where(((int x, int z) t) => !keys.Contains(t) && !reachAfter.Contains(t)).ToList();
			Check("door placement: no floor cut off by the letters (" + reachBefore.Count + " -> " + reachAfter.Count + " walkable)", cutOff.Count == 0, string.Join(" ", cutOff.Select(((int x, int z) k) => k.ToString()).ToArray()));
			int removed = 0;
			foreach (Entity e in created.Concat(onTiles).Distinct())
			{
				if (em.Exists(e))
				{
					em.DestroyEntity(e);
					removed++;
				}
			}
			Info("door placement: removed the " + removed + " test letters / blueprints");
		}
		for (int f = 0; f < 10; f++)
		{
			yield return null;
		}
	}

	/// <summary>
	/// Plans (without spawning) more items than the door area and the free floor inside can take, with "letters
	/// inside" on: the rest is no longer scattered outside but stacked on the post rows in front of the door (round
	/// robin, so empty post-row tiles are used first), never inside, never in the door lane, never on furniture.
	/// </summary>
	private void OutsideFallbackChecks(SpawnPlacer placer)
	{
		TileManager tm = placer.GameTiles;
		Vector3 door = placer.FrontDoor;
		(int x, int z) doorKey = PlacementPlanner.Key(door.x, door.z);
		int count = placer.FreeDoorTiles() + tm.InteriorTileCount() + 30;
		List<SpawnPlacer.Spot> plan = placer.Plan(count, PlayerUpdatePatch.LocalPlayerPosition);
		int stackTiles = placer.CurrentStackTiles().Count;
		List<(int x, int z)> stacked = plan.Where((SpawnPlacer.Spot s) => s.Kind == Placement.Stacked).Select((SpawnPlacer.Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList();
		HashSet<(int x, int z)> rows = FrontRowSet(placer);
		Bounds b = placer.LotBounds;
		Info("overflow fallback: planned " + count + " (" + string.Join(", ", PlacementPlanner.Summarise(plan.Select((SpawnPlacer.Spot s) => s.Kind)).Select(((Placement kind, int count) p) => p.kind + " " + p.count).ToArray()) + "), " + stacked.Distinct().Count() + " stack tiles used of " + stackTiles + ", lot bounds " + b.min + " .. " + b.max);
		Check("overflow fallback: all " + count + " planned, nothing scattered outside, the rest stacked at the door", plan.Count == count && stacked.Count > 0 && (stackTiles == 0 || plan.All((SpawnPlacer.Spot s) => s.Kind != Placement.Outside)), plan.Count + " planned, " + stacked.Count + " stacked, " + stackTiles + " stack tiles");
		List<(int x, int z)> wrong = stacked.Distinct().Where(((int x, int z) k) => !rows.Contains(k) || placer.IsInsideTile(new Vector3(k.x, 0f, k.z)) || PlacementPlanner.InDoorLane(k, doorKey) || tm.GetTile(new Vector3(k.x, 0f, k.z)).HasFeature).ToList();
		Check("overflow fallback: stacks only on the post rows (never inside, never in the door lane, no wall)", wrong.Count == 0, string.Join(" ", wrong.Select(((int x, int z) k) => k.ToString()).ToArray()));
		List<(int x, int z)> onFixed = stacked.Distinct().Where(((int x, int z) k) => { Entity o = tm.GetOccupant(new Vector3(k.x, 0f, k.z)); return o != default(Entity) && !SpawnPlacer.IsStackable(tm.EntityManager, o); }).ToList();
		Check("overflow fallback: never on furniture / parcels (TileManager)", onFixed.Count == 0, string.Join(" ", onFixed.Select(((int x, int z) k) => k.ToString()).ToArray()));
	}

	/// <summary>Hob letters and blueprints lying on the given tiles that were not there before (test items).</summary>
	private static List<Entity> HobItemsOn(EntityManager em, int hobId, HashSet<(int x, int z)> tiles, HashSet<(int x, int z)> before)
	{
		List<Entity> list = new List<Entity>();
		using (EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[1] { ComponentType.ReadOnly<CPosition>() },
			Any = new ComponentType[2]
			{
				ComponentType.ReadOnly<CLetterBlueprint>(),
				ComponentType.ReadOnly<CApplianceBlueprint>()
			},
			None = new ComponentType[1] { ComponentType.ReadOnly<CHeldBy>() }
		}))
		{
			using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in entities)
				{
					Vector3 p = em.GetComponentData<CPosition>(e).Position;
					(int x, int z) key = PlacementPlanner.Key(p.x, p.z);
					if (!tiles.Contains(key) || before.Contains(key))
					{
						continue;
					}
					bool isHob = (em.HasComponent<CLetterBlueprint>(e) && em.GetComponentData<CLetterBlueprint>(e).ApplianceID == hobId) || (em.HasComponent<CApplianceBlueprint>(e) && em.GetComponentData<CApplianceBlueprint>(e).Appliance == hobId);
					if (isHob)
					{
						list.Add(e);
					}
				}
			}
		}
		return list;
	}

	private static string DescribeTiles(TileManager tm, IEnumerable<(int x, int z)> tiles)
	{
		List<string> parts = new List<string>();
		(int x, int z)? first = null;
		foreach ((int x, int z) t in tiles)
		{
			Vector3 v = new Vector3(t.x, 0f, t.z);
			CLayoutRoomTile tile = tm.GetTile(v);
			string reach = (first.HasValue ? (" reach " + tm.CanReach(new Vector3(first.Value.x, 0f, first.Value.z), v)) : "");
			Entity occupant = tm.GetOccupant(v);
			string occ = (occupant == default(Entity)) ? "free" : (OccupantName(tm.EntityManager, occupant) + (tm.EntityManager.HasComponent<CAllowPlacingOver>(occupant) ? " (place-over)" : ""));
			parts.Add(t.x + "," + t.z + " " + tile.Type + " " + occ + reach);
			first = first ?? t;
		}
		return string.Join(" | ", parts.ToArray());
	}

	private static string OccupantName(EntityManager em, Entity e)
	{
		if (em.HasComponent<CAppliance>(e) && GameData.Main.TryGet<Appliance>(em.GetComponentData<CAppliance>(e).ID, out var appliance, warn_if_fail: false))
		{
			return appliance.name;
		}
		return "entity " + e.Index;
	}

	private static IEnumerable<(int x, int z)> Neighbours((int x, int z) t)
	{
		yield return (t.x + 1, t.z);
		yield return (t.x - 1, t.z);
		yield return (t.x, t.z + 1);
		yield return (t.x, t.z - 1);
	}

	/// <summary>Tiles the game's TileManager has an occupant on (Default layer), over the lot plus a margin.</summary>
	private static HashSet<(int x, int z)> GameOccupiedTiles(TileManager tm, Bounds bounds)
	{
		HashSet<(int x, int z)> tiles = new HashSet<(int x, int z)>();
		for (int x = Mathf.FloorToInt(bounds.min.x) - 3; x <= Mathf.CeilToInt(bounds.max.x) + 3; x++)
		{
			for (int z = Mathf.FloorToInt(bounds.min.z) - 4; z <= Mathf.CeilToInt(bounds.max.z) + 3; z++)
			{
				if (tm.GetOccupant(new Vector3(x, 0f, z)) != default(Entity))
				{
					tiles.Add((x, z));
				}
			}
		}
		return tiles;
	}

	/// <summary>
	/// The game's TileManager has an occupant on the tile (Default layer) that is not one the game lets you place over
	/// (CAllowPlacingOver: e.g. markers in front of the door, which players walk over).
	/// </summary>
	private static bool BlocksWalking(TileManager tm, Vector3 position)
	{
		Entity occupant = tm.GetOccupant(position);
		return occupant != default(Entity) && !tm.EntityManager.HasComponent<CAllowPlacingOver>(occupant);
	}

	/// <summary>
	/// Room tiles walkable from <paramref name="start" /> by the game's own rules: a step needs TileManager.CanReach
	/// between the two tiles and no blocking occupant (see <see cref="BlocksWalking" />) on the next one.
	/// </summary>
	private static HashSet<(int x, int z)> GameReachable(TileManager tm, (int x, int z) start)
	{
		HashSet<(int x, int z)> seen = new HashSet<(int x, int z)> { start };
		Queue<(int x, int z)> queue = new Queue<(int x, int z)>();
		queue.Enqueue(start);
		while (queue.Count > 0 && seen.Count < 5000)
		{
			(int x, int z) tile = queue.Dequeue();
			foreach ((int x, int z) next in Neighbours(tile))
			{
				Vector3 position = new Vector3(next.x, 0f, next.z);
				if (seen.Contains(next) || tm.GetTile(position).Type == Kitchen.Layouts.RoomType.NoRoom || BlocksWalking(tm, position) || !tm.CanReach(new Vector3(tile.x, 0f, tile.z), position))
				{
					continue;
				}
				seen.Add(next);
				queue.Enqueue(next);
			}
		}
		return seen;
	}

	/// <summary>
	/// In the HQ (no restaurant door): blueprints go next to the player, one per tile, only on tiles the player can
	/// walk to (the game's TileManager), never on an occupied tile. Plans 6, then spawns one real Hob letter, shows
	/// its toast, takes a world screenshot and removes the letter again.
	/// </summary>
	private IEnumerator HqPlacementChecks()
	{
		World world = World.DefaultGameObjectInjectionWorld;
		SpawnPlacer placer = SpawnPlacer.For(world);
		PickerEntry hob = Find("Hob");
		if (GameInfo.CurrentScene != SceneType.Franchise || placer == null || hob == null || !PlayerUpdatePatch.HasLocalPlayer)
		{
			Skip("HQ placement", "not in the HQ with a local player (scene " + GameInfo.CurrentScene + ", placer " + (placer != null) + ")");
			yield break;
		}
		List<(int x, int z)> keys = null;
		Step("HQ placement: plan", delegate
		{
			TileManager tm = placer.GameTiles;
			Vector3 player = PlayerUpdatePatch.LocalPlayerPosition;
			(int x, int z) origin = PlacementPlanner.Key(player.x, player.z);
			Check("HQ placement: no restaurant door in the HQ", !placer.HasDoor);
			HashSet<(int x, int z)> occupied = GameOccupiedTiles(tm, new Bounds(player, new Vector3(20f, 1f, 20f)));
			HashSet<(int x, int z)> reach = GameReachable(tm, origin);
			List<SpawnPlacer.Spot> spots = placer.Plan(6, player);
			keys = spots.Select((SpawnPlacer.Spot s) => PlacementPlanner.Key(s.Position.x, s.Position.z)).ToList();
			Info("HQ placement: player " + player + ", " + reach.Count + " walkable tiles, planned " + string.Join(" ", keys.Select(((int x, int z) k) => k.x + "," + k.z).ToArray()));
			Check("HQ placement: next to the player (kind Player)", spots.Count == 6 && spots.All((SpawnPlacer.Spot s) => s.Kind == Placement.Player), string.Join(",", spots.Select((SpawnPlacer.Spot s) => s.Kind.ToString()).ToArray()));
			Check("HQ placement: one item per tile", keys.Distinct().Count() == keys.Count);
			Check("HQ placement: never on an occupied tile (TileManager)", keys.All(((int x, int z) k) => !occupied.Contains(k)), string.Join(" ", keys.Where(((int x, int z) k) => occupied.Contains(k)).Select(((int x, int z) k) => k.ToString()).ToArray()));
			Check("HQ placement: only tiles the player can walk to (TileManager.CanReach)", reach.Count > 1 && keys.All(reach.Contains), string.Join(" ", keys.Where(((int x, int z) k) => !reach.Contains(k)).Select(((int x, int z) k) => k.ToString()).ToArray()));
			float first = (keys.Count > 0) ? Mathf.Sqrt(PlacementPlanner.DistanceSq(keys[0], player.x, player.z)) : 99f;
			float farthest = (keys.Count > 0) ? keys.Max(((int x, int z) k) => Mathf.Sqrt(PlacementPlanner.DistanceSq(k, player.x, player.z))) : 99f;
			Check("HQ placement: close to the player (first <= 1.6 tiles, all <= 3)", first <= 1.6f && farthest <= 3f, "first " + first.ToString("0.0") + ", farthest " + farthest.ToString("0.0"));
		});
		List<Entity> created = new List<Entity>();
		int historyBefore = SpawnToast.History.Count;
		Step("HQ placement: spawn", delegate
		{
			string error;
			Check("HQ placement: spawn a Hob blueprint", SpawnService.Spawn(hob, originalPrice: false, out error) == SpawnService.Outcome.Spawned, error);
			created.AddRange(SpawnService.LastEntities);
			SpawnPlacer.Spot spot = SpawnService.LastSpots.FirstOrDefault();
			Check("HQ placement: spawned next to the player", SpawnService.LastSpots.Count == 1 && spot.Kind == Placement.Player && keys != null && keys.Count > 0 && PlacementPlanner.Key(spot.Position.x, spot.Position.z) == keys[0], spot.Kind + "@" + spot.Position);
		});
		for (int f = 0; f < 5; f++)
		{
			yield return null;
		}
		string expected = SpawnToast.Compose(ApplianceRegistry.GetDisplayName(hob), isDecor: false, 1, Placement.Player);
		List<string> shown = SpawnToast.History.Skip(historyBefore).ToList();
		Check("HQ placement: toast \"next to you\"", shown.Contains(expected), string.Join(" | ", shown.ToArray()));
		if (SpawnToast.Canvas != null)
		{
			yield return CaptureCanvas(SpawnToast.Canvas, "toast_hq");
		}
		yield return CaptureWorld("world_hq_spawn");
		EntityManager em = world.EntityManager;
		int removed = 0;
		foreach (Entity e in created)
		{
			if (em.Exists(e))
			{
				em.DestroyEntity(e);
				removed++;
			}
		}
		Info("HQ placement: removed the " + removed + " test letter(s)");
		yield return new WaitForSecondsRealtime(ToastTiming.Lifetime + 0.5f);
	}

	/// <summary>
	/// The starting loadout uses the same placement and announces every blueprint with one toast per kind of place
	/// ("Hob ×2 (at the door)"), shown once the new restaurant has faded in. Captures the toasts (toast_loadout.png).
	/// </summary>
	private IEnumerator LoadoutToastChecks()
	{
		Dictionary<int, int> got = StartingLoadout.LastProvided;
		Placement[] kinds = new Placement[6] { Placement.Door, Placement.Inside, Placement.Indoors, Placement.Outside, Placement.Placed, Placement.Stacked };
		// Items announced for one blueprint (sum of the ×N), and in how many toasts.
		Func<KeyValuePair<int, int>, (int items, int toasts)> matches = delegate(KeyValuePair<int, int> item)
		{
			PickerEntry entry = ApplianceRegistry.GetEntry(item.Key);
			if (entry == null)
			{
				return (-1, 0);
			}
			string name = ApplianceRegistry.GetDisplayName(entry);
			int sum = 0;
			int toasts = 0;
			foreach (string text in SpawnToast.History.Skip(_historyAtStart))
			{
				foreach (Placement kind in kinds)
				{
					for (int n = 1; n <= item.Value; n++)
					{
						if (text == SpawnToast.Compose(name, entry.IsDecor, n, kind))
						{
							sum += n;
							toasts++;
						}
					}
				}
			}
			return (sum, toasts);
		};
		Func<KeyValuePair<int, int>, int> announced = (KeyValuePair<int, int> item) => matches(item).items;
		float until = Time.unscaledTime + 10f;
		while (Time.unscaledTime < until && !got.All((KeyValuePair<int, int> p) => announced(p) >= p.Value))
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(0.3f);
		List<string> shown = SpawnToast.History.Skip(_historyAtStart).ToList();
		Info("starting loadout toasts: " + string.Join(" | ", shown.ToArray()));
		foreach (KeyValuePair<int, int> item in got)
		{
			Check("starting loadout toast: " + SourceName(item.Key) + " ×" + item.Value + " announced", announced(item) == item.Value, announced(item).ToString());
		}
		foreach (KeyValuePair<int, int> item in got.Where((KeyValuePair<int, int> p) => p.Value > 1))
		{
			(int items, int toasts) m = matches(item);
			if (m.toasts == 1)
			{
				Check("starting loadout toast: " + SourceName(item.Key) + " ×" + item.Value + " in one toast (×N, not one per item)", m.items == item.Value);
			}
			else
			{
				Info("starting loadout toast: " + SourceName(item.Key) + " ×" + item.Value + " split over " + m.toasts + " places");
			}
		}
		if (SpawnToast.Canvas != null && !_loadoutToastsCaptured)
		{
			yield return CaptureCanvas(SpawnToast.Canvas, "toast_loadout");
		}
	}

	private static bool IsLatin(char ch)
	{
		return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
	}

	/// <summary>Screen rectangle of an overlay-canvas element (pixels, origin bottom-left).</summary>
	private static Rect ScreenRect(RectTransform rect)
	{
		Vector3[] corners = new Vector3[4];
		rect.GetWorldCorners(corners);
		return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
	}
}
