using System;
using System.Collections.Generic;
using System.Globalization;
using KitchenData;
using PlateUpQoL.Core.L10n;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Cards;

/// <summary>
/// Cards manager texts: a thin wrapper over <see cref="QolText"/> rows "cm:&lt;id&gt;" (src/Core/L10n/QolText.Cards.cs) plus the inline
/// <see cref="Choose"/> pairs. The language comes from the one resolver <see cref="QolLocale"/> (zh-Hans / zh-Hant / de / en).
/// </summary>
internal static class CMText
{
	private static readonly HashSet<string> MissingKeys = new HashSet<string>(StringComparer.Ordinal);

	private static bool LocaleRead;

	private static Locale LastLocale;

	private static bool Chinese;

	private static int LanguageRevision;

	private static bool FontWarningLogged;

	/// <summary>True when the game's language is Chinese (Simplified or Traditional). There is no manual override.</summary>
	internal static bool IsChinese
	{
		get
		{
			RefreshLanguage();
			return Chinese;
		}
	}

	/// <summary>Increments whenever the game language changes, so UI can rebuild its text.</summary>
	internal static int Revision
	{
		get
		{
			RefreshLanguage();
			return LanguageRevision;
		}
	}

	/// <summary>The UI language always follows the game: Simplified and Traditional Chinese both use the Chinese text (zh-Hant generated).</summary>
	internal static bool ResolveChinese(Locale gameLocale)
	{
		return QolText.IsChinese(QolLocale.From(gameLocale));
	}

	internal static bool RefreshLanguage()
	{
		Locale currentLocale = Localisation.CurrentLocale;
		if (LocaleRead && LastLocale == currentLocale)
		{
			return false;
		}
		LocaleRead = true;
		LastLocale = currentLocale;
		Chinese = ResolveChinese(currentLocale);
		LanguageRevision++;
		return true;
	}

	internal static string Escape(string value)
	{
		return (value ?? string.Empty).Replace("<", "＜").Replace(">", "＞");
	}

	private static int _captureDepth;

	/// <summary>
	/// While the returned scope is open, <see cref="Choose" /> returns both languages (see
	/// <see cref="Net.Bilingual" />), so a host message can be shown to each player in their own language.
	/// Turn the result into display text with <see cref="Resolve" />.
	/// </summary>
	internal static CaptureScope CaptureBoth()
	{
		_captureDepth++;
		return new CaptureScope(true);
	}

	internal readonly struct CaptureScope : IDisposable
	{
		private readonly bool _active;

		internal CaptureScope(bool active)
		{
			_active = active;
		}

		public void Dispose()
		{
			if (_active && _captureDepth > 0)
			{
				_captureDepth--;
			}
		}
	}

	/// <summary>Plain single-language text again until the returned scope is disposed (e.g. while UI listeners run).</summary>
	internal static SuspendScope SuspendCapture()
	{
		SuspendScope scope = new SuspendScope(_captureDepth);
		_captureDepth = 0;
		return scope;
	}

	internal readonly struct SuspendScope : IDisposable
	{
		private readonly int _depth;

		internal SuspendScope(int depth)
		{
			_depth = depth;
		}

		public void Dispose()
		{
			_captureDepth = _depth;
		}
	}

	/// <summary>Picks this player's language out of a multi-language host text (plain text is returned unchanged).</summary>
	internal static string Resolve(string text)
	{
		RefreshLanguage();
		QolLang lang = QolText.Current;
		string resolved = Net.Bilingual.Resolve(text, QolText.IsChinese(lang) ? Net.Bilingual.Chinese : lang == QolLang.De ? Net.Bilingual.German : Net.Bilingual.English);
		return QolText.IsChinese(lang) ? QolText.Zh(resolved) : resolved;
	}

