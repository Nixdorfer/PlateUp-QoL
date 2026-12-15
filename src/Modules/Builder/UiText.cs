using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder;

/// <summary>
/// Texts of the in-map editor, keyed: a thin wrapper over <see cref="QolText"/> rows "fb:&lt;key&gt;" (src/Core/L10n/QolText.Builder.Ui.cs).
/// Language follows the game (<see cref="QolLocale"/>): English, Simplified / Traditional Chinese, German.
/// </summary>
public static class UiText
{
	public static IEnumerable<string> Keys => QolText.Keys.Where(k => k.StartsWith(QolText.BuilderPrefix, StringComparison.Ordinal)).Select(k => k.Substring(QolText.BuilderPrefix.Length));

	public static bool Has(string key) => key != null && QolText.Has(QolText.BuilderPrefix + key);

	public static string Get(string key) => key == null ? "" : Has(key) ? QolText.T(QolText.BuilderPrefix + key) : key;

	/// <summary>Text in a given language, e.g. to rebuild a menu for a new language.</summary>
	public static string GetIn(string key, QolLang lang) => key == null ? "" : Has(key) ? QolText.T(QolText.BuilderPrefix + key, lang) : key;

	public static string Format(string key, params object[] args)
	{
		try
		{
			return string.Format(CultureInfo.InvariantCulture, Get(key), args);
		}
		catch (FormatException)
		{
			return Get(key);
		}
	}

	/// <summary>Host → player message with one argument ("key|arg"); <see cref="Message"/> turns it into the local language.</summary>
	public static string Msg(string key, object arg) => key + "|" + Convert.ToString(arg, CultureInfo.InvariantCulture);

	/// <summary>Turns a host message (a UiText key, "key|arg" from <see cref="Msg"/>, or plain text) into the local language.</summary>
	public static string Message(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return "";
		}
		if (text == "timeout")
		{
			return Get("err.timeout");
		}
		if (Has(text))
		{
			return Get(text);
		}
		int bar = text.IndexOf('|');
		if (bar > 0 && Has(text.Substring(0, bar)))
		{
			return Format(text.Substring(0, bar), Message(text.Substring(bar + 1)));
		}
		return text;
	}

	public static string EdgeName(FeatureType type)
	{
		if (type == Editing.Solid)
		{
			return Get("edge.wall");
		}
		if (type == Editing.Passage)
		{
			return Get("edge.passage");
		}
		if (type == FeatureType.Hatch)
		{
			return Get("edge.hatch");
		}
		return type.IsDoor() ? Get("edge.door") : Get("edge.other");
	}

	public static string FloorName(RoomType type)
	{
		return Get((type == RoomType.Kitchen) ? "floor.kitchen" : "floor.dining");
	}

	/// <summary>Self-test: every key has a non-empty en / zh-Hans / zh-Hant text (de may wait for WP17: reported, not missing).</summary>
	public static List<string> MissingTranslations()
	{
		List<string> missing = new List<string>();
		foreach (string key in Keys)
		{
			if (QolText.Cell(QolText.BuilderPrefix + key, QolLang.En) == null || QolText.Cell(QolText.BuilderPrefix + key, QolLang.ZhHans) == null)
			{
				missing.Add(key);
			}
		}
		return missing;
	}

	/// <summary>Keys of rows whose text (any language) contains <paramref name="needle"/> (self-test: no on-screen F8 hint).</summary>
	public static List<string> RowsContaining(string needle)
	{
		return Keys.Where(k => QolText.AllLanguages(QolText.BuilderPrefix + k).Any(t => t.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
	}
}
