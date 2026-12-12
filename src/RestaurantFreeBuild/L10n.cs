using System.Collections.Generic;
using UnityEngine;

namespace RestaurantFreeBuild;

public static class L10n
{
	private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>
	{
		{ "Перезапусти игру перед перестройкой ресторана.", "Restart the game before rebuilding the restaurant." },
		{ "Стройка [F8]", "Build [F8]" },
		{ "Перестройка ресторана", "Restaurant builder" },
		{ "Хост · между днями · стены меняй по границам, пол — нажатием на клетки", "Host · between days · click edges for walls, tiles for flooring" },
		{ "Применить", "Apply" },
		{ "Сбросить набросок", "Reset draft" },
		{ "Вернуть планировку", "Undo applied layout" },
		{ "Инструменты", "Tools" },
		{ "Стена", "Wall" },
		{ "Дверь", "Door" },
		{ "Окно выдачи", "Serving hatch" },
		{ "Проход", "Passage" },
		{ "Пол зала", "Dining floor" },
		{ "Пол кухни", "Kitchen floor" },
		{ "Закрывает границу между клетками.", "Blocks the edge between tiles." },
		{ "Соединяет комнаты дверью.", "Connects rooms with a door." },
		{ "Для передачи блюд. Пройти нельзя.", "Pass dishes through. Not walkable." },
		{ "Убирает стену между клетками.", "Removes the wall between tiles." },
		{ "Нажимай на клетки: пол как в зале.", "Click tiles to use dining flooring." },
		{ "Нажимай на клетки: кухонная плитка.", "Click tiles to use kitchen flooring." },
		{ "К — кухня\nЗ — зал\nВХОД — дверь для гостей", "K — kitchen\nD — dining\nENTRY — customer entrance" },
		{ "Здесь появится схема\nтвоего ресторана", "Your restaurant layout\nwill appear here" },
		{ "ВХОД", "ENTRY" },
		{ "К", "K" },
		{ "З", "D" },
		{ "Набросок сброшен. Текущий ресторан без изменений.", "Draft reset. Your current restaurant is unchanged." },
		{ "Набросок изменён. Нажми «Применить».", "Draft updated. Click Apply to commit." },
		{ "Пол в наброске изменён. Нажми «Применить».", "Floor updated in draft. Click Apply to commit." },
		{ "Планировку меняет хост. У всех игроков должны быть этот мод одной версии и HarmonyX.", "Only the host can build. Everyone needs the same mod version and HarmonyX." },
		{ "Применяем планировку…", "Applying layout…" },
		{ "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.", "The host can build between days. Enter a restaurant and wait for it to load." },
		{ "Ожидаем ресторан…", "Waiting for a restaurant…" },
		{ "Текущая планировка · пока нет изменений", "Current layout · no pending changes" },
		{ "Зайди в ресторан между рабочими днями.", "Enter a restaurant between working days." },
		{ "Менять можно внутренние границы соседних клеток.", "Only interior edges between adjacent tiles can be edited." },
		{ "Не найден вход ресторана.", "Restaurant entrance not found." },
		{ "Комната отрезана от входа. Добавь дверь или проход.", "A room is cut off from the entrance. Add a door or passage." },
		{ "Пол меняется только внутри ресторана.", "Flooring can only be changed inside the restaurant." },
		{ "Ресторан загружается. Закрой панель и открой её снова через несколько секунд.", "The restaurant is loading. Reopen the panel in a few seconds." },
		{ "Готово! Планировка применена, комнаты пересчитаны по стенам.", "Layout applied! Rooms were re-derived from walls." },
		{ "Найдено несколько ресторанов с одинаковой схемой. Открой панель заново.", "Multiple matching restaurants found. Reopen the panel." },
		{ "Изменять ресторан может только хост.", "Only the host can modify the restaurant." },
		{ "Сетевой канал ресторана ещё не готов.", "The restaurant network channel is not ready yet." },
		{ "Не найден сетевой вид ресторана. Открой панель заново.", "Restaurant network view not found. Reopen the panel." },
		{ "Баланс ресторана ещё не готов.", "Restaurant balance is not ready yet." },
		{ "Все изменения этой ночи отменены.", "All of tonight's changes were undone." }
	};