	/// <summary>
	/// An inline text in the current language (WP17: every inline pair carries German too; there is no two-language overload, so a
	/// new call cannot forget it). zh-Hant is converted from <paramref name="chinese"/>; an empty German / Chinese text falls back
	/// to English. While <see cref="CaptureBoth"/> is open all three travel (host message, see <see cref="Net.Bilingual"/>).
	/// </summary>
	internal static string Choose(string english, string chinese, string german)
	{
		if (_captureDepth > 0)
		{
			return Net.Bilingual.Mark(english ?? string.Empty, chinese, german);
		}
		RefreshLanguage();
		QolLang lang = QolText.Current;
		string text = english;
		if (QolText.IsChinese(lang) && !string.IsNullOrEmpty(chinese))
		{
			text = QolText.Zh(chinese);
		}
		else if (lang == QolLang.De && !string.IsNullOrEmpty(german))
		{
			text = german;
		}
		return text ?? string.Empty;
	}

	internal static string Get(string key, params object[] args)
	{
		if (key == null)
		{
			return string.Empty;
		}
		string text;
		string row = QolText.CardsPrefix + key;
		if (QolText.Has(row))
		{
			text = Choose(QolText.T(row, QolLang.En), QolText.Cell(row, QolLang.ZhHans), QolText.Cell(row, QolLang.De));
		}
		else
		{
			text = key;
			if (MissingKeys.Add(key))
			{
				CardsModule.LogWarning("Missing UI translation: " + key);
			}
		}
		if (args == null || args.Length == 0)
		{
			return text;
		}
		try
		{
			return string.Format(IsChinese ? CultureInfo.GetCultureInfo("zh-CN") : CultureInfo.InvariantCulture, text, args);
		}
		catch (FormatException)
		{
			CardsModule.LogWarning("Invalid UI translation format: " + key);
			return text;
		}
	}

	internal static void ApplyFonts(Transform root)
	{
		if (root == null)
		{
			return;
		}
		bool isChinese = IsChinese;
		if (isChinese && GameData.Main?.Fonts == null)
		{
			return;
		}
		TMP_Text[] componentsInChildren = root.GetComponentsInChildren<TMP_Text>(includeInactive: true);
		foreach (TMP_Text tMP_Text in componentsInChildren)
		{
			LocalizedTextStyle localizedTextStyle = tMP_Text.GetComponent<LocalizedTextStyle>();
			if (localizedTextStyle == null)
			{
				if (!isChinese)
				{
					continue;
				}
				localizedTextStyle = tMP_Text.gameObject.AddComponent<LocalizedTextStyle>();
			}
			localizedTextStyle.Initialise(tMP_Text);
			TMP_FontAsset font = (isChinese ? (FindFont(localizedTextStyle.OriginalFont, Localisation.CurrentLocale) ?? FindFont(localizedTextStyle.OriginalFont, Locale.ChineseSimplified)) : localizedTextStyle.OriginalFont);
			localizedTextStyle.Apply(font, isChinese);
		}
	}

	private static TMP_FontAsset FindFont(TMP_FontAsset currentFont, Locale locale)
	{
		TMP_FontAsset tMP_FontAsset = null;
		foreach (FontLookup font in GameData.Main.Fonts)
		{
			if (!((UnityEngine.Object)(object)font == null) && font.Substitutions != null && ((font.Substitutions.TryGetValue(locale, out var value) && !(value == null)) || (!ResolveChinese(locale) && font.Substitutions.TryGetValue(Locale.Default, out value) && !(value == null))))
			{
				if (tMP_FontAsset == null)
				{
					tMP_FontAsset = value;
				}
				if ((font.BaseFonts != null && font.BaseFonts.Contains(currentFont)) || font.Substitutions.ContainsValue(currentFont))
				{
					return value;
				}
			}
		}
		if (tMP_FontAsset == null && locale == Locale.ChineseSimplified && !FontWarningLogged)
		{
			FontWarningLogged = true;
			CardsModule.LogWarning("The game's Chinese font is unavailable; Chinese UI glyphs may be missing.");
		}
		return tMP_FontAsset;
	}
}
