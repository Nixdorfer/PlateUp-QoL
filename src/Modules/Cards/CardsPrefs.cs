using System;
using System.Collections.Generic;
using System.Globalization;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;

namespace PlateUpQoL.Cards;

/// <summary>
/// Drop-in replacement of the PreferenceSystemManager the Cards code used (Get / TryGet / Set / AddProperty
/// with the old keys), backed by the Core settings (WP-4c): the rule / hold / grouping keys map to the F1
/// registry (cards.*), the per-card keys ("&lt;ID&gt;", "&lt;ID&gt;_AutoAdd") and "Favourites" live in cards.json
/// ({"enabled": {id: bool}, "autoAdd": {id: bool}, "favourites": "ids"}). "Language" is gone (the UI follows
/// the game). Values are read live, so F1 changes apply at once.
/// </summary>
internal sealed class CardsPrefs
{
	private const string TableEnabled = "enabled";

	private const string TableAutoAdd = "autoAdd";

	private const string KeyFavourites = "favourites";

	private static readonly Dictionary<string, string> Scalar = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["Mode"] = "cards.mode",
		["ResetMode"] = "cards.resetMode",
		["CardGroupsEnabled"] = "cards.groups",
		["CardDayInterval"] = "cards.dayInterval",
		["AddRemoveValidityCheck"] = "cards.preventInvalidCombos",
		["EnableDisableHoldDuration"] = "cards.hold.enableDisable",
		["AddRemoveHoldDuration"] = "cards.hold.addRemove",
		["AutoAddHoldDuration"] = "cards.hold.autoAdd",
		["dishCardsGrouping"] = "cards.window.dishGrouping"
	};

	/// <summary>Defaults of the per-card keys (registered from game data, like the old AddProperty calls).</summary>
	private readonly Dictionary<string, bool> _cardDefaults = new Dictionary<string, bool>(StringComparer.Ordinal);

	private static QolDataFile Data => CardsSettings.Data;

	public CardsPrefs AddProperty<T>(string key, T initialValue)
	{
		if (!Scalar.ContainsKey(key) && initialValue is bool b)
		{
			_cardDefaults[key] = b;
		}
		return this;
	}

	public T Get<T>(string key)
	{
		return TryGet(key, out T value) ? value : default(T);
	}

	public bool TryGet<T>(string key, out T value)
	{
		value = default(T);
		object raw;
		if (Scalar.TryGetValue(key, out string newKey))
		{
			SettingDescriptor d = QolSettings.Find(newKey);
			if (d == null)
			{
				return false;
			}
			raw = QolSettings.Get(newKey);
			if (d.Type == SettingType.Choice)
			{
				// Old types: Mode / ResetMode / dishCardsGrouping = index, CardGroupsEnabled = upper-case name.
				raw = key == "CardGroupsEnabled" ? (object)((string)raw).ToUpperInvariant() : Array.IndexOf(d.Choices, (string)raw);
			}
		}
		else if (key == "Favourites")
		{
			raw = Data.GetString(KeyFavourites);
		}
		else if (key == "Language")
		{
			raw = "auto";
		}
		else if (TryCardKey(key, out string table, out string id))
		{
			object stored = Data.GetIn(table, id);
			if (stored is bool sb)
			{
				raw = sb;
			}
			else if (_cardDefaults.TryGetValue(key, out bool def))
			{
				raw = def;
			}
			else
			{
				return false;
			}
		}
		else
		{
			return false;
		}
		return Convert(raw, out value);
	}

	public void Set<T>(string key, T value)
	{
		if (Scalar.TryGetValue(key, out string newKey))
		{
			SettingDescriptor d = QolSettings.Find(newKey);
			if (d == null)
			{
				return;
			}
			object v = value;
			if (d.Type == SettingType.Choice)
			{
				v = value is string s ? (object)s.ToLowerInvariant() : value;
			}
			QolSettings.Set(newKey, v);
			return;
		}
		if (key == "Favourites")
		{
			Data.Set(KeyFavourites, value as string ?? "");
			return;
		}
		if (TryCardKey(key, out string table, out string id) && value is bool b)
		{
			Data.SetIn(table, id, b);
		}
	}

	/// <summary>One cards.json write for many per-card changes.</summary>
	public IDisposable Batch() => Data.Batch();

	private static bool TryCardKey(string key, out string table, out string id)
	{
		table = TableEnabled;
		id = key;
		if (key.EndsWith("_AutoAdd", StringComparison.Ordinal))
		{
			table = TableAutoAdd;
			id = key.Substring(0, key.Length - "_AutoAdd".Length);
		}
		return int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
	}

	private static bool Convert<T>(object raw, out T value)
	{
		value = default(T);
		try
		{
			if (raw is T t)
			{
				value = t;
				return true;
			}
			Type type = typeof(T);
			if (type == typeof(int) && raw is long l)
			{
				value = (T)(object)(int)l;
				return true;
			}
			if (type == typeof(float) && (raw is double || raw is long))
			{
				value = (T)(object)System.Convert.ToSingle(raw, CultureInfo.InvariantCulture);
				return true;
			}
			if (type == typeof(string))
			{
				value = (T)(object)System.Convert.ToString(raw, CultureInfo.InvariantCulture);
				return true;
			}
			value = (T)System.Convert.ChangeType(raw, type, CultureInfo.InvariantCulture);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
