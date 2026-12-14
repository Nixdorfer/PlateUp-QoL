using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kitchen;
using PlateUpQoL.Cards.Helpers;
using KitchenData;

namespace PlateUpQoL.Cards;

/// <summary>One card as shown in the cards window.</summary>
internal sealed class CardEntry
{
	internal Unlock Unlock;

	internal int Id;

	internal CardKind Kind;

	/// <summary>Name of the mod that adds the card, or null for vanilla cards.</summary>
	internal string ModName;

	internal string Name;

	internal string EnglishName;

	internal string Description;

	internal string[] SearchFields;

	/// <summary>Pages registered for this card through CardsManagerUtil.RegisterUnlock.</summary>
	internal readonly HashSet<string> Pages = new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>Builds the card list for the cards window and reads per-card state (favourites, current run).</summary>
internal static class CardCatalog
{
	private static HashSet<int> _favourites;

	private static string _favouritesSource;

	internal static List<CardEntry> Build()
	{
		List<CardEntry> list = new List<CardEntry>();
		Dictionary<int, CardEntry> byId = new Dictionary<int, CardEntry>();
		foreach (Unlock unlock in UnlockHelpers.GetDisplayUnlocksEnumerable())
		{
			if (unlock == null || byId.ContainsKey(unlock.ID))
			{
				continue;
			}
			CardEntry entry = CreateEntry(unlock);
			byId.Add(entry.Id, entry);
			list.Add(entry);
		}
		foreach (CardsManagerUtil.UnlockPageData page in CardsManagerUtil.GetRegisteredPages())
		{
			if (page.Rows == null)
			{
				continue;
			}
			foreach (List<Unlock> row in page.Rows.Values)
			{
				foreach (Unlock unlock2 in row)
				{
					if (unlock2 != null && byId.TryGetValue(unlock2.ID, out var entry2))
					{
						entry2.Pages.Add(page.Name);
					}
				}
			}
		}
		CompareInfo compare = (CMText.IsChinese ? CultureInfo.GetCultureInfo("zh-CN") : CultureInfo.InvariantCulture).CompareInfo;
		list.Sort(delegate(CardEntry a, CardEntry b)
		{
			int num = ((int)a.Kind).CompareTo((int)b.Kind);
			if (num != 0)
			{
				return num;
			}
			num = (a.ModName != null).CompareTo(b.ModName != null);
			if (num != 0)
			{
				return num;
			}
			num = string.Compare(a.ModName ?? "", b.ModName ?? "", StringComparison.OrdinalIgnoreCase);
			if (num != 0)
			{
				return num;
			}
			num = compare.Compare(a.Name ?? "", b.Name ?? "", CompareOptions.IgnoreCase);
			return (num != 0) ? num : a.Id.CompareTo(b.Id);
		});
		return list;
	}

	private static CardEntry CreateEntry(Unlock unlock)
	{
		CardEntry entry = new CardEntry
		{
			Unlock = unlock,
			Id = unlock.ID,
			Kind = Classify(unlock),
			Name = CardRules.StripRichText(UnlockHelpers.GetDisplayName(unlock)),
			EnglishName = GetEnglishName(unlock),
			Description = CardRules.StripRichText(UnlockHelpers.GetDisplayDescription(unlock))
		};
		if (UnlockHelpers.IsModded(unlock.ID, out var modName))
		{
			entry.ModName = ((string.IsNullOrWhiteSpace(modName) || modName == "Modded") ? CMText.Get("cat.modded") : modName);
		}
		entry.SearchFields = new string[5]
		{
			entry.Name,
			entry.EnglishName,
			entry.Description,
			unlock.name,
			entry.ModName
		};
		return entry;
	}

	internal static CardKind Classify(Unlock unlock)
	{
		int dishType = ((unlock is Dish dish) ? ((int)dish.Type) : (-1));
		return CardRules.Classify(dishType, (int)unlock.CardType, unlock is ThemeUnlock, IsCustomerCard(unlock));
	}

