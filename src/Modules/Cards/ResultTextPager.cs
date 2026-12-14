using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KitchenCardsManager;

internal static class ResultTextPager
{
	internal static List<string> CreatePages(string text, int columns = 36, int linesPerPage = 6)
	{
		if (columns < 2)
		{
			throw new ArgumentOutOfRangeException("columns");
		}
		if (linesPerPage < 1)
		{
			throw new ArgumentOutOfRangeException("linesPerPage");
		}
		string text2 = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");
		List<string> list = new List<string>();
		string[] array = text2.Split('\n');
		foreach (string str in array)
		{
			List<string> list2 = new List<string>();
			TextElementEnumerator textElementEnumerator = StringInfo.GetTextElementEnumerator(str);
			while (textElementEnumerator.MoveNext())
			{
				list2.Add(textElementEnumerator.GetTextElement());
			}
			if (list2.Count == 0)
			{
				list.Add(string.Empty);
				continue;
			}
			int num = 0;
			while (num < list2.Count)
			{
				int j = num;
				int num2 = 0;
				int num3 = -1;
				for (; j < list2.Count; j++)
				{
					int num4 = Width(list2[j]);
					if (num2 + num4 > columns && j > num)
					{
						break;
					}
					num2 += num4;
					if (string.IsNullOrWhiteSpace(list2[j]))
					{
						num3 = j + 1;
					}
				}
				if (j < list2.Count && num3 > num)
				{
					j = num3;
				}
				StringBuilder stringBuilder = new StringBuilder();
				for (int k = num; k < j; k++)
				{
					stringBuilder.Append(list2[k]);
				}
				list.Add(stringBuilder.ToString());
				num = j;
			}
		}
		List<string> list3 = new List<string>();
		for (int l = 0; l < list.Count; l += linesPerPage)
		{
			list3.Add(string.Join("\n", list.GetRange(l, Math.Min(linesPerPage, list.Count - l))));
		}
		return list3;
	}

	internal static bool NeedsDetails(string text)
	{
		if (!string.IsNullOrEmpty(text))
		{
			if (text.Length <= 160)
			{
				return text.IndexOfAny(new char[2] { '\r', '\n' }) >= 0;
			}
			return true;
		}
		return false;
	}

	internal static string FirstLine(string text)
	{
		string text2 = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
		int num = text2.IndexOf('\n');
		if (num >= 0)
		{
			text2 = text2.Substring(0, num);
		}
		if (text2.Length <= 160)
		{
			return text2;
		}
		int num2 = 160;
		if (char.IsHighSurrogate(text2[num2 - 1]))
		{
			num2--;
		}
		return text2.Substring(0, num2) + "…";
	}

	private static int Width(string element)
	{
		if (((element.Length > 1 && char.IsSurrogatePair(element, 0)) ? char.ConvertToUtf32(element, 0) : element[0]) < 4352)
		{
			return 1;
		}
		return 2;
	}
}
