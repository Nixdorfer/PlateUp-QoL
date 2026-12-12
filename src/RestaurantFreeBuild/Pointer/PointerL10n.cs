using System.Collections.Generic;
using KitchenData;

namespace RestaurantFreeBuild.Pointer;

/// <summary>
/// Texts for the pointer / camera features. Follows the game's interface language automatically
/// (Chinese simplified + traditional, Russian, German, otherwise English). No manual selector.
/// </summary>
public static class PointerL10n
{
	public enum Lang
	{
		English,
		Chinese,
		Russian,
		German
	}

	private static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
	{
		// key: English, Chinese, Russian, German
		{ "title", new[] { "Pointer & camera", "指针与镜头", "Указатель и камера", "Zeiger & Kamera" } },
		{ "facing", new[] { "Face the mouse pointer", "面朝鼠标指针", "Смотреть на указатель", "Zum Mauszeiger schauen" } },
		{ "facingInfo", new[] {
			"Keyboard + mouse only. The chef faces the pointer and uses the object under it; WASD movement is unchanged.",
			"仅限键鼠。厨师面朝指针，并与指针下的物体交互；WASD 移动不变。",
			"Только клавиатура и мышь. Повар смотрит на указатель и работает с предметом под ним; движение WASD не меняется.",
			"Nur Tastatur und Maus. Der Koch schaut zum Zeiger und benutzt das Objekt darunter; WASD-Bewegung bleibt gleich." } },
		{ "arm", new[] { "Arm length", "手臂长度", "Длина руки", "Armlänge" } },
		{ "armInfo", new[] {
			"How many tiles away the chef can reach. 1 = only the 8 tiles around the chef.",
			"厨师能够到多少格之外。1 = 只能碰到身边 8 格。",
			"На сколько клеток дотягивается повар. 1 = только 8 соседних клеток.",
			"Wie viele Felder weit der Koch greifen kann. 1 = nur die 8 Nachbarfelder." } },
		{ "obstacles", new[] { "Walls block reach", "墙壁阻挡交互", "Стены мешают дотянуться", "Wände blockieren" } },
		{ "walk", new[] { "Walk through walls", "穿墙行走", "Ходить сквозь стены", "Durch Wände gehen" } },
		{ "centred", new[] { "Player-centred camera (X)", "人物居中镜头（X 键）", "Камера за игроком (X)", "Spielerkamera (X)" } },
		{ "centredInfo", new[] {
			"X switches between building and player framing. Turns on by itself for buildings larger than 16×12.",
			"按 X 在建筑居中与人物居中之间切换。建筑大于 16×12 时自动开启。",
			"X переключает обзор здания и камеру за игроком. Для зданий больше 16×12 включается сама.",
			"X wechselt zwischen Gebäude- und Spieleransicht. Bei Gebäuden über 16×12 automatisch an." } },
		{ "zoom", new[] { "Mouse wheel zoom", "鼠标滚轮缩放", "Масштаб колесом мыши", "Mausrad-Zoom" } },
		{ "mpInfo", new[] {
			"Each player uses their own settings. Everyone needs the same mod version.",
			"每位玩家使用自己的设置。所有玩家需要相同版本的 mod。",
			"У каждого игрока свои настройки. У всех должна быть одна версия мода.",
			"Jeder Spieler nutzt seine eigenen Einstellungen. Alle brauchen dieselbe Mod-Version." } },
		{ "on", new[] { "On", "开", "Вкл", "An" } },
		{ "off", new[] { "Off", "关", "Выкл", "Aus" } },
		{ "tiles", new[] { "tiles", "格", "кл.", "Felder" } },
		{ "camPlayer", new[] { "Camera: player", "镜头：人物居中", "Камера: игрок", "Kamera: Spieler" } },
		{ "camBuilding", new[] { "Camera: building", "镜头：建筑居中", "Камера: здание", "Kamera: Gebäude" } }
	};

	public static Lang Current
	{
		get
		{
			Locale locale;
			try
			{
				locale = Localisation.CurrentLocale;
			}
			catch
			{
				return Lang.English;
			}
			return FromLocale(locale);
		}
	}

	public static Lang FromLocale(Locale locale)
	{
		switch (locale)
		{
		case Locale.ChineseSimplified:
		case Locale.ChineseTraditional:
			return Lang.Chinese;
		case Locale.Russian:
			return Lang.Russian;
		case Locale.German:
			return Lang.German;
		default:
			return Lang.English;
		}
	}

	public static string T(string key)
	{
		return T(key, Current);
	}

	public static string T(string key, Lang lang)
	{
		if (!Texts.TryGetValue(key, out var v))
		{
			return key;
		}
		return v[(int)lang] ?? v[0];
	}

	/// <summary>"Walk through walls: On" style option text.</summary>
	public static string Toggle(string key, bool value, Lang lang)
	{
		return T(key, lang) + (lang == Lang.Chinese ? "：" : ": ") + T(value ? "on" : "off", lang);
	}

	public static string Arm(int arm, Lang lang)
	{
		return T("arm", lang) + (lang == Lang.Chinese ? "：" : ": ") + arm + " " + T("tiles", lang);
	}
}