	private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
	{
		{ "Перезапусти игру перед перестройкой ресторана.", "改建餐厅前请重启游戏。" },
		{ "Стройка [F8]", "建造 [F8]" },
		{ "Перестройка ресторана", "餐厅改建" },
		{ "Хост · между днями · стены меняй по границам, пол — нажатием на клетки", "仅房主 · 两天之间 · 点格子边缘改墙，点格子改地板" },
		{ "Хост · между рабочими днями", "仅房主 · 营业日之间" },
		{ "Применить", "应用" },
		{ "Сбросить набросок", "重置草稿" },
		{ "Вернуть планировку", "撤销已应用布局" },
		{ "Инструменты", "工具" },
		{ "Стена", "墙" },
		{ "Дверь", "门" },
		{ "Окно выдачи", "传菜口" },
		{ "Проход", "通道" },
		{ "Пол зала", "餐厅地板" },
		{ "Пол кухни", "厨房地板" },
		{ "Закрывает границу между клетками.", "封住两格之间的边。" },
		{ "Соединяет комнаты дверью.", "用门连接房间。" },
		{ "Для передачи блюд. Пройти нельзя.", "用于传递餐品，不可通行。" },
		{ "Убирает стену между клетками.", "拆除两格之间的墙。" },
		{ "Нажимай на клетки: пол как в зале.", "点击格子：铺餐厅地板。" },
		{ "Нажимай на клетки: кухонная плитка.", "点击格子：铺厨房瓷砖。" },
		{ "К — кухня\nЗ — зал\nВХОД — дверь для гостей", "厨 — 厨房\n厅 — 餐厅\n入口 — 顾客入口" },
		{ "К — кухня · З — зал · П — прочие\nНомер — комната · ВХОД — вход", "厨 — 厨房 · 厅 — 餐厅 · 其 — 其他\n数字 — 房间编号 · 入口 — 入口" },
		{ "Здесь появится схема\nтвоего ресторана", "这里将显示\n你的餐厅布局" },
		{ "ВХОД", "入口" },
		{ "К", "厨" },
		{ "З", "厅" },
		{ "П", "其" },
		{ "Набросок сброшен. Текущий ресторан без изменений.", "草稿已重置，当前餐厅未改动。" },
		{ "Набросок изменён. Нажми «Применить».", "草稿已修改，点击「应用」生效。" },
		{ "Пол в наброске изменён. Нажми «Применить».", "草稿地板已修改，点击「应用」生效。" },
		{ "Планировку меняет хост. У всех игроков должны быть этот мод одной версии и HarmonyX.", "只有房主能改建。所有玩家都需要相同版本的本 mod 和 HarmonyX。" },
		{ "Применяем планировку…", "正在应用布局…" },
		{ "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.", "房主可在两天之间改建。请进入餐厅并等待加载完成。" },
		{ "Ожидаем ресторан…", "等待餐厅加载…" },
		{ "Текущая планировка · пока нет изменений", "当前布局 · 暂无改动" },
		{ "Зайди в ресторан между рабочими днями.", "请在营业日之间进入餐厅。" },
		{ "Менять можно внутренние границы соседних клеток.", "只能修改相邻室内格子之间的边。" },
		{ "Не найден вход ресторана.", "找不到餐厅入口。" },
		{ "Комната отрезана от входа. Добавь дверь или проход.", "有房间与入口不连通，请添加门或通道。" },
		{ "Пол меняется только внутри ресторана.", "只能修改餐厅室内的地板。" },
		{ "Ресторан загружается. Закрой панель и открой её снова через несколько секунд.", "餐厅正在加载，请关闭面板，几秒后再打开。" },
		{ "Готово! Планировка применена, комнаты пересчитаны по стенам.", "完成！布局已应用，房间已按墙壁重新划分。" },
		{ "Найдено несколько ресторанов с одинаковой схемой. Открой панель заново.", "找到多个布局相同的餐厅，请重新打开面板。" },
		{ "Изменять ресторан может только хост.", "只有房主能修改餐厅。" },
		{ "Сетевой канал ресторана ещё не готов.", "餐厅网络通道尚未就绪。" },
		{ "Не найден сетевой вид ресторана. Открой панель заново.", "找不到餐厅网络视图，请重新打开面板。" },
		{ "Монеты списываются при применении. Возврат планировки тоже платный; демонтаж без возврата монет.", "点击应用时扣除金币。撤销布局也要付费；拆除不退还金币。" },
		{ "Бесплатная стройка включена.", "已开启免费建造。" },
		{ "Стоимость: ВКЛ", "建造费用：开" },
		{ "Стоимость: ВЫКЛ", "建造费用：关" },
		{ "Кнопка F8: скрыта", "F8 按钮：隐藏" },
		{ "Кнопка F8: видна", "F8 按钮：显示" },
		{ " · Комнат: ", " · 房间数：" },
		{ " · Цена: ", " · 费用：" },
		{ " · Баланс: ", " · 余额：" },
		{ " · Недостаточно монет", " · 金币不足" },
		{ "Вписать", "适应" },
		{ "Отмена", "撤销" },
		{ "Повтор", "重做" },
		{ "Проверка интерфейса пройдена.", "界面检查通过。" },
		{ "Баланс ресторана ещё не готов.", "餐厅余额尚未就绪。" },
		{ "Недостаточно монет. Нужно: ", "金币不足。需要：" },
		{ "Все изменения этой ночи отменены.", "已撤销今晚的全部改动。" },
	};

