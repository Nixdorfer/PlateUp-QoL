using System;
using System.Collections.Generic;
using System.Globalization;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace RestaurantFreeBuild;

/// <summary>
/// Texts of the in-map editor, keyed. Language follows the game (see <see cref="L10n.Language"/>):
/// English, Russian, German, Chinese. Every key must have all four languages (checked by the self-test).
/// </summary>
public static class UiText
{
	// key → { en, ru, de, zh }
	private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
	{
		{ "title", new[] { "Layout editor", "Перепланировка", "Grundriss-Editor", "布局编辑" } },
		{ "group.walls", new[] { "Walls", "Стены", "Wände", "墙体" } },
		{ "group.floors", new[] { "Floors", "Пол", "Böden", "地板" } },
		{ "tool.wall", new[] { "Wall", "Стена", "Wand", "墙" } },
		{ "tool.door", new[] { "Door", "Дверь", "Tür", "门" } },
		{ "tool.hatch", new[] { "Hatch", "Окно", "Durchreiche", "传菜口" } },
		{ "tool.passage", new[] { "Remove", "Снести", "Abreißen", "拆除" } },
		{ "tool.dining", new[] { "Dining", "Зал", "Speisesaal", "餐厅" } },
		{ "tool.kitchen", new[] { "Kitchen", "Кухня", "Küche", "厨房" } },
		{ "hint.wall", new[] { "Builds a wall between two tiles. Hold and drag: one straight wall, placed on release.", "Ставит стену между клетками. Зажми и тяни: одна прямая стена, ставится при отпускании.", "Baut eine Wand zwischen zwei Feldern. Halten und ziehen: eine gerade Wand, gesetzt beim Loslassen.", "在两格之间砌墙。按住拖动：拉出一道直墙，松开左键才放置。" } },
		{ "hint.door", new[] { "Connects rooms with a door.", "Соединяет комнаты дверью.", "Verbindet Räume mit einer Tür.", "用门连接房间。" } },
		{ "hint.hatch", new[] { "Pass dishes through. Not walkable.", "Для передачи блюд. Пройти нельзя.", "Zum Durchreichen. Nicht begehbar.", "用于传递餐品，不可通行。" } },
		{ "hint.passage", new[] { "Removes the wall, door or hatch.", "Убирает стену, дверь или окно.", "Entfernt Wand, Tür oder Durchreiche.", "拆除墙、门或传菜口。" } },
		{ "hint.dining", new[] { "Click a room: fills all of it with dining floor.", "Клик по комнате: вся комната получает пол зала.", "Raum anklicken: ganzer Raum bekommt Speisesaal-Boden.", "点击房间：整个房间铺餐厅地板。" } },
		{ "hint.kitchen", new[] { "Click a room: fills all of it with kitchen tiles.", "Клик по комнате: вся комната получает кухонную плитку.", "Raum anklicken: ganzer Raum bekommt Küchenfliesen.", "点击房间：整个房间铺厨房瓷砖。" } },
		{ "group.shape", new[] { "Shape", "Форма", "Form", "外形" } },
		{ "group.size", new[] { "Building size", "Размер участка", "Grundstück", "建筑尺寸" } },
		{ "tool.indoor", new[] { "Indoor", "Внутри", "Innen", "室内" } },
		{ "tool.outdoor", new[] { "Outdoor", "Снаружи", "Außen", "室外" } },
		{ "tool.entrance", new[] { "Entrance", "Вход", "Eingang", "入口" } },
		{ "hint.indoor", new[] { "Drag a rectangle: outdoor tiles become indoor; outer walls follow. No outdoor tiles yet? Enlarge X/Y first.", "Выдели прямоугольник: уличные клетки станут внутренними; наружные стены следуют. Нет уличных клеток? Сначала увеличь X/Y.", "Rechteck ziehen: Außenfelder werden Innenraum; Außenwände folgen. Keine Außenfelder? Erst X/Y vergrößern.", "框选矩形：室外格子变为室内，外墙自动跟随。没有室外格子？请先增大 X/Y。" } },
		{ "hint.outdoor", new[] { "Drag a rectangle: tiles become outdoor; outer walls follow.", "Выдели прямоугольник: клетки станут уличными; наружные стены следуют.", "Rechteck ziehen: Felder werden Außenbereich; Außenwände folgen.", "框选矩形：格子变为室外，外墙自动跟随。" } },
		{ "hint.entrance", new[] { "Click an outer wall that faces the street.", "Нажми на наружную стену со стороны улицы.", "Außenwand zur Straße anklicken.", "点击朝向街道的外墙。" } },
		{ "hint.size", new[] { "The street side stays; −/+ change the lot.", "Сторона улицы не двигается; −/+ меняют участок.", "Straßenseite bleibt; −/+ ändern das Grundstück.", "临街一侧固定；−/+ 调整用地。" } },
		{ "tile.indoor", new[] { "Indoor tile", "Клетка внутри", "Innenfeld", "室内格子" } },
		{ "tile.outdoor", new[] { "Outdoor tile", "Клетка снаружи", "Außenfeld", "室外格子" } },
		{ "tip.fill", new[] { "Room: {0} tiles, {1} change", "Комната: {0} клеток, меняется {1}", "Raum: {0} Felder, {1} ändern sich", "房间 {0} 格，改动 {1} 格" } },
		{ "edge.wall", new[] { "Wall", "Стена", "Wand", "墙" } },
		{ "edge.door", new[] { "Door", "Дверь", "Tür", "门" } },
		{ "edge.hatch", new[] { "Hatch", "Окно", "Durchreiche", "传菜口" } },
		{ "edge.passage", new[] { "Open", "Проход", "Offen", "通道" } },
		{ "edge.other", new[] { "Opening", "Проём", "Öffnung", "开口" } },
		{ "floor.dining", new[] { "Dining floor", "Пол зала", "Speisesaal-Boden", "餐厅地板" } },
		{ "floor.kitchen", new[] { "Kitchen floor", "Пол кухни", "Küchenboden", "厨房地板" } },
		{ "why.exteriorEdge", new[] { "Outer wall: use the Indoor / Outdoor / Entrance tools", "Наружная стена: используй «Внутри», «Снаружи» или «Вход»", "Außenwand: Werkzeuge Innen / Außen / Eingang benutzen", "外墙：请用室内 / 室外 / 入口工具" } },
		{ "why.outsideLot", new[] { "Outside the building lot", "За пределами участка", "Außerhalb des Grundstücks", "超出建筑用地" } },
		{ "why.outsideLotGrow", new[] { "Outside the building lot: enlarge X/Y first to get outdoor space", "За пределами участка: сначала увеличь X/Y, чтобы появилось место", "Außerhalb des Grundstücks: erst X/Y vergrößern, um Platz zu bekommen", "超出建筑用地：请先增大 X/Y 以获得室外空间" } },
		{ "why.special", new[] { "Special outdoor area (garden)", "Особая уличная зона (сад)", "Besonderer Außenbereich (Garten)", "特殊室外区域（花园）" } },
		{ "why.notAdjacent", new[] { "Must touch an indoor tile", "Нужна соседняя клетка внутри", "Muss an ein Innenfeld grenzen", "必须与室内格子相邻" } },
		{ "why.lastTile", new[] { "The restaurant needs at least one indoor tile", "Нужна хотя бы одна клетка внутри", "Mindestens ein Innenfeld nötig", "餐厅至少需要一个室内格子" } },
		{ "why.occupied", new[] { "An appliance stands here; move it first", "Здесь стоит предмет; сначала убери его", "Hier steht ein Gerät; erst wegräumen", "这里有设备，请先移走" } },
		{ "why.entranceTile", new[] { "This is the entrance; move it first", "Здесь вход; сначала перенеси его", "Hier ist der Eingang; erst versetzen", "这里是入口，请先移动入口" } },
		{ "why.entranceOutside", new[] { "The tile in front of the entrance stays outdoor", "Клетка перед входом должна быть снаружи", "Das Feld vor dem Eingang bleibt draußen", "入口前的格子必须保持室外" } },
		{ "why.entranceStreet", new[] { "Customers need a clear path from the street to the entrance", "Гостям нужен свободный путь от улицы ко входу", "Gäste brauchen einen freien Weg von der Straße zum Eingang", "顾客需要从街道到入口的通路" } },
		{ "why.entranceWall", new[] { "The entrance must be on an outer wall", "Вход должен быть в наружной стене", "Der Eingang muss in einer Außenwand liegen", "入口必须在外墙上" } },
		{ "why.entranceSouth", new[] { "The entrance must face the street (bottom side)", "Вход должен смотреть на улицу (нижняя сторона)", "Der Eingang muss zur Straße zeigen (unten)", "入口必须朝向街道（下侧）" } },
		{ "err.shrinkWalls", new[] { "Can't shrink: that would cut the outer walls. Make those tiles outdoor first.", "Нельзя уменьшить: это разрежет наружные стены. Сначала сделай клетки уличными.", "Verkleinern nicht möglich: Außenwände würden durchtrennt. Erst Felder zu Außenbereich machen.", "无法缩小：会切断外墙。请先把这些格子改为室外。" } },
		{ "err.shrinkOccupied", new[] { "Can't shrink: an appliance stands on the tiles that would be removed.", "Нельзя уменьшить: на удаляемых клетках стоят предметы.", "Verkleinern nicht möglich: Auf den entfernten Feldern stehen Geräte.", "无法缩小：要移除的格子上有设备。" } },
		{ "err.sizeLimit", new[] { "The building size must be 3–30 tiles per side.", "Размер участка: от 3 до 30 клеток по стороне.", "Die Größe muss 3–30 Felder pro Seite betragen.", "建筑尺寸每边需在 3–30 格之间。" } },
		{ "err.streetSide", new[] { "The street side of the building can't move.", "Сторону улицы сдвигать нельзя.", "Die Straßenseite kann nicht verschoben werden.", "临街一侧不能移动。" } },
		{ "err.entranceCount", new[] { "There must be exactly one entrance.", "Вход должен быть ровно один.", "Es muss genau einen Eingang geben.", "必须有且只有一个入口。" } },
		{ "err.noIndoor", new[] { "The restaurant needs indoor tiles.", "Ресторану нужны клетки внутри.", "Das Restaurant braucht Innenfelder.", "餐厅需要室内格子。" } },
		{ "why.exteriorTile", new[] { "Only indoor tiles", "Только клетки внутри", "Nur Innenfelder", "仅限室内格子" } },
		{ "why.same", new[] { "Already like this", "Уже так", "Schon so", "已经是这样" } },
		{ "act.costs", new[] { "Costs", "Стоимость", "Kosten", "建造费用" } },
		{ "state.on", new[] { "ON", "ВКЛ", "AN", "开" } },
		{ "state.off", new[] { "OFF", "ВЫКЛ", "AUS", "关" } },
		{ "act.apply", new[] { "Apply", "Применить", "Anwenden", "应用" } },
		{ "act.applyCost", new[] { "Apply · {0}", "Применить · {0}", "Anwenden · {0}", "应用 · {0}" } },
		{ "act.undo", new[] { "Undo", "Отменить", "Rückgängig", "撤销" } },
		{ "act.redo", new[] { "Redo", "Повторить", "Wiederholen", "重做" } },
		{ "act.reset", new[] { "Reset draft", "Сбросить набросок", "Entwurf verwerfen", "重置草稿" } },
		{ "act.undoAll", new[] { "Undo all", "Отменить всё", "Alles rückgängig", "撤销全部" } },
		{ "act.undoAllRefund", new[] { "Undo all · +{0}", "Отменить всё · +{0}", "Alles rückgängig · +{0}", "撤销全部 · +{0}" } },
		{ "act.clear", new[] { "Clear layout", "Очистить план", "Grundriss leeren", "清空布局" } },
		{ "act.clearConfirm", new[] { "Click again to clear", "Нажми ещё раз", "Zum Leeren erneut klicken", "再点一次确认" } },
		{ "act.exit", new[] { "Exit", "Выход", "Beenden", "退出" } },
		{ "layer.furniture", new[] { "Furniture", "Мебель", "Möbel", "家具" } },
		{ "layer.rooms", new[] { "Rooms", "Комнаты", "Räume", "房间" } },
		{ "layer.draft", new[] { "Draft", "Набросок", "Entwurf", "草稿" } },
		{ "mode.hidden", new[] { "Hidden", "Скрыть", "Aus", "隐藏" } },
		{ "mode.translucent", new[] { "Ghost", "Прозрачно", "Transparent", "半透明" } },
		{ "mode.normal", new[] { "Normal", "Обычно", "Normal", "正常" } },
		{ "mode.show", new[] { "Show", "Показать", "Zeigen", "显示" } },
		{ "mode.hide", new[] { "Hide", "Скрыть", "Aus", "隐藏" } },
		{ "mode.original", new[] { "Original", "Как было", "Original", "原样" } },
		{ "mode.compare", new[] { "Compare", "Сравнить", "Vergleich", "对比" } },
		{ "mode.draft", new[] { "Draft", "Набросок", "Entwurf", "草稿" } },
		{ "top.changes", new[] { "{0} changes", "Изменений: {0}", "{0} Änderungen", "改动 {0}" } },
		{ "top.oneChange", new[] { "1 change", "Изменений: 1", "1 Änderung", "改动 1" } },
		{ "top.noChanges", new[] { "No changes", "Нет изменений", "Keine Änderungen", "暂无改动" } },
		{ "top.rooms", new[] { "Rooms: {0}", "Комнат: {0}", "Räume: {0}", "房间 {0}" } },
		{ "top.cost", new[] { "Cost: {0}", "Цена: {0}", "Kosten: {0}", "费用 {0}" } },
		{ "top.balance", new[] { "Coins: {0}", "Монеты: {0}", "Münzen: {0}", "余额 {0}" } },
		{ "top.notEnough", new[] { "Not enough coins", "Недостаточно монет", "Nicht genug Münzen", "金币不足" } },
		{ "top.busy", new[] { "Applying…", "Применяем…", "Wird angewendet…", "正在应用…" } },
		{ "room.kitchen", new[] { "Kitchen {0}", "Кухня {0}", "Küche {0}", "厨房 {0}" } },
		{ "room.dining", new[] { "Dining {0}", "Зал {0}", "Speisesaal {0}", "餐厅 {0}" } },
		{ "room.other", new[] { "Room {0}", "Комната {0}", "Raum {0}", "房间 {0}" } },
		{ "msg.applied", new[] { "Layout applied", "Планировка применена", "Grundriss angewendet", "布局已应用" } },
		{ "msg.appliedCost", new[] { "Layout applied · −{0} coins", "Планировка применена · −{0} монет", "Grundriss angewendet · −{0} Münzen", "布局已应用 · −{0} 金币" } },
		{ "msg.undoneAll", new[] { "All of tonight's changes were undone", "Все изменения этой ночи отменены", "Alle Änderungen dieser Nacht rückgängig gemacht", "已撤销今晚的全部改动" } },
		{ "msg.undoneAllRefund", new[] { "All of tonight's changes were undone · +{0} coins", "Все изменения этой ночи отменены · +{0} монет", "Alle Änderungen dieser Nacht rückgängig · +{0} Münzen", "已撤销今晚的全部改动 · 退还 {0} 金币" } },
		{ "msg.reverted", new[] { "Reverted to the applied layout", "Возвращено к текущей планировке", "Auf den aktuellen Grundriss zurückgesetzt", "已撤销该处改动" } },
		{ "msg.rebased", new[] { "Another player changed the layout; your draft now sits on top of it", "Другой игрок изменил планировку; набросок перенесён на неё", "Ein anderer Spieler hat den Grundriss geändert; dein Entwurf wurde übertragen", "其他玩家修改了布局，你的草稿已叠加到新布局上" } },
		{ "msg.closeMenus", new[] { "Close the other menu or text field first.", "Сначала закрой другое меню или поле ввода.", "Erst das andere Menü bzw. Textfeld schließen.", "请先关闭其他菜单或输入框。" } },
		{ "msg.dayOnly", new[] { "Rebuilding is only possible at night, inside the restaurant.", "Перестройка возможна только ночью, в ресторане.", "Umbauen geht nur nachts im Restaurant.", "只能在夜间（营业日之间）于餐厅内改建。" } },
		{ "msg.noChannel", new[] { "The host does not run the same Restaurant FreeBuild version.", "У хоста нет этого мода той же версии.", "Der Host hat nicht dieselbe FreeBuild-Version.", "房主没有安装相同版本的本 mod。" } },
		{ "msg.costsOn", new[] { "Construction costs ON: coins are charged on Apply", "Стоимость ВКЛ: монеты списываются при применении", "Baukosten AN: Münzen werden beim Anwenden abgezogen", "建造费用已开启：应用时扣除金币" } },
		{ "msg.costsOff", new[] { "Free building", "Бесплатная стройка", "Kostenloses Bauen", "免费建造" } },
		{ "msg.cleared", new[] { "Draft: one big dining room. Click Apply to build it.", "Набросок: один большой зал. Нажми «Применить».", "Entwurf: ein großer Speisesaal. Zum Bauen „Anwenden“.", "草稿：一个大餐厅。点击「应用」生效。" } },
		{ "msg.reset", new[] { "Draft reset to the current layout", "Набросок сброшен", "Entwurf zurückgesetzt", "草稿已重置为当前布局" } },
		{ "msg.ended", new[] { "Edit mode closed: building is not possible right now.", "Режим стройки закрыт: сейчас строить нельзя.", "Bearbeitung beendet: Bauen ist gerade nicht möglich.", "已退出编辑模式：当前无法改建。" } },
		{ "msg.failed", new[] { "Not applied: {0}", "Не применено: {0}", "Nicht angewendet: {0}", "未应用：{0}" } },
		{ "err.conflict", new[] { "Another player changed the layout first. Check your draft and apply again.", "Другой игрок успел изменить планировку. Проверь набросок и примени снова.", "Ein anderer Spieler war schneller. Entwurf prüfen und erneut anwenden.", "其他玩家先修改了布局，请检查草稿后重新应用。" } },
		{ "err.nothing", new[] { "There is nothing to apply.", "Нечего применять.", "Nichts anzuwenden.", "没有可应用的改动。" } },
		{ "err.nothingTonight", new[] { "Nothing was built tonight.", "Этой ночью ничего не строили.", "Heute Nacht wurde nichts gebaut.", "今晚没有改建过。" } },
		{ "err.timeout", new[] { "The host did not answer.", "Хост не ответил.", "Der Host antwortet nicht.", "房主没有响应。" } },
		{ "tip.price", new[] { "+{0} coins", "+{0} монет", "+{0} Münzen", "+{0} 金币" } },
		{ "tip.free", new[] { "free", "бесплатно", "kostenlos", "免费" } },
		{ "tip.skipped", new[] { "{0} skipped", "пропущено: {0}", "{0} übersprungen", "跳过 {0} 处" } },
		{ "hud.keys", new[] { "LMB click/drag · RMB revert piece · Wheel height · WASD move · 1–9 tools · Ctrl+Z / Ctrl+Y · Esc exit", "ЛКМ: клик/тянуть · ПКМ: откатить часть · Колесо: высота · WASD: сдвиг · 1–9 · Ctrl+Z / Ctrl+Y · Esc выход", "LMT klicken/ziehen · RMT Teil zurück · Rad Höhe · WASD bewegen · 1–9 · Strg+Z / Strg+Y · Esc Ende", "左键点击/拖动 · 右键撤销该处 · 滚轮高度 · WASD 移动 · 1–9 切换工具 · Ctrl+Z / Ctrl+Y · Esc 退出" } },
		// Pointer, reach, walk-through and camera options (PreferenceSystem menu)
		{ "ptr.menuName", new[] { "Restaurant Free Build", "Свободная стройка ресторана", "Restaurant-Freibau", "餐厅自由建造" } },
		{ "ptr.title", new[] { "Pointer & camera", "Указатель и камера", "Zeiger & Kamera", "指针与镜头" } },
		{ "ptr.facing", new[] { "Face the mouse pointer (C)", "Смотреть на указатель (C)", "Zum Mauszeiger schauen (C)", "面朝鼠标指针（C 键）" } },
		{ "ptr.facingToast", new[] { "Mouse pointer facing", "Взгляд на указатель", "Zum Mauszeiger schauen", "鼠标指向" } },
		{ "ptr.facingInfo", new[] { "Keyboard + mouse only. The chef faces the pointer and uses the object under it; WASD movement is unchanged. C switches it on / off.", "Только клавиатура и мышь. Повар смотрит на указатель и работает с предметом под ним; движение WASD не меняется. C включает и выключает.", "Nur Tastatur und Maus. Der Koch schaut zum Zeiger und benutzt das Objekt darunter; WASD-Bewegung bleibt gleich. C schaltet es an / aus.", "仅限键鼠。厨师面朝指针，并与指针下的物体交互；WASD 移动不变。按 C 键开关。" } },
		{ "ptr.arm", new[] { "Arm length", "Длина руки", "Armlänge", "手臂长度" } },
		{ "ptr.armInfo", new[] { "How many tiles away the chef can reach. 1 = only the 8 tiles around the chef.", "На сколько клеток дотягивается повар. 1 = только 8 соседних клеток.", "Wie viele Felder weit der Koch greifen kann. 1 = nur die 8 Nachbarfelder.", "厨师能够到多少格之外。1 = 只能碰到身边 8 格。" } },
		{ "ptr.obstacles", new[] { "Walls block reach", "Стены мешают дотянуться", "Wände blockieren", "墙壁阻挡交互" } },
		{ "ptr.walk", new[] { "Walk through walls", "Ходить сквозь стены", "Durch Wände gehen", "穿墙行走" } },
		{ "ptr.centred", new[] { "Player-centred camera (X)", "Камера за игроком (X)", "Spielerkamera (X)", "人物居中镜头（X 键）" } },
		{ "ptr.centredInfo", new[] { "X switches between building and player framing. Turns on by itself for buildings larger than 16×12.", "X переключает обзор здания и камеру за игроком. Для зданий больше 16×12 включается сама.", "X wechselt zwischen Gebäude- und Spieleransicht. Bei Gebäuden über 16×12 automatisch an.", "按 X 在建筑居中与人物居中之间切换。建筑大于 16×12 时自动开启。" } },
		{ "ptr.zoom", new[] { "Mouse wheel zoom", "Масштаб колесом мыши", "Mausrad-Zoom", "鼠标滚轮缩放" } },
		{ "ptr.mpInfo", new[] { "Each player uses their own settings (except softcore mode: the host's applies). Everyone needs the same mod version.", "У каждого игрока свои настройки (кроме мягкого режима: действует настройка хоста). У всех должна быть одна версия мода.", "Jeder Spieler nutzt seine eigenen Einstellungen (außer Softcore-Modus: es gilt die des Hosts). Alle brauchen dieselbe Mod-Version.", "每位玩家使用自己的设置（软核模式除外：以房主为准）。所有玩家需要相同版本的 mod。" } },
		{ "ptr.softcore", new[] { "Softcore mode", "Мягкий режим", "Softcore-Modus", "软核模式" } },
		{ "ptr.softcoreInfo", new[] { "Losing no longer ends the run on any day: like on days 1–3 you can retry the day from the save made when it began. You can still end the run by declining the retry. Multiplayer: the host's setting applies.", "Поражение больше не завершает забег ни в какой день: как в дни 1–3, день можно переиграть с сохранения на его начало. Завершить забег по-прежнему можно, отказавшись от повтора. Мультиплеер: действует настройка хоста.", "Eine Niederlage beendet den Lauf an keinem Tag mehr: wie an Tag 1–3 lässt sich der Tag ab dem Speicherstand vom Tagesbeginn wiederholen. Den Lauf beendet man weiterhin, indem man die Wiederholung ablehnt. Mehrspieler: Die Einstellung des Hosts gilt.", "任何一天失败都不再结束存档：像前三天一样，可以从当天开始时的存档重新开始这一天。仍可通过放弃重来主动结束存档。联机时以房主的设置为准。" } },
		{ "ptr.softcoreRetryTitle", new[] { "Want to try again?", "Хотите попробовать ещё раз?", "Noch einmal versuchen?", "你想再重来一次吗？" } },
		{ "ptr.softcoreRetryBody", new[] { "The restaurant didn't make it. Restart from the start of today?", "Ресторан не выстоял. Начать заново с начала сегодняшнего дня?", "Das Restaurant hat es nicht geschafft. Ab dem Beginn des heutigen Tages neu starten?", "餐厅撑不下去了。要从今天开始前重新来过吗？" } },
		{ "ptr.on", new[] { "On", "Вкл", "An", "开" } },
		{ "ptr.off", new[] { "Off", "Выкл", "Aus", "关" } },
		{ "ptr.tiles", new[] { "tiles", "кл.", "Felder", "格" } },
		{ "ptr.camPlayer", new[] { "Camera: player", "Камера: игрок", "Kamera: Spieler", "镜头：人物居中" } },
		{ "ptr.camBuilding", new[] { "Camera: building", "Камера: здание", "Kamera: Gebäude", "镜头：建筑居中" } },
		{ "ptr.collTitle", new[] { "Collisions (shared)", "Столкновения (общие)", "Kollisionen (gemeinsam)", "碰撞（全员共享）" } },
		{ "ptr.collPlayers", new[] { "Player collision", "Столкновения игроков", "Spieler-Kollision", "玩家碰撞" } },
		{ "ptr.collCustomers", new[] { "Customer collision", "Столкновения с посетителями", "Kunden-Kollision", "顾客碰撞" } },
		{ "ptr.collDoors", new[] { "Door collision", "Столкновения с дверями", "Tür-Kollision", "房门碰撞" } },
		{ "ptr.collBuilding", new[] { "Building collision (walls, appliances)", "Столкновения со зданием (стены, мебель)", "Gebäude-Kollision (Wände, Geräte)", "建筑碰撞（墙壁、家具设备）" } },
		{ "ptr.collInfo", new[] { "Off = chefs walk through other chefs / customers / walls and appliances (but stay on the map); doors swing out of the way, the front door too. The host's settings apply to everyone and any player may change them.", "Выкл = повара проходят сквозь других поваров / посетителей / стены и мебель (но не покидают карту); двери, включая входную, сами открываются. Действуют настройки хоста, менять может любой игрок.", "Aus = Köche gehen durch andere Köche / Kunden / Wände und Geräte (bleiben aber auf der Karte); Türen schwingen von selbst auf, auch die Eingangstür. Es gelten die Einstellungen des Hosts, jeder Spieler darf sie ändern.", "关 = 厨师可穿过其他厨师 / 顾客 / 墙壁和家具设备（不会离开地图）；房门（包括正门）会自动让开。所有人使用房主的设置，任何玩家都可以修改。" } },
		{ "ptr.collOriginal", new[] { "Original mod detected, it takes over the matching option on this machine: {0}", "Обнаружен оригинальный мод, на этом компьютере соответствующая настройка передана ему: {0}", "Originalmod erkannt, er übernimmt die passende Option auf diesem Rechner: {0}", "检测到原 mod，本机上对应的选项由它接管：{0}" } },
		{ "crane.warning.name", new[] { "Players in build mode", "Игроки в режиме стройки", "Spieler im Baumodus", "有玩家处于建造模式" } },
		{ "crane.warning.desc", new[] { "Tab switches chef / build mode. The ready key leaves build mode and readies up.", "Tab переключает повара и режим стройки. Клавиша готовности выходит из режима стройки и отмечает готовность.", "Tab wechselt zwischen Koch und Baumodus. Die Bereit-Taste verlässt den Baumodus und meldet bereit.", "Tab 切换人物/建造模式；按准备键会先退出建造模式再准备。" } },
	};

