using System;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>Belt speed of a piece: slow (blue) or fast (yellow). Only the speed differs: players, customers and grabbers
/// may take from either (U5 removed "take only from the slow belt").</summary>
public enum SushiSpeed : byte
{
	Slow = 0,
	Fast = 1
}

/// <summary>
/// Which half-tile lane, relative to the travel direction. It is invariant along a connected path: a right-side lane
/// stays on the right through straights and both kinds of turn, so a whole loop has one side.
/// </summary>
public enum SushiSide : byte
{
	Right = 0,
	Left = 1
}

public enum SushiPieceKind : byte
{
	/// <summary>Half-tile lane straight across the tile, offset 0.25 from the centre line.</summary>
	Straight,
	/// <summary>Quarter circle of radius 0.25 around a tile corner (one quarter of the tile).</summary>
	Inner,
	/// <summary>Quarter circle of radius 0.75 around the same corner (the other three quarters).</summary>
	Outer,
	/// <summary>U-turn inside one tile: not representable.</summary>
	Invalid
}

/// <summary>Quarters of a tile, by compass corner.</summary>
[Flags]
public enum SushiQuarter : byte
{
	None = 0,
	NE = 1,
	SE = 2,
	SW = 4,
	NW = 8,
	All = 15
}

/// <summary>
/// One lane piece in one tile: enters heading <see cref="In" />, leaves heading <see cref="Out" /> on lane side
/// <see cref="Side" />. Kind follows: In == Out straight; a right turn on the right lane (or a left turn on the left
/// lane) hugs the corner = inner (r 0.25), otherwise outer (r 0.75). Lanes cross tile edges only at +-0.25 from the
/// edge middle, so the successor of a piece is the piece in <see cref="Next" /> with In == this.Out and the same side.
/// </summary>
public readonly struct SushiPiece : IEquatable<SushiPiece>, IComparable<SushiPiece>
{
	public const float InnerRadius = 0.25f;

	public const float OuterRadius = 0.75f;

	public const float LaneOffset = 0.25f;

	public readonly SushiTile Tile;

	public readonly SushiDir In;

	public readonly SushiDir Out;

	public readonly SushiSide Side;

	public readonly SushiSpeed Speed;

	public SushiPiece(SushiTile tile, SushiDir @in, SushiDir @out, SushiSide side, SushiSpeed speed = SushiSpeed.Slow)
	{
		Tile = tile;
		In = @in;
		Out = @out;
		Side = side;
		Speed = speed;
	}

	public static SushiPiece Straight(int x, int y, SushiDir d, SushiSide side, SushiSpeed speed = SushiSpeed.Slow) => new SushiPiece(new SushiTile(x, y), d, d, side, speed);

	public SushiPieceKind Kind
	{
		get
		{
			if (In == Out)
			{
				return SushiPieceKind.Straight;
			}
			if (Out == In.Opposite())
			{
				return SushiPieceKind.Invalid;
			}
			bool rightTurn = Out == In.Right();
			return rightTurn == (Side == SushiSide.Right) ? SushiPieceKind.Inner : SushiPieceKind.Outer;
		}
	}

	public bool IsTurn => In != Out;

	public bool IsValid => Kind != SushiPieceKind.Invalid;

	/// <summary>Arc length in tiles: straight 1, inner pi/8, outer 3pi/8.</summary>
	public float Length
	{
		get
		{
			switch (Kind)
			{
			case SushiPieceKind.Straight:
				return 1f;
			case SushiPieceKind.Inner:
				return (float)(Math.PI / 8.0);
			case SushiPieceKind.Outer:
				return (float)(3.0 * Math.PI / 8.0);
			default:
				return 0f;
			}
		}
	}

	/// <summary>Turn radius (0 for straights).</summary>
	public float Radius => Kind == SushiPieceKind.Inner ? InnerRadius : (Kind == SushiPieceKind.Outer ? OuterRadius : 0f);

	/// <summary>Tile this piece leaves into.</summary>
	public SushiTile Next => Tile.Step(Out);

	/// <summary>Tile this piece comes from.</summary>
	public SushiTile Prev => Tile.Step(In.Opposite());

	/// <summary>Absolute half of the tile the lane uses at its entry (right of In for the right side).</summary>
	public SushiDir EntryHalf => Side == SushiSide.Right ? In.Right() : In.Left();

	/// <summary>Turn centre (a tile corner) relative to the tile centre.</summary>
	public SushiVec2 CornerLocal => (In.Opposite().Vector() + Out.Vector()) * 0.5f;

	public SushiQuarter Quarters
	{
		get
		{
			switch (Kind)
			{
			case SushiPieceKind.Straight:
				return SushiShape.Half(EntryHalf);
			case SushiPieceKind.Inner:
				return SushiShape.Corner(In.Opposite(), Out);
			case SushiPieceKind.Outer:
				return SushiQuarter.All & ~SushiShape.Corner(In.Opposite(), Out);
			default:
				return SushiQuarter.All;
			}
		}
	}

	/// <summary>Key of the port this piece enters through (its tile, heading, side).</summary>
	public SushiPort EntryPort => new SushiPort(Tile, In, Side);

	/// <summary>Key of the port the successor must enter through.</summary>
	public SushiPort ExitPort => new SushiPort(Next, Out, Side);

	public SushiPiece WithSpeed(SushiSpeed speed) => new SushiPiece(Tile, In, Out, Side, speed);

	public SushiPiece WithOut(SushiDir @out) => new SushiPiece(Tile, In, @out, Side, Speed);

	public SushiPiece WithIn(SushiDir @in) => new SushiPiece(Tile, @in, Out, Side, Speed);

	/// <summary>Same geometry and direction (speed ignored).</summary>
	public bool SameShape(SushiPiece o) => Tile == o.Tile && In == o.In && Out == o.Out && Side == o.Side;

	public bool Equals(SushiPiece o) => SameShape(o) && Speed == o.Speed;

	public override bool Equals(object obj) => obj is SushiPiece p && Equals(p);

	public override int GetHashCode() => Tile.GetHashCode() * 31 ^ ((int)In | (int)Out << 2 | (int)Side << 4 | (int)Speed << 5);

	public int CompareTo(SushiPiece o)
	{
		int c = Tile.CompareTo(o.Tile);
		if (c != 0)
		{
			return c;
		}
		c = In.CompareTo(o.In);
		if (c != 0)
		{
			return c;
		}
		c = Out.CompareTo(o.Out);
		if (c != 0)
		{
			return c;
		}
		c = Side.CompareTo(o.Side);
		return c != 0 ? c : Speed.CompareTo(o.Speed);
	}

	public static bool operator ==(SushiPiece a, SushiPiece b) => a.Equals(b);

	public static bool operator !=(SushiPiece a, SushiPiece b) => !a.Equals(b);

	public override string ToString() => Tile + " " + In.Letter() + Out.Letter() + " " + (Side == SushiSide.Right ? "R" : "L") + " " + (Speed == SushiSpeed.Fast ? "fast" : "slow") + " " + Kind;
}

/// <summary>A lane crossing point seen from the tile entered: the tile, the heading and the lane side.</summary>
public readonly struct SushiPort : IEquatable<SushiPort>
{
	public readonly SushiTile Tile;

	public readonly SushiDir Heading;

	public readonly SushiSide Side;

	public SushiPort(SushiTile tile, SushiDir heading, SushiSide side)
	{
		Tile = tile;
		Heading = heading;
		Side = side;
	}

	/// <summary>World point where the lane crosses into <see cref="Tile" />.</summary>
	public SushiVec2 Point
	{
		get
		{
			SushiDir half = Side == SushiSide.Right ? Heading.Right() : Heading.Left();
			return Tile.Centre - Heading.Vector() * 0.5f + half.Vector() * SushiPiece.LaneOffset;
		}
	}

	public bool Equals(SushiPort o) => Tile == o.Tile && Heading == o.Heading && Side == o.Side;

	public override bool Equals(object obj) => obj is SushiPort p && Equals(p);

	public override int GetHashCode() => Tile.GetHashCode() * 7 ^ ((int)Heading | (int)Side << 2);

	public override string ToString() => Tile + " " + Heading.Letter() + (Side == SushiSide.Right ? "R" : "L");
}
