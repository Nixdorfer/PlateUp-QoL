using System;
using System.Collections.Generic;

namespace KitchenCardsManager;

/// <summary>
/// The cards a state category (Enabled, Disabled, Favourites, Auto-add) lists are fixed when the
/// category is entered: toggling a card there keeps its cell in place (with the new badge) instead of
/// making it vanish under the mouse. The list is taken again when the category is entered again (also
/// by clicking it once more), when the window is opened or when the search changes. This holds for
/// changes made by other players too. Pure, so it is checked offline.
/// </summary>
internal sealed class CategorySnapshot
{
	private readonly HashSet<int> _ids = new HashSet<int>();

	private string _key;

	private string _query;

	private bool _valid;

	/// <summary>Categories whose membership depends on a card's state and therefore uses a snapshot.</summary>
	internal static bool IsStateCategory(string key)
	{
		return key == CardsModalKeys.Enabled || key == CardsModalKeys.Disabled || key == CardsModalKeys.Favourites || key == CardsModalKeys.AutoAdd;
	}

	internal bool Valid => _valid;

	internal string Key => _key;

	internal int Count => _ids.Count;

	/// <summary>True when the list must be taken (again) for this category and search.</summary>
	internal bool NeedsRetake(string key, string query, bool reenter)
	{
		return reenter || !_valid || !string.Equals(key, _key, StringComparison.Ordinal) || !string.Equals(query ?? "", _query, StringComparison.Ordinal);
	}

	internal void Take(string key, string query, IEnumerable<int> ids)
	{
		_ids.Clear();
		if (ids != null)
		{
			_ids.UnionWith(ids);
		}
		_key = key;
		_query = query ?? "";
		_valid = true;
	}

	internal void Invalidate()
	{
		_valid = false;
		_ids.Clear();
	}

	internal bool Contains(int id)
	{
		return _valid && _ids.Contains(id);
	}
}

/// <summary>Sidebar keys of the state categories (shared with <see cref="CategorySnapshot" />, which is built without the window).</summary>
internal static class CardsModalKeys
{
	internal const string Enabled = "enabled";

	internal const string Disabled = "disabled";

	internal const string Favourites = "fav";

	internal const string AutoAdd = "autoadd";
}
