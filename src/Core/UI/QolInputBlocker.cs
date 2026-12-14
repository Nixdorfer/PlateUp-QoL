using Controllers;
using PlateUpQoL.Core.Input;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// While any QoL window is open the game gets no keyboard / mouse / gamepad input (chef, 3D menus); after
/// the last one closes input stays blocked until every mouse button is up and for 2 more frames, so the
/// closing click or key never reaches the game (merged Picker InputBlocker / Cards CardsInputBlocker).
/// Unity UI keeps its input. Registered last = asked first (MoveToFront on every open).
/// </summary>
public sealed class QolInputBlocker : IInputConsumer
{
	public static readonly QolInputBlocker Instance = new QolInputBlocker();

	private static int _closedFrame = -100;

	private static bool _mouseLatched;

	private QolInputBlocker()
	{
	}

	public static void Ensure()
	{
		if (!LocalInputSourceConsumers.Consumers.Contains(Instance))
		{
			LocalInputSourceConsumers.Register(Instance);
		}
	}

	public static void MoveToFront()
	{
		LocalInputSourceConsumers.Remove(Instance);
		LocalInputSourceConsumers.Register(Instance);
	}

	public static void NotifyClosed()
	{
		_closedFrame = Time.frameCount;
		_mouseLatched = QolKeys.AnyMouseButton;
	}

	/// <summary>A QoL window is open, or input is still held back after closing one.</summary>
	public static bool IsBlocking => QolWindowStack.Count > 0 || QolWindowStack.BlockingExternalOpen || _mouseLatched || Time.frameCount - _closedFrame <= 2;

	public InputConsumerState TakeInput(int player_id, InputState state)
	{
		if (_mouseLatched && !QolKeys.AnyMouseButton)
		{
			_mouseLatched = false;
		}
		return IsBlocking ? InputConsumerState.Terminated : InputConsumerState.NotConsumed;
	}
}
