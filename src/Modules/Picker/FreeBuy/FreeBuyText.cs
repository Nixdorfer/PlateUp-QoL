using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// Texts of the night shop in the game's language: a thin wrapper over <see cref="QolText"/> rows "fs:" + the English text
/// (src/Core/L10n/QolText.Picker.cs), kept apart from <see cref="L10n"/> so the feature stays in its own rows. Falls back to
/// <see cref="L10n"/> for shared texts.
/// </summary>
public static class FreeBuyText
{
	public static string T(string english)
	{
		if (english != null && QolText.Has(QolText.ShopPrefix + english))
		{
			return QolText.T(QolText.ShopPrefix + english);
		}
		return L10n.T(english);
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}
}
