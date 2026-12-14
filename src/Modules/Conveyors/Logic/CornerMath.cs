using System;

namespace PlateUpQoL.Conveyors.Logic;

/// <summary>
/// Corner (rotatable grabber) direction maths (design §2 B2, conveyors.md §1.4 #3), pure C#: linked into tests/Conveyors.
/// <para>World directions are 0 = north (+Z, up on screen: the QoL camera has no yaw), 1 = east (+X), 2 = south, 3 = west
/// (clockwise seen from above). A grabber always takes from right behind it (<c>CPosition.Forward(-1)</c>) and pushes to
/// <c>Rotation ⊗ (Target ?? Up)</c>, so the input (red) fixes the facing (= the opposite side) and the output (blue) is the
/// vanilla <c>CConveyPushRotatable.Target</c> relative to that facing: opposite side = Up, facing + 90° = Right, facing − 90° = Left.
/// Every one of the 12 (input ≠ output) pairs is expressible with the vanilla components.</para>
/// </summary>
public static class CornerMath
{
	/// <summary>Vanilla <c>Kitchen.Orientation</c> values (Null 0, Right 1, Down 2, Left 4, Up 8).</summary>
	public const int OrientNull = 0;

	public const int OrientRight = 1;

	public const int OrientDown = 2;

	public const int OrientLeft = 4;

	public const int OrientUp = 8;

	public const int North = 0;

	public const int East = 1;

	public const int South = 2;

	public const int West = 3;

	public static int Wrap(int d) => ((d % 4) + 4) % 4;

	public static int Opposite(int d) => Wrap(d + 2);

	/// <summary>
	/// Input side + output side (world directions) → facing (world direction of the grabber's forward) + vanilla Target.
	/// False when a side is out of range or both are the same side.
	/// </summary>
	public static bool TryFromInOut(int input, int output, out int facing, out int target)
	{
		facing = 0;
		target = OrientUp;
		if (input < 0 || input > 3 || output < 0 || output > 3 || input == output)
		{
			return false;
		}
		facing = Opposite(input);
		switch (Wrap(output - facing))
		{
		case 0:
			target = OrientUp;
			return true;
		case 1:
			target = OrientRight;
			return true;
		case 3:
			target = OrientLeft;
			return true;
		default:
			return false;
		}
	}

	/// <summary>Facing + vanilla Target → input side + output side (Null = Up, like vanilla PushItems; Down = back, never set by vanilla).</summary>
	public static void ToInOut(int facing, int target, out int input, out int output)
	{
		facing = Wrap(facing);
		input = Opposite(facing);
		output = Wrap(facing + RelativeTurns(target));
	}

	/// <summary>Quarter turns clockwise of a vanilla relative orientation (Up 0, Right 1, Down 2, Left 3; Null = Up).</summary>
	public static int RelativeTurns(int orientation)
	{
		switch (orientation)
		{
		case OrientRight:
			return 1;
		case OrientDown:
			return 2;
		case OrientLeft:
			return 3;
		default:
			return 0;
		}
	}

	/// <summary>World direction of a forward vector (nearest quarter; ties go clockwise).</summary>
	public static int FacingFromForward(float x, float z)
	{
		double yaw = Math.Atan2(x, z) * 180.0 / Math.PI;
		int q = (int)Math.Floor(yaw / 90.0 + 0.5);
		return Wrap(q);
	}

	/// <summary>Yaw in radians of a facing (rotation about +Y: 0 = +Z, π/2 = +X).</summary>
	public static float YawRadians(int facing) => (float)(Wrap(facing) * Math.PI / 2.0);

	/// <summary>Unit offset (x, z) of a world direction.</summary>
	public static (int x, int z) Offset(int d)
	{
		switch (Wrap(d))
		{
		case North:
			return (0, 1);
		case East:
			return (1, 0);
		case South:
			return (0, -1);
		default:
			return (-1, 0);
		}
	}
}

/// <summary>Colour of one direction square of the corner bubble (design §2 B2).</summary>
public enum BubbleCell : byte
{
	Gray,
	/// <summary>Input (triangle pointing at the centre).</summary>
	Red,
	/// <summary>Output (triangle pointing outwards).</summary>
	Blue
}

/// <summary>
/// The four direction squares of the corner bubble (index = world direction, <see cref="CornerMath"/>). Clicks per design:
/// left = gray/red → blue, blue → gray; right = gray/blue → red, red → gray. A square that turns red / blue takes that colour
/// from any other square (back to gray), so one click moves the input or the output (decision WP12). Confirm only with exactly one
/// red and one blue.
/// </summary>
public sealed class BubbleState
{
	public readonly BubbleCell[] Cells = new BubbleCell[4];

	public static BubbleState FromInOut(int input, int output)
	{
		BubbleState s = new BubbleState();
		if (input >= 0 && input < 4)
		{
			s.Cells[input] = BubbleCell.Red;
		}
		if (output >= 0 && output < 4 && output != input)
		{
			s.Cells[output] = BubbleCell.Blue;
		}
		return s;
	}

	public void LeftClick(int d)
	{
		if (d < 0 || d > 3)
		{
			return;
		}
		if (Cells[d] == BubbleCell.Blue)
		{
			Cells[d] = BubbleCell.Gray;
			return;
		}
		Take(BubbleCell.Blue, d);
	}

	public void RightClick(int d)
	{
		if (d < 0 || d > 3)
		{
			return;
		}
		if (Cells[d] == BubbleCell.Red)
		{
			Cells[d] = BubbleCell.Gray;
			return;
		}
		Take(BubbleCell.Red, d);
	}

	private void Take(BubbleCell colour, int d)
	{
		for (int i = 0; i < 4; i++)
		{
			if (Cells[i] == colour)
			{
				Cells[i] = BubbleCell.Gray;
			}
		}
		Cells[d] = colour;
	}

	public int Count(BubbleCell colour)
	{
		int n = 0;
		foreach (BubbleCell c in Cells)
		{
			if (c == colour)
			{
				n++;
			}
		}
		return n;
	}

	public bool CanConfirm => Count(BubbleCell.Red) == 1 && Count(BubbleCell.Blue) == 1;

	/// <summary>The input / output sides when <see cref="CanConfirm"/>.</summary>
	public bool TryGet(out int input, out int output)
	{
		input = Array.IndexOf(Cells, BubbleCell.Red);
		output = Array.IndexOf(Cells, BubbleCell.Blue);
		return CanConfirm;
	}

	public override string ToString()
	{
		char[] c = new char[4];
		for (int i = 0; i < 4; i++)
		{
			c[i] = Cells[i] == BubbleCell.Red ? 'R' : Cells[i] == BubbleCell.Blue ? 'B' : '.';
		}
		return new string(c);
	}
}
