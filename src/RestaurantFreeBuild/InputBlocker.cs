using Controllers;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// While the builder panel is open (or the cursor is on the Build [F8] button),
/// mouse clicks belong to the panel: the game receives no input for that press,
/// including the rest of the press after the panel closes.
/// </summary>
public sealed class InputBlocker : IInputConsumer
{
	public static readonly InputBlocker Instance = new InputBlocker();

	private static bool Latched;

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

	public InputConsumerState TakeInput(int player_id, InputState state)
	{
		if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1))
		{
			Latched = false;
			return InputConsumerState.NotConsumed;
		}
		if (BuilderPanel.BlocksMouse)
		{
			Latched = true;
		}
		return Latched ? InputConsumerState.Terminated : InputConsumerState.NotConsumed;
	}
}
