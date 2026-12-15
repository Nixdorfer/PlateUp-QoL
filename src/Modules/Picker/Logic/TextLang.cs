namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// Language of the picker's own pure tables (decor names, sprite labels, qualifiers). Chinese is the Simplified source text; the
/// runtime converts it to zh-Hant (QolText.Zh) when the game runs in Traditional Chinese. Picker.L10n.Lang maps the game language.
/// </summary>
public enum TextLang
{
	En = 0,
	Zh = 1,
	De = 2
}
