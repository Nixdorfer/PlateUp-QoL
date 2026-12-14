using System.Collections.Generic;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// Texts of the night shop in the game's language (Chinese for both Chinese locales, otherwise English, like L10n),
/// kept apart from L10n so the feature stays in its own files. Falls back to L10n for shared texts.
/// </summary>
public static class FreeBuyText
{
	internal static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
	{
		["Night blueprints"] = "夜间蓝图",
		["Random"] = "随机刷新",
		["Free purchase"] = "自由购买",
		["Random: the game's random blueprints at the door every night.\nFree purchase: everyone shops in the night shop."] = "随机刷新：每晚照常在门口随机刷新蓝图。\n自由购买：每晚由所有玩家在夜间商店中挑选。",
		["Night shop · day {0}"] = "夜间商店 · 第 {0} 天",
		["Night shop · {0}/{1} ready"] = "夜间商店 · {0}/{1} 就绪",
		["Open the night shop"] = "打开夜间商店",
		["Search blueprints…"] = "搜索蓝图（中文或英文名）…",
		["+ Add to cart"] = "+ 加入购物车",
		["Cart · {0} blueprints"] = "购物车 · {0} 张蓝图",
		["Empty cart"] = "清空",
		["Total price: {0}"] = "总价：{0}",
		["Total price: {0} (random prices tonight)"] = "总价：{0}（今晚价格随机）",
		["Ready {0}"] = "就绪 {0}",
		["★ Ready {0}"] = "★ 已就绪 {0}",
		["Skip {0}"] = "跳过 {0}",
		["★ Skip {0}"] = "★ 已跳过 {0}",
		["Ready: {0}"] = "已就绪：{0}",
		["Waiting for: {0}"] = "等待：{0}",
		["Player"] = "玩家",
		["Cancel"] = "取消",
		["The letters spawn when everyone is ready. Changing the cart clears every ready."] = "所有人就绪后生成蓝图信件。\n修改购物车会取消所有人的就绪。",
		["Your cart is empty. Click + on a blueprint, click again for more copies. Need nothing tonight? Press Skip."] = "购物车是空的。\n点击蓝图的 + 加入，再点可多买几张。\n今晚不需要蓝图？直接点「跳过」。",
		["Adding to the cart and Ready are free. The letters arrive at the door; each blueprint is then bought at its price, as usual."] = "加入购物车和就绪都是免费的。蓝图信件会出现在门口，之后照常按价格购买每张蓝图。",
		["Waiting for the game's popup / card choice…"] = "请先完成游戏的弹窗 / 卡牌选择…",
		["No blueprint can be bought tonight."] = "今晚没有可以购买的蓝图。",
		["The cart is full ({0} at most, {1} of each)"] = "购物车已满（最多 {0} 张，每种最多 {1} 张）",
		["The host doesn't run the same version of this mod."] = "主机没有运行相同版本的本模组。",
		["{0} results for \"{1}\""] = "搜索「{1}」：{0} 个结果",
		["The cart changed: check it and press Ready again."] = "购物车有变动：请确认后再次点击就绪。",
		["The cart changed: check it and press Skip again."] = "购物车有变动：请确认后再次点击跳过。",
		["Controller: D-pad choose · A add · X remove one · Start Ready/Skip · B close"] = "手柄：方向键选择 · A 加入 · X 减少一张 · Start 就绪/跳过 · B 关闭"
	};

	public static string T(string english)
	{
		if (L10n.IsChinese && Chinese.TryGetValue(english, out var value))
		{
			return value;
		}
		return L10n.T(english);
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}
}
