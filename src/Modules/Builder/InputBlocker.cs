using Controllers;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// While edit mode is active the local players receive no game input at all (keyboard, mouse,
/// gamepad): they cannot walk or interact. After leaving, input stays blocked until every mouse
/// button is released and for a couple of frames, so the closing click/key never reaches the
/// game. Unity UI still receives input as normal.
/// </summary>
public sealed class InputBlocker : IInputConsumer
{
	public static readonly InputBlocker Instance = new InputBlocker();

	private static int ClosedFrame = -100;

	private static bool MouseLatched;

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
		ClosedFrame = Time.frameCount;
		MouseLatched = AnyMouseButton();
	}

	public static bool IsBlocking => EditMode.IsActive || MouseLatched || Time.frameCount - ClosedFrame <= 2;

	private static bool AnyMouseButton()
	{
		return Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
	}

	public InputConsumerState TakeInput(int player_id, InputState state)
	{
		if (MouseLatched && !AnyMouseButton())
		{
			MouseLatched = false;
		}
		return (IsBlocking || CraneTyping()) ? InputConsumerState.Terminated : InputConsumerState.NotConsumed;
	}

	/// <summary>
	/// Build mode: K (ready) and the other game keys come from the game's own input, which does not
	/// know about text fields. While an own keyboard player is a crane and a text field has focus, the
	/// game gets no input, so typing "k" never leaves build mode / readies. (The F6 / F7 windows block
	/// game input themselves; Tab and WASD panning check <see cref="CameraControl.UiBlockers"/>.)
	/// </summary>
	private static bool CraneTyping()
	{
		try
		{
			return CameraControl.UiBlockers.TextInputFocused() && Crane.CraneClient.OwnMouseCrane;
		}
		catch
		{
			return false;
		}
	}
}
