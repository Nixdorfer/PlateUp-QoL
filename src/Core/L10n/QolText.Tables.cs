namespace PlateUpQoL.Core.L10n;

/// <summary>
/// WP06 texts: dining tables (Facilities › Dining tables). Contract shape <c>Def(key, en, zhHans, de)</c> through the WP01 helper
/// <c>D</c> (QolText.Facility.cs); its last (Russian) argument only feeds the current offline tests and goes away with WP02.
/// </summary>
public static partial class QolText
{
	private static void AddTables()
	{
		D("page.tables/merge", "Joining tables", "拼桌", "Tische verbinden", "Объединение столов");
		D("set." + "tables.merge.sameAxis", "Join only tables with the same facing", "同朝向的餐桌才拼桌", "Nur gleich ausgerichtete Tische verbinden", "Объединять только столы с одной ориентацией");
		D("set." + "tables.merge.sameAxis.info", "Up/down tables join each other, left/right ones too, never across.\nA table put down takes the facing of the table it touches.", "上下朝向互拼、左右朝向互拼，两者不拼。\n放下的餐桌沿用相邻餐桌的朝向。", "Hoch/runter verbinden sich, links/rechts auch, nie gemischt.\nEin abgestellter Tisch übernimmt die Richtung des Nachbarn.", "Вверх/вниз объединяются, влево/вправо тоже, но не между собой.\nПоставленный стол берёт ориентацию соседнего.");
		D("set." + "tables.axisOverlay", "Show the table facing at night", "夜间显示餐桌朝向", "Tischrichtung nachts anzeigen", "Показывать ориентацию столов ночью");
		D("set." + "tables.axisOverlay.info", "A thin line on every joinable table along its facing (only on your screen).", "在可拼的餐桌上沿朝向画一条细线（只在你的屏幕上）。", "Eine dünne Linie auf jedem verbindbaren Tisch (nur bei dir).", "Тонкая линия на каждом столе вдоль ориентации (только у вас).");
	}
}
