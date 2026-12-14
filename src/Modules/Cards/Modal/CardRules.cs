using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KitchenCardsManager;

/// <summary>The sidebar group a card belongs to (besides the state-based groups such as Enabled or Favourites).</summary>
internal enum CardKind
{
	Main,
	Side,
	Starter,
	Dessert,
	Extra,
	OtherDish,
	Customers,
	Effects,
	Themes,
	Franchise,
	HeatChill,
	Halloween,
	Settings,
	Other
}

/// <summary>
/// Pure helpers for the cards window: classification, search, favourites encoding and text cleanup.
/// No Unity or game types are used here, so these can be tested outside the game.
/// </summary>
internal static class CardRules
{
	/// <summary>Values of KitchenData.DishType.</summary>
	internal const int DishBase = 0;

	internal const int DishMain = 1;

	internal const int DishExtra = 2;

	internal const int DishSide = 3;

	internal const int DishStarter = 4;

	internal const int DishDessert = 5;

	/// <summary>Values of KitchenData.CardType.</summary>
	internal const int CardDefault = 0;

	internal const int CardFranchiseTier = 1;

	internal const int CardContract = 2;

	internal const int CardThemeUnlock = 3;

	internal const int CardHalloweenTreat = 4;

	internal const int CardHalloweenTrick = 5;

	internal const int CardSetting = 6;

	internal const int CardHeat = 7;

	internal const int CardChill = 8;

	/// <summary>
	/// Sorts a card into exactly one group.
	/// </summary>
	/// <param name="dishType">KitchenData.DishType as int, or -1 when the card is not a dish.</param>
	/// <param name="cardType">KitchenData.CardType as int.</param>
	/// <param name="isTheme">The card is a ThemeUnlock.</param>
	/// <param name="isCustomer">The card is a CustomerGroup or adds/enables customer groups.</param>
	internal static CardKind Classify(int dishType, int cardType, bool isTheme, bool isCustomer)
	{
		if (dishType >= 0)
		{
			switch (dishType)
			{
			case DishBase:
			case DishMain:
				return CardKind.Main;
			case DishSide:
				return CardKind.Side;
			case DishStarter:
				return CardKind.Starter;
			case DishDessert:
				return CardKind.Dessert;
			case DishExtra:
				return CardKind.Extra;
			default:
				return CardKind.OtherDish;
			}
		}
		switch (cardType)
		{
		case CardFranchiseTier:
			return CardKind.Franchise;
		case CardThemeUnlock:
			return CardKind.Themes;
		case CardHalloweenTreat:
		case CardHalloweenTrick:
			return CardKind.Halloween;
		case CardSetting:
			return CardKind.Settings;
		case CardHeat:
		case CardChill:
			return CardKind.HeatChill;
		}
		if (isTheme)
		{
			return CardKind.Themes;
		}
		if (isCustomer)
		{
			return CardKind.Customers;
		}
		if (cardType == CardDefault)
		{
			return CardKind.Effects;
		}
		return CardKind.Other;
	}

	/// <summary>Splits a search query into lower-case words.</summary>
	internal static string[] Tokenize(string query)
	{
		if (string.IsNullOrWhiteSpace(query))
		{
			return Array.Empty<string>();
		}
		return query.Trim().Split(new char[3] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries);
	}

	/// <summary>
	/// True when every word of the query appears in one of the fields (case-insensitive),
	/// or the query is the card's ID. An empty query matches everything.
	/// </summary>
	internal static bool MatchesSearch(string query, IList<string> fields, int id)
	{
		string[] tokens = Tokenize(query);
		if (tokens.Length == 0)
		{
			return true;
		}
		string idText = id.ToString(CultureInfo.InvariantCulture);
		if (tokens.Length == 1 && tokens[0] == idText)
		{
			return true;
		}
		foreach (string token in tokens)
		{
			bool found = false;
			if (fields != null)
			{
				foreach (string field in fields)
				{
					if (!string.IsNullOrEmpty(field) && field.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
					{
						found = true;
						break;
					}
				}
			}
			if (!found)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>Reads a comma-separated list of card IDs, ignoring anything that is not a number.</summary>
	internal static HashSet<int> ParseIds(string text)
	{
		HashSet<int> result = new HashSet<int>();
		if (string.IsNullOrEmpty(text))
		{
			return result;
		}
		foreach (string part in text.Split(new char[2] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
		{
			if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id != 0)
			{
				result.Add(id);
			}
		}
		return result;
	}

	/// <summary>Writes card IDs as a sorted comma-separated list (stable, so the preferences file does not churn).</summary>
	internal static string FormatIds(IEnumerable<int> ids)
	{
		if (ids == null)
		{
			return string.Empty;
		}
		return string.Join(",", ids.Where((int id) => id != 0).Distinct().OrderBy((int id) => id).Select((int id) => id.ToString(CultureInfo.InvariantCulture)));
	}

	/// <summary>
	/// Removes TextMeshPro markup (sprites, styles, links…) that Unity's legacy Text cannot show.
	/// &lt;br&gt; becomes a line break; text between tags is kept.
	/// </summary>
	internal static string StripRichText(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}
		StringBuilder builder = new StringBuilder(text.Length);
		int i = 0;
		while (i < text.Length)
		{
			char c = text[i];
			if (c == '<')
			{
				int end = text.IndexOf('>', i + 1);
				if (end > i)
				{
					string tag = text.Substring(i + 1, end - i - 1).Trim().ToLowerInvariant();
					if (tag == "br" || tag == "br/" || tag == "br /")
					{
						builder.Append('\n');
					}
					i = end + 1;
					continue;
				}
			}
			builder.Append(c);
			i++;
		}
		return builder.ToString().Replace("\r\n", "\n").Trim();
	}

	/// <summary>
	/// Size in canvas units of a CanvasScaler in ScaleWithScreenSize mode (Unity's formula: the scale
	/// factor is interpolated in log2 space between the width and height ratios by <paramref name="match" />).
	/// </summary>
	internal static void CanvasSize(float screenWidth, float screenHeight, float referenceWidth, float referenceHeight, float match, out float width, out float height)
	{
		if (screenWidth <= 0f || screenHeight <= 0f || referenceWidth <= 0f || referenceHeight <= 0f)
		{
			width = referenceWidth;
			height = referenceHeight;
			return;
		}
		double logWidth = Math.Log(screenWidth / referenceWidth, 2.0);
		double logHeight = Math.Log(screenHeight / referenceHeight, 2.0);
		double scale = Math.Pow(2.0, logWidth + (logHeight - logWidth) * match);
		width = (float)(screenWidth / scale);
		height = (float)(screenHeight / scale);
	}

	/// <summary>
	/// Uniform scale (at most 1) that fits a window of <paramref name="width" /> x <paramref name="height" />
	/// into the available area, keeping <paramref name="margin" /> units free around it.
	/// </summary>
	internal static float FitScale(float availableWidth, float availableHeight, float width, float height, float margin)
	{
		if (width <= 0f || height <= 0f || availableWidth <= 0f || availableHeight <= 0f)
		{
			return 1f;
		}
		float scale = Math.Min((availableWidth - margin * 2f) / width, (availableHeight - margin * 2f) / height);
		return Math.Max(0.2f, Math.Min(1f, scale));
	}
}
