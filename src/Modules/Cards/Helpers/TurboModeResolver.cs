using System;
using System.Reflection;
using KitchenData;

namespace PlateUpQoL.Cards.Helpers;

internal static class TurboModeResolver
{
	private static object _data;

	private static bool _checked;

	private static int _settingId;

	private static bool _failed;

	internal static string Warning
	{
		get
		{
			if (_failed)
			{
				return CMText.Choose("Turbo compatibility could not be verified. The game's original card pack is being preserved.", "无法确认 Turbo 模式兼容性，已保留游戏原生卡包。", "Turbo-Kompatibilität konnte nicht geprüft werden. Das originale Kartenpaket des Spiels bleibt erhalten.");
			}
			return "";
		}
	}

	internal static bool TryGetSettingId(out int id)
	{
		id = 0;
		if (GameData.Main == null)
		{
			return false;
		}
		if (_data != GameData.Main)
		{
			_data = GameData.Main;
			_checked = false;
		}
		if (!_checked)
		{
			_checked = true;
			_failed = !TryReadReference(typeof(AssetReference), "MarchSetting", out _settingId) || !GameData.Main.TryGet<RestaurantSetting>(_settingId, out var output) || output == null;
			if (_failed)
			{
				CardsModule.LogWarning("Unable to resolve the game's AssetReference.MarchSetting; Whitelist pack replacement is disabled.");
			}
		}
		if (_failed)
		{
			return false;
		}
		id = _settingId;
		return true;
	}

	internal static bool TryReadReference(Type referenceType, string name, out int id)
	{
		id = 0;
		if (referenceType == null)
		{
			return false;
		}
		FieldInfo field = referenceType.GetField(name, BindingFlags.Static | BindingFlags.Public);
		if (field == null || field.FieldType != typeof(int))
		{
			return false;
		}
		try
		{
			id = (int)field.GetValue(null);
			return id != 0;
		}
		catch (Exception ex) when (ex is MemberAccessException || ex is TargetException || ex is TypeInitializationException)
		{
			return false;
		}
	}
}
