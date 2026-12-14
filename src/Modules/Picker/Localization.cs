using System.Collections.Generic;
using KitchenData;

namespace PlateUpQoL.Picker;

/// <summary>
/// UI text in the game's current language. English is the source text and the fallback;
/// other languages are looked up by that English text. Appliance names are not translated
/// here: they come from the game's own localised data (see ApplianceRegistry.GetDisplayName).
/// </summary>
public static class L10n
{
	private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
	{
		["Dory's Appliance Picker"] = "Dory 家具选择器",
		["View Mode"] = "浏览方式",
		["Default (Categories)"] = "按分类",
		["Alphabetical"] = "按字母",
		["Dev Options"] = "开发选项",
		["Appliance Picker"] = "家具选择器",
		["Number of appliances shown per page in the picker's category lists."] = "分类列表中每页显示的家具数量。",
		["Small (10)"] = "少（10）",
		["Large (15)"] = "多（15）",
		["Whether spawned appliances arrive free, or with their real purchase cost."] = "生成的家具蓝图是免费，还是按原价购买。",
		["Free"] = "免费",
		["Original Price"] = "原价",
		["Appliance Deleter"] = "家具删除器",
		["Disabled"] = "关闭",
		["Enabled"] = "开启",
		["No Refund"] = "不退款",
		["Refund Purchase Cost"] = "退还购买费用",
		["Home = drop a 3x3 clear zone at your position. Delete = remove everything inside it."] = "Home = 在你的位置放置 3×3 清除区域。Delete = 删除区域内的所有家具。",
		["Automation"] = "自动化",
		["All"] = "全部",
		["★ Favourites"] = "★ 收藏",
		["Favourites"] = "收藏",
		["Spawn: Free"] = "生成：免费",
		["Spawn: Original Price"] = "生成：原价",
		["Search appliances…"] = "搜索家具（中文或英文名）…",
		["No preview"] = "无预览",
		["Spawned: {0} (free)"] = "已生成：{0}（免费）",
		["Spawned: {0} (price {1})"] = "已生成：{0}（原价 {1}）",
		["Failed to spawn {0}: {1}"] = "生成失败：{0} — {1}",
		["Now spawning for free"] = "已切换为免费生成",
		["Now spawning at original price"] = "已切换为原价生成",
		["Appliance list not loaded yet"] = "家具列表尚未加载",
		["{0} results for \"{1}\""] = "搜索「{1}」：{0} 个结果",
		["Showing {0} / {1} appliances"] = "显示 {0} / {1} 个家具",
		["0-9 / Symbols"] = "数字/符号",
		["Ingredients"] = "食材",
		["Kitchen"] = "厨房",
		["Dining"] = "餐厅",
		["Research"] = "研究",
		["Other Decorations"] = "其他装饰",
		["Beautify"] = "美化",
		["{0} Decor"] = "{0}装饰",
		["Showing {0} / {1} items"] = "显示 {0} / {1} 项",
		["Price: {0}"] = "价格：{0}",
		["Floor covering for a whole room."] = "铺满整个房间的地板。",
		["Wallpaper for a whole room."] = "贴满整个房间的墙纸。",
		["Free (wallpapers and floors have no price)"] = "免费（墙纸和地板没有价格）",
		["Pick it up and press interact inside a room to apply it to the whole room."] = "拿起后在室内按交互键，应用到整个房间。",
		["Asked the host to spawn {0}…"] = "已请求主机生成：{0}…",
		["Host could not spawn {0}: {1}"] = "主机无法生成 {0}：{1}",
		["Host cleared the trash zone"] = "主机已清空删除区域",
		["The host doesn't run the same version of this mod, so you can't spawn in this game."] = "主机没有安装相同版本的本 mod，无法在这局游戏中生成。",
		["Starting Loadout"] = "开局配置",
		["The host doesn't run the same version of this mod, so you can't change the starting loadout in this game."] = "主机没有安装相同版本的本 mod，无法在这局游戏中修改开局配置。",
		["(+{0} not in the current blueprint list: kept, not handed out; \u201cClear loadout\u201d removes them)"] = "（另有 {0} 张不在当前蓝图列表中：已保留，但不会发放；「清空开局配置」可删除）",
		["+ Add to start"] = "+ 添至开局",
		["Clear loadout"] = "清空开局配置",
		["Click again to clear"] = "再次点击以清空",
		["Added to the starting loadout: {0} (×{1})"] = "已添至开局：{0}（×{1}）",
		["Removed from the starting loadout: {0}"] = "已从开局配置移除：{0}",
		["Starting loadout cleared"] = "已清空开局配置",
		["The starting loadout is full ({0} blueprints at most, {1} of each)"] = "开局配置已满（最多 {0} 张，每种最多 {1} 张）",
		["Nothing here yet. Press \u201c+ Add to start\u201d on any card: every new run then starts with those blueprints, free."] = "这里还没有内容。在任意卡片上点击「+ 添至开局」，之后每次新开局都会免费获得这些蓝图。",
		["Starting loadout: {0} free blueprints for every new run"] = "开局配置：每次新开局免费获得 {0} 张蓝图",
		["Starting loadout (the host's, shared by every player): {0} free blueprints for every new run"] = "开局配置（主机的，所有玩家共享）：每次新开局免费获得 {0} 张蓝图",
		["Click a blueprint to spawn · ☆ favourite · + starting loadout · F6 / Esc to close"] = "点击蓝图生成 · ☆ 收藏 · + 添至开局 · F6 / Esc 关闭",
		["Blueprint spawned: {0}"] = "已生成蓝图：{0}",
		["Spawned: {0}"] = "已生成：{0}",
		["(at the door)"] = "（门口）",
		["(inside, the door area is full)"] = "（室内空地，门口已满）",
		["(outside, no free tile left near the door)"] = "（门外，门口和室内都已无空位）",
		["(stacked at the door, no free tile left)"] = "（叠放在门口，门口和室内都已无空位）",
		["(next to you)"] = "（你身旁）",
		["(inside)"] = "（室内）",
		["(next to another player)"] = "（其他玩家身旁）",
		["(next to {0})"] = "（{0}身旁）"
	};

	/// <summary>True when the game's interface language is Chinese (Simplified or Traditional).</summary>
	public static bool IsChinese
	{
		get
		{
			Locale locale = Localisation.CurrentLocale;
			return locale == Locale.ChineseSimplified || locale == Locale.ChineseTraditional;
		}
	}

	/// <summary>The English text in the game's current language.</summary>
	public static string T(string english)
	{
		if (IsChinese && Chinese.TryGetValue(english, out var value))
		{
			return value;
		}
		return english;
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}
}
