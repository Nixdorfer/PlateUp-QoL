using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder;

/// <summary>
/// Builder's view of the game language: a thin wrapper over the one resolver <see cref="QolLocale"/> (zh-Hans / zh-Hant / de, else
/// English). The texts live in <see cref="QolText"/> ("fb:" rows, see <see cref="UiText"/>); host → player messages are ASCII keys
/// (<c>srv.*</c>, formerly Russian source texts) turned into the local language by <see cref="UiText.Message"/>.
/// </summary>
public static class L10n
{
	/// <summary>Follows the game's interface language.</summary>
	public static QolLang Language => QolLocale.Current;

	public static QolLang FromLocale(KitchenData.Locale locale) => QolLocale.From(locale);

	public static bool English => Language == QolLang.En;

	/// <summary>Simplified or Traditional Chinese.</summary>
	public static bool IsChinese => QolText.IsChinese(Language);

	public static bool IsGerman => Language == QolLang.De;
}
