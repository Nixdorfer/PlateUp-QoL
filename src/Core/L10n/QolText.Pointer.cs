namespace PlateUpQoL.Core.L10n;

/// <summary>
/// Batch 3 WP10 texts: the "ping at the pointer" option (F1 → Character → Pointer &amp; interaction). Same shape as
/// QolText.Facility (<c>D(key, en, zhHans, de, ru)</c>; the ru column only until WP02 drops Russian).
/// </summary>
public static partial class QolText
{
	private static void AddPointer()
	{
		D("set.builder.pointer.pingAtPointer", "Ping (L) at the pointer", "L 键标记在指针处", "Markieren (L) am Zeiger", "Метка (L) у указателя");
		D("set.builder.pointer.pingAtPointer.info", "L marks the spot under the mouse, at any distance.\nFar appliances show their info card / window too.", "按 L 标记鼠标所指处，不限距离、可隔墙。\n远处的设备也会显示信息卡 / 打开窗口。", "L markiert die Stelle unter der Maus, beliebig weit.\nAuch entfernte Geräte zeigen Infokarte / Fenster.", "L ставит метку под мышью на любом расстоянии.\nДальние устройства тоже показывают карточку / окно.");
	}
}
