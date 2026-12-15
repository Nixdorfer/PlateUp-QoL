using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PlateUpQoL.Core.L10n;

namespace L10nTests;

/// <summary>
/// Offline checks of QoL's one text table (batch 3 WP02, user U3: zh-Hans / zh-Hant / de / en; no Russian, no Italian):
/// <list type="bullet">
/// <item>no Cyrillic character anywhere in src/ (Russian removed, Builder messages are ASCII keys);</item>
/// <item>QolLang is exactly En / ZhHans / ZhHant / De;</item>
/// <item>every row has en and zh-Hans; zh-Hant is generated and fully converted; de may be empty (reported for WP17);</item>
/// <item>QolText.Hant.g.cs is up to date: the same literal scan as tools/gen_hant.py gives the generated hash;</item>
/// <item>format placeholders agree between the languages of a row; module prefixes are present; fallbacks.</item>
/// </list>
/// </summary>
public static class Program
{
	private static int _pass;

	private static int _fail;

	private static void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_pass++;
			Console.WriteLine("PASS " + name);
		}
		else
		{
			_fail++;
			Console.WriteLine("FAIL " + name + (string.IsNullOrEmpty(detail) ? "" : " - " + detail));
		}
	}

	private static string Root()
	{
		foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
		{
			DirectoryInfo d = new DirectoryInfo(start);
			while (d != null)
			{
				if (File.Exists(Path.Combine(d.FullName, "src", "PlateUpQoL.csproj")))
				{
					return d.FullName;
				}
				d = d.Parent;
			}
		}
		throw new InvalidOperationException("repository root (src/PlateUpQoL.csproj) not found");
	}

	public static int Main()
	{
		string root = Root();
		string src = Path.Combine(root, "src");
		Languages();
		NoCyrillic(src);
		Rows();
		HantTable(src);
		Placeholders();
		Prefixes();
		Fallbacks();
		Console.WriteLine("RESULT pass=" + _pass + " fail=" + _fail);
		return _fail == 0 ? 0 : 1;
	}

	// ------------------------------------------------------------------ languages

	private static void Languages()
	{
		string[] names = Enum.GetNames(typeof(QolLang));
		Check("lang.exactly en / zh-Hans / zh-Hant / de", names.SequenceEqual(new[] { "En", "ZhHans", "ZhHant", "De" }), string.Join(",", names));
		Check("lang.Chinese variants", QolText.IsChinese(QolLang.ZhHans) && QolText.IsChinese(QolLang.ZhHant) && !QolText.IsChinese(QolLang.De) && !QolText.IsChinese(QolLang.En));
		Check("lang.Def has no Russian / Italian column", typeof(QolText).GetMethods().Where(m => m.Name == "Def").All(m => m.GetParameters().Select(p => p.Name).SequenceEqual(new[] { "key", "en", "zhHans", "de" })));
		Check("lang.old Add(…, ru, de) is gone", typeof(QolText).GetMethods().All(m => m.Name != "Add"));
	}

	// ------------------------------------------------------------------ Russian removed

	private static void NoCyrillic(string src)
	{
		Regex cyr = new Regex("[Ѐ-ӿ]");
		List<string> hits = new List<string>();
		int files = 0;
		foreach (string path in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).Where(p => !p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
		{
			string ext = Path.GetExtension(path).ToLowerInvariant();
			if (ext != ".cs" && ext != ".json" && ext != ".txt" && ext != ".csproj" && ext != ".md")
			{
				continue;
			}
			files++;
			string[] lines = File.ReadAllLines(path, Encoding.UTF8);
			for (int i = 0; i < lines.Length; i++)
			{
				if (cyr.IsMatch(lines[i]))
				{
					hits.Add(Path.GetRelativePath(src, path) + ":" + (i + 1));
				}
			}
		}
		Check("ru.no Cyrillic in src/ (" + files + " files)", files > 200 && hits.Count == 0, hits.Count + ": " + string.Join(", ", hits.Take(20)));
	}

	// ------------------------------------------------------------------ rows

	private static void Rows()
	{
		List<string> keys = QolText.Keys.ToList();
		Check("rows.count", keys.Count > 700, keys.Count.ToString());
		List<string> noEn = keys.Where(k => QolText.Cell(k, QolLang.En) == null).ToList();
		Check("rows.every key has en", noEn.Count == 0, string.Join(", ", noEn.Take(20)));
		List<string> noZh = keys.Where(k => QolText.Cell(k, QolLang.ZhHans) == null).ToList();
		Check("rows.every key has zh-Hans", noZh.Count == 0, string.Join(", ", noZh.Take(20)));
		List<string> noHant = keys.Where(k => string.IsNullOrEmpty(QolText.T(k, QolLang.ZhHant)) || QolText.T(k, QolLang.ZhHant) == k).ToList();
		Check("rows.every key has zh-Hant", noHant.Count == 0, string.Join(", ", noHant.Take(20)));
		// Converting the zh-Hant text again changes nothing: no Simplified character the table knows is left.
		List<string> half = keys.Where(k => QolText.Hant(QolText.T(k, QolLang.ZhHant)) != QolText.T(k, QolLang.ZhHant)).ToList();
		Check("rows.zh-Hant fully converted", half.Count == 0, string.Join(", ", half.Take(20).Select(k => k + "=" + QolText.T(k, QolLang.ZhHant))));
		List<string> changed = keys.Where(k => QolText.T(k, QolLang.ZhHant) != QolText.T(k, QolLang.ZhHans)).ToList();
		Check("rows.zh-Hant differs from zh-Hans where Chinese changes", changed.Count > keys.Count / 2, changed.Count + " of " + keys.Count);
		Regex latinWord = new Regex("[A-Za-z]{3,}");
		List<string> deMissing = keys.Where(k => QolText.Cell(k, QolLang.De) == null && latinWord.IsMatch(QolText.Cell(k, QolLang.En) ?? "")).ToList();
		Check("rows.every key has de (WP17)", deMissing.Count == 0, deMissing.Count + " of " + keys.Count + " - by prefix: "
			+ string.Join(", ", deMissing.GroupBy(Prefix).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())) + ": " + string.Join(", ", deMissing.Take(20)));
		// A German cell that is just the English text again is a missed translation unless the words are the same in German (names,
		// units, loan words): every such row is listed here on purpose.
		List<string> deSame = keys.Where(k => QolText.Cell(k, QolLang.De) != null && QolText.Cell(k, QolLang.De) == QolText.Cell(k, QolLang.En) && latinWord.IsMatch(QolText.Cell(k, QolLang.En)) && !SameInGerman(QolText.Cell(k, QolLang.En))).ToList();
		Check("rows.de is not a copy of en (except shared words)", deSame.Count == 0, deSame.Count + ": " + string.Join(", ", deSame.Take(30).Select(k => k + "=" + QolText.Cell(k, QolLang.En))));
		List<string> deTooLong = keys.Where(k => !k.EndsWith(".info", StringComparison.Ordinal) && QolText.Cell(k, QolLang.De) != null && QolText.Cell(k, QolLang.En).Length >= 4
			&& QolText.Cell(k, QolLang.De).Length > Math.Max(QolText.Cell(k, QolLang.En).Length * 2 + 6, 24)).ToList();
		Check("rows.de not far longer than en (UI widths)", deTooLong.Count == 0, string.Join(", ", deTooLong.Take(20).Select(k => k + "=" + QolText.Cell(k, QolLang.De))));
	}

	/// <summary>English texts that are also correct German (brand / proper names, units, symbols, words German uses unchanged).</summary>
	private static readonly HashSet<string> SharedWords = new HashSet<string>(StringComparer.Ordinal)
	{
		"PlateUp QoL", "Host", "Softcore", "System", "Normal", "Original", "Blacklist", "Whitelist", "Upgrade", "Upgrades", "Extra", "Extras",
		"Filter", "Auto", "Vanilla", "Desserts", "Franchise", "Halloween", "Mods"
	};

	private static bool SameInGerman(string en) => SharedWords.Contains(en);

	private static string Prefix(string key)
	{
		int colon = key.IndexOf(':');
		if (colon > 0)
		{
			return key.Substring(0, colon + 1);
		}
		int dot = key.IndexOf('.');
		return dot > 0 ? key.Substring(0, dot + 1) : key;
	}

	// ------------------------------------------------------------------ generated zh-Hant table

	private static readonly Regex CharLit = new Regex("'(?:[^'\\\\\\r\\n]|\\\\.)'");

	private static readonly Regex StrLit = new Regex("\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"");

	private static readonly Regex Cjk = new Regex("[㐀-鿿]");

	/// <summary>Mirror of tools/gen_hant.py scan().</summary>
	private static HashSet<string> Scan(string src)
	{
		HashSet<string> found = new HashSet<string>(StringComparer.Ordinal);
		foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
		{
			if (path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) || path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
			{
				continue;
			}
			string text = File.ReadAllText(path, Encoding.UTF8);
			foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
			{
				if (raw.Trim().StartsWith("//", StringComparison.Ordinal))
				{
					continue;
				}
				string line = CharLit.Replace(raw, "");
				foreach (Match m in StrLit.Matches(line))
				{
					string body = m.Value.Substring(1, m.Value.Length - 2);
					if (Cjk.IsMatch(body))
					{
						found.Add(body);
					}
				}
			}
		}
		return found;
	}

	private static void HantTable(string src)
	{
		HashSet<string> found = Scan(src);
		List<string> sorted = found.ToList();
		sorted.Sort(StringComparer.Ordinal);
		string hash;
		using (SHA256 sha = SHA256.Create())
		{
			hash = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", sorted))).Select(b => b.ToString("x2")));
		}
		Check("hant.generated table matches the sources (run: python tools/gen_hant.py)", hash == QolText.HantSourceHash && found.Count == QolText.HantSourceCount,
			"scan " + found.Count + " literals " + hash.Substring(0, 12) + " vs generated " + QolText.HantSourceCount + " " + QolText.HantSourceHash.Substring(0, 12));
		string undo = File.ReadAllText(Path.Combine(src, "Modules", "Cards", "Modal", "CardsUndo.cs"));
		string markZh = Regex.Match(undo, "DeliveredMarkerZh = \"([^\"]*)\"").Groups[1].Value;
		string markHant = Regex.Match(undo, "DeliveredMarkerHant = \"([^\"]*)\"").Groups[1].Value;
		Check("hant.Cards delivery marker matches what zh-Hant shows", markZh.Length > 0 && QolText.Hant(markZh) == markHant, markZh + " -> " + QolText.Hant(markZh) + " vs " + markHant);
		Check("hant.whole string", QolText.Hant("重新随机") == "重新隨機" && QolText.Hant("设施设置") == "設施設定" && QolText.Hant("开") == "開");
		Check("hant.term overrides (TW usage)", QolText.T("page.system", QolLang.ZhHant) == "系統設定" && !QolText.Keys.Any(k => QolText.T(k, QolLang.ZhHant).Contains("默認")));
		Check("hant.per character for composed texts", QolText.Hant("门 12 · 墙") == "門 12 · 牆", QolText.Hant("门 12 · 墙"));
		Check("hant.valid Traditional characters stay (game texts)", QolText.Hant("托盤 / 工作台 / 后") == "托盤 / 工作台 / 后", QolText.Hant("托盤 / 工作台 / 后"));
		Check("hant.non-Chinese unchanged", QolText.Hant("Layout editor {0}") == "Layout editor {0}" && QolText.Hant(null) == null && QolText.Hant("") == "");
		Func<QolLang> old = QolText.LangProvider;
		QolText.LangProvider = () => QolLang.ZhHant;
		bool zhHant = QolText.Zh("布局编辑") == QolText.Hant("布局编辑") && QolText.Zh("布局编辑") != "布局编辑";
		QolText.LangProvider = () => QolLang.ZhHans;
		bool zhHans = QolText.Zh("布局编辑") == "布局编辑";
		QolText.LangProvider = old;
		Check("hant.Zh() only converts in zh-Hant", zhHant && zhHans);
	}

	// ------------------------------------------------------------------ placeholders

	private static readonly Regex Placeholder = new Regex("\\{(\\d+)(?:[,:][^}]*)?\\}");

	private static string Holes(string s) => s == null ? null : string.Join(",", Placeholder.Matches(s).Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x));

	private static void Placeholders()
	{
		List<string> bad = new List<string>();
		foreach (string k in QolText.Keys)
		{
			string en = Holes(QolText.Cell(k, QolLang.En));
			foreach (QolLang lang in new[] { QolLang.ZhHans, QolLang.ZhHant, QolLang.De })
			{
				string other = Holes(QolText.Cell(k, lang));
				if (other != null && other != en)
				{
					bad.Add(k + " " + lang + " {" + other + "} vs en {" + en + "}");
				}
			}
		}
		Check("format.placeholders agree across languages", bad.Count == 0, string.Join("; ", bad.Take(20)));
	}

	// ------------------------------------------------------------------ module prefixes

	private static void Prefixes()
	{
		Dictionary<string, int> counts = new[] { QolText.BuilderPrefix, QolText.CardsPrefix, QolText.PickerPrefix, QolText.ShopPrefix, QolText.DeskPrefix }
			.ToDictionary(p => p, p => QolText.Keys.Count(k => k.StartsWith(p, StringComparison.Ordinal)));
		Check("prefix.module tables merged (fb / cm / pk / fs / desk)", counts[QolText.BuilderPrefix] > 150 && counts[QolText.CardsPrefix] > 100 && counts[QolText.PickerPrefix] > 80 && counts[QolText.ShopPrefix] > 30 && counts[QolText.DeskPrefix] > 20,
			string.Join(", ", counts.Select(kv => kv.Key + kv.Value)));
		string[] srv = QolText.Keys.Where(k => k.StartsWith(QolText.BuilderPrefix + "srv.", StringComparison.Ordinal)).ToArray();
		Check("prefix.builder host messages are ASCII keys", srv.Length >= 18 && srv.All(k => k.All(c => c < 128)), srv.Length.ToString());
		Check("prefix.builder message with argument", QolText.FIn(QolLang.ZhHans, QolText.BuilderPrefix + "srv.notEnoughCoins", 25) == "金币不足。需要：25" && QolText.FIn(QolLang.En, QolText.BuilderPrefix + "srv.notEnoughCoins", 25) == "Not enough coins. Required: 25"
			&& QolText.FIn(QolLang.De, QolText.BuilderPrefix + "srv.notEnoughCoins", 25) == "Nicht genug Münzen. Benötigt: 25");
		Check("prefix.picker rows keyed by English", QolText.T(QolText.PickerPrefix + "Free", QolLang.ZhHans) == "免费" && QolText.T(QolText.PickerPrefix + "Free", QolLang.ZhHant) == "免費" && QolText.T(QolText.PickerPrefix + "Free", QolLang.En) == "Free");
		Check("prefix.cards rows", QolText.T(QolText.CardsPrefix + "settings", QolLang.De) == "Einstellungen" && QolText.T(QolText.CardsPrefix + "settings", QolLang.ZhHant) == "設定");
	}

	// ------------------------------------------------------------------ fallbacks

	private static void Fallbacks()
	{
		QolText.Def("test.wp02.noDe", "Only English", "只有中文");
		Check("fallback.de empty → en", QolText.T("test.wp02.noDe", QolLang.De) == "Only English" && QolText.Cell("test.wp02.noDe", QolLang.De) == null);
		Check("fallback.zh-Hant from zh-Hans", QolText.T("test.wp02.noDe", QolLang.ZhHant) == QolText.Hant("只有中文"));
		Check("fallback.missing key → key", QolText.T("no.such.key", QolLang.De) == "no.such.key" && QolText.T("no.such.key", QolLang.ZhHant) == "no.such.key" && QolText.TOrNull("no.such.key", QolLang.En) == null);
		Check("fallback.search covers all four languages", QolText.AllLanguages("ui.on").SequenceEqual(new[] { "On", "开", "開", "An" }), string.Join("|", QolText.AllLanguages("ui.on")));
		Check("fallback.bad format keeps the text", QolText.FIn(QolLang.En, "test.wp02.noDe", 1) == "Only English");
	}
}
