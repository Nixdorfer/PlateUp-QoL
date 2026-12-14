using Controllers;
using UnityEngine;

namespace PlateUpQoL.Picker;

/// <summary>
/// While the picker is open the game receives no keyboard, mouse or gamepad input, so clicks
/// and typing in the window never move the chef or interact with the kitchen. After it closes,
/// input stays blocked until every mouse button is released and for a couple of frames, so the
/// closing click or key never reaches the game either. Unity UI still gets input as normal.
/// </summary>
public sealed class InputBlocker : IInputConsumer
{
	public static readonly InputBlocker Instance = new InputBlocker();

	private static int _closedFrame = -100;

	private static bool _mouseLatched;

	private InputBlocker()
	{
	}

	public static void Ensure()
	{
		if (!LocalInputSourceConsumers.Consumers.Contains(Instance))
		{
			LocalInputSourceConsumers.Register(Instance);
		}
	}

	public static void NotifyClosed()
	{
		_closedFrame = Time.frameCount;
		_mouseLatched = AnyMouseButton();
	}

	/// <summary>True while the picker is open or input is still being held back after closing it.</summary>
	public static bool IsBlocking => PickerModule.ShowMenu || FreeBuy.FreeBuyWindow.IsOpen || _mouseLatched || Time.frameCount - _closedFrame <= 2;

	private static bool AnyMouseButton()
	{
		return Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
	}

	public InputConsumerState TakeInput(int player_id, InputState state)
	{
		if (_mouseLatched && !AnyMouseButton())
		{
			_mouseLatched = false;
		}
		if (FreeBuy.FreeBuyWindow.IsOpen)
		{
			// The night shop opens by itself: controllers drive it through the game's menu actions.
			FreeBuy.FreeBuyWindow.Instance?.OnMenuInput(player_id, state);
		}
		return IsBlocking ? InputConsumerState.Terminated : InputConsumerState.NotConsumed;
	}
}
