using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PlateUpQoL.Picker.Logic;

public enum DetailKind
{
	Title,
	Description,
	Section,
	Tag,
	Price,
	Hint
}

/// <summary>One line of the hover card, in the same order as the game's own appliance info card.</summary>
public struct DetailRow
{
	public DetailKind Kind;

	public string Title;

	public string Body;

	public string Range;

	public bool Centre;

	public static DetailRow Of(DetailKind kind, string body)
	{
		return new DetailRow
		{
			Kind = kind,
			Body = body ?? ""
		};
	}

	public override string ToString()
	{
		return Kind + ": " + (string.IsNullOrEmpty(Title) ? "" : Title + " / ") + Body + (string.IsNullOrEmpty(Range) ? "" : " (" + Range + ")");
	}
}

/// <summary>
/// Turns hover-card rows into rich text. The game's strings carry TextMeshPro markup (sprites for processes,
/// decoration icons, &lt;nobr&gt; ...). With TextMeshPro they are kept as they are, so icons look exactly like in
/// the game; with plain Unity UI text the sprites become readable [labels] and TMP-only tags are removed.
/// </summary>
public static class RichText
{
	private static readonly Regex SpriteTag = new Regex("<sprite[^>]*?name=\"?([^\" >]+)\"?[^>]*>", RegexOptions.IgnoreCase);

	private static readonly Regex TmpOnlyTag = new Regex("</?(nobr|align|voffset|mspace|cspace|line-height|font|style|indent|margin|mark|sprite|link|pos|space|width|rotate|lowercase|uppercase|smallcaps|allcaps|sup|sub|u|s|alpha|noparse|page|br)\\b[^>]*>", RegexOptions.IgnoreCase);

	private static readonly (string key, string en, string zh, string de)[] SpriteLabels = new(string, string, string, string)[]
	{
		("waitforfood", "Waiting", "等餐", "Warten"),
		("cook", "Cook", "烹饪", "Kochen"),
		("chop", "Chop", "切", "Schneiden"),
		("knead", "Knead", "揉", "Kneten"),
		("clean", "Clean", "清洗", "Reinigen"),
		("wash", "Clean", "清洗", "Reinigen"),
		("range", "Range", "范围", "Reichweite"),
		("thinking", "Thinking", "思考", "Überlegen"),
		("deliver", "Delivery", "上菜", "Servieren"),
		("service", "Service", "服务", "Service"),
		("money", "Coins", "金币", "Münzen"),
		("coin", "Coins", "金币", "Münzen"),
		("enchant", "Enchant", "附魔", "Verzaubern"),
		("copy", "Copy", "复制", "Kopieren"),
		("manual", "Manual", "手动", "Manuell"),
		("split", "Split", "分份", "Teilen"),
		("upgrad", "Upgradable", "可升级", "Aufrüstbar"),
		("exclusive", "Exclusive", "独家美味", "Exklusiv"),
		("affordable", "Affordable", "实惠", "Günstig"),
		("cosy", "Charming", "魅力", "Charmant"),
		("charming", "Charming", "魅力", "Charmant"),
		("formal", "Formal", "庄重", "Formell"),
		("refined", "Refined", "雅致", "Edel"),
		("speed", "Speed", "速度", "Tempo"),
		("patience", "Patience", "耐心", "Geduld")
	};

	/// <summary>Maps a Simplified Chinese label to the current Chinese variant (runtime: QolText.Zh; identity offline).</summary>
	public static Func<string, string> Zh = s => s;

	private static TextLang Of(bool chinese) => chinese ? TextLang.Zh : TextLang.En;

	/// <summary>Readable label for a TMP sprite name (falls back to the sprite name itself).</summary>
	public static string SpriteLabel(string spriteName, bool chinese) => SpriteLabel(spriteName, Of(chinese));

	public static string SpriteLabel(string spriteName, TextLang lang)
	{
		string lower = (spriteName ?? "").ToLowerInvariant();
		foreach (var (key, en, zh, de) in SpriteLabels)
		{
			if (lower.Contains(key))
			{
				return lang == TextLang.Zh ? Zh(zh) : lang == TextLang.De ? de : en;
			}
		}
		return spriteName ?? "";
	}

	/// <summary>Plain Unity UI version of a TextMeshPro string.</summary>
	public static string ToUiText(string tmp, bool chinese) => ToUiText(tmp, Of(chinese));

	public static string ToUiText(string tmp, TextLang lang)
	{
		if (string.IsNullOrEmpty(tmp))
		{
			return "";
		}
		string text = SpriteTag.Replace(tmp, (Match m) => "[" + SpriteLabel(m.Groups[1].Value, lang) + "]");
		return TmpOnlyTag.Replace(text, "").Trim();
	}

	/// <summary>Text without any markup at all (used by the self-test and for logging).</summary>
	public static string Plain(string tmp, bool chinese) => Plain(tmp, Of(chinese));

	public static string Plain(string tmp, TextLang lang)
	{
		return Regex.Replace(ToUiText(tmp, lang), "</?(b|i|color|size|material|quad)\\b[^>]*>", "", RegexOptions.IgnoreCase);
	}

	/// <summary>Rich text for the hover card. Sizes are absolute so both TextMeshPro and Unity UI read them the same way.</summary>
	public static string Compose(IList<DetailRow> rows, bool textMeshPro, bool chinese) => Compose(rows, textMeshPro, Of(chinese));

	public static string Compose(IList<DetailRow> rows, bool textMeshPro, TextLang lang)
	{
		StringBuilder sb = new StringBuilder();
		bool tagsOpen = false;
		foreach (DetailRow row in rows)
		{
			string body = textMeshPro ? (row.Body ?? "") : ToUiText(row.Body, lang);
			if (row.Kind != DetailKind.Tag)
			{
				tagsOpen = false;
			}
			switch (row.Kind)
			{
			case DetailKind.Title:
				sb.Append("<size=22><b>").Append(body).Append("</b></size>\n");
				break;
			case DetailKind.Description:
				if (body.Length > 0)
				{
					sb.Append("<color=#D8D8E8>").Append(body).Append("</color>\n");
				}
				break;
			case DetailKind.Section:
			{
				string title = textMeshPro ? (row.Title ?? "") : ToUiText(row.Title, lang);
				string range = textMeshPro ? (row.Range ?? "") : ToUiText(row.Range, lang);
				sb.Append("<size=6>\n</size>");
				sb.Append("<b><color=#FFD166>").Append(title).Append("</color></b>");
				if (range.Length > 0)
				{
					sb.Append("   <size=13><color=#A9AEC4>").Append(range).Append("</color></size>");
				}
				sb.Append('\n');
				if (body.Length > 0)
				{
					if (row.Centre && textMeshPro)
					{
						sb.Append("<align=center>").Append(body).Append("</align>\n");
					}
					else
					{
						sb.Append(body).Append('\n');
					}
				}
				break;
			}
			case DetailKind.Tag:
				if (!tagsOpen)
				{
					sb.Append("<size=6>\n</size>");
					tagsOpen = true;
				}
				sb.Append("<color=#9BE07A>• ").Append(body).Append("</color>\n");
				break;
			case DetailKind.Price:
				sb.Append("<size=6>\n</size>");
				sb.Append("<b><color=#FFB347>").Append(body).Append("</color></b>\n");
				break;
			case DetailKind.Hint:
				sb.Append("<size=6>\n</size>");
				sb.Append("<i><color=#A9AEC4>").Append(body).Append("</color></i>\n");
				break;
			}
		}
		return sb.ToString().TrimEnd('\n');
	}
}
