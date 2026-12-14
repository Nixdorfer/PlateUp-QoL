using Controllers;
using UnityEngine;

namespace KitchenCardsManager;

/// <summary>
/// While the cards window is open the game receives no keyboard, mouse or gamepad input, so clicks
/// and typing in the window never reach the chef or the 3D menus behind it. After it closes, input
/// stays blocked until every mouse button is released and for a couple of frames, so the closing
/// click or key never reaches the game either. Unity UI still gets input as normal.
/// </summary>
internal sealed class CardsInputBlocker : IInputConsumer
{
	internal static readonly CardsInputBlocker Instance = new CardsInputBlocker();

	private static int _closedFrame = -100;

	private static bool _mouseLatched;

	private CardsInputBlocker()
	{
	}

	/// <summary>Registers the blocker as the highest-priority consumer (consumers are asked last-registered first).</summary>
	internal static void MoveToFront()
	{
		LocalInputSourceConsumers.Remove(Instance);
		LocalInputSourceConsumers.Register(Instance);
	}

	internal static void Ensure()
	{
		if (!LocalInputSourceConsumers.Consumers.Contains(Instance))
		{
			LocalInputSourceConsumers.Register(Instance);
		}
	}

	internal static void NotifyClosed()
	{
		_closedFrame = Time.frameCount;
		_mouseLatched = AnyMouseButton();
	}

	/// <summary>True while the window is open or input is still being held back after closing it.</summary>
	internal static bool IsBlocking => CardsModal.IsOpen || _mouseLatched || Time.frameCount - _closedFrame <= 2;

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
		return IsBlocking ? InputConsumerState.Terminated : InputConsumerState.NotConsumed;
	}
}
