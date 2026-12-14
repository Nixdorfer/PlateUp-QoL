using System.Collections.Generic;

namespace PlateUpQoL.Picker;

/// <summary>
/// UI text of the starting loadout's modes (original furniture, blueprint mode), in the game's language. Same
/// mechanism as L10n (English is the key and the fallback; Chinese Simplified and Traditional use the Chinese
/// text), kept in its own table so the loadout modes stay in one place.
/// </summary>
public static class LoadoutText
{
	private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
	{
		["Original furniture: On"] = "原本家具：开",
		["Original furniture: Off"] = "原本家具：关",
		["New runs get the game's own starting furniture"] = "新开局会生成游戏原本的家具",
		["New runs start without the game's own furniture (HQ storage items and what the dish needs still arrive)"] = "新开局不再生成游戏原本的家具（总部仓库带来的物品和菜品所需的家具仍会生成）",
		["Blueprint mode: On"] = "蓝图模式：开",
		["Blueprint mode: Off"] = "蓝图模式：关",
		["{0}: arrives as a free blueprint at the door"] = "{0}：以免费蓝图送到门口",
		["{0}: placed in the restaurant, ready to use"] = "{0}：直接摆放在餐厅内",
		["Starting loadout: {0} free items for every new run"] = "开局配置：每次新开局免费获得 {0} 件",
		["Starting loadout (the host's, shared by every player): {0} free items for every new run"] = "开局配置（主机的，所有玩家共享）：每次新开局免费获得 {0} 件",
		["Placed: {0}"] = "已摆放：{0}",
		["(in the restaurant)"] = "（餐厅内）",
		["The host runs an older version of this mod without this setting, so nothing changed."] = "主机的本模组版本较旧，没有这项设置，因此没有更改。",
		["The host refused the change to the starting loadout."] = "主机拒绝了对开局配置的更改。"
	};

	public static string T(string english)
	{
		if (L10n.IsChinese && Chinese.TryGetValue(english, out var value))
		{
			return value;
		}
		return english;
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}

	/// <summary>Every English key (self-test: each has a Chinese text).</summary>
	internal static IEnumerable<string> Keys => Chinese.Keys;
}
