using KitchenData;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// Texts for the pointer / camera features (stored in <see cref="QolText"/> under "fb:ptr.*", see <see cref="UiText"/>). Follows the
/// game's interface language through <see cref="QolLocale"/> (Simplified / Traditional Chinese, German, otherwise English). No manual
/// selector.
/// </summary>
public static class PointerL10n
{
	/// <summary>True when the key exists (texts live in <see cref="UiText"/> as "ptr.&lt;key&gt;").</summary>
	public static bool Has(string key) => UiText.Has("ptr." + key);

	public static QolLang Current => QolLocale.Current;

	public static QolLang FromLocale(Locale locale) => QolLocale.From(locale);

	/// <summary>Every language QoL shows (self-tests iterate it).</summary>
	public static readonly QolLang[] All = new QolLang[4] { QolLang.En, QolLang.ZhHans, QolLang.ZhHant, QolLang.De };

	/// <summary>Either Chinese variant (full-width punctuation).</summary>
	public static bool IsChinese(QolLang lang) => QolText.IsChinese(lang);

	/// <summary>"Name: value" separator in the language.</summary>
	public static string Colon(QolLang lang) => IsChinese(lang) ? "：" : ": ";

	public static string T(string key)
	{
		return T(key, Current);
	}

	public static string T(string key, QolLang lang)
	{
		return Has(key) ? UiText.GetIn("ptr." + key, lang) : key;
	}

	/// <summary>"Walk through walls: On" style option text.</summary>
	public static string Toggle(string key, bool value, QolLang lang)
	{
		return T(key, lang) + Colon(lang) + T(value ? "on" : "off", lang);
	}

	/// <summary>Value shown in the arm length box ("1 tile", "3 tiles"); the name is the label above it.</summary>
	public static string Arm(int arm, QolLang lang)
	{
		return arm + " " + T(arm == 1 ? "tile" : "tiles", lang);
	}
}
