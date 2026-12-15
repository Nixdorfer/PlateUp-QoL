using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Kitchen;
using KitchenData;
using PlateUpQoL.Builder;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Cards;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Picker.FreeBuy;
using PlateUpQoL.Picker.Logic;
using UnityEngine;
using UnityEngine.UI;
using PickerL10n = PlateUpQoL.Picker.L10n;

namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP02 in-game self-test (title screen, no save): <c>--qol-l10n-selftest [--qol-l10n-selftest-quit]
/// [--qol-l10n-selftest-out=DIR]</c>. Switches the game locale like the options menu does and checks that the one resolver
/// (<see cref="QolLocale"/>) and every module's texts follow it — zh-Hans / zh-Hant (generated) / de / en, Russian and the other game
/// languages fall back to English (user U3) —, that Builder's host messages are ASCII keys, that the uGUI font list puts Traditional
/// glyphs first in zh-Hant, and renders F1 offscreen in each of the four languages (l10n-f1-&lt;lang&gt;.png). Restores the locale.
/// With <c>--qol-l10n-selftest-full</c> (batch 3 WP17) it also runs <see cref="Full"/>.
/// Writes PASS / FAIL / INFO lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class QolL10nSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-l10n-selftest";

	internal const string QuitArgument = "--qol-l10n-selftest-quit";

	/// <summary>WP17 (batch 3): also run the full-translation checks (<see cref="Full"/>): German everywhere, every F1 section in four languages.</summary>
	internal const string FullArgument = "--qol-l10n-selftest-full";

	private static readonly string OutDir = ArgValue("--qol-l10n-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-b3-wp02/result";

	private static bool _armed;

	private static bool _finished;

	private static float _nextTick;

	private static QolL10nSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private static void Log(object m) => Debug.Log("[QoL/L10n] " + m);

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any(a => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string ArgValue(string prefix)
	{
		try
		{
			string arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
			return arg?.Substring(prefix.Length + 1);
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
		Log("l10n self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		GameObject go = new GameObject("QoL l10n self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<QolL10nSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Write(string line)
	{
		Log("[selftest] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception ex)
		{
			Log("self-test log failed: " + ex.Message);
		}
	}

	private void Info(string text) => Write("INFO " + text);

	private void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_passed++;
		}
		else
		{
			_failed++;
		}
		Write((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" - " + detail)));
	}

	private IEnumerator Start()
	{
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		Log("SELFTEST START");
		Write("QoL l10n self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		yield return new WaitForSecondsRealtime(2f);
		Locale previous = Localisation.CurrentLocale;
		Info("game locale at start: " + previous);
		IEnumerator body = Run();
		while (true)
		{
			object current;
			try
			{
				if (!body.MoveNext())
				{
					break;
				}
				current = body.Current;
			}
			catch (Exception ex)
			{
				Check("selftest.exception", false, ex.ToString());
				break;
			}
			yield return current;
		}
		Localisation.CurrentLocale = previous;
		yield return null;
		yield return null;
		Check("restore.locale", Localisation.CurrentLocale == previous && QolText.Current == QolLocale.From(previous), Localisation.CurrentLocale + " / " + QolText.Current);
		try
		{
			if (QolUiHost.Settings != null && QolUiHost.Settings.IsOpen)
			{
				QolUiHost.Settings.Close();
			}
		}
		catch (Exception ex)
		{
			Info("close F1 failed: " + ex.Message);
		}
		Write("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	// ---------------------------------------------------------------- checks

	private static readonly (Locale Locale, QolLang Lang)[] Cases = new (Locale, QolLang)[7]
	{
		(Locale.English, QolLang.En),
		(Locale.ChineseSimplified, QolLang.ZhHans),
		(Locale.ChineseTraditional, QolLang.ZhHant),
		(Locale.German, QolLang.De),
		(Locale.Russian, QolLang.En),
		(Locale.French, QolLang.En),
		(Locale.Japanese, QolLang.En)
	};

	/// <summary>Expected "Wall" (Builder fb:tool.wall) per language: the zh-Hant text is the generated one.</summary>
	private static readonly Dictionary<QolLang, string> Wall = new Dictionary<QolLang, string>
	{
		[QolLang.En] = "Wall",
		[QolLang.ZhHans] = "墙",
		[QolLang.ZhHant] = "牆",
		[QolLang.De] = "Wand"
	};

	private IEnumerator Run()
	{
		// ---------------------------------------------------------------- table (Mono runtime)
		List<string> keys = QolText.Keys.ToList();
		List<string> cyrillic = keys.Where(k => QolText.AllLanguages(k).Any(t => t.Any(c => c >= '\u0400' && c <= '\u04FF'))).ToList();
		Check("table.no-russian", keys.Count > 700 && cyrillic.Count == 0, keys.Count + " rows; cyrillic: " + string.Join(", ", cyrillic.Take(10)));
		Check("table.languages", Enum.GetNames(typeof(QolLang)).SequenceEqual(new[] { "En", "ZhHans", "ZhHant", "De" }), string.Join(",", Enum.GetNames(typeof(QolLang))));
		List<string> half = keys.Where(k => QolText.Hant(QolText.T(k, QolLang.ZhHant)) != QolText.T(k, QolLang.ZhHant)).ToList();
		Check("table.zh-hant-generated", QolText.HantSourceCount > 500 && half.Count == 0, QolText.HantSourceCount + " literals; half-converted: " + string.Join(", ", half.Take(10)));

		// ---------------------------------------------------------------- every module follows the game locale
		foreach ((Locale locale, QolLang lang) in Cases)
		{
			Localisation.CurrentLocale = locale;
			yield return null;
			yield return null;
			bool chinese = QolText.IsChinese(lang);
			string tag = locale.ToString();
			Check("resolve." + tag, QolLocale.Current == lang && QolText.Current == lang && Builder.L10n.Language == lang && PointerL10n.Current == lang && PickerL10n.IsChinese == chinese && CMText.IsChinese == chinese,
				"core=" + QolLocale.Current + " builder=" + Builder.L10n.Language + " pointer=" + PointerL10n.Current + " pickerZh=" + PickerL10n.IsChinese + " cardsZh=" + CMText.IsChinese);
			string wall = UiText.Get("tool.wall");
			string free = PickerL10n.T("Free");
			string cards = CMText.Get("settings");
			string shop = FreeBuyText.T("Night blueprints");
			string desk = QolText.T(QolText.DeskPrefix + "Upgrade");
			string f1 = QolText.T("page.system");
			Check("texts." + tag, wall == Wall[lang] && free == QolText.T(QolText.PickerPrefix + "Free", lang) && cards == QolText.T(QolText.CardsPrefix + "settings", lang)
				&& shop == QolText.T(QolText.ShopPrefix + "Night blueprints", lang) && desk == QolText.T(QolText.DeskPrefix + "Upgrade", lang) && f1 == QolText.T("page.system", lang)
				&& (lang == QolLang.En) == (free == "Free"),
				"wall=" + wall + " free=" + free + " cards=" + cards + " shop=" + shop + " desk=" + desk + " f1=" + f1);
			string message = UiText.Message(UiText.Msg("srv.notApplied", UiText.Msg("srv.notEnoughCoins", 25)));
			string expected = QolText.FIn(lang, QolText.BuilderPrefix + "srv.notApplied", QolText.FIn(lang, QolText.BuilderPrefix + "srv.notEnoughCoins", "25"));
			Check("host-message." + tag, message == expected && message.Contains("25") && UiText.Message("srv.hostOnly") == QolText.T(QolText.BuilderPrefix + "srv.hostOnly", lang), message);
			string toggle = PointerL10n.Toggle("walk", true, lang);
			Check("punctuation." + tag, toggle.Contains(chinese ? "：" : ": "), toggle);
			if (lang == QolLang.ZhHant)
			{
				Check("hant.texts-traditional", wall == "牆" && cards == "設定" && f1 == "系統設定" && CMText.Choose("x", "门", "y") == "門", "wall=" + wall + " cards=" + cards + " f1=" + f1);
				string first = QolLocale.OsFontNames().FirstOrDefault();
				string[] uiFont = QolUi.Font != null ? QolUi.Font.fontNames : new string[0];
				Check("hant.font-traditional-first", first == "Microsoft JhengHei UI" && uiFont.FirstOrDefault() == "Microsoft JhengHei UI", first + " / " + string.Join(",", uiFont.Take(2)));
			}
			if (lang == QolLang.ZhHans)
			{
				string[] uiFont = QolUi.Font != null ? QolUi.Font.fontNames : new string[0];
				Check("hans.font-simplified-first", uiFont.FirstOrDefault() == "Microsoft YaHei UI", string.Join(",", uiFont.Take(2)));
			}
		}

		// ---------------------------------------------------------------- F1 in each language (offscreen screenshots)
		SettingsSheet sheet = QolUiHost.Settings;
		if (sheet == null)
		{
			Check("f1.sheet", false, "no settings sheet");
			yield break;
		}
		foreach ((Locale locale, QolLang lang) in Cases.Take(4))
		{
			Localisation.CurrentLocale = locale;
			yield return null;
			if (!sheet.IsOpen)
			{
				sheet.Open();
			}
			yield return null;
			sheet.Select("system/modules");
			yield return null;
			yield return null;
			string tabLabel = sheet.SideButtons.TryGetValue("system", out Button head) ? head.GetComponentInChildren<Text>()?.text : null;
			string tag = Tag(lang);
			Check("f1.sidebar." + tag, tabLabel != null && tabLabel.Contains(QolText.T("page.system", lang)), "label=" + tabLabel + " expected=" + QolText.T("page.system", lang));
			Canvas canvas = sheet.WindowCanvas;
			string path = Path.Combine(OutDir, "l10n-f1-" + tag + ".png");
			float ink = canvas != null ? HotkeySelfTest.Render(canvas, path) : 0f;
			Check("f1.screenshot." + tag, File.Exists(path) && ink > 0.01f, path + " ink=" + ink.ToString("0.000", CultureInfo.InvariantCulture));
		}
		sheet.Close();
		yield return null;
		if (HasArgument(FullArgument))
		{
			IEnumerator full = Full(sheet);
			while (full.MoveNext())
			{
				yield return full.Current;
			}
		}
	}

	// ---------------------------------------------------------------- WP17: every text translated, every F1 section in four languages

	/// <summary>
	/// WP17 checks (title screen, no save), only with <see cref="FullArgument"/>:
	/// <list type="bullet">
	/// <item>full.table.*: on Mono every row has its own German (shared words such as "Host" excepted) and no row lacks zh-Hans;</item>
	/// <item>full.cards.*: the Cards inline texts (CMText.Choose, now with German) and host messages (three-part Bilingual) per language;</item>
	/// <item>full.picker.*: decor names / sprite labels / series in German and zh-Hant;</item>
	/// <item>full.f1.*: every F1 section opened in en / zh-Hans / zh-Hant / de: row labels are that language's text, no text of the
	/// window is cut off at its smallest best-fit size, one offscreen PNG per tab and language (l10n-full-&lt;lang&gt;-&lt;tab&gt;.png).</item>
	/// </list>
	/// </summary>
	private IEnumerator Full(SettingsSheet sheet)
	{
		// ---------------------------------------------------------------- table
		List<string> keys = QolText.Keys.ToList();
		HashSet<string> shared = new HashSet<string>(StringComparer.Ordinal) { "PlateUp QoL", "Host", "Softcore", "System", "Normal", "Original", "Blacklist", "Whitelist", "Upgrade", "Upgrades", "Extra", "Extras", "Filter", "Auto", "Vanilla", "Desserts", "Franchise", "Halloween", "Mods" };
		List<string> noDe = keys.Where(k => QolText.Cell(k, QolLang.De) == null && (QolText.Cell(k, QolLang.En) ?? "").Count(char.IsLetter) >= 3).ToList();
		List<string> copyDe = keys.Where(k => QolText.Cell(k, QolLang.De) != null && QolText.Cell(k, QolLang.De) == QolText.Cell(k, QolLang.En) && QolText.Cell(k, QolLang.En).Count(char.IsLetter) >= 3 && !shared.Contains(QolText.Cell(k, QolLang.En))).ToList();
		Check("full.table.german-everywhere", keys.Count > 900 && noDe.Count == 0 && copyDe.Count == 0, keys.Count + " rows; no de: " + string.Join(", ", noDe.Take(10)) + "; de = en: " + string.Join(", ", copyDe.Take(10)));
		Check("full.table.zh-hans-everywhere", keys.All(k => QolText.Cell(k, QolLang.ZhHans) != null && QolText.Cell(k, QolLang.ZhHant) != null), string.Join(", ", keys.Where(k => QolText.Cell(k, QolLang.ZhHans) == null).Take(10)));

		// ---------------------------------------------------------------- Cards inline texts + host messages, Picker tables
		string marked;
		using (CMText.CaptureBoth())
		{
			marked = CMText.Choose("Removed ", "已移除：", "Entfernt: ") + "Burgers";
		}
		Dictionary<QolLang, (string choose, string host, string decor, string sprite)> expected = new Dictionary<QolLang, (string, string, string, string)>
		{
			[QolLang.En] = ("Unknown card", "Removed Burgers", "Wallpaper: Damask", "Cook"),
			[QolLang.ZhHans] = ("未知卡片", "已移除：Burgers", "墙纸：大马士革纹", "烹饪"),
			[QolLang.ZhHant] = (QolText.Hant("未知卡片"), QolText.Hant("已移除：Burgers"), QolText.Hant("墙纸：大马士革纹"), QolText.Hant("烹饪")),
			[QolLang.De] = ("Unbekannte Karte", "Entfernt: Burgers", "Tapete: Damast", "Kochen")
		};
		foreach ((Locale locale, QolLang lang) in Cases.Take(4))
		{
			Localisation.CurrentLocale = locale;
			yield return null;
			yield return null;
			string tag = Tag(lang);
			string choose = CMText.Choose("Unknown card", "未知卡片", "Unbekannte Karte");
			string host = CMText.Resolve(marked);
			Check("full.cards." + tag, choose == expected[lang].choose && host == expected[lang].host && CMText.Get("settings") == QolText.T(QolText.CardsPrefix + "settings", lang),
				"choose=" + choose + " host=" + host + " settings=" + CMText.Get("settings"));
			string decor = DecorNames.Display("Wallpaper - Damask", isFloor: false, PickerL10n.Lang);
			decor = PickerL10n.IsChinese ? PickerL10n.Zh(decor) : decor;
			string sprite = RichText.SpriteLabel("cook", PickerL10n.Lang);
			string series = PlateUpQoL.Picker.PickerCategories.SeriesName("Formal");
			Check("full.picker." + tag, decor == expected[lang].decor && sprite == expected[lang].sprite && !string.IsNullOrWhiteSpace(series) && (!QolText.IsChinese(lang) || series != "Formal"),
				"decor=" + decor + " sprite=" + sprite + " series=" + series);
		}

		// ---------------------------------------------------------------- F1: every section in every language
		Dictionary<string, string> firstOfTab = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string page in sheet.PageIds)
		{
			string tab = SettingsLayout.TabOf(page);
			if (!firstOfTab.ContainsKey(tab))
			{
				firstOfTab[tab] = page;
			}
		}
		foreach ((Locale locale, QolLang lang) in Cases.Take(4))
		{
			string tag = Tag(lang);
			if (sheet.IsOpen)
			{
				sheet.Close();
			}
			Localisation.CurrentLocale = locale;
			yield return null;
			sheet.Rebuild();
			sheet.Open();
			yield return null;
			yield return null;
			List<string> cut = new List<string>();
			List<string> wrongLabel = new List<string>();
			int sections = 0;
			int texts = 0;
			foreach (string page in sheet.PageIds.ToList())
			{
				sheet.Select(page);
				yield return null;
				Canvas.ForceUpdateCanvases();
				sections++;
				Canvas canvas = sheet.WindowCanvas;
				if (canvas == null)
				{
					continue;
				}
				foreach (Text text in canvas.GetComponentsInChildren<Text>(includeInactive: false))
				{
					texts++;
					if (!Fits(text))
					{
						cut.Add(page + ":" + text.name + "=" + text.text.Replace("\n", " "));
					}
				}
				foreach (Transform row in canvas.GetComponentsInChildren<Transform>(includeInactive: false).Where(r => r.name.StartsWith("Row.", StringComparison.Ordinal)))
				{
					string key = row.name.Substring(4);
					Text label = row.Find("Label")?.GetComponent<Text>();
					string want = QolText.T("set." + key, lang);
					if (label == null || !label.text.EndsWith(want, StringComparison.Ordinal))
					{
						wrongLabel.Add(page + ":" + key + "=" + (label?.text ?? "null"));
					}
				}
				if (firstOfTab.TryGetValue(SettingsLayout.TabOf(page), out string first) && first == page)
				{
					string path = Path.Combine(OutDir, "l10n-full-" + tag + "-" + SettingsLayout.TabOf(page) + ".png");
					float ink = HotkeySelfTest.Render(canvas, path);
					if (!File.Exists(path) || ink <= 0.01f)
					{
						cut.Add(page + ": screenshot failed ink=" + ink.ToString("0.000", CultureInfo.InvariantCulture));
					}
				}
			}
			Check("full.f1.sections." + tag, sections == SettingsLayout.Sections.Length, sections + " of " + SettingsLayout.Sections.Length);
			Check("full.f1.labels-translated." + tag, wrongLabel.Count == 0, wrongLabel.Count + ": " + string.Join(" | ", wrongLabel.Take(10)));
			Check("full.f1.nothing-cut." + tag, texts > 200 && cut.Count == 0, texts + " texts; " + cut.Count + ": " + string.Join(" | ", cut.Take(10)));
		}
		sheet.Close();
		yield return null;
	}

	/// <summary>True when a uGUI text shows all of its characters at its smallest best-fit size (wrapping inside its rect).</summary>
	private static bool Fits(Text text)
	{
		if (text == null || string.IsNullOrEmpty(text.text) || text.font == null)
		{
			return true;
		}
		Vector2 size = text.rectTransform.rect.size;
		if (size.x <= 1f || size.y <= 1f)
		{
			return true;
		}
		TextGenerationSettings s = text.GetGenerationSettings(size);
		s.resizeTextForBestFit = false;
		s.fontSize = text.resizeTextForBestFit ? text.resizeTextMinSize : text.fontSize;
		s.verticalOverflow = VerticalWrapMode.Overflow;
		float scale = s.scaleFactor > 0f ? s.scaleFactor : 1f;
		float height = new TextGenerator().GetPreferredHeight(text.text, s) / scale;
		if (s.horizontalOverflow == HorizontalWrapMode.Overflow)
		{
			float width = new TextGenerator().GetPreferredWidth(text.text, s) / scale;
			return width <= size.x + 1f && height <= size.y + 1f;
		}
		return height <= size.y + 1f;
	}

	private static string Tag(QolLang lang) => lang switch
	{
		QolLang.ZhHans => "zh-Hans",
		QolLang.ZhHant => "zh-Hant",
		QolLang.De => "de",
		_ => "en"
	};
}
