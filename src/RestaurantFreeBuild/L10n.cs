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
		{ "Готово! Планировка применена. Можно продолжать стройку.", "Layout applied! You can keep building." },
		{ "Найдено несколько ресторанов с одинаковой схемой. Открой панель заново.", "Multiple matching restaurants found. Reopen the panel." },
		{ "Изменять ресторан может только хост.", "Only the host can modify the restaurant." },
		{ "Сетевой канал ресторана ещё не готов.", "The restaurant network channel is not ready yet." },
		{ "Не найден сетевой вид ресторана. Открой панель заново.", "Restaurant network view not found. Reopen the panel." }
	};

	public static bool English => PlayerPrefs.GetInt("FreeBuild.Language", (Application.systemLanguage != SystemLanguage.Russian) ? 1 : 0) == 1;

	public static string T(string ru, string en)
	{
		if (!English)
		{
			return ru;
		}
		return en;
	}

	public static void Toggle()
	{
		PlayerPrefs.SetInt("FreeBuild.Language", (!English) ? 1 : 0);
		PlayerPrefs.Save();
	}

	public static string Translate(string text)
	{
		if (!English || text == null)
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