	private static readonly Dictionary<string, string> German = new Dictionary<string, string>
	{
		{ "Перезапусти игру перед перестройкой ресторана.", "Starte das Spiel neu, bevor du das Restaurant umbaust." },
		{ "Стройка [F8]", "Bauen [F8]" },
		{ "Перестройка ресторана", "Restaurant umbauen" },
		{ "Применить", "Anwenden" },
		{ "Сбросить набросок", "Entwurf verwerfen" },
		{ "Вернуть планировку", "Grundriss zurücksetzen" },
		{ "Инструменты", "Werkzeuge" },
		{ "Стена", "Wand" },
		{ "Дверь", "Tür" },
		{ "Окно выдачи", "Durchreiche" },
		{ "Проход", "Durchgang" },
		{ "Пол зала", "Speisesaal-Boden" },
		{ "Пол кухни", "Küchenboden" },
		{ "ВХОД", "EINGANG" },
		{ "К", "K" },
		{ "З", "S" },
		{ "П", "R" },
		{ "Планировку меняет хост. У всех игроков должны быть этот мод одной версии и HarmonyX.", "Alle Spieler brauchen dieselbe Version dieses Mods und HarmonyX." },
		{ "Применяем планировку…", "Grundriss wird angewendet…" },
		{ "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.", "Umbauen geht nur nachts im Restaurant. Warte, bis es geladen ist." },
		{ "Ожидаем ресторан…", "Warte auf ein Restaurant…" },
		{ "Зайди в ресторан между рабочими днями.", "Betritt ein Restaurant zwischen zwei Arbeitstagen." },
		{ "Менять можно внутренние границы соседних клеток.", "Nur Innenkanten zwischen benachbarten Feldern sind änderbar." },
		{ "Не найден вход ресторана.", "Restauranteingang nicht gefunden." },
		{ "Комната отрезана от входа. Добавь дверь или проход.", "Ein Raum ist vom Eingang abgeschnitten. Füge eine Tür oder einen Durchgang hinzu." },
		{ "Пол меняется только внутри ресторана.", "Böden lassen sich nur im Restaurant ändern." },
		{ "Ресторан загружается. Закрой панель и открой её снова через несколько секунд.", "Das Restaurant lädt noch. Versuche es in ein paar Sekunden erneut." },
		{ "Готово! Планировка применена, комнаты пересчитаны по стенам.", "Fertig! Grundriss angewendet, Räume nach den Wänden neu berechnet." },
		{ "Найдено несколько ресторанов с одинаковой схемой. Открой панель заново.", "Mehrere passende Restaurants gefunden. Versuche es erneut." },
		{ "Изменять ресторан может только хост.", "Nur der Host kann das Restaurant ändern." },
		{ "Сетевой канал ресторана ещё не готов.", "Der Netzwerkkanal des Restaurants ist noch nicht bereit." },
		{ "Не найден сетевой вид ресторана. Открой панель заново.", "Netzwerkansicht des Restaurants nicht gefunden. Versuche es erneut." },
		{ "Баланс ресторана ещё не готов.", "Der Kontostand des Restaurants ist noch nicht bereit." },
		{ "Недостаточно монет. Нужно: ", "Nicht genug Münzen. Benötigt: " },
		{ "Все изменения этой ночи отменены.", "Alle Änderungen dieser Nacht wurden rückgängig gemacht." },
		{ "Бесплатная стройка включена.", "Kostenloses Bauen ist aktiv." },
		{ "Стоимость: ВКЛ", "Kosten: AN" },
		{ "Стоимость: ВЫКЛ", "Kosten: AUS" }
	};

