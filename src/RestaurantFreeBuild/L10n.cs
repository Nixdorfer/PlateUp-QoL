using System;
using System.Collections.Generic;

namespace RestaurantFreeBuild;

/// <summary>
/// Host / validation messages that are produced as Russian source text (the original mod's
/// convention) and translated on the receiving player. Every row has en, de and zh (checked by the
/// self-test); the key itself is the Russian text. Editor UI texts live in <see cref="UiText"/>.
/// </summary>
public static class L10n
{
	// Russian source → { en, de, zh }
	private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
	{
		{ "Перезапусти игру перед перестройкой ресторана.", new[] { "Restart the game before rebuilding the restaurant.", "Starte das Spiel neu, bevor du das Restaurant umbaust.", "改建餐厅前请重启游戏。" } },
		{ "Применить", new[] { "Apply", "Anwenden", "应用" } },
		{ "Сбросить набросок", new[] { "Reset draft", "Entwurf verwerfen", "重置草稿" } },
		{ "Стена", new[] { "Wall", "Wand", "墙" } },
		{ "Дверь", new[] { "Door", "Tür", "门" } },
		{ "Проход", new[] { "Passage", "Durchgang", "通道" } },
		{ "Пол зала", new[] { "Dining floor", "Speisesaal-Boden", "餐厅地板" } },
		{ "Пол кухни", new[] { "Kitchen floor", "Küchenboden", "厨房地板" } },
		{ "Соединяет комнаты дверью.", new[] { "Connects rooms with a door.", "Verbindet Räume mit einer Tür.", "用门连接房间。" } },
		{ "Для передачи блюд. Пройти нельзя.", new[] { "Pass dishes through. Not walkable.", "Zum Durchreichen. Nicht begehbar.", "用于传递餐品，不可通行。" } },
		{ "Применяем планировку…", new[] { "Applying layout…", "Grundriss wird angewendet…", "正在应用布局…" } },
		{ "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.", new[] { "The host can build between days. Enter a restaurant and wait for it to load.", "Umbauen geht nur nachts im Restaurant. Warte, bis es geladen ist.", "房主可在两天之间改建。请进入餐厅并等待加载完成。" } },
		{ "Зайди в ресторан между рабочими днями.", new[] { "Enter a restaurant between working days.", "Betritt ein Restaurant zwischen zwei Arbeitstagen.", "请在营业日之间进入餐厅。" } },
		{ "Менять можно внутренние границы соседних клеток.", new[] { "Only interior edges between adjacent tiles can be edited.", "Nur Innenkanten zwischen benachbarten Feldern sind änderbar.", "只能修改相邻室内格子之间的边。" } },
		{ "Не найден вход ресторана.", new[] { "Restaurant entrance not found.", "Restauranteingang nicht gefunden.", "找不到餐厅入口。" } },
		{ "Комната отрезана от входа. Добавь дверь или проход.", new[] { "A room is cut off from the entrance. Add a door or passage.", "Ein Raum ist vom Eingang abgeschnitten. Füge eine Tür oder einen Durchgang hinzu.", "有房间与入口不连通，请添加门或通道。" } },
		{ "Пол меняется только внутри ресторана.", new[] { "Flooring can only be changed inside the restaurant.", "Böden lassen sich nur im Restaurant ändern.", "只能修改餐厅室内的地板。" } },
		{ "Ресторан загружается. Закрой панель и открой её снова через несколько секунд.", new[] { "The restaurant is loading. Reopen the panel in a few seconds.", "Das Restaurant lädt noch. Versuche es in ein paar Sekunden erneut.", "餐厅正在加载，请关闭面板，几秒后再打开。" } },
		{ "Готово! Планировка применена, комнаты пересчитаны по стенам.", new[] { "Layout applied! Rooms were re-derived from walls.", "Fertig! Grundriss angewendet, Räume nach den Wänden neu berechnet.", "完成！布局已应用，房间已按墙壁重新划分。" } },
		{ "Найдено несколько ресторанов с одинаковой схемой. Открой панель заново.", new[] { "Multiple matching restaurants found. Reopen the panel.", "Mehrere passende Restaurants gefunden. Versuche es erneut.", "找到多个布局相同的餐厅，请重新打开面板。" } },
		{ "Изменять ресторан может только хост.", new[] { "Only the host can modify the restaurant.", "Nur der Host kann das Restaurant ändern.", "只有房主能修改餐厅。" } },
		{ "Сетевой канал ресторана ещё не готов.", new[] { "The restaurant network channel is not ready yet.", "Der Netzwerkkanal des Restaurants ist noch nicht bereit.", "餐厅网络通道尚未就绪。" } },
		{ "Не найден сетевой вид ресторана. Открой панель заново.", new[] { "Restaurant network view not found. Reopen the panel.", "Netzwerkansicht des Restaurants nicht gefunden. Versuche es erneut.", "找不到餐厅网络视图，请重新打开面板。" } },
		{ "Баланс ресторана ещё не готов.", new[] { "Restaurant balance is not ready yet.", "Der Kontostand des Restaurants ist noch nicht bereit.", "餐厅余额尚未就绪。" } },
		{ "Все изменения этой ночи отменены.", new[] { "All of tonight's changes were undone.", "Alle Änderungen dieser Nacht wurden rückgängig gemacht.", "已撤销今晚的全部改动。" } },
		{ "Недостаточно монет. Нужно: ", new[] { "Not enough coins. Required: ", "Nicht genug Münzen. Benötigt: ", "金币不足。需要：" } },
	};