	private static bool IsCustomerCard(Unlock unlock)
	{
		if (unlock is CustomerGroup)
		{
			return true;
		}
		if (unlock is UnlockCard card && card.Effects != null)
		{
			foreach (UnlockEffect effect in card.Effects)
			{
				if (effect is CustomerSpawnEffect || effect is EnableGroupEffect)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static string GetEnglishName(Unlock unlock)
	{
		try
		{
			string name = unlock.Info?.Get(Locale.English)?.Name;
			return string.IsNullOrWhiteSpace(name) ? "" : CardRules.StripRichText(name);
		}
		catch (Exception)
		{
			return "";
		}
	}

	internal static string KindLabel(CardKind kind)
	{
		return kind switch
		{
			CardKind.Main => CMText.Get("cat.main"), 
			CardKind.Side => CMText.Get("cat.side"), 
			CardKind.Starter => CMText.Get("cat.starter"), 
			CardKind.Dessert => CMText.Get("cat.dessert"), 
			CardKind.Extra => CMText.Get("cat.extra"), 
			CardKind.OtherDish => CMText.Get("cat.otherdish"), 
			CardKind.Customers => CMText.Get("cat.customers"), 
			CardKind.Effects => CMText.Get("cat.effects"), 
			CardKind.Themes => CMText.Get("cat.themes"), 
			CardKind.Franchise => CMText.Get("cat.franchise"), 
			CardKind.HeatChill => CMText.Get("cat.heatchill"), 
			CardKind.Halloween => CMText.Get("cat.halloween"), 
			CardKind.Settings => CMText.Get("cat.settings"), 
			_ => CMText.Get("cat.other"), 
		};
	}

	internal static bool IsDishKind(CardKind kind)
	{
		return kind <= CardKind.OtherDish;
	}

	/// <summary>Favourite card IDs, stored in the "Favourites" preference.</summary>
	internal static HashSet<int> Favourites
	{
		get
		{
			string text = "";
			if (CardsModule.PrefManager != null && CardsModule.PrefManager.TryGet<string>("Favourites", out var value))
			{
				text = value ?? "";
			}
			if (_favourites == null || _favouritesSource != text)
			{
				_favourites = CardRules.ParseIds(text);
				_favouritesSource = text;
			}
			return _favourites;
		}
	}

	internal static bool IsFavourite(int id)
	{
		return Favourites.Contains(id);
	}

	internal static void SetFavourite(int id, bool favourite)
	{
		HashSet<int> set = new HashSet<int>(Favourites);
		if (favourite ? set.Add(id) : set.Remove(id))
		{
			string text = CardRules.FormatIds(set);
			CardsModule.PrefManager.Set("Favourites", text);
			_favourites = set;
			_favouritesSource = text;
		}
	}

	/// <summary>
	/// Cards active in the current restaurant: the ECS progression unlocks when available (host; on a
	/// client the host's list from the request channel), plus the game's current card list.
	/// </summary>
	internal static HashSet<int> ReadActiveIds()
	{
		HashSet<int> ids;
		bool fromEcs;
		if (Net.CardsNet.IsClient && Net.CardsNet.Mirror.Valid && Net.CardsNet.Mirror.RunKnown)
		{
			ids = new HashSet<int>(Net.CardsNet.Mirror.Run);
			fromEcs = true;
		}
		else
		{
			fromEcs = CardsManagerController.TryGetCurrentUnlockIds(out ids);
		}
		if (ids == null)
		{
			ids = new HashSet<int>();
		}
		if (!Net.CardsNet.InKitchen || GameInfo.CurrentScene != SceneType.Kitchen)
		{
			ids.Clear();
			return ids;
		}
		List<ICard> cards = GameInfo.AllCurrentCards;
		if (cards != null)
		{
			foreach (ICard card in cards)
			{
				if (card != null && (!fromEcs || !(card is Unlock)))
				{
					ids.Add(card.CardID);
				}
			}
		}
		return ids;
	}
}
