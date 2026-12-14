using System.Collections.Generic;
using KitchenData;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// Texts of the night shop in the game's language (Chinese for both Chinese locales, Russian, German, otherwise English, like L10n),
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
		["Controller: D-pad choose · A add · X remove one · Start Ready/Skip"] = "手柄：方向键选择 · A 加入 · X 减少一张 · Start 就绪/跳过",
		["{0} (no window: counts as ready)"] = "{0}（窗口未显示，视为就绪）",
		["Finish now ({0} not ready)"] = "立即结束（{0} 人未就绪）",
		["Click again: finish for everyone"] = "再点一次：为所有人结束",
		["End the shop for everyone now with the current cart? Not ready: {0}. Click again within {1} s to confirm."] = "用当前购物车为所有人立即结束商店？未就绪：{0}。{1} 秒内再点一次确认。"
	};

	internal static readonly Dictionary<string, string> Russian = new Dictionary<string, string>
	{
		["Night blueprints"] = "Ночные чертежи",
		["Random"] = "Случайно",
		["Free purchase"] = "Свободная покупка",
		["Random: the game's random blueprints at the door every night.\nFree purchase: everyone shops in the night shop."] = "Случайно: обычные случайные чертежи у двери каждую ночь.\nСвободная покупка: все выбирают в ночном магазине.",
		["Night shop · day {0}"] = "Ночной магазин · день {0}",
		["Night shop · {0}/{1} ready"] = "Ночной магазин · готовы {0}/{1}",
		["Open the night shop"] = "Открыть ночной магазин",
		["Search blueprints…"] = "Поиск чертежей…",
		["+ Add to cart"] = "+ В корзину",
		["Cart · {0} blueprints"] = "Корзина · {0} шт.",
		["Empty cart"] = "Очистить",
		["Total price: {0}"] = "Итого: {0}",
		["Total price: {0} (random prices tonight)"] = "Итого: {0} (цены сегодня случайны)",
		["Ready {0}"] = "Готов {0}",
		["★ Ready {0}"] = "★ Готов {0}",
		["Skip {0}"] = "Пропуск {0}",
		["★ Skip {0}"] = "★ Пропуск {0}",
		["Ready: {0}"] = "Готовы: {0}",
		["Waiting for: {0}"] = "Ждём: {0}",
		["Player"] = "Игрок",
		["The letters spawn when everyone is ready. Changing the cart clears every ready."] = "Письма появятся, когда все готовы. Изменение корзины сбрасывает готовность.",
		["Your cart is empty. Click + on a blueprint, click again for more copies. Need nothing tonight? Press Skip."] = "Корзина пуста. Нажмите + на чертеже, ещё раз для копий. Ничего не нужно? Нажмите Пропуск.",
		["Adding to the cart and Ready are free. The letters arrive at the door; each blueprint is then bought at its price, as usual."] = "Корзина и готовность бесплатны. Письма придут к двери; каждый чертёж затем покупается по своей цене, как обычно.",
		["Waiting for the game's popup / card choice…"] = "Ждём окно игры / выбор карты…",
		["No blueprint can be bought tonight."] = "Сегодня нельзя купить чертежи.",
		["The cart is full ({0} at most, {1} of each)"] = "Корзина полна (макс. {0}, по {1} каждого)",
		["The host doesn't run the same version of this mod."] = "У хоста другая версия этого мода.",
		["{0} results for \"{1}\""] = "Найдено {0} по \"{1}\"",
		["The cart changed: check it and press Ready again."] = "Корзина изменилась: проверьте и снова нажмите Готов.",
		["The cart changed: check it and press Skip again."] = "Корзина изменилась: проверьте и снова нажмите Пропуск.",
		["Controller: D-pad choose · A add · X remove one · Start Ready/Skip"] = "Геймпад: D-pad выбор · A добавить · X убрать · Start Готов/Пропуск",
		["{0} (no window: counts as ready)"] = "{0} (нет окна: считается готовым)",
		["Finish now ({0} not ready)"] = "Завершить сейчас (не готовы: {0})",
		["Click again: finish for everyone"] = "Ещё раз: завершить для всех",
		["End the shop for everyone now with the current cart? Not ready: {0}. Click again within {1} s to confirm."] = "Завершить магазин для всех с текущей корзиной? Не готовы: {0}. Нажмите ещё раз в течение {1} с."
	};

	internal static readonly Dictionary<string, string> German = new Dictionary<string, string>
	{
		["Night blueprints"] = "Nacht-Baupläne",
		["Random"] = "Zufällig",
		["Free purchase"] = "Freier Kauf",
		["Random: the game's random blueprints at the door every night.\nFree purchase: everyone shops in the night shop."] = "Zufällig: jede Nacht die zufälligen Baupläne an der Tür.\nFreier Kauf: alle kaufen im Nachtladen ein.",
		["Night shop · day {0}"] = "Nachtladen · Tag {0}",
		["Night shop · {0}/{1} ready"] = "Nachtladen · {0}/{1} bereit",
		["Open the night shop"] = "Nachtladen öffnen",
		["Search blueprints…"] = "Baupläne suchen…",
		["+ Add to cart"] = "+ In den Korb",
		["Cart · {0} blueprints"] = "Korb · {0} Baupläne",
		["Empty cart"] = "Leeren",
		["Total price: {0}"] = "Gesamt: {0}",
		["Total price: {0} (random prices tonight)"] = "Gesamt: {0} (heute Zufallspreise)",
		["Ready {0}"] = "Bereit {0}",
		["★ Ready {0}"] = "★ Bereit {0}",
		["Skip {0}"] = "Passen {0}",
		["★ Skip {0}"] = "★ Passen {0}",
		["Ready: {0}"] = "Bereit: {0}",
		["Waiting for: {0}"] = "Warte auf: {0}",
		["Player"] = "Spieler",
		["The letters spawn when everyone is ready. Changing the cart clears every ready."] = "Die Briefe kommen, wenn alle bereit sind. Korb ändern hebt jedes Bereit auf.",
		["Your cart is empty. Click + on a blueprint, click again for more copies. Need nothing tonight? Press Skip."] = "Korb ist leer. + auf einem Bauplan klicken, erneut für mehr Kopien. Heute nichts nötig? Passen drücken.",
		["Adding to the cart and Ready are free. The letters arrive at the door; each blueprint is then bought at its price, as usual."] = "Korb und Bereit sind gratis. Die Briefe kommen an die Tür; jeder Bauplan wird dann wie üblich zu seinem Preis gekauft.",
		["Waiting for the game's popup / card choice…"] = "Warte auf Popup / Kartenwahl des Spiels…",
		["No blueprint can be bought tonight."] = "Heute ist kein Bauplan kaufbar.",
		["The cart is full ({0} at most, {1} of each)"] = "Korb voll (max. {0}, je {1})",
		["The host doesn't run the same version of this mod."] = "Der Host nutzt nicht dieselbe Modversion.",
		["{0} results for \"{1}\""] = "{0} Treffer für \"{1}\"",
		["The cart changed: check it and press Ready again."] = "Korb geändert: prüfen und erneut Bereit drücken.",
		["The cart changed: check it and press Skip again."] = "Korb geändert: prüfen und erneut Passen drücken.",
		["Controller: D-pad choose · A add · X remove one · Start Ready/Skip"] = "Controller: D-pad wählen · A hinzu · X eins weg · Start Bereit/Passen",
		["{0} (no window: counts as ready)"] = "{0} (kein Fenster: gilt als bereit)",
		["Finish now ({0} not ready)"] = "Jetzt beenden ({0} nicht bereit)",
		["Click again: finish for everyone"] = "Nochmal: für alle beenden",
		["End the shop for everyone now with the current cart? Not ready: {0}. Click again within {1} s to confirm."] = "Laden jetzt für alle mit dem aktuellen Korb beenden? Nicht bereit: {0}. Innerhalb von {1} s erneut klicken."
	};

	public static string T(string english)
	{
		if (L10n.IsChinese && Chinese.TryGetValue(english, out var value))
		{
			return value;
		}
		Locale locale = Localisation.CurrentLocale;
		if (locale == Locale.Russian && Russian.TryGetValue(english, out value))
		{
			return value;
		}
		if (locale == Locale.German && German.TryGetValue(english, out value))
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
