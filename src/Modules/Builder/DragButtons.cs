using System;

namespace RestaurantFreeBuild;

/// <summary>What the editor does with the mouse buttons this frame (<see cref="DragButtons.Step"/>).</summary>
[Flags]
public enum DragStep
{
	None = 0,
	/// <summary>Left press: open the gesture (preview of the pressed edge / tile).</summary>
	Start = 1,
	/// <summary>Left release: the previewed change becomes one undo step.</summary>
	Finish = 2,
	/// <summary>Right press while the left button draws: drop the preview, nothing is placed.</summary>
	Cancel = 4,
	/// <summary>Plain right click: revert the drafted change under the pointer.</summary>
	RightClick = 8
}

/// <summary>
/// Mouse-button state machine of the F8 editor's press-drag-release gestures (wall line, rectangle,
/// click tools). A right press while the left button is held cancels the open gesture; from then
/// on both buttons are swallowed until both are up, so releasing the left button places nothing
/// and the cancelling right press / release does not also revert or start anything.
/// Pure (no Unity), tested offline in tests/PointerMathTests. Drafts are local until Apply, so a
/// cancelled gesture never reaches the host (multiplayer-safe by construction).
/// </summary>
public sealed class DragButtons
{
	/// <summary>True after a cancel until both buttons are released.</summary>
	public bool Swallowing { get; private set; }

	/// <summary>Forgets a pending swallow (editor closed).</summary>
	public void Reset()
	{
		Swallowing = false;
	}

	/// <param name="open">A gesture is open (the left button is drawing).</param>
	/// <param name="leftDown">Left pressed this frame.</param>
	/// <param name="leftHeld">Left is down now.</param>
	/// <param name="rightDown">Right pressed this frame.</param>
	/// <param name="rightHeld">Right is down now.</param>
	/// <param name="canStart">A left press may start a gesture (not over the HUD, no reply pending).</param>
	/// <param name="canRightClick">A right press may revert (not over the HUD, no reply pending, no stroke).</param>
	public DragStep Step(bool open, bool leftDown, bool leftHeld, bool rightDown, bool rightHeld, bool canStart, bool canRightClick)
	{
		if (Swallowing)
		{
			if (!leftHeld && !rightHeld)
			{
				Swallowing = false;
			}
			return DragStep.None;
		}
		if (open)
		{
			if (rightDown)
			{
				Swallowing = leftHeld || rightHeld;
				return DragStep.Cancel;
			}
			return leftHeld ? DragStep.None : DragStep.Finish;
		}
		if (leftDown && canStart)
		{
			if (rightDown)
			{
				// Both pressed in the same frame: neither draws nor reverts.
				Swallowing = leftHeld || rightHeld;
				return DragStep.None;
			}
			return leftHeld ? DragStep.Start : (DragStep.Start | DragStep.Finish);
		}
		if (rightDown && canRightClick)
		{
			return DragStep.RightClick;
		}
		return DragStep.None;
	}
}
