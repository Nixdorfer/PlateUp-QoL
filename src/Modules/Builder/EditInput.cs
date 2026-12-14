using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RestaurantFreeBuild;

/// <summary>
/// Mouse and keyboard as the editor reads them: the Input System devices first (the same path the
/// pointer features use, and the one the self-test can feed with real device events), the legacy
/// Input Manager as a fallback. Buttons are OR-ed, so either source counts.
/// </summary>
public static class EditInput
{
	public static Vector2 MousePosition
	{
		get
		{
			try
			{
				Mouse mouse = Mouse.current;
				if (mouse != null)
				{
					return mouse.position.ReadValue();
				}
			}
			catch (Exception)
			{
			}
			return Input.mousePosition;
		}
	}

	private static UnityEngine.InputSystem.Controls.ButtonControl Button(int index)
	{
		try
		{
			Mouse mouse = Mouse.current;
			if (mouse == null)
			{
				return null;
			}
			return index switch
			{
				0 => mouse.leftButton,
				1 => mouse.rightButton,
				_ => mouse.middleButton,
			};
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static bool MouseDown(int index)
	{
		var b = Button(index);
		return (b != null && b.wasPressedThisFrame) || Input.GetMouseButtonDown(index);
	}

	public static bool MouseHeld(int index)
	{
		var b = Button(index);
		return (b != null && b.isPressed) || Input.GetMouseButton(index);
	}

	/// <summary>Wheel notches this frame (positive = away from the user).</summary>
	public static float WheelNotches()
	{
		float raw;
		try
		{
			Mouse mouse = Mouse.current;
			raw = (mouse != null) ? mouse.scroll.ReadValue().y : Input.mouseScrollDelta.y;
		}
		catch (Exception)
		{
			raw = Input.mouseScrollDelta.y;
		}
		return Pointer.PointerMath.NormaliseScroll(raw);
	}

	private static KeyControlPair Map(KeyCode code)
	{
		Key key = code switch
		{
			KeyCode.W => Key.W,
			KeyCode.A => Key.A,
			KeyCode.S => Key.S,
			KeyCode.D => Key.D,
			KeyCode.UpArrow => Key.UpArrow,
			KeyCode.DownArrow => Key.DownArrow,
			KeyCode.LeftArrow => Key.LeftArrow,
			KeyCode.RightArrow => Key.RightArrow,
			KeyCode.Z => Key.Z,
			KeyCode.Y => Key.Y,
			KeyCode.Escape => Key.Escape,
			KeyCode.F8 => Key.F8,
			KeyCode.Tab => Key.Tab,
			KeyCode.K => Key.K,
			KeyCode.L => Key.L,
			KeyCode.LeftAlt => Key.LeftAlt,
			KeyCode.RightAlt => Key.RightAlt,
			KeyCode.LeftControl => Key.LeftCtrl,
			KeyCode.RightControl => Key.RightCtrl,
			KeyCode.LeftShift => Key.LeftShift,
			KeyCode.RightShift => Key.RightShift,
			_ => Key.None,
		};
		if (key == Key.None && code >= KeyCode.Alpha1 && code <= KeyCode.Alpha9)
		{
			key = Key.Digit1 + (code - KeyCode.Alpha1);
		}
		else if (code == KeyCode.Alpha0)
		{
			key = Key.Digit0;
		}
		else if (key == Key.None && code >= KeyCode.Keypad0 && code <= KeyCode.Keypad9)
		{
			key = Key.Numpad0 + (code - KeyCode.Keypad0);
		}
		return new KeyControlPair(key);
	}

	private readonly struct KeyControlPair
	{
		public readonly Key Key;

		public KeyControlPair(Key key)
		{
			Key = key;
		}

		public UnityEngine.InputSystem.Controls.KeyControl Control
		{
			get
			{
				if (Key == Key.None)
				{
					return null;
				}
				try
				{
					return Keyboard.current?[Key];
				}
				catch (Exception)
				{
					return null;
				}
			}
		}
	}

	public static bool KeyDown(KeyCode code)
	{
		var c = Map(code).Control;
		return (c != null && c.wasPressedThisFrame) || Input.GetKeyDown(code);
	}

	public static bool KeyHeld(KeyCode code)
	{
		var c = Map(code).Control;
		return (c != null && c.isPressed) || Input.GetKey(code);
	}

	public static bool Ctrl => KeyHeld(KeyCode.LeftControl) || KeyHeld(KeyCode.RightControl);

	/// <summary>Self-test: replaces the gamepad right stick reading (null = real gamepads).</summary>
	public static Vector2? TestStick;

	/// <summary>
	/// Gamepad right stick as a build-mode pan direction (largest tilt of all connected gamepads; vanilla
	/// binds nothing to it), after the dead zone (<see cref="Crane.CraneMath.StickAxis"/>).
	/// </summary>
	public static Vector2 StickPanAxis()
	{
		Vector2 raw = Vector2.zero;
		if (TestStick.HasValue)
		{
			raw = TestStick.Value;
		}
		else
		{
			try
			{
				foreach (Gamepad pad in Gamepad.all)
				{
					Vector2 v = pad.rightStick.ReadValue();
					if (v.sqrMagnitude > raw.sqrMagnitude)
					{
						raw = v;
					}
				}
			}
			catch (Exception)
			{
				return Vector2.zero;
			}
		}
		(float x, float y) = Crane.CraneMath.StickAxis(raw.x, raw.y);
		return new Vector2(x, y);
	}

	/// <summary>WASD / arrow keys as a camera pan direction (x = right, y = up on screen), unit length or zero.</summary>
	public static Vector2 PanAxis()
	{
		if (Ctrl)
		{
			return Vector2.zero;
		}
		Vector2 v = Vector2.zero;
		if (KeyHeld(KeyCode.W) || KeyHeld(KeyCode.UpArrow))
		{
			v.y += 1f;
		}
		if (KeyHeld(KeyCode.S) || KeyHeld(KeyCode.DownArrow))
		{
			v.y -= 1f;
		}
		if (KeyHeld(KeyCode.D) || KeyHeld(KeyCode.RightArrow))
		{
			v.x += 1f;
		}
		if (KeyHeld(KeyCode.A) || KeyHeld(KeyCode.LeftArrow))
		{
			v.x -= 1f;
		}
		return (v.sqrMagnitude > 1f) ? v.normalized : v;
	}
}
