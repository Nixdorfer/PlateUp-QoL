using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Picker;

/// <summary>
/// UI text in the game's current language: a thin wrapper over <see cref="QolText"/> rows "pk:" + the English text
/// (src/Core/L10n/QolText.Picker.cs). English is the source text and the fallback; the language comes from the one resolver
/// <see cref="QolLocale"/> (zh-Hans / zh-Hant / de / en). Appliance names are not translated here: they come from the game's own
/// localised data (see ApplianceRegistry.GetDisplayName).
/// </summary>
public static class L10n
{
	static L10n()
	{
		Logic.RichText.Zh = QolText.Zh;
	}

	/// <summary>True when the game's interface language is Chinese (Simplified or Traditional).</summary>
	public static bool IsChinese => QolLocale.IsChinese;

	/// <summary>Language of the picker's pure tables (decor names, sprite labels, qualifiers): zh-Hans / zh-Hant → Zh, de → De, else En.</summary>
	public static Logic.TextLang Lang => QolLocale.IsChinese ? Logic.TextLang.Zh : QolLocale.IsGerman ? Logic.TextLang.De : Logic.TextLang.En;

	/// <summary>The English text in the game's current language.</summary>
	public static string T(string english)
	{
		if (english == null)
		{
			return "";
		}
		return QolText.Has(QolText.PickerPrefix + english) ? QolText.T(QolText.PickerPrefix + english) : english;
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}

	/// <summary>A Chinese text of the picker's own zh-only tables (decor names, series, qualifiers) in the current Chinese variant.</summary>
	public static string Zh(string zhHans) => QolText.Zh(zhHans);
}
