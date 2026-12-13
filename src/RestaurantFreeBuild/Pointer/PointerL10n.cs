using System.Collections.Generic;
using KitchenData;

namespace RestaurantFreeBuild.Pointer;

/// <summary>
/// Texts for the pointer / camera features (stored in <see cref="UiText"/> under "ptr.*", so the
/// self-test's 4-language check covers them). Follows the game's interface language automatically
/// (Chinese simplified + traditional, Russian, German, otherwise English). No manual selector.
/// </summary>
public static class PointerL10n
{
	public enum Lang
	{
		English,
		Chinese,
		Russian,
		German
	}

	private static readonly int[] Columns = new int[4] { 0, 3, 1, 2 };

	/// <summary>True when the key exists (texts live in <see cref="UiText"/> as "ptr.&lt;key&gt;").</summary>
	public static bool Has(string key) => UiText.Has("ptr." + key);

	public static Lang Current
	{
		get
		{
			Locale locale;
			try
			{
				locale = Localisation.CurrentLocale;
			}
			catch
			{
				return Lang.English;
			}
			return FromLocale(locale);
		}
	}

	public static Lang FromLocale(Locale locale)
	{
		switch (locale)
		{
		case Locale.ChineseSimplified:
		case Locale.ChineseTraditional:
			return Lang.Chinese;
		case Locale.Russian:
			return Lang.Russian;
		case Locale.German:
			return Lang.German;
		default:
			return Lang.English;
		}
	}

	public static string T(string key)
	{
		return T(key, Current);
	}

	public static string T(string key, Lang lang)
	{
		return Has(key) ? UiText.GetIn("ptr." + key, Columns[(int)lang]) : key;
	}

	/// <summary>"Walk through walls: On" style option text.</summary>
	public static string Toggle(string key, bool value, Lang lang)
	{
		return T(key, lang) + (lang == Lang.Chinese ? "：" : ": ") + T(value ? "on" : "off", lang);
	}

	/// <summary>Value shown in the arm length box ("1 tile", "3 tiles"); the name is the label above it.</summary>
	public static string Arm(int arm, Lang lang)
	{
		return arm + " " + T(arm == 1 ? "tile" : "tiles", lang);
	}
}
