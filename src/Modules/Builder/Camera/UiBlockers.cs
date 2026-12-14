using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Controllers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PlateUpQoL.Builder.CameraControl;

/// <summary>
/// Decides whether the mouse wheel / X key / C key belong to some UI instead of the camera / facing hotkey:
/// pointer over uGUI, IMGUI interaction, a focused text field, a local player's input being
/// consumed or locked (pause menu, modals that use an input consumer), and other mods' open
/// flags found by reflection (fail-safe when the mod or the member is absent).
/// </summary>
public static class UiBlockers
{
	/// <summary>Extra hooks; PointerFeature adds FreeBuild's <c>EditMode.CapturesMouse</c> (edit mode open or pointer over its HUD).</summary>
	public static readonly List<Func<bool>> Extra = new List<Func<bool>>();

	/// <summary>
	/// Other mods' modal flags still found by reflection (fail-safe when absent). The QoL windows (F1 and the
	/// F5 / F6 / F7 windows and blockers) are asked directly in <see cref="QolWindowsOpen"/>.
	/// </summary>
	private static readonly (string type, string member)[] KnownFlags = new(string, string)[]
	{
		// FriendOS (Workshop 3833117255): its in-game desktop window (F10) with text fields.
		("FriendOS.FriendOSView", "IsOpen")
	};

	/// <summary>
	/// Any QoL window: the Core window stack (F1 and every window registered with it), its input blocker,
	/// and the module blockers, which also stay true for a couple of frames after their window closed, so
	/// the key that closed it (Esc) is not seen as a second action by the builder in the same frame.
	/// </summary>
	public static bool QolWindowsOpen()
	{
		return global::PlateUpQoL.Core.UI.QolWindowStack.AnyOpen || global::PlateUpQoL.Core.UI.QolInputBlocker.IsBlocking
			|| global::PlateUpQoL.Picker.InputBlocker.IsBlocking || global::PlateUpQoL.Cards.CardsInputBlocker.IsBlocking;
	}

	/// <summary>
	/// The game's card choice screen is up: WASD / arrows must not pan the build-mode / editor camera under it (user
	/// 2026-12-14). Only the pan keys: the wheel, X / C and F8 are not card-choice keys and keep working.
	/// </summary>
	public static bool CardChoiceKeys()
	{
		try
		{
			return global::PlateUpQoL.Cards.Pick.CardPickScreen.BlocksCamera;
		}
		catch
		{
			return false;
		}
	}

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

	/// <summary>
	/// Root objects whose raycast targets never count as "UI under the pointer". The game keeps the
	/// loading screen's full-screen backdrop (<c>Loading Bar Fadeout/Canvas/Backdrop</c>) alive and
	/// raycastable after it has faded out, so <c>EventSystem.IsPointerOverGameObject()</c> is true
	/// everywhere during play: pointer facing, wheel zoom and X never reacted to the real mouse.
	/// </summary>
	private static readonly HashSet<string> IgnoredRoots = new HashSet<string> { "Loading Bar Fadeout" };

	private static readonly List<RaycastResult> Hits = new List<RaycastResult>();

	private static int CachedFrame = -1;

	private static bool CachedOver;

	/// <summary>
	/// True when a visible uGUI element is under the mouse. Raycast hits that are invisible
	/// (alpha 0 through the graphic or a CanvasGroup) or belong to <see cref="IgnoredRoots"/> are
	/// skipped. Evaluated once per frame.
	/// </summary>
	public static bool PointerOverUi()
	{
		if (CachedFrame == Time.frameCount)
		{
			return CachedOver;
		}
		CachedFrame = Time.frameCount;
		CachedOver = ComputePointerOverUi();
		return CachedOver;
	}

	private static bool ComputePointerOverUi()
	{
		EventSystem current = EventSystem.current;
		if (current == null || !current.IsPointerOverGameObject())
		{
			return false;
		}
		Hits.Clear();
		current.RaycastAll(new PointerEventData(current) { position = Pointer.LocalPointer.MousePosition() }, Hits);
		foreach (RaycastResult hit in Hits)
		{
			if (Blocks(hit))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Whether one EventSystem raycast hit is real, visible UI (public for the self-test diagnostics).</summary>
	public static bool Blocks(RaycastResult hit)
	{
		GameObject go = hit.gameObject;
		if (go == null || !(hit.module is GraphicRaycaster) || IgnoredRoots.Contains(go.transform.root.name))
		{
			return false;
		}
		float alpha = 1f;
		Graphic graphic = go.GetComponent<Graphic>();
		if (graphic != null)
		{
			alpha *= graphic.color.a * graphic.canvasRenderer.GetAlpha();
		}
		for (Transform t = go.transform; t != null; t = t.parent)
		{
			CanvasGroup group = t.GetComponent<CanvasGroup>();
			if (group != null)
			{
				alpha *= group.alpha;
				if (group.ignoreParentGroups)
				{
					break;
				}
			}
		}
		return alpha > 0.02f;
	}

	public static bool TextInputFocused()
	{
		EventSystem current = EventSystem.current;
		GameObject selected = current != null ? current.currentSelectedGameObject : null;
		// A closed window can leave its (now inactive) search box selected: that is not typing.
		if (selected == null || !selected.activeInHierarchy)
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

	/// <summary>
	/// Another mod's window (F6 picker, F7 cards manager) or a focused text field owns the keyboard,
	/// ignoring FreeBuild's own input blocker (which terminates game input while the editor is open,
	/// so <see cref="LocalInputBlocked"/> is always true there). Used inside the editor and build mode:
	/// Ctrl+Z / Ctrl+Y / tool digits / Esc / clicks / editor WASD then belong to that window only.
	/// Fail-safe: false on errors.
	/// </summary>
	public static bool ForeignUiOpen()
	{
		try
		{
			return TextInputFocused() || ForeignFlagSet();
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
		if (QolWindowsOpen())
		{
			return true;
		}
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

	/// <summary>
	/// True when a local player's controls (the game's keyboard map, including rebinds made in the
	/// controls menu) put one of the game's own actions on this keyboard key. Vanilla binds nothing to
	/// C by default. Fail-safe: false on errors.
	/// </summary>
	public static bool GameBindsKey(string key)
	{
		try
		{
			BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
			if (source == null)
			{
				return false;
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
				UnityEngine.InputSystem.InputActionMap map = (value as PlayerData)?.InputData?.Map;
				if (map == null)
				{
					continue;
				}
				List<string> paths = new List<string>();
				foreach (UnityEngine.InputSystem.InputBinding binding in map.bindings)
				{
					paths.Add(binding.effectivePath);
				}
				if (Pointer.PointerMath.BindsKeyboardKey(paths, key))
				{
					return true;
				}
			}
		}
		catch
		{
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
