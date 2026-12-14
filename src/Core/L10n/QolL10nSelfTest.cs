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
using PlateUpQoL.Picker.FreeBuy;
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
/// Writes PASS / FAIL / INFO lines and "SELFTEST DONE" to result.txt.
/// </summary>
internal sealed class QolL10nSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-l10n-selftest";

	internal const string QuitArgument = "--qol-l10n-selftest-quit";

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
				Check("hant.texts-traditional", wall == "牆" && cards == "設定" && f1 == "系統設定" && CMText.Choose("x", "门") == "門", "wall=" + wall + " cards=" + cards + " f1=" + f1);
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
	}

	private static string Tag(QolLang lang) => lang switch
	{
		QolLang.ZhHans => "zh-Hans",
		QolLang.ZhHant => "zh-Hant",
		QolLang.De => "de",
		_ => "en"
	};
}
