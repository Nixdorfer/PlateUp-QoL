using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;
using PlateUpQoL.Picker.FreeBuy;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using PreferenceSystem;
using PreferenceSystem.Menus;

namespace PlateUpQoL.Picker;

/// <summary>
/// The original mod's pause-menu options. PreferenceSystem keeps every text it is given, so each text added here
/// is also remembered with the function that produces it; when the game language changes (see SyncLanguage) the
/// texts are re-translated in place and the menu shows the new language the next time it is drawn.
/// </summary>
public static class NativeMenu
{
	/// <summary>A text in the built menu and the function that gives it in the current language.</summary>
	private sealed class TrackedText
	{
		public Action Apply;

		public Func<bool> IsCurrent;
	}

	private static readonly List<TrackedText> Tracked = new List<TrackedText>();

	private static Locale _textsLocale;

	private static readonly FieldInfo ElementsField = typeof(PreferenceSystemManager).GetField("_elements", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo TopLevelKeyField = typeof(PreferenceSystemManager).GetField("_topLevelTypeKey", BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly FieldInfo RegisteredMenusField = typeof(PreferenceSystemMenu<MenuAction>).GetField("RegisteredMenus", BindingFlags.Static | BindingFlags.NonPublic);

	/// <summary>Texts that could not be tracked (PreferenceSystem internals changed); they stay in the language the menu was built in.</summary>
	internal static int UntrackedTexts { get; private set; }
	private const string DeleterEnabledKey = "deleterEnabled";

	private const string RefundEnabledKey = "deleterRefund";

	private const string PageSizeKey = "pickerPageSize";

	private const int PageSizeSmall = 10;

	private const int PageSizeLarge = 15;

	private const string SpawnAtOriginalPriceKey = "spawnAtOriginalPrice";

	private const string ViewModeKey = "pickerViewMode";

	/// <summary>Night blueprints: FreeBuyRules.ModeRandom (vanilla) or ModeFreePurchase (the night shop).</summary>
	private const string NightShopKey = "nightShopMode";

	private const string ViewModeDefault = "Default";

	private const string ViewModeAlphabetical = "Alphabetical";

	private static PreferenceSystemManager _prefManager;

	private static readonly (string label, char from, char to)[] AlphabetRanges = new(string, char, char)[5]
	{
		("A - F", 'A', 'F'),
		("G - M", 'G', 'M'),
		("N - P", 'N', 'P'),
		("Q - S", 'Q', 'S'),
		("T - Z", 'T', 'Z')
	};

	public static bool IsBuilt { get; private set; } = false;

	public static bool IsDeleterEnabled => _prefManager != null && _prefManager.Get<bool>("deleterEnabled");

	public static bool IsRefundEnabled => _prefManager != null && _prefManager.Get<bool>("deleterRefund");

	public static bool SpawnAtOriginalPrice => _prefManager != null && _prefManager.Get<bool>("spawnAtOriginalPrice");

	/// <summary>Where the night's blueprints come from (only the host's setting is used).</summary>
	public static NightShopMode NightShop => (_prefManager != null) ? FreeBuyRules.ParseMode(_prefManager.Get<string>(NightShopKey)) : NightShopMode.Random;

	public static void Build()
	{
		if (IsBuilt)
		{
			return;
		}
		ApplianceRegistry.EnsureCurrent();
		if (ApplianceRegistry.IsReady)
		{
			Tracked.Clear();
			UntrackedTexts = 0;
			_textsLocale = Localisation.CurrentLocale;
			_prefManager = new PreferenceSystemManager("dory.plateup.appliancepicker", L10n.T("Dory's Appliance Picker"));
			Label(() => L10n.T("Dory's Appliance Picker"));
			Label(() => FreeBuyText.T("Night blueprints"));
			Info(() => FreeBuyText.T("Random: the game's random blueprints at the door every night.\nFree purchase: everyone shops in the night shop."));
			Option(NightShopKey, FreeBuyRules.ModeRandom, new string[2] { FreeBuyRules.ModeRandom, FreeBuyRules.ModeFreePurchase }, () => new string[2]
			{
				FreeBuyText.T("Random"),
				FreeBuyText.T("Free purchase")
			});
			_prefManager.AddSpacer();
			Submenu(() => L10n.T("View Mode"), "AppliancePickerViewMode");
			Option("pickerViewMode", "Default", new string[2] { "Default", "Alphabetical" }, () => new string[2]
			{
				L10n.T("Default (Categories)"),
				L10n.T("Alphabetical")
			});
			_prefManager.AddSpacer().SubmenuDone();
			_prefManager.AddConditionalBlocker(() => _prefManager.Get<string>("pickerViewMode") == "Default");
			BuildPageSizeVariants(BuildAlphabeticalRanges, "Alpha");
			_prefManager.ConditionalBlockerDone();
			_prefManager.AddConditionalBlocker(() => _prefManager.Get<string>("pickerViewMode") == "Alphabetical");
			BuildPageSizeVariants(BuildDefaultCategories, "Tag");
			_prefManager.ConditionalBlockerDone();
			_prefManager.AddSpacer();
			Submenu(() => L10n.T("Dev Options"), "AppliancePickerDevOptions");
			Label(() => L10n.T("Appliance Picker"));
			Info(() => L10n.T("Number of appliances shown per page in the picker's category lists."));
			Option("pickerPageSize", 10, new int[2] { 10, 15 }, () => new string[2]
			{
				L10n.T("Small (10)"),
				L10n.T("Large (15)")
			});
			Info(() => L10n.T("Whether spawned appliances arrive free, or with their real purchase cost."));
			Option("spawnAtOriginalPrice", false, new bool[2] { false, true }, () => new string[2]
			{
				L10n.T("Free"),
				L10n.T("Original Price")
			});
			_prefManager.AddSpacer();
			Label(() => L10n.T("Appliance Deleter"));
			Option("deleterEnabled", false, new bool[2] { false, true }, () => new string[2]
			{
				L10n.T("Disabled"),
				L10n.T("Enabled")
			});
			Option("deleterRefund", true, new bool[2] { false, true }, () => new string[2]
			{
				L10n.T("No Refund"),
				L10n.T("Refund Purchase Cost")
			});
			Info(() => L10n.T("Home = drop a 3x3 clear zone at your position. Delete = remove everything inside it."));
			_prefManager.AddSpacer();
			_prefManager.SubmenuDone();
			_prefManager.RegisterMenu(PreferenceSystemManager.MenuType.PauseMenu);
			TrackMenuName(() => L10n.T("Dory's Appliance Picker"));
			IsBuilt = true;
		}
	}

	/// <summary>
	/// Re-translates the built menu when the game language changed (called every frame and right after
	/// GameData.ReLocalise; does nothing while the language is unchanged).
	/// </summary>
	public static void SyncLanguage()
	{
		if (!IsBuilt || _textsLocale == Localisation.CurrentLocale)
		{
			return;
		}
		_textsLocale = Localisation.CurrentLocale;
		foreach (TrackedText text in Tracked)
		{
			try
			{
				text.Apply();
			}
			catch (Exception ex)
			{
				UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] Pause menu text not updated: " + ex.Message);
			}
		}
	}

	/// <summary>Tracked menu texts that are not in the current language (self-test: 0 after a language change).</summary>
	internal static int StaleTexts()
	{
		return Tracked.Count((TrackedText t) => !t.IsCurrent());
	}

	internal static int TrackedTexts => Tracked.Count;

	private static void Label(Func<string> text)
	{
		_prefManager.AddLabel(text());
		TrackText(0, "Text", text);
	}

	private static void Info(Func<string> text)
	{
		_prefManager.AddInfo(text());
		TrackText(0, "Text", text);
	}

	private static void Submenu(Func<string> text, string key)
	{
		_prefManager.AddSubmenu(text(), key);
		// The submenu's button sits in the parent list, one level below the new (empty) submenu list.
		TrackText(1, "ButtonText", text);
	}

	private static void Button(Func<string> text, Action<int> onActivate, int arg)
	{
		_prefManager.AddButton(text(), onActivate, closeOnPress: false, arg, 1f, 0f);
		TrackText(0, "ButtonText", text);
	}

	private static void Option<T>(string key, T initialValue, T[] values, Func<string[]> strings)
	{
		_prefManager.AddOption(key, initialValue, values, strings());
		object data = LastElement(0);
		List<string> list = data?.GetType().GetField("Strings", BindingFlags.Instance | BindingFlags.Public)?.GetValue(data) as List<string>;
		if (list == null)
		{
			UntrackedTexts++;
			return;
		}
		// The option keeps this list and reads it every time the menu is drawn; update its contents in place.
		Tracked.Add(new TrackedText
		{
			Apply = delegate
			{
				string[] now = strings();
				if (now.Length == list.Count)
				{
					list.Clear();
					list.AddRange(now);
				}
			},
			IsCurrent = () => list.SequenceEqual(strings())
		});
	}

	/// <summary>The data of the element added last to the list <paramref name="depth" /> levels below the top of the builder's stack.</summary>
	private static object LastElement(int depth)
	{
		try
		{
			if (!(ElementsField?.GetValue(_prefManager) is IEnumerable stack))
			{
				return null;
			}
			if (!(stack.Cast<object>().ElementAtOrDefault(depth) is IList list) || list.Count == 0)
			{
				return null;
			}
			object tuple = list[list.Count - 1];
			return tuple?.GetType().GetField("Item2")?.GetValue(tuple);
		}
		catch (Exception)
		{
			return null;
		}
	}

	/// <summary>
	/// Element data are boxed readonly structs; setting the field on the box changes what the menu draws, because
	/// the menu unboxes a fresh copy every time it is drawn.
	/// </summary>
	private static void TrackText(int depth, string fieldName, Func<string> text)
	{
		object data = LastElement(depth);
		FieldInfo field = data?.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public);
		if (field == null || field.FieldType != typeof(string))
		{
			UntrackedTexts++;
			return;
		}
		Tracked.Add(new TrackedText
		{
			Apply = delegate
			{
				field.SetValue(data, text());
			},
			IsCurrent = () => (string)field.GetValue(data) == text()
		});
	}

