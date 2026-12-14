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
		{ "msg.drawCancelled", new[] { "Drawing cancelled", "Рисование отменено", "Zeichnen abgebrochen", "已取消本次绘制" } },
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
		{ "ptr.title", new[] { "Pointer & reach", "Указатель", "Zeiger & Reichweite", "指针与交互" } },
		{ "ptr.camTitle", new[] { "Camera", "Камера", "Kamera", "镜头" } },
		{ "ptr.facing", new[] { "Face pointer (C)", "К курсору (C)", "Zeigerblick (C)", "面朝指针（C）" } },
		{ "ptr.facingToast", new[] { "Mouse pointer facing", "Взгляд на указатель", "Zum Mauszeiger schauen", "鼠标指向" } },
		{ "ptr.facingInfo", new[] { "Keyboard + mouse only.\nChef uses what you point at.", "Только клавиатура и мышь.\nПовар смотрит на курсор.", "Nur Tastatur + Maus.\nKoch schaut zum Zeiger.", "仅限键鼠，WASD 不变。\n厨师面朝并使用指针下的物体。" } },
		{ "ptr.arm", new[] { "Arm length", "Длина руки", "Armlänge", "手臂长度" } },
		{ "ptr.armInfo", new[] { "How far the chef reaches.\n1 = the 8 tiles around you.", "Как далеко тянется повар.\n1 = 8 соседних клеток.", "Wie weit der Koch greift.\n1 = die 8 Nachbarfelder.", "厨师能触及多远。\n1 = 厨师身边 8 格。" } },
		{ "ptr.obstacles", new[] { "Walls block reach", "Стены мешают", "Wände blockieren", "墙壁阻挡交互" } },
		{ "ptr.walk", new[] { "Walk through walls", "Сквозь стены", "Durch Wände", "穿墙行走" } },
		{ "ptr.swap", new[] { "Swap items", "Обмен вещами", "Items tauschen", "交换物品" } },
		{ "ptr.swapInfo", new[] { "Hand and target both full:\ngrab swaps if nothing moves.", "Полные руки и полная цель:\nобмен, если иначе ничего.", "Hand und Ziel belegt:\ntauschen statt nichts.", "手上与目标都有物品时，\n原本无事发生则交换两者。" } },
		{ "ptr.centred", new[] { "Player camera (X)", "За игроком (X)", "Spielerkamera (X)", "人物居中（X）" } },
		{ "ptr.centredInfo", new[] { "X: building / player view.\nOff: always building view.", "X: обзор здания или игрока.\nВыкл: всегда здание.", "X: Gebäude / Spieler.\nAus: immer Gebäude.", "X 键切换建筑居中 / 人物居中。\n关闭后始终建筑居中。" } },
		{ "ptr.centrePlay", new[] { "Play camera", "Камера игры", "Spielkamera", "日常镜头" } },
		{ "ptr.centreBuild", new[] { "Build mode camera", "Камера стройки", "Baumodus-Kamera", "建造模式镜头" } },
		{ "ptr.centreEditor", new[] { "Editor camera", "Камера редактора", "Editor-Kamera", "布局编辑镜头" } },
		{ "ptr.centreAuto", new[] { "Auto", "Авто", "Auto", "自动" } },
		{ "ptr.centreMap", new[] { "Building", "Здание", "Gebäude", "建筑居中" } },
		{ "ptr.centrePlayer", new[] { "Player", "Игрок", "Spieler", "人物居中" } },
		{ "ptr.centreInfo", new[] { "X switches play / editor.\nAuto: player above 16×12.", "X: игра или редактор.\nАвто: игрок после 16×12.", "X: Spiel oder Editor.\nAuto: Spieler ab 16×12.", "X 键切换日常 / 编辑镜头。\n自动：超过 16×12 人物居中。" } },
		{ "ptr.centreBuildInfo", new[] { "Build mode: always building.\nMap: WASD / right stick.", "Стройка: всегда здание.\nКарта: WASD / правый стик.", "Baumodus: immer Gebäude.\nKarte: WASD / R-Stick.", "建造模式始终建筑居中。\nWASD / 右摇杆平移地图。" } },
		{ "ptr.zoom", new[] { "Mouse wheel zoom", "Зум колесом", "Mausrad-Zoom", "鼠标滚轮缩放" } },
		{ "ptr.mpInfo", new[] { "Settings are per player,\ncollisions + softcore: host.", "Настройки у каждого свои,\nколлизии и мягкий — у хоста.", "Jeder hat eigene Optionen,\nKollision, Softcore: Host.", "每位玩家使用自己的设置，\n碰撞和软核模式以房主为准。" } },
		{ "ptr.mpInfo2", new[] { "Multiplayer: everyone needs\nthe same mod version.", "Мультиплеер: у всех должна\nбыть одна версия мода.", "Mehrspieler: alle brauchen\ndieselbe Mod-Version.", "联机时所有玩家\n需要相同版本的 mod。" } },
		{ "ptr.softcore", new[] { "Softcore mode", "Мягкий режим", "Softcore-Modus", "软核模式" } },
		{ "ptr.softcoreInfo", new[] { "Losing won't end the run:\nretry like on days 1–3.", "Проигрыш не конец забега:\nдень можно начать заново.", "Verlust beendet Lauf nicht:\nTag neu wie an Tag 1–3.", "任何一天失败都不再结束存档，\n可像前三天一样从当天重来。" } },
		{ "ptr.softcoreInfo2", new[] { "Declining it ends the run.\nMultiplayer: host decides.", "Отказ завершает забег.\nМультиплеер: решает хост.", "Ablehnen beendet den Lauf.\nMehrspieler: Host bestimmt.", "放弃重来即结束存档。\n联机时以房主设置为准。" } },
		{ "ptr.softcoreRetryTitle", new[] { "Want to try again?", "Хотите попробовать ещё раз?", "Noch einmal versuchen?", "你想再重来一次吗？" } },
		{ "ptr.softcoreRetryBody", new[] { "The restaurant didn't make it. Restart from the start of today?", "Ресторан не выстоял. Начать заново с начала сегодняшнего дня?", "Das Restaurant hat es nicht geschafft. Ab dem Beginn des heutigen Tages neu starten?", "餐厅撑不下去了。要从今天开始前重新来过吗？" } },
		{ "ptr.dayFlow", new[] { "Day flow", "Ход дня", "Tagesablauf", "营业流程" } },
		{ "ptr.dayEnd", new[] { "End day manually", "Конец дня по K", "Tagesende manuell", "手动结束一天" } },
		{ "ptr.dayEndInfo", new[] { "After service: keep working;\nready up (K) to end the day.", "После смены кухня открыта,\nпока все не нажмут K.", "Nach Service bleibt Küche\noffen, bis alle K drücken.", "营业结束后先打烊，继续干活，\n所有人按 K 读条后才进入准备。" } },
		{ "ptr.dayEndInfo2", new[] { "Off = vanilla: prep at once.\nMultiplayer: host decides.", "Выкл. = как в игре.\nМультиплеер: решает хост.", "Aus = wie im Spiel.\nMehrspieler: Host bestimmt.", "关闭 = 原版：立即进入准备。\n联机时以房主设置为准。" } },
		{ "dayend.closed", new[] { "Closed for today", "На сегодня закрыто", "Für heute geschlossen", "今天已打烊" } },
		{ "dayend.hint", new[] { "Press {0} to end the day", "Нажмите {0}, чтобы завершить день", "{0} drücken, um den Tag zu beenden", "按 {0} 结束今天" } },
		{ "ptr.on", new[] { "On", "Вкл", "An", "开" } },
		{ "ptr.off", new[] { "Off", "Выкл", "Aus", "关" } },
		{ "ptr.tile", new[] { "tile", "кл.", "Feld", "格" } },
		{ "ptr.tiles", new[] { "tiles", "кл.", "Felder", "格" } },
		{ "ptr.camPlayer", new[] { "Camera: player", "Камера: игрок", "Kamera: Spieler", "镜头：人物居中" } },
		{ "ptr.camBuilding", new[] { "Camera: building", "Камера: здание", "Kamera: Gebäude", "镜头：建筑居中" } },
		{ "ptr.collTitle", new[] { "Collisions (shared)", "Коллизии (общие)", "Kollisionen (alle)", "碰撞（全员共享）" } },
		{ "ptr.collPlayers", new[] { "Players", "Игроки", "Spieler", "玩家碰撞" } },
		{ "ptr.collCustomers", new[] { "Customers", "Посетители", "Kunden", "顾客碰撞" } },
		{ "ptr.collDoors", new[] { "Doors", "Двери", "Türen", "房门碰撞" } },
		{ "ptr.collBuilding", new[] { "Walls & appliances", "Стены и мебель", "Wände & Geräte", "建筑碰撞" } },
		{ "ptr.collInfo", new[] { "Off: chefs pass, doors open.\nThe host's settings apply.", "Выкл = проходят насквозь.\nДействуют настройки хоста.", "Aus = hindurch, Türen auf.\nGemeinsam: Es gilt der Host.", "关 = 可直接穿过，房门让开。\n以房主设置为准，任何人可改。" } },
		{ "ptr.collOriginal", new[] { "Original mods run here:", "Здесь ведут исходные моды:", "Hier laufen Originalmods:", "本机由原 mod 接管：" } },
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