	public static IEnumerable<string> Keys => Table.Keys;

	public static bool Has(string key) => key != null && Table.ContainsKey(key);

	private static int Column
	{
		get
		{
			switch (L10n.Language)
			{
			case L10n.Russian:
				return 1;
			case L10n.GermanLanguage:
				return 2;
			case L10n.ChineseLanguage:
				return 3;
			default:
				return 0;
			}
		}
	}

	public static string Get(string key)
	{
		if (key == null || !Table.TryGetValue(key, out string[] row))
		{
			return key ?? "";
		}
		string s = row[Column];
		return string.IsNullOrEmpty(s) ? row[0] : s;
	}

	/// <summary>Text in a given column (0 en, 1 ru, 2 de, 3 zh), e.g. to rebuild a menu for a new language.</summary>
	public static string GetIn(string key, int column)
	{
		if (key == null || !Table.TryGetValue(key, out string[] row))
		{
			return key ?? "";
		}
		string s = (column >= 0 && column < row.Length) ? row[column] : null;
		return string.IsNullOrEmpty(s) ? row[0] : s;
	}

	public static string Format(string key, params object[] args)
	{
		try
		{
			return string.Format(CultureInfo.InvariantCulture, Get(key), args);
		}
		catch (FormatException)
		{
			return Get(key);
		}
	}