	/// <summary>The menu's name in the pause menu's mod list.</summary>
	private static void TrackMenuName(Func<string> text)
	{
		Type topKey = TopLevelKeyField?.GetValue(_prefManager) as Type;
		IDictionary menus = RegisteredMenusField?.GetValue(null) as IDictionary;
		if (topKey == null || menus == null)
		{
			UntrackedTexts++;
			return;
		}
		object key = (topKey, typeof(MenuAction));
		if (!menus.Contains(key))
		{
			UntrackedTexts++;
			return;
		}
		Tracked.Add(new TrackedText
		{
			Apply = delegate
			{
				menus[key] = text();
			},
			IsCurrent = () => (string)menus[key] == text()
		});
	}

	private static void BuildPageSizeVariants(Action<int, string> builder, string keySuffix)
	{
		_prefManager.AddConditionalBlocker(() => _prefManager.Get<int>("pickerPageSize") == 10);
		builder(15, keySuffix + "_15");
		_prefManager.ConditionalBlockerDone();
		_prefManager.AddConditionalBlocker(() => _prefManager.Get<int>("pickerPageSize") == 15);
		builder(10, keySuffix + "_10");
		_prefManager.ConditionalBlockerDone();
	}

	private static void BuildDefaultCategories(int pageSize, string keySuffix)
	{
		foreach (SidebarCategory category in PickerCategories.Build(includeAllAndFavourites: false))
		{
			List<PickerEntry> list = ApplianceRegistry.Entries.Where((PickerEntry e) => e.CategoryKey == category.Key).ToList();
			if (list.Count > 0)
			{
				string categoryKey = category.Key;
				AddCategorySubmenu(() => PickerCategories.Label(categoryKey), "Cat_" + category.Key.Replace(":", "_") + "_" + keySuffix, list, pageSize);
			}
		}
	}

