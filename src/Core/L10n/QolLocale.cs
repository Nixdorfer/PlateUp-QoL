using KitchenData;

namespace PlateUpQoL.Core.L10n;

/// <summary>
/// The one language resolver of QoL: game locale → <see cref="QolLang"/> (zh-Hans / zh-Hant / de, everything else English; user U3
/// 2026-12-14). Read every call, so a language change in the game options applies at once (no QoL language option). Every module
/// (Builder, Picker, Cards, Desks …) asks here instead of reading <c>Localisation.CurrentLocale</c> itself.
/// </summary>
public static class QolLocale
{
	public static void Install()
	{
		QolText.LangProvider = FromGame;
	}

	public static QolLang FromGame()
	{
		Locale locale;
		try
		{
			locale = Localisation.CurrentLocale;
		}
		catch
		{
			return QolLang.En;
		}
		return From(locale);
	}

	public static QolLang From(Locale locale)
	{
		return locale switch
		{
			Locale.ChineseSimplified => QolLang.ZhHans,
			Locale.ChineseTraditional => QolLang.ZhHant,
			Locale.German => QolLang.De,
			_ => QolLang.En
		};
	}

	/// <summary>Current QoL language (same as <see cref="QolText.Current"/>).</summary>
	public static QolLang Current => QolText.Current;

	/// <summary>Either Chinese variant (punctuation, sorting, CJK fonts).</summary>
	public static bool IsChinese => QolText.IsChineseNow;

	public static bool IsHant => QolText.Current == QolLang.ZhHant;

	public static bool IsGerman => QolText.Current == QolLang.De;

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

	private static readonly string[] HansFonts = new string[8] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC", "SimHei", "Segoe UI", "Arial" };

	private static readonly string[] HantFonts = new string[9] { "Microsoft JhengHei UI", "Microsoft JhengHei", "PingFang TC", "Noto Sans CJK TC", "Source Han Sans TC", "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "Arial" };

	/// <summary>OS font list covering Latin and CJK for uGUI windows; Traditional glyph shapes first when the game is in zh-Hant.</summary>
	public static string[] OsFontNames(QolLang lang) => lang == QolLang.ZhHant ? (string[])HantFonts.Clone() : (string[])HansFonts.Clone();

	public static string[] OsFontNames() => OsFontNames(Current);
}