	public const int Russian = 0;

	public const int EnglishLanguage = 1;

	public const int ChineseLanguage = 2;

	public const int GermanLanguage = 3;

	/// <summary>Follows the game's interface language: Russian, Chinese, German, otherwise English.</summary>
	public static int Language
	{
		get
		{
			KitchenData.Locale locale = KitchenData.Localisation.CurrentLocale;
			if (locale == KitchenData.Locale.ChineseSimplified || locale == KitchenData.Locale.ChineseTraditional)
			{
				return 2;
			}
			if (locale == KitchenData.Locale.German)
			{
				return 3;
			}
			return (locale == KitchenData.Locale.Russian) ? 0 : 1;
		}
	}

	public static bool English => Language == 1;

	public static bool IsChinese => Language == 2;

	public static bool IsGerman => Language == 3;

	public static string T(string ru, string en)
	{
		if (IsGerman)
		{
			return German.TryGetValue(ru, out var de) ? de : en;
		}
		if (IsChinese)
		{
			if (!Chinese.TryGetValue(ru, out var value))
			{
				return en;
			}
			return value;
		}
		if (!English)
		{
			return ru;
		}
		return en;
	}

	public static string Translate(string text)
	{
		if (text == null)
		{
			return text;
		}
		if (text.StartsWith("Недостаточно монет. Нужно: "))
		{
			return T("Недостаточно монет. Нужно: ", "Not enough coins. Required: ") + text.Substring("Недостаточно монет. Нужно: ".Length);
		}
		if (IsGerman)
		{
			if (German.TryGetValue(text, out var de))
			{
				return de;
			}
			if (text.StartsWith("Изменения не применены: "))
			{
				return "Nicht angewendet: " + Translate(text.Substring("Изменения не применены: ".Length));
			}
			if (Texts.TryGetValue(text, out var deEn))
			{
				return deEn;
			}
			return text;
		}
		if (IsChinese)
		{
			if (Chinese.TryGetValue(text, out var zh))
			{
				return zh;
			}
			if (text.StartsWith("Изменения не применены: "))
			{
				return "未应用更改：" + Translate(text.Substring("Изменения не применены: ".Length));
			}
			if (text.StartsWith("Изменений: "))
			{
				return "改动：" + text.Substring("Изменений: ".Length).Replace(" · набросок ещё не применён", " · 草稿未应用");
			}
			if (Texts.TryGetValue(text, out var en))
			{
				return en;
			}
			return text;
		}
		if (!English)
		{
			return text;
		}
		if (Texts.TryGetValue(text, out var value))
		{
			return value;
		}
		if (text.StartsWith("Изменения не применены: "))
		{
			return "Changes were not applied: " + Translate(text.Substring("Изменения не применены: ".Length));
		}
		if (text.StartsWith("Изменений: "))
		{
			return "Changes: " + text.Substring("Изменений: ".Length).Replace(" · набросок ещё не применён", " · draft not applied");
		}
		return text;
	}
}