	private static void BuildAlphabeticalRanges(int pageSize, string keySuffix)
	{
		(string, char, char)[] alphabetRanges = AlphabetRanges;
		for (int i = 0; i < alphabetRanges.Length; i++)
		{
			(string, char, char) tuple = alphabetRanges[i];
			string item = tuple.Item1;
			char from = tuple.Item2;
			char to = tuple.Item3;
			List<PickerEntry> list = (from e in ApplianceRegistry.Entries
				where FirstLetter(e) >= @from && FirstLetter(e) <= to
				orderby SortName(e)
				select e).ToList();
			if (list.Count != 0)
			{
				AddCategorySubmenu(() => item, "Range_" + from + to + "_" + keySuffix, list, pageSize, showAssetName: true);
			}
		}
		List<PickerEntry> list2 = (from e in ApplianceRegistry.Entries
			where FirstLetter(e) < 'A' || FirstLetter(e) > 'Z'
			orderby SortName(e)
			select e).ToList();
		if (list2.Count > 0)
		{
			AddCategorySubmenu(() => L10n.T("0-9 / Symbols"), "AlphaOther_" + keySuffix, list2, pageSize, showAssetName: true);
		}
	}

	/// <summary>Asset name (without "Source - "), which the A–Z view groups by.</summary>
	private static string SortName(PickerEntry entry)
	{
		return (entry.Appliance != null) ? ApplianceRegistry.GetName(entry.Appliance) : ApplianceRegistry.AssetName(entry.Decor);
	}

