using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using KitchenData;

namespace PlateUpQoL.Picker;

public sealed class SidebarCategory
{
	public string Key;

	public string Label;
}

/// <summary>
/// The sidebar, shared by the F6 window and the pause menu:
/// All · Favourites · Starting loadout · Ingredients · Kitchen · Automation · Dining · Research · one entry per decoration series ·
/// Other decorations · Beautify (wallpapers and floors).
/// </summary>
public static class PickerCategories
{
	public const string All = "All";

	public const string Favourites = "Favourites";

	/// <summary>Blueprints every new run starts with (see StartingLoadout).</summary>
	public const string StartLoadout = "StartLoadout";

	private static readonly Dictionary<DecorationType, string> SeriesFallbackChinese = new Dictionary<DecorationType, string>
	{
		{ DecorationType.Exclusive, "独家美味" },
		{ DecorationType.Affordable, "实惠" },
		{ DecorationType.Charming, "魅力" },
		{ DecorationType.Formal, "庄重" },
		{ DecorationType.Kitchen, "厨房" }
	};

	/// <summary>German series names when the game data has none (WP17; normally the theme card's own German name is used).</summary>
	private static readonly Dictionary<DecorationType, string> SeriesFallbackGerman = new Dictionary<DecorationType, string>
	{
		{ DecorationType.Exclusive, "Exklusiv" },
		{ DecorationType.Affordable, "Günstig" },
		{ DecorationType.Charming, "Charmant" },
		{ DecorationType.Formal, "Formell" },
		{ DecorationType.Kitchen, "Küche" },
		{ DecorationType.Refined, "Edel" }
	};

	/// <summary>DecorationType names in enum order, without Null.</summary>
	public static IEnumerable<string> SeriesOrder()
	{
		return from DecorationType t in Enum.GetValues(typeof(DecorationType))
			where t != DecorationType.Null
			select t.ToString();
	}

	/// <summary>Localised series name: the name of the theme's own unlock card (e.g. "Formal" / "庄重").</summary>
	public static string SeriesName(string series)
	{
		if (!Enum.TryParse<DecorationType>(series, out var type))
		{
			return series;
		}
		try
		{
			ThemeUnlock unlock = GameData.Main?.Get<ThemeUnlock>().FirstOrDefault((ThemeUnlock u) => u != null && u.IsPrimary && u.Type == type);
			string name = unlock?.Info?.Get(Localisation.CurrentLocale)?.Name;
			if (!string.IsNullOrWhiteSpace(name))
			{
				return name.Trim();
			}
		}
		catch (Exception)
		{
		}
		if (L10n.IsChinese)
		{
			if (type == DecorationType.Refined)
			{
				return L10n.Zh("雅致");
			}
			if (SeriesFallbackChinese.TryGetValue(type, out var zh))
			{
				return L10n.Zh(zh);
			}
		}
		if (L10n.Lang == TextLang.De && SeriesFallbackGerman.TryGetValue(type, out var de))
		{
			return de;
		}
		return series;
	}

	public static string Label(string key)
	{
		switch (key)
		{
		case All:
			return L10n.T("All");
		case Favourites:
			return L10n.T("Favourites");
		case StartLoadout:
			return L10n.T("Starting Loadout");
		case "Ingredients":
			return L10n.T("Ingredients");
		case "Kitchen":
			return L10n.T("Kitchen");
		case "Automation":
			return L10n.T("Automation");
		case "Dining":
			return L10n.T("Dining");
		case "Research":
			return L10n.T("Research");
		case "OtherDecor":
			return L10n.T("Other Decorations");
		case "Beautify":
			return L10n.T("Beautify");
		case "Wallpaper":
			// Night shop only (renovation shop, batch 3 E1).
			return L10n.T("Wallpapers");
		case "Floor":
			return L10n.T("Floors");
		}
		if (key.StartsWith("Series:"))
		{
			return L10n.F("{0} Decor", SeriesName(key.Substring("Series:".Length)));
		}
		return key;
	}

	/// <summary>Every sidebar key in display order, series included (empty ones are hidden by the UI). All, Favourites and Starting loadout are F6-window only.</summary>
	public static List<SidebarCategory> Build(bool includeAllAndFavourites = true)
	{
		List<string> keys = new List<string>();
		if (includeAllAndFavourites)
		{
			keys.Add(All);
			keys.Add(Favourites);
			keys.Add(StartLoadout);
		}
		keys.AddRange(new string[5] { "Ingredients", "Kitchen", "Automation", "Dining", "Research" });
		keys.AddRange(SeriesOrder().Select((string s) => CatalogRules.CategoryKey(PickerGroup.Series, s)));
		keys.Add("OtherDecor");
		keys.Add("Beautify");
		return keys.Select((string k) => new SidebarCategory
		{
			Key = k,
			Label = Label(k)
		}).ToList();
	}

	public static bool InCategory(PickerEntry entry, string key)
	{
		switch (key)
		{
		case All:
			return true;
		case Favourites:
			return ApplianceRegistry.IsFavourite(entry.Id);
		case StartLoadout:
			return Net.StartingLoadout.Count(entry.Id) > 0;
		default:
			return entry.CategoryKey == key;
		}
	}
}
