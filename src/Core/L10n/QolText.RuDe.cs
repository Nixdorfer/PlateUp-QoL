namespace PlateUpQoL.Core.L10n;

/// <summary>Russian and German texts of the Core / settings keys (added after the en / zh rows; zh-Hant falls back to zh-Hans).</summary>
public static partial class QolText
{
	/// <summary>Fills ru / de of an existing key (unknown keys are ignored, so a renamed key never adds a label-less row).</summary>
	private static void R(string key, string ru, string de)
	{
		if (Table.TryGetValue(key, out string[] row))
		{
			row[(int)QolLang.Ru] = ru;
			row[(int)QolLang.De] = de;
		}
	}

	private static void AddRuDe()
	{
		// ---------------------------------------------------------------- core
		R("ui.search", "Поиск настроек…", "Einstellungen suchen…");
		R("ui.on", "Вкл", "An");
		R("ui.off", "Выкл", "Aus");
		R("ui.reset", "Сброс", "Standard");
		R("ui.resetPage", "Сбросить страницу", "Seite zurücksetzen");
		R("ui.badge.host", "Хост", "Host");
		R("ui.badge.shared", "Общее", "Geteilt");
		R("ui.badge.perPlayer", "У каждого", "Pro Spieler");
		R("ui.hostDecides", "Решает хост", "Legt der Host fest");
		R("ui.confirm", "Нажмите ещё раз", "Zum Bestätigen erneut klicken");
		R("ui.noResults", "Ничего не найдено.", "Keine Treffer.");
		R("ui.status", "{0} / Esc — закрыть · изменения сразу", "{0} / Esc schließt · wirkt sofort");
		R("ui.pressKey", "Нажмите клавишу… (Esc — отмена)", "Taste drücken… (Esc bricht ab)");
		R("ui.keyTaken", "{0} уже занята: «{1}»", "{0} ist schon belegt: „{1}“");
		R("ui.keyReserved", "{0} — клавиша игры", "{0} ist eine Spieltaste");
		R("ui.notWired", "Пока недоступно", "Noch nicht verfügbar");
		R("ui.moduleOff", "Модуль выключен", "Modul ist aus");
		R("ui.parentOff", "Нужно «{0}»", "Benötigt „{0}“");
		R("ui.rejected", "Хост отклонил: {0}", "Host abgelehnt: {0}");
		R("ui.searchResults", "Поиск", "Suche");
		R("unit.seconds", "{0} с", "{0} s");
		R("unit.tiles", "{0} клет.", "{0} Felder");
		R("unit.times", "{0}×", "{0}×");
		R("unit.ms", "{0} мс", "{0} ms");
		R("unit.degrees", "{0}°", "{0}°");

		R("page.general", "Общие", "Allgemein");
		R("page.general/modules", "Модули", "Module");
		R("page.general/hotkeys", "Клавиши", "Tasten");
		R("page.general/ui", "Интерфейс", "Oberfläche");
		R("page.general/net", "Сетевая игра", "Mehrspieler");
		R("page.general/diagnostics", "Диагностика", "Diagnose");
		R("page.general/maintenance", "Обслуживание", "Wartung");
		R("page.builder", "Стройка", "Bauen");
		R("page.builder/pointer", "Указатель", "Zeiger");
		R("page.builder/itemSwap", "Обмен предметов", "Gegenstandstausch");
		R("page.builder/camera", "Камера", "Kamera");
		R("page.builder/collision", "Столкновения", "Kollisionen");
		R("page.builder/softcore", "Мягкий режим", "Softcore");
		R("page.builder/dayEnd", "Конец дня", "Tagesende");
		R("page.builder/editor", "Редактор (F8)", "Layout-Editor (F8)");
		R("page.builder/buildMode", "Режим стройки", "Baumodus");
		R("page.picker", "Оборудование", "Geräte");
		R("page.picker/window", "Окно выбора (F6)", "Geräteauswahl (F6)");
		R("page.picker/spawn", "Появление", "Erzeugen");
		R("page.picker/deleter", "Удаление", "Löschzone");
		R("page.picker/loadout", "Стартовый набор", "Startausstattung");
		R("page.picker/nightShop", "Ночной магазин", "Nachtladen");
		R("page.cards", "Карты", "Karten");
		R("ui.openWindow", "Открыть", "Öffnen");
		R("page.system", "Система", "System");
		R("page.gameplay", "Игровой процесс", "Spielablauf");
		R("page.character", "Персонаж", "Figur");
		R("page.build", "Стройка", "Bauen");
		R("page.system/modules", "Модули", "Module");
		R("page.system/hotkeys", "Клавиши", "Tasten");
		R("page.system/ui", "Интерфейс", "Oberfläche");
		R("page.system/net", "Сетевая игра", "Mehrspieler");
		R("page.system/maintenance", "Обслуживание", "Wartung");
		R("page.gameplay/general", "Общие", "Allgemein");
		R("page.gameplay/nightShop", "Ночной магазин", "Nachtladen");
		R("page.gameplay/loadout", "Начало забега", "Startkonfiguration");
		R("page.gameplay/desks", "Столы", "Tische");
		R("page.character/pointer", "Указатель и действия", "Zeiger & Interaktion");
		R("page.character/collision", "Столкновения", "Kollisionen");
		R("page.character/camera", "Камера", "Kamera");
		R("page.build/buildMode", "Режим стройки", "Baumodus");
		R("page.build/editor", "Редактор (F8)", "Layout-Editor (F8)");
		R("page.build/picker", "Выбор оборудования (F6)", "Geräteauswahl (F6)");
		R("page.build/deleter", "Удаление", "Löschzone");
		R("set.builder.pointer.walkThroughWalls.info", "Ваш повар проходит сквозь стены, окна и двери\n(оборудование мешает). Только для вас.", "Dein Koch geht durch Wände, Durchreichen und Türen\n(Geräte blockieren weiter). Nur für dich.");
		R("set.builder.buildMode.autoEnter.info", "В сетевой игре у каждого игрока своё.", "Im Mehrspieler für jeden Spieler einzeln.");
		R("set.picker.loadout.originalFurniture.info", "Выкл = новый забег без стоек, столов …\n(оборудование для блюда остаётся).", "Aus = neuer Lauf ohne Theken, Tische …\n(Geräte für das Gericht bleiben).");
		R("page.cards/rules", "Режим и правила", "Modus & Regeln");
		R("page.cards/window", "Окно карт (F7)", "Kartenfenster (F7)");
		R("page.cards/hold", "Удержание", "Haltezeiten");
		R("page.cards/maintenance", "Сброс", "Zurücksetzen");
		R("page.desks", "Столы", "Tische");
		R("page.desks/targeting", "Радиус и приоритет", "Reichweite & Priorität");
		R("page.desks/upgrade", "Выбор улучшения", "Upgrade-Wahl");
		R("page.desks/types", "Типы столов", "Tischarten");
		R("page.desks/net", "Сетевая игра", "Mehrspieler");

		// ---------------------------------------------------------------- general
		R("set.general.module.builder", "Стройка (указатель, камера, столкновения …)", "Bauen (Zeiger, Kamera, Kollisionen …)");
		R("set.general.module.picker", "Оборудование (выбор, набор, магазин …)", "Geräte (Auswahl, Start, Nachtladen …)");
		R("set.general.module.cards", "Менеджер карт", "Karten-Manager");
		R("set.general.module.desks", "Столы и шкафы чертежей", "Tische & Bauplanschränke");
		R("set.general.module.builder.info", "Выкл = сразу как в оригинале.\nПерезапуск не нужен.", "Aus = sofort wie im Original.\nKein Neustart nötig.");
		R("set.general.hotkeys.settings", "Настройки (это окно)", "Einstellungen (dieses Fenster)");
		R("set.general.hotkeys.desks", "Окно столов", "Tischfenster");
		R("set.general.hotkeys.picker", "Выбор оборудования", "Geräteauswahl");
		R("set.general.hotkeys.cards", "Окно карт", "Kartenfenster");
		R("set.general.hotkeys.editor", "Редактор планировки", "Layout-Editor");
		R("set.general.hotkeys.centreCamera", "Камера: повар / здание", "Kamera: Koch / Gebäude");
		R("set.general.hotkeys.facingPointer", "Смотреть на указатель", "Zum Mauszeiger schauen");
		R("set.general.hotkeys.buildMode", "Режим стройки", "Baumodus");
		R("set.general.hotkeys.deleterZone", "Поставить зону удаления", "Löschzone setzen");
		R("set.general.hotkeys.deleterDelete", "Удалить всё в зоне", "Alles in der Zone löschen");
		R("set.general.ui.scale", "Масштаб окон", "Fenstergröße");
		R("set.general.ui.scale.info", "Для F1, F5, F6 и F7.\n1.0 = по размеру экрана.", "Gilt für F1, F5, F6 und F7.\n1.0 = automatisch.");
		R("set.general.toast.seconds", "Время уведомлений", "Anzeigedauer Hinweise");
		R("set.general.toast.position", "Место уведомлений", "Position der Hinweise");
		R("set.general.toast.position.topRight", "Справа вверху", "Oben rechts");
		R("set.general.toast.position.bottomRight", "Справа внизу", "Unten rechts");
		R("set.general.net.clientsEdit", "Игроки меняют настройки хоста", "Spieler ändern Host-Einstellungen");
		R("set.general.net.clientsEdit.info", "Общие настройки может менять каждый.\nНастройки хоста — только если включено.", "Geteilte Einstellungen: immer änderbar.\nHost-Einstellungen nur wenn an.");
		R("set.general.debug.verboseLog", "Подробный журнал", "Ausführliches Log");
		R("act.general.openFolder", "Открыть папку настроек", "Einstellungsordner öffnen");
		R("act.general.resetAll", "Сбросить все настройки", "Alles zurücksetzen");

		// ---------------------------------------------------------------- builder
		R("set.builder.pointer.enabled", "Указатель мыши", "Mauszeiger");
		R("set.builder.pointer.enabled.info", "Повар смотрит и тянется к мыши.\nВыкл = как в оригинале.", "Koch schaut und greift zur Maus.\nAus = wie im Original.");
		R("set.builder.pointer.facing", "Смотреть на указатель (C)", "Zum Zeiger schauen (C)");
		R("set.builder.pointer.armLength", "Длина руки", "Armlänge");
		R("set.builder.pointer.armLength.info", "Как далеко тянется повар.\n1 = 8 клеток вокруг.", "Wie weit der Koch greift.\n1 = die 8 Felder ringsum.");
		R("set.builder.pointer.wallsBlockReach", "Стены мешают тянуться", "Wände blockieren Reichweite");
		R("set.builder.pointer.walkThroughWalls", "Ходить сквозь стены", "Durch Wände gehen");
		R("set.builder.itemSwap.enabled", "Обмен левой кнопкой", "Tausch mit Linksklick");
		R("set.builder.itemSwap.enabled.info", "Если в оригинале ничего не происходит,\nвзятие меняет предметы местами.", "Wenn sonst nichts passiert, tauscht\nGreifen die Gegenstände.");
		R("set.builder.camera.playerCentredFeature", "Камера на поваре (X)", "Kamera am Koch (X)");
		R("set.builder.camera.centre.play", "Центр в игре", "Zentrierung im Spiel");
		R("set.builder.camera.centre.editor", "Центр в редакторе", "Zentrierung im Editor");
		R("set.builder.camera.centre.play.auto", "Авто", "Automatisch");
		R("set.builder.camera.centre.play.map", "Здание", "Gebäude");
		R("set.builder.camera.centre.play.player", "Повар", "Koch");
		R("set.builder.camera.centre.editor.auto", "Авто", "Automatisch");
		R("set.builder.camera.centre.editor.map", "Здание", "Gebäude");
		R("set.builder.camera.centre.editor.player", "Повар", "Koch");
		R("set.builder.camera.centre.play.info", "В режиме стройки — всегда здание.\nАвто = повар, если здание большое.", "Baumodus: immer am Gebäude.\nAutomatisch = Koch bei großem Gebäude.");
		R("set.builder.camera.autoCentreWidth", "Авто: шире чем", "Automatisch: breiter als");
		R("set.builder.camera.autoCentreHeight", "Авто: глубже чем", "Automatisch: tiefer als");
		R("set.builder.camera.transitionMs", "Время перехода камеры", "Kamerawechsel-Dauer");
		R("set.builder.camera.wheelZoom", "Зум колесом мыши", "Zoom mit Mausrad");
		R("set.builder.camera.zoomMin", "Ближний зум", "Nächster Zoom");
		R("set.builder.camera.zoomMax", "Дальний зум", "Weitester Zoom");
		R("set.builder.collision.players", "Игроки сталкиваются", "Spieler kollidieren");
		R("set.builder.collision.customers", "Посетители сталкиваются", "Kunden kollidieren");
		R("set.builder.collision.doors", "Двери сталкиваются", "Türen kollidieren");
		R("set.builder.collision.doorOpenAngle", "Угол открытия двери", "Türöffnungswinkel");
		R("set.builder.collision.doorOpenAngle.info", "Когда двери без столкновений:\nна сколько дверь отходит.", "Wenn Türen nicht kollidieren:\nso weit schwingen sie auf.");
		R("set.builder.softcore.enabled", "Мягкий режим", "Softcore-Modus");
		R("set.builder.softcore.enabled.info", "Проигранный день всегда можно повторить\n(в оригинале только дни 1–3).", "Ein verlorener Tag ist immer wiederholbar\n(Original: nur Tag 1–3).");
		R("set.builder.dayEnd.manual", "Завершать день вручную", "Tag manuell beenden");
		R("set.builder.dayEnd.manual.info", "Табличка «Закрыто»; работайте дальше,\nудерживайте K для подготовки.", "Schild „Heute geschlossen“; weiterarbeiten,\nK halten für die Vorbereitung.");
		R("set.builder.editor.enabled", "Редактор (F8)", "Layout-Editor (F8)");
		R("set.builder.editor.chargeCosts", "Платная стройка", "Bau kostet Geld");
		R("set.builder.editor.layer.furniture", "Слой мебели", "Möbel-Ebene");
		R("set.builder.editor.layer.furniture.hidden", "Скрыт", "Versteckt");
		R("set.builder.editor.layer.furniture.ghost", "Призрак", "Transparent");
		R("set.builder.editor.layer.furniture.normal", "Обычный", "Normal");
		R("set.builder.editor.layer.rooms", "Показывать комнаты", "Räume anzeigen");
		R("set.builder.editor.layer.draft", "Вид черновика", "Entwurfsansicht");
		R("set.builder.editor.layer.draft.original", "Исходный", "Original");
		R("set.builder.editor.layer.draft.compare", "Сравнение", "Vergleich");
		R("set.builder.editor.layer.draft.draft", "Черновик", "Entwurf");
		R("set.builder.editor.backups.keep", "Резервных копий", "Layout-Backups");
		R("set.builder.editor.backups.keep.info", "Сколько новых копий хранить в FreeBuildBackups.\n0 = хранить все.", "Neueste Backups in FreeBuildBackups.\n0 = alle behalten.");
		R("set.builder.buildMode.enabled", "Улучшенный режим стройки", "Baumodus-Änderungen");
		R("set.builder.buildMode.enabled.info", "Выкл = как в оригинале (удерживать L,\nулучшение штаба, экскаватор).", "Aus = Original-Baumodus (L halten,\nHQ-Upgrade, Bagger).");
		R("set.builder.buildMode.autoEnter", "Подготовка в режиме стройки", "Vorbereitung im Baumodus starten");
		R("set.builder.buildMode.tabToggle", "Tab переключает стройку", "Tab schaltet Baumodus");
		R("set.builder.buildMode.readyWithK", "K = готов в режиме стройки", "K = bereit im Baumodus");
		R("set.builder.buildMode.wasdPan", "WASD двигает камеру", "WASD schwenkt die Kamera");
		R("set.builder.buildMode.keyboardPingOnly", "Удержание L — только метка", "L halten markiert nur (Tastatur)");
		R("set.builder.buildMode.noExcavator", "Без экскаватора у двери", "Kein Bagger an der Tür");

		// ---------------------------------------------------------------- picker
		R("set.picker.window.enabled", "Выбор оборудования (F6)", "Geräteauswahl (F6)");
		R("set.picker.window.viewMode", "Вид списка", "Listenansicht");
		R("set.picker.window.viewMode.categories", "Категории", "Kategorien");
		R("set.picker.window.viewMode.alphabetical", "По алфавиту", "Alphabetisch");
		R("set.picker.window.pageSize", "На странице", "Pro Seite");
		R("act.picker.clearFavourites", "Очистить избранное", "Favoriten leeren");
		R("set.picker.spawn.originalPrice", "По исходной цене", "Zum Originalpreis");
		R("set.picker.spawn.originalPrice.info", "Выкл = оборудование бесплатно.", "Aus = erzeugte Geräte sind gratis.");
		R("set.picker.spawn.doorStack", "Стопкой у двери, если тесно", "Bei Platzmangel an der Tür stapeln");
		R("set.picker.spawn.doorStack.info", "У двери → внутри → стопкой перед дверью.\nНичего не пропадает.", "Tür → innen → gestapelt vor der Tür.\nNichts geht verloren.");
		R("set.picker.spawn.toasts", "Уведомления о появлении", "Hinweise beim Erzeugen");
		R("set.picker.deleter.enabled", "Удаление (Home / Delete)", "Löschzone (Home / Delete)");
		R("set.picker.deleter.refund", "Возврат стоимости", "Kaufpreis erstatten");
		R("set.picker.deleter.size", "Размер зоны", "Zonengröße");
		R("set.picker.loadout.enabled", "Стартовый набор", "Startausstattung");
		R("set.picker.loadout.enabled.info", "Каждый забег начинается с этих чертежей.\nСписок — в F6.", "Jeder Lauf startet mit diesen Bauplänen.\nListe in F6 bearbeiten.");
		R("set.picker.loadout.originalFurniture", "Оставить исходную мебель", "Original-Startmöbel behalten");
		R("set.picker.loadout.paidBlueprints", "Чертежи по исходной цене", "Baupläne zum Originalpreis");
		R("set.picker.loadout.paidBlueprints.info", "Чертежи набора стоят исходную цену; без исходной мебели\nеё стойки, столы … приходят такими чертежами. Выкл = бесплатно.", "Startbaupläne kosten den Originalpreis; ohne Original-Möbel\nkommen deren Theken, Tische … als solche Baupläne. Aus = gratis.");
		R("set.picker.loadout.maxPerEntry", "Макс. на предмет", "Max. pro Gerät");
		R("set.picker.loadout.maxTotal", "Макс. всего", "Max. insgesamt");
		R("set.picker.nightShop.mode", "Ночные чертежи", "Nächtliche Baupläne");
		R("set.picker.nightShop.mode.random", "Случайно (оригинал)", "Zufällig (Original)");
		R("set.picker.nightShop.mode.freePurchase", "Свободная покупка", "Freier Kauf");
		R("set.picker.nightShop.mode.info", "Свободная покупка: все выбирают в магазине;\nпустая корзина — пропуск.", "Freier Kauf: alle kaufen im Nachtladen;\nleerer Korb = passen.");
		R("set.picker.nightShop.maxPerItem", "Корзина: макс. на предмет", "Korb: max. pro Artikel");
		R("set.picker.nightShop.maxTotal", "Корзина: макс. всего", "Korb: max. insgesamt");
		R("set.picker.nightShop.closeWhenAllReady", "Закрыть, когда все готовы", "Schließen, wenn alle bereit");
		R("set.picker.nightShop.autoOpen", "Открывать магазин ночью", "Laden nachts selbst öffnen");

		// ---------------------------------------------------------------- cards
		R("set.cards.mode", "Режим", "Modus");
		R("set.cards.mode.vanilla", "Оригинал", "Original");
		R("set.cards.mode.blacklist", "Чёрный список", "Blacklist");
		R("set.cards.mode.whitelist", "Белый список", "Whitelist");
		R("set.cards.resetMode", "Вернуть оригинал", "Zurück zum Original");
		R("set.cards.resetMode.never", "Никогда", "Nie");
		R("set.cards.resetMode.newRun", "Новый забег", "Neuer Lauf");
		R("set.cards.resetMode.hq", "В штабе", "Im HQ");
		R("set.cards.groups", "Группы карт", "Kartengruppen");
		R("set.cards.groups.all", "Все", "Alle");
		R("set.cards.groups.vanilla", "Оригинал", "Original");
		R("set.cards.groups.modded", "Моды", "Mods");
		R("set.cards.dayInterval", "Карта каждые N дней", "Karte alle N Tage");
		R("set.cards.dayInterval.info", "-1 = как в игре, 0 = без карт.", "-1 = Spielstandard, 0 = keine Karten.");
		R("set.cards.preventInvalidCombos", "Запрет несовместимых карт", "Ungültige Kombis verhindern");
		R("set.cards.window.enabled", "Окно карт (F7)", "Kartenfenster (F7)");
		R("set.cards.window.dishGrouping", "Группировка блюд", "Gerichte gruppieren");
		R("set.cards.window.dishGrouping.byGroup", "По группе", "Nach Gruppe");
		R("set.cards.window.dishGrouping.byDishType", "По типу блюда", "Nach Gerichtart");
		R("act.cards.openWindow", "Открыть окно карт", "Kartenfenster öffnen");
		R("act.cards.clearFavourites", "Очистить избранное", "Favoriten leeren");
		R("set.cards.hold.enableDisable", "Удерж.: вкл / выкл", "Halten: an / aus");
		R("set.cards.hold.addRemove", "Удерж.: добавить / убрать", "Halten: hinzu / weg");
		R("set.cards.hold.autoAdd", "Удерж.: автодобавление", "Halten: auto. hinzufügen");
		R("act.cards.resetAll", "Сбросить настройки карт", "Karteneinstellungen zurücksetzen");

		// ---------------------------------------------------------------- desks
		R("set.desks.targeting.enabled", "Цели столов (радиус и приоритет)", "Tischziele (Reichweite & Priorität)");
		R("set.desks.targeting.enabled.info", "Выкл = столы выбирают шкафы как в оригинале.", "Aus = Tische wählen Schränke wie im Original.");
		R("set.desks.range", "Радиус столов", "Tischreichweite");
		R("set.desks.range.adjacent", "Рядом (оригинал)", "Angrenzend (Original)");
		R("set.desks.range.room", "Та же комната", "Gleicher Raum");
		R("set.desks.range.restaurant", "Весь ресторан", "Ganzes Restaurant");
		R("set.desks.priority.enabled", "Список приоритета", "Prioritätsliste nutzen");
		R("set.desks.priority.noSharedTarget", "Столы одного типа не делят шкаф", "Gleiche Tische teilen keinen Schrank");
		R("set.desks.priority.newCabinet", "Новые шкафы", "Neue Schränke");
		R("set.desks.priority.newCabinet.appendEnabled", "В конец, вкл", "Ans Ende, an");
		R("set.desks.priority.newCabinet.appendDisabled", "В конец, выкл", "Ans Ende, aus");
		R("set.desks.priority.newCabinet.top", "Первыми", "Zuerst");
		R("set.desks.upgradeChoice.enabled", "Выбор результата улучшения", "Upgrade-Ergebnis wählen");
		R("set.desks.upgradeChoice.enabled.info", "Однократно: после улучшения шкаф\nне отвечает исследовательским столам.", "Einmalig: nach dem Upgrade ignoriert\nder Schrank Forschungstische.");
		R("set.desks.type.research", "Исследовательский стол", "Forschungstisch");
		R("set.desks.type.discount", "Стол скидок", "Rabatttisch");
		R("set.desks.type.copy", "Копировальный стол", "Kopiertisch");
		R("set.desks.type.enchant", "Стол зачарования", "Verzauberungstisch");
		R("set.desks.net.clientsEdit", "Игроки меняют настройки столов", "Spieler ändern Tisch-Einstellungen");
	}
}