	/// <summary>Turns a host message (UiText key or Russian source text) into the local language.</summary>
	public static string Message(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return "";
		}
		if (text == "timeout")
		{
			return Get("err.timeout");
		}
		return Has(text) ? Get(text) : L10n.Translate(text);
	}

	public static string EdgeName(FeatureType type)
	{
		if (type == Editing.Solid)
		{
			return Get("edge.wall");
		}
		if (type == Editing.Passage)
		{
			return Get("edge.passage");
		}
		if (type == FeatureType.Hatch)
		{
			return Get("edge.hatch");
		}
		return type.IsDoor() ? Get("edge.door") : Get("edge.other");
	}

	public static string FloorName(RoomType type)
	{
		return Get((type == RoomType.Kitchen) ? "floor.kitchen" : "floor.dining");
	}

	/// <summary>Self-test: every key has a non-empty text in every language.</summary>
	public static List<string> MissingTranslations()
	{
		List<string> missing = new List<string>();
		foreach (KeyValuePair<string, string[]> row in Table)
		{
			if (row.Value.Length != 4 || Array.Exists(row.Value, string.IsNullOrEmpty))
			{
				missing.Add(row.Key);
			}
		}
		return missing;
	}

	/// <summary>Keys of rows whose text (any language) contains <paramref name="needle"/> (self-test: no on-screen F8 hint).</summary>
	public static List<string> RowsContaining(string needle)
	{
		List<string> keys = new List<string>();
		foreach (KeyValuePair<string, string[]> row in Table)
		{
			if (Array.Exists(row.Value, t => t != null && t.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0))
			{
				keys.Add(row.Key);
			}
		}
		return keys;
	}
}
