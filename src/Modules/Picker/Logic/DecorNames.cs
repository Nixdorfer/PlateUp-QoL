using System.Collections.Generic;

namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// Display names for wallpapers and floors. The game has no localisation for Decor objects (only the asset
/// name, e.g. "Floor - Carpet - Blue"), so English is derived from the asset name and Chinese comes from this table.
/// </summary>
public static class DecorNames
{
	private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
	{
		["Floor - Carpet - Blue"] = "蓝色地毯",
		["Floor - Carpet - Odd Beige"] = "米色地毯",
		["Floor - Carpet - Red"] = "红色地毯",
		["Floor - Herringbone"] = "人字纹木地板",
		["Floor - Herringbone Tile"] = "人字纹瓷砖",
		["Floor - Large Stone Tile"] = "大石砖",
		["Floor - Lino - Blue"] = "蓝色油毡",
		["Floor - Marble"] = "大理石",
		["Floor - Marble Dark"] = "深色大理石",
		["Floor - Planks - Smart"] = "精致木板",
		["Floor - Planks - Tattered"] = "破旧木板",
		["Floor - Posh Carpet"] = "豪华地毯",
		["Floor - Tiles - Black and White"] = "黑白格瓷砖",
		["Floor - Tiles - Cobblestone"] = "鹅卵石",
		["Floor - Tiles - Hex"] = "六边形瓷砖",
		["Floor - Tiles - Simple"] = "简约瓷砖",
		["Floor - Tiles - Slate"] = "石板砖",
		["Floor - Tiles - Terracotta"] = "陶土砖",
		["Floor - Wood - Chevrons"] = "鱼骨纹木地板",
		["Floor - Wood - Neat Planks"] = "整齐木地板",
		["Wallpaper - Basic - Beige"] = "纯色·米色",
		["Wallpaper - Basic - Blue"] = "纯色·蓝",
		["Wallpaper - Basic - Deep Red"] = "纯色·深红",
		["Wallpaper - Basic - Green"] = "纯色·绿",
		["Wallpaper - Basic - Red"] = "纯色·红",
		["Wallpaper - Basic - Yellow"] = "纯色·黄",
		["Wallpaper - CNY 1"] = "春节 1",
		["Wallpaper - CNY 2"] = "春节 2",
		["Wallpaper - CNY 3"] = "春节 3",
		["Wallpaper - Damask"] = "大马士革纹",
		["Wallpaper - Damask Blue"] = "蓝色大马士革纹",
		["Wallpaper - Hearts"] = "爱心",
		["Wallpaper - Hearts Icons"] = "爱心图案",
		["Wallpaper - KitchenTile Blue"] = "厨房瓷砖·蓝",
		["Wallpaper - KitchenTile Green"] = "厨房瓷砖·绿",
		["Wallpaper - Leaves"] = "树叶",
		["Wallpaper - Pattern - Bones"] = "骨头图案",
		["Wallpaper - Pattern - Floral"] = "花卉图案",
		["Wallpaper - Pattern - Snow"] = "雪花图案",
		["Wallpaper - Stripes - Blue"] = "条纹·蓝",
		["Wallpaper - Stripes - Green"] = "条纹·绿",
		["Wallpaper - Stripes - Orange"] = "条纹·橙",
		["Wallpaper - Stripes - Red"] = "条纹·红",
		["Wallpaper - Tiles - Blue"] = "瓷砖·蓝",
		["Wallpaper - Tiles - Red"] = "瓷砖·红",
		["Wallpaper - Trees"] = "树木",
		["Wallpaper - WoodPanelling"] = "木质护墙板",
		["Wallpaper - Turkey"] = "火鸡"
	};

	/// <summary>True when the table has a Chinese name for this asset.</summary>
	public static bool HasChinese(string assetName)
	{
		return assetName != null && Chinese.ContainsKey(assetName);
	}

	/// <summary>"Floor - Tiles - Hex" -> "Tiles - Hex"; unknown (mod) decors keep their asset name.</summary>
	public static string EnglishShort(string assetName)
	{
		string name = (assetName ?? "").Trim();
		foreach (string prefix in new string[2] { "Wallpaper - ", "Floor - " })
		{
			if (name.StartsWith(prefix))
			{
				return name.Substring(prefix.Length);
			}
		}
		return name;
	}

	/// <summary>Name without the wallpaper/floor prefix, in Chinese when <paramref name="chinese" /> is set and known.</summary>
	public static string Short(string assetName, bool chinese)
	{
		if (chinese && assetName != null && Chinese.TryGetValue(assetName, out var value))
		{
			return value;
		}
		return EnglishShort(assetName);
	}

	/// <summary>Card / tooltip name, e.g. "Wallpaper: Damask" or "墙纸：大马士革纹".</summary>
	public static string Display(string assetName, bool isFloor, bool chinese)
	{
		string kind = chinese ? (isFloor ? "地板" : "墙纸") : (isFloor ? "Floor" : "Wallpaper");
		return kind + (chinese ? "：" : ": ") + Short(assetName, chinese);
	}
}