	private static char FirstLetter(PickerEntry entry)
	{
		string name = SortName(entry);
		if (string.IsNullOrEmpty(name))
		{
			return '\0';
		}
		return char.ToUpperInvariant(name.TrimStart()[0]);
	}

	private static void AddCategorySubmenu(Func<string> label, string key, List<PickerEntry> entries, int pageSize, bool showAssetName = false)
	{
		Submenu(label, "AppliancePicker_" + key);
		_prefManager.AddPageSelector(pageSize);
		foreach (PickerEntry entry in entries)
		{
			_prefManager.StartPagedItem();
			Button(() => ButtonLabel(entry, showAssetName), OnApplianceClicked, entry.Id);
			_prefManager.PagedItemDone();
		}
		_prefManager.AddSpacer().SubmenuDone();
	}

	/// <summary>
	/// The in-game name in the current language (with a qualifier where several items share a name). In the A–Z
	/// view, where lists are grouped by the asset name's first letter, a name that differs from the asset name
	/// shows that asset name instead, so the grouping makes sense and same-named items differ.
	/// </summary>
	private static string ButtonLabel(PickerEntry entry, bool showAssetName)
	{
		if (!showAssetName)
		{
			return ApplianceRegistry.GetDisplayName(entry);
		}
		string displayName = ApplianceRegistry.GetBaseDisplayName(entry);
		string name = SortName(entry);
		if (displayName == name)
		{
			return ApplianceRegistry.GetDisplayName(entry);
		}

		return displayName + " (" + name + ")";
	}


	private static void OnApplianceClicked(int id)
	{
		PickerEntry entry = ApplianceRegistry.GetEntry(id);
		if (entry != null)
		{
			Spawn(entry);
		}
	}

	/// <summary>Spawns the blueprint (or wallpaper / floor) at the front door, free or at its original price; clients ask the host.</summary>
	internal static SpawnService.Outcome Spawn(PickerEntry entry)
	{
		return SpawnService.Spawn(entry, SpawnAtOriginalPrice, out var _);
	}

	/// <summary>Changes the night blueprints option (self-test; writes the preference like the menu does).</summary>
	internal static void SetNightShop(NightShopMode mode)
	{
		_prefManager?.Set(NightShopKey, (mode == NightShopMode.FreePurchase) ? FreeBuyRules.ModeFreePurchase : FreeBuyRules.ModeRandom);
	}

	/// <summary>Changes the Free / Original Price option (same setting as in Dev Options).</summary>
	internal static void SetSpawnAtOriginalPrice(bool value)
	{
		_prefManager?.Set("spawnAtOriginalPrice", value);
	}
}

/// <summary>The game language was changed in the options: re-translate the pause menu right away.</summary>
[HarmonyPatch(typeof(GameData), nameof(GameData.ReLocalise))]
internal static class ReLocalisePatch
{
	[HarmonyPostfix]
	private static void Postfix()
	{
		try
		{
			NativeMenu.SyncLanguage();
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] " + ex.Message);
		}
	}
}