	public const int Russian = 0;

	public const int EnglishLanguage = 1;

	public const int ChineseLanguage = 2;

	public const int GermanLanguage = 3;

	/// <summary>Follows the game's interface language: Russian, Chinese (simplified + traditional), German, otherwise English.</summary>
	public static int Language
	{
		get
		{
			KitchenData.Locale locale;
			try
			{
				locale = KitchenData.Localisation.CurrentLocale;
			}
			catch
			{
				return EnglishLanguage;
			}
			return FromLocale(locale);
		}
	}

	public static int FromLocale(KitchenData.Locale locale)
	{
		if (locale == KitchenData.Locale.ChineseSimplified || locale == KitchenData.Locale.ChineseTraditional)
		{
			return ChineseLanguage;
		}
		if (locale == KitchenData.Locale.German)
		{
			return GermanLanguage;
		}
		return (locale == KitchenData.Locale.Russian) ? Russian : EnglishLanguage;
	}

	public static bool English => Language == EnglishLanguage;

	public static bool IsChinese => Language == ChineseLanguage;

	public static bool IsGerman => Language == GermanLanguage;

	private static int Column => Language switch
	{
		GermanLanguage => 1,
		ChineseLanguage => 2,
		_ => 0
	};

	/// <summary>Russian text with an inline English fallback.</summary>
	public static string T(string ru, string en)
	{
		if (Language == Russian)
		{
			return ru;
		}
		if (Table.TryGetValue(ru, out string[] row) && !string.IsNullOrEmpty(row[Column]))
		{
			return row[Column];
		}
		return en;
	}

	private static readonly (string ru, string[] tr)[] Prefixes = new (string, string[])[]
	{
		("Недостаточно монет. Нужно: ", new[] { "Not enough coins. Required: ", "Nicht genug Münzen. Benötigt: ", "金币不足。需要：" }),
		("Изменения не применены: ", new[] { "Changes were not applied: ", "Nicht angewendet: ", "未应用更改：" }),
		("Изменений: ", new[] { "Changes: ", "Änderungen: ", "改动：" })
	};

	public static string Translate(string text)
	{
		if (text == null || Language == Russian)
		{
			return text;
		}
		if (Table.TryGetValue(text, out string[] row))
		{
			return string.IsNullOrEmpty(row[Column]) ? row[0] : row[Column];
		}
		foreach ((string ru, string[] tr) in Prefixes)
		{
			if (text.StartsWith(ru, StringComparison.Ordinal))
			{
				string rest = text.Substring(ru.Length);
				if (ru == "Изменений: ")
				{
					rest = rest.Replace(" · набросок ещё не применён", Column switch
					{
						1 => " · Entwurf nicht angewendet",
						2 => " · 草稿未应用",
						_ => " · draft not applied"
					});
					return tr[Column] + rest;
				}
				return tr[Column] + (ru == "Недостаточно монет. Нужно: " ? rest : Translate(rest));
			}
		}
		return text;
	}

	/// <summary>Self-test: every message has en, de and zh.</summary>
	public static List<string> MissingTranslations()
	{
		List<string> missing = new List<string>();
		foreach (KeyValuePair<string, string[]> row in Table)
		{
			if (row.Value.Length != 3 || Array.Exists(row.Value, string.IsNullOrEmpty))
			{
				missing.Add(row.Key);
			}
		}
		return missing;
	}
}
