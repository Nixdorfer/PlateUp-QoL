using System;

namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// The night shop's category sidebar (same categories as the F6 picker, plus All). While search text is entered the
/// search spans every category (All is highlighted, the others are muted); clicking any other category then clears the
/// search and opens that category (the behaviour the user asked for in F6). Pure (verified offline).
/// </summary>
public sealed class ShopSidebar
{
	public const string All = "All";

	public const string Favourites = "Favourites";

	public string Selected { get; private set; } = All;

	private static bool Searching(string query)
	{
		return !string.IsNullOrWhiteSpace(query);
	}

	/// <summary>The search text changed: a search spans every category.</summary>
	public void QueryChanged(string query)
	{
		if (Searching(query))
		{
			Selected = All;
		}
	}

	/// <summary>A category was clicked. True: clear the search text (the category opens without it).</summary>
	public bool Click(string key, string query)
	{
		Selected = string.IsNullOrEmpty(key) ? All : key;
		return Searching(query) && Selected != All;
	}

	/// <summary>Drawn muted (still clickable) while a search spans every category.</summary>
	public bool Muted(string key, string query)
	{
		return Searching(query) && key != All;
	}

	public bool Highlighted(string key, string query)
	{
		return Searching(query) ? key == All : key == Selected;
	}

	/// <summary>
	/// A blueprint of <paramref name="category" /> (<paramref name="favourite" />: starred in F6) is shown for the
	/// selected category (a search shows every category).
	/// </summary>
	public bool Shows(string category, bool favourite, string query)
	{
		if (Searching(query) || Selected == All)
		{
			return true;
		}
		if (Selected == Favourites)
		{
			return favourite;
		}
		return string.Equals(category, Selected, StringComparison.Ordinal);
	}

	/// <summary>A new night (new catalog): back to All.</summary>
	public void Reset()
	{
		Selected = All;
	}
}
