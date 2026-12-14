using Controllers;
using UnityEngine;

namespace PlateUpQoL.Desks.UI;

/// <summary>
/// While the F5 window is open the game gets no input; after closing, input stays blocked until the mouse buttons
/// are released and for two frames (same pattern as the Picker's InputBlocker). Replaced by Core QolInputBlocker
/// at integration.
/// </summary>
internal sealed class DeskInputBlocker : IInputConsumer
{
	public static readonly DeskInputBlocker Instance = new DeskInputBlocker();

	private static int _closedFrame = -100;

	private static bool _mouseLatched;

	private DeskInputBlocker()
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
		_mouseLatched = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
	}

	public static bool IsBlocking => DeskWindow.IsOpen || _mouseLatched || Time.frameCount - _closedFrame <= 2;

	public InputConsumerState TakeInput(int player_id, InputState state)
	{
		if (_mouseLatched && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
		{
			_mouseLatched = false;
		}
		return IsBlocking ? InputConsumerState.Terminated : InputConsumerState.NotConsumed;
	}
}
