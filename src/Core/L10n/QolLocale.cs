using KitchenData;

namespace PlateUpQoL.Core.L10n;

/// <summary>Game locale → <see cref="QolLang"/>. Read every call, so a language change in the game options applies at once (no QoL language option).</summary>
public static class QolLocale
{
	public static void Install()
	{
		QolText.LangProvider = FromGame;
	}

	public static QolLang FromGame()
	{
		return Localisation.CurrentLocale switch
		{
			Locale.ChineseSimplified => QolLang.ZhHans,
			Locale.ChineseTraditional => QolLang.ZhHant,
			Locale.Russian => QolLang.Ru,
			Locale.German => QolLang.De,
			_ => QolLang.En
		};
	}

	/// <summary>Bumps when the game language changes (windows rebuild their texts).</summary>
	public static Locale Seen = Localisation.CurrentLocale;

	public static bool Changed()
	{
		Locale now = Localisation.CurrentLocale;
		if (now == Seen)
		{
			return false;
		}
		Seen = now;
		return true;
	}
}
