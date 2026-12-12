using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Controllers;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RestaurantFreeBuild.CameraControl;

/// <summary>
/// Decides whether the mouse wheel / X key belong to some UI instead of the camera:
/// pointer over uGUI, IMGUI interaction, a focused text field, a local player's input being
/// consumed or locked (pause menu, modals that use an input consumer), and other mods' open
/// flags found by reflection (fail-safe when the mod or the member is absent).
/// </summary>
public static class UiBlockers
{
	/// <summary>Extra hooks; PointerFeature adds FreeBuild's <c>EditMode.CapturesMouse</c> (edit mode open or pointer over its HUD).</summary>
	public static readonly List<Func<bool>> Extra = new List<Func<bool>>();

	/// <summary>(type full name, static bool property or field) of known modal flags, checked by reflection.</summary>
	private static readonly (string type, string member)[] KnownFlags = new(string, string)[]
	{
		("AppliancePicker.ApplianceGUI", "IsOpen"),
		("AppliancePicker.ApplianceGUI", "IsSearchFocused"),
		("AppliancePicker.Main", "ShowMenu"),
		("AppliancePicker.InputBlocker", "IsBlocking"),
		("KitchenCardsManager.CardsModal", "IsOpen"),
		("KitchenCardsManager.CardBrowserView", "IsOpen"),
		("KitchenCardsManager.CardsManagerController", "IsOpen"),
		("KitchenCardsManager.CardsManagerController", "IsBrowserOpen"),
		("KitchenCardsManager.Main", "IsBrowserOpen"),
		("KitchenCardsManager.Main", "IsOpen")
	};

	private static List<Func<bool>> Resolved;

	private static float NextResolve;

	private static FieldInfo PlayersField;

	public static bool Any()
	{
		try
		{
			return PointerOverUi() || TextInputFocused() || GUIUtility.hotControl != 0 || ModalFlagSet() || LocalInputBlocked();
		}
		catch
		{
			return true;
		}
	}

	public static bool PointerOverUi()
	{
		EventSystem current = EventSystem.current;
		return current != null && current.IsPointerOverGameObject();
	}

	public static bool TextInputFocused()
	{
		EventSystem current = EventSystem.current;
		GameObject selected = current != null ? current.currentSelectedGameObject : null;
		if (selected == null)
		{
			return false;
		}
		foreach (Component component in selected.GetComponents<Component>())
		{
			if (component != null && component.GetType().Name.IndexOf("InputField", StringComparison.Ordinal) >= 0)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Something other than FreeBuild's own editor owns the keyboard/mouse: a focused text field,
	/// another mod's modal (F6 picker, F7 cards manager) or a locked/consumed local player (pause
	/// menu). Used to ignore F8 then. Fail-safe: false on errors so F8 never gets stuck.
	/// </summary>
	public static bool OtherUiOpen()
	{
		try
		{
			return TextInputFocused() || ForeignFlagSet() || LocalInputBlocked();
		}
		catch
		{
			return false;
		}
	}

	public static bool ModalFlagSet()
	{
		foreach (Func<bool> hook in Extra)
		{
			try
			{
				if (hook())
				{
					return true;
				}
			}
			catch
			{
			}
		}
		return ForeignFlagSet();
	}

	/// <summary>Other mods' public static "open" flags (reflection, absent mods are skipped).</summary>
	public static bool ForeignFlagSet()
	{
		if (Resolved == null || Time.realtimeSinceStartup >= NextResolve)
		{
			Resolve();
		}
		foreach (Func<bool> flag in Resolved)
		{
			try
			{
				if (flag())
				{
					return true;
				}
			}
			catch
			{
			}
		}
		return false;
	}

	/// <summary>Any local player whose input a consumer terminated this frame, or who is locked by a menu.</summary>
	public static bool LocalInputBlocked()
	{
		BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
		if (source == null)
		{
			return false;
		}
		if (source.GlobalLock.IsLocked)
		{
			return true;
		}
		if (PlayersField == null)
		{
			PlayersField = typeof(BaseInputSource).GetField("Players", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
		}
		if (!(PlayersField?.GetValue(source) is IDictionary players))
		{
			return false;
		}
		foreach (object value in players.Values)
		{
			if (value is PlayerData data)
			{
				if (data.Lock != null && data.Lock.IsLocked)
				{
					return true;
				}
				if (data.InputState.MenuTrigger == ButtonState.Consumed && data.InputState.GrabAction == ButtonState.Consumed)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static void Resolve()
	{
		NextResolve = Time.realtimeSinceStartup + 5f;
		List<Func<bool>> list = new List<Func<bool>>();
		foreach ((string typeName, string member) in KnownFlags)
		{
			Type type = FindType(typeName);
			if (type == null)
			{
				continue;
			}
			PropertyInfo property = type.GetProperty(member, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (property != null && property.PropertyType == typeof(bool) && property.GetGetMethod(nonPublic: true) != null)
			{
				list.Add(() => (bool)property.GetValue(null, null));
				continue;
			}
			FieldInfo field = type.GetField(member, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null && field.FieldType == typeof(bool))
			{
				list.Add(() => (bool)field.GetValue(null));
			}
		}
		Resolved = list;
	}

	private static Type FindType(string fullName)
	{
		foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
		{
			Type type;
			try
			{
				type = assembly.GetType(fullName, throwOnError: false);
			}
			catch
			{
				continue;
			}
			if (type != null)
			{
				return type;
			}
		}
		return null;
	}
}
