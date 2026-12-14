using System;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Options;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// C key: switches "face the mouse pointer" on / off. It flips the same PreferenceSystem option the
/// menu shows (<see cref="PointerOptions.ToggleFacing"/>, saved like a menu change, local to this
/// player) and shows a short toast in the game language ("Mouse pointer facing: On").
/// Read by <see cref="PointerCamera"/> next to X, with the same guards: ignored while the F8 editor is
/// open, while some UI owns the input (<see cref="UiBlockers.Any"/>: text field, F6 / F7 / other mod
/// windows, pause menu), in build mode, and while the game has one of its own (rebound) actions on C.
/// </summary>
public static class FacingHotkey
{
	public const string KeyName = "c";

	/// <summary>Number of accepted C presses (self-test).</summary>
	public static int Toggles { get; private set; }

	/// <summary>Why the last C press was ignored ("" = accepted; self-test diagnostics).</summary>
	public static string LastIgnored { get; private set; } = "";

	private static bool LoggedBound;

	/// <summary>Called once per frame by the camera with the guards it already computed for X.</summary>
	public static void Tick(bool editing, bool uiBlocked, bool buildMode)
	{
		if (!Pressed())
		{
			return;
		}
		bool bound = UiBlockers.GameBindsKey(KeyName);
		if (!PointerMath.FacingHotkeyAccepted(editing, uiBlocked, buildMode, bound))
		{
			LastIgnored = editing ? "editor" : uiBlocked ? "ui" : buildMode ? "build mode" : "game binding";
			if (bound && !LoggedBound)
			{
				LoggedBound = true;
				Debug.Log("[FreeBuild] C is bound to a game action (controls menu), the pointer facing hotkey stays off.");
			}
			return;
		}
		LastIgnored = "";
		Toggle();
	}

	/// <summary>Flips the option and shows the toast. Returns the new value.</summary>
	public static bool Toggle()
	{
		bool on = PointerOptions.ToggleFacing();
		Toggles++;
		try
		{
			EditHud.Toast(ToastText(on), error: false, seconds: 1.5f);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Facing toast failed: " + ex.Message);
		}
		return on;
	}

	public static string ToastText(bool on)
	{
		return PointerL10n.Toggle("facingToast", on, PointerL10n.Current);
	}

	/// <summary>The facing hotkey (F1 → General → Hotkeys, default C), old + new input; nothing while the pointer master is off.</summary>
	private static bool Pressed()
	{
		return (global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.Pointer?.On ?? true) && global::PlateUpQoL.Core.Input.QolKeys.KeyDown(global::PlateUpQoL.Core.Input.QolKeys.CodeOf(global::PlateUpQoL.Core.Input.QolAction.FacingPointer));
	}
}
