using System;
using System.Collections.Generic;
using PlateUpQoL.Core.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Key = UnityEngine.InputSystem.Key;
using Keyboard = UnityEngine.InputSystem.Keyboard;

namespace PlateUpQoL.Core.Input;

/// <summary>
/// QoL hotkeys (merge-plan §3.2): the binding of each <see cref="QolAction"/> comes from its
/// general.hotkeys.* setting (KeyCode name, hot), read with the old Input API AND the new InputSystem
/// (self-tests inject keys with QueueStateEvent, which the old API never sees: HOWTO §13). While a text
/// field has focus every check is false except for the function keys F1-F15 (they type nothing: TextBlocks). Note: inside PlateUpQoL.Core.* "Input" is this namespace, so
/// Unity's class is always written UnityEngine.Input.
/// </summary>
public static class QolKeys
{
	private static readonly Dictionary<string, KeyCode> Parsed = new Dictionary<string, KeyCode>(StringComparer.Ordinal);

	/// <summary>The key that fires <paramref name="action"/> now (KeyCode.None = unbound after a conflict).</summary>
	public static KeyCode CodeOf(QolAction action)
	{
		string name = QolKeyBindings.Effective(action, a => QolSettings.GetString(QolKeyBindings.SettingKey(a)));
		return Parse(name);
	}

	public static string NameOf(QolAction action) => CodeOf(action).ToString();

	/// <summary>Pressed this frame (and no text field focused, unless it is a function key).</summary>
	public static bool Down(QolAction action)
	{
		KeyCode code = CodeOf(action);
		return code != KeyCode.None && KeyDown(code) && !TextBlocks(code);
	}

	public static bool Held(QolAction action)
	{
		KeyCode code = CodeOf(action);
		return code != KeyCode.None && KeyHeld(code) && !TextBlocks(code);
	}

	/// <summary>F1..F15 type nothing into a text field, so a focused field never blocks them (F1 over the F6 picker's search box).</summary>
	public static bool IsFunctionKey(KeyCode code) => code >= KeyCode.F1 && code <= KeyCode.F15;

	/// <summary>A focused text field takes <paramref name="code"/> as typing (every key except the function keys).</summary>
	public static bool TextBlocks(KeyCode code) => !IsFunctionKey(code) && TextFieldFocused();

	/// <summary>Rebinds <paramref name="action"/> (refused when reserved or used by another action).</summary>
	public static BindResult Bind(QolAction action, KeyCode code, out QolAction conflict)
	{
		BindResult r = QolKeyBindings.Check(action, code.ToString(), a => NameOf(a), out conflict);
		if (r == BindResult.Ok)
		{
			QolSettings.Set(QolKeyBindings.SettingKey(action), code.ToString());
		}
		return r;
	}

	private static KeyCode Parse(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return KeyCode.None;
		}
		if (!Parsed.TryGetValue(name, out KeyCode code))
		{
			code = Enum.TryParse(name, out KeyCode c) ? c : KeyCode.None;
			Parsed[name] = code;
		}
		return code;
	}

	// ---------------------------------------------------------------- dual read

	public static bool KeyDown(KeyCode code)
	{
		if (SafeOld(() => UnityEngine.Input.GetKeyDown(code)))
		{
			return true;
		}
		return NewControl(code)?.wasPressedThisFrame ?? false;
	}

	public static bool KeyHeld(KeyCode code)
	{
		if (SafeOld(() => UnityEngine.Input.GetKey(code)))
		{
			return true;
		}
		return NewControl(code)?.isPressed ?? false;
	}

	public static bool Ctrl => KeyHeld(KeyCode.LeftControl) || KeyHeld(KeyCode.RightControl);

	public static bool Shift => KeyHeld(KeyCode.LeftShift) || KeyHeld(KeyCode.RightShift);

	public static bool AnyMouseButton => SafeOld(() => UnityEngine.Input.GetMouseButton(0) || UnityEngine.Input.GetMouseButton(1) || UnityEngine.Input.GetMouseButton(2));

	private static bool SafeOld(Func<bool> read)
	{
		try
		{
			return read();
		}
		catch (InvalidOperationException)
		{
			// Old input disabled in the player settings: only the new system answers.
			return false;
		}
	}

	private static UnityEngine.InputSystem.Controls.KeyControl NewControl(KeyCode code)
	{
		Keyboard kb = Keyboard.current;
		if (kb == null)
		{
			return null;
		}
		Key key = ToKey(code);
		return key == Key.None ? null : kb[key];
	}

	/// <summary>KeyCode → InputSystem Key (same names except the cases below).</summary>
	public static Key ToKey(KeyCode code)
	{
		if (code >= KeyCode.Alpha0 && code <= KeyCode.Alpha9)
		{
			return Key.Digit0 + (code - KeyCode.Alpha0);
		}
		if (code >= KeyCode.Keypad0 && code <= KeyCode.Keypad9)
		{
			return Key.Numpad0 + (code - KeyCode.Keypad0);
		}
		switch (code)
		{
		case KeyCode.Return:
			return Key.Enter;
		case KeyCode.KeypadEnter:
			return Key.NumpadEnter;
		case KeyCode.KeypadPlus:
			return Key.NumpadPlus;
		case KeyCode.KeypadMinus:
			return Key.NumpadMinus;
		case KeyCode.KeypadMultiply:
			return Key.NumpadMultiply;
		case KeyCode.KeypadDivide:
			return Key.NumpadDivide;
		case KeyCode.KeypadPeriod:
			return Key.NumpadPeriod;
		case KeyCode.LeftControl:
			return Key.LeftCtrl;
		case KeyCode.RightControl:
			return Key.RightCtrl;
		case KeyCode.BackQuote:
			return Key.Backquote;
		case KeyCode.Print:
			return Key.PrintScreen;
		case KeyCode.Numlock:
			return Key.NumLock;
		case KeyCode.None:
			return Key.None;
		}
		return Enum.TryParse(code.ToString(), out Key key) ? key : Key.None;
	}

	/// <summary>Rebinding: the keyboard key pressed this frame (mouse / joystick ignored), or None.</summary>
	public static KeyCode CaptureKeyDown()
	{
		foreach (KeyCode code in CaptureCandidates)
		{
			if (KeyDown(code))
			{
				return code;
			}
		}
		return KeyCode.None;
	}

	private static List<KeyCode> _candidates;

	private static List<KeyCode> CaptureCandidates
	{
		get
		{
			if (_candidates == null)
			{
				_candidates = new List<KeyCode>();
				foreach (KeyCode code in (KeyCode[])Enum.GetValues(typeof(KeyCode)))
				{
					if (code != KeyCode.None && code < KeyCode.Mouse0 && !_candidates.Contains(code))
					{
						_candidates.Add(code);
					}
				}
			}
			return _candidates;
		}
	}

	/// <summary>A uGUI / TMP input field has keyboard focus (any window, ours or another mod's).</summary>
	public static bool TextFieldFocused()
	{
		GameObject selected = EventSystem.current?.currentSelectedGameObject;
		if (selected == null)
		{
			return false;
		}
		UnityEngine.UI.InputField field = selected.GetComponent<UnityEngine.UI.InputField>();
		if (field != null && field.isFocused)
		{
			return true;
		}
		TMP_InputField tmp = selected.GetComponent<TMP_InputField>();
		return tmp != null && tmp.isFocused;
	}
}
