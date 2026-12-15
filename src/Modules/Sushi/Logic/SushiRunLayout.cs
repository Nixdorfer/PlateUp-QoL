using System;
using System.Collections.Generic;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Logic;

// Pure C# (no Unity / game types): compiled into the mod and into tests/Sushi/RuntimeTests. The running belt as the ECS
// systems, the views and the self-test see it: closed loops with equally spaced carrier slots (U5: one slot per tile lane)
// that move by a phase (arc distance), lane lookups per tile and the carrier choice rules (push / grab / customers / players).

/// <summary>Belt speeds in tiles per second (design §H: slow 0.5, fast = slow x 1.5; both F1 settings).</summary>
public static class SushiSpeeds
{
	public const float DefaultSlow = 0.5f;

	public const float DefaultFastMul = 1.5f;

	public const float MinSlow = 0.1f;

	public const float MaxSlow = 3f;

	public const float MinFastMul = 1f;

	public const float MaxFastMul = 4f;

	public static float TilesPerSecond(SushiSpeed speed, float slow, float fastMul)
	{
		if (float.IsNaN(slow) || slow < MinSlow)
		{
			slow = slow > 0f ? MinSlow : DefaultSlow;
		}
		if (slow > MaxSlow)
		{
			slow = MaxSlow;
		}
		if (float.IsNaN(fastMul) || fastMul < MinFastMul)
		{
			fastMul = MinFastMul;
		}
		if (fastMul > MaxFastMul)
		{
			fastMul = MaxFastMul;
		}
		return speed == SushiSpeed.Fast ? slow * fastMul : slow;
	}
}

/// <summary>One closed loop of the running belt: its geometry, carrier slot count (one per piece, U5) and phase.</summary>
public sealed class SushiRunLoop
{
	public readonly int Index;

	public readonly SushiLoop Loop;

	/// <summary>Carrier slots (= pieces: one food per tile lane, U5).</summary>
	public readonly int Slots;

	/// <summary>How far the carriers moved along the loop (arc distance, wrapped to 0..Length).</summary>
	public float Phase;

	public SushiRunLoop(int index, SushiLoop loop)
	{
		Index = index;
		Loop = loop;
		Slots = loop.SlotCount();
	}

	public SushiSpeed Speed => Loop.Speed;

	/// <summary>Equal arc distance between two neighbouring carriers.</summary>
	public float Spacing => Loop.Length / Math.Max(1, Slots);

	public float SlotDistance(int slot) => Loop.SlotDistance(slot, Slots, Phase);

	public float SlotDistanceAt(int slot, float phase) => Loop.SlotDistance(slot, Slots, phase);

	public SushiPose SlotPose(int slot) => Loop.Sample(SlotDistance(slot));

	public SushiPose SlotPoseAt(int slot, float phase) => Loop.Sample(SlotDistanceAt(slot, phase));

	public int PieceOfSlot(int slot) => Loop.Locate(SlotDistance(slot)).Index;

	/// <summary>Moves the carriers by <paramref name="distance" /> (arc length).</summary>
	public void Advance(float distance)
	{
		if (float.IsNaN(distance) || float.IsInfinity(distance))
		{
			return;
		}
		Phase = Loop.Wrap(Phase + distance);
	}

	/// <summary>
	/// Slots whose carrier is on piece <paramref name="piece" /> or within <paramref name="margin" /> (arc length) before or after
	/// it, added to <paramref name="into" /> in slot order.
	/// </summary>
	public void SlotsOnPiece(int piece, float margin, List<int> into)
	{
		if (piece < 0 || piece >= Loop.Pieces.Count)
		{
			return;
		}
		if (margin < 0f)
		{
			margin = 0f;
		}
		float start = Loop.Starts[piece] - margin;
		float span = Loop.Pieces[piece].Length + 2f * margin;
		for (int s = 0; s < Slots; s++)
		{
			float rel = Loop.Wrap(SlotDistance(s) - start);
			if (rel <= span || span >= Loop.Length)
			{
				into.Add(s);
			}
		}
	}
}

/// <summary>A lane piece of a running loop: loop index + piece index in that loop.</summary>
public readonly struct SushiLane : IEquatable<SushiLane>
{
	public readonly int Loop;

	public readonly int Piece;

	public SushiLane(int loop, int piece)
	{
		Loop = loop;
		Piece = piece;
	}

	public bool Equals(SushiLane o) => Loop == o.Loop && Piece == o.Piece;

	public override bool Equals(object obj) => obj is SushiLane l && Equals(l);

	public override int GetHashCode() => Loop * 7919 ^ Piece;

	public override string ToString() => "loop " + Loop + " piece " + Piece;
}

/// <summary>A carrier: loop index + slot.</summary>
public readonly struct SushiSlotRef : IEquatable<SushiSlotRef>
{
	public readonly int Loop;

	public readonly int Slot;

	public SushiSlotRef(int loop, int slot)
	{
		Loop = loop;
		Slot = slot;
	}

	public bool Valid => Loop >= 0 && Slot >= 0;

	public static readonly SushiSlotRef None = new SushiSlotRef(-1, -1);

	public bool Equals(SushiSlotRef o) => Loop == o.Loop && Slot == o.Slot;

	public override bool Equals(object obj) => obj is SushiSlotRef s && Equals(s);

	public override int GetHashCode() => Loop * 7919 ^ Slot;

	public override string ToString() => Loop + "/" + Slot;
}

/// <summary>
/// The running belt built from an applied (validated) track: its closed loops in topology order (the same order on every game
/// instance for the same track), lanes per tile and the carrier rules. Open chains of an invalid track are ignored.
/// </summary>
public sealed class SushiRunLayout
{
	/// <summary>Carriers within this arc distance before / after a piece still count for a player's take / put and a push.</summary>
	public const float HandMargin = 0.3f;

	/// <summary>Rest positions closer than this identify a carrier view (<see cref="TryIdentify" />).</summary>
	public const float IdentifyTolerance = 0.05f;

	public static readonly SushiRunLayout Empty = new SushiRunLayout(new SushiTrack(), new List<SushiRunLoop>());

	public readonly SushiTrack Track;

	public readonly List<SushiRunLoop> Loops;

	private readonly Dictionary<SushiTile, List<SushiLane>> _byTile = new Dictionary<SushiTile, List<SushiLane>>();

	private SushiRunLayout(SushiTrack track, List<SushiRunLoop> loops)
	{
		Track = track;
		Loops = loops;
		foreach (SushiRunLoop l in loops)
		{
			for (int p = 0; p < l.Loop.Pieces.Count; p++)
			{
				SushiTile t = l.Loop.Pieces[p].Tile;
				if (!_byTile.TryGetValue(t, out List<SushiLane> list))
				{
					list = new List<SushiLane>(2);
					_byTile[t] = list;
				}
				list.Add(new SushiLane(l.Index, p));
			}
		}
	}

	public static SushiRunLayout Build(SushiTrack track)
	{
		if (track == null || track.Count == 0)
		{
			return Empty;
		}
		SushiTopology topo = SushiTopology.Build(track);
		List<SushiRunLoop> loops = new List<SushiRunLoop>(topo.Loops.Count);
		foreach (SushiLoop l in topo.Loops)
		{
			loops.Add(new SushiRunLoop(loops.Count, l));
		}
		return new SushiRunLayout(track.Clone(), loops);
	}

	public bool IsEmpty => Loops.Count == 0;

	/// <summary>Every tile a running lane passes (proxies stand on these).</summary>
	public IEnumerable<SushiTile> Tiles => _byTile.Keys;

	public int TileCount => _byTile.Count;

	public int CarrierCount
	{
		get
		{
			int n = 0;
			foreach (SushiRunLoop l in Loops)
			{
				n += l.Slots;
			}
			return n;
		}
	}

	public bool Occupies(SushiTile tile) => _byTile.ContainsKey(tile);

	private static readonly List<SushiLane> NoLanes = new List<SushiLane>();

	public IReadOnlyList<SushiLane> LanesIn(SushiTile tile) => _byTile.TryGetValue(tile, out List<SushiLane> l) ? l : NoLanes;

	public SushiPiece PieceOf(SushiLane lane) => Loops[lane.Loop].Loop.Pieces[lane.Piece];

	/// <summary>Moves every loop by its speed for <paramref name="seconds" />.</summary>
	public void Advance(float seconds, float slow, float fastMul)
	{
		if (!(seconds > 0f))
		{
			return;
		}
		foreach (SushiRunLoop l in Loops)
		{
			l.Advance(SushiSpeeds.TilesPerSecond(l.Speed, slow, fastMul) * seconds);
		}
	}

	/// <summary>Sets every loop's phase (host state copy, tests).</summary>
	public void SetPhases(IList<float> phases)
	{
		for (int i = 0; i < Loops.Count && phases != null && i < phases.Count; i++)
		{
			Loops[i].Phase = Loops[i].Loop.Wrap(phases[i]);
		}
	}

	/// <summary>
	/// The lane in <paramref name="tile" /> passing nearest to <paramref name="point" /> (the vanilla rule "the belt nearest to the
	/// player / pusher / grabber / table"; with the QoL pointer the point is the pointer, U9). False when no lane runs there.
	/// </summary>
	public bool NearestLane(SushiTile tile, SushiVec2 point, out SushiLane lane)
	{
		lane = default;
		float best = float.MaxValue;
		bool found = false;
		foreach (SushiLane l in LanesIn(tile))
		{
			SushiShape.Project(PieceOf(l), point, out float d);
			if (d < best - 1e-6f)
			{
				best = d;
				lane = l;
				found = true;
			}
		}
		return found;
	}

	/// <summary>Where a carrier view rests when created (its slot at phase 0): the identity a view finds itself by.</summary>
	public SushiVec2 RestPosition(SushiSlotRef slot) => Loops[slot.Loop].SlotPoseAt(slot.Slot, 0f).Position;

	/// <summary>The carrier whose rest position is within <see cref="IdentifyTolerance" /> of <paramref name="rest" />.</summary>
	public bool TryIdentify(SushiVec2 rest, out SushiSlotRef slot)
	{
		slot = SushiSlotRef.None;
		float best = IdentifyTolerance * IdentifyTolerance;
		foreach (SushiRunLoop l in Loops)
		{
			for (int s = 0; s < l.Slots; s++)
			{
				float d = (l.SlotPoseAt(s, 0f).Position - rest).SqrLength;
				if (d <= best)
				{
					best = d;
					slot = new SushiSlotRef(l.Index, s);
				}
			}
		}
		return slot.Valid;
	}

	public SushiPose Pose(SushiSlotRef slot) => Loops[slot.Loop].SlotPose(slot.Slot);

	/// <summary>
	/// The carrier on lane <paramref name="lane" /> (within <paramref name="margin" /> of the piece) nearest to
	/// <paramref name="reference" /> that <paramref name="accept" /> takes (e.g. "holds food" / "is empty"); None when there is none.
	/// </summary>
	public SushiSlotRef PickSlot(SushiLane lane, SushiVec2 reference, float margin, Func<SushiSlotRef, bool> accept)
	{
		if (lane.Loop < 0 || lane.Loop >= Loops.Count)
		{
			return SushiSlotRef.None;
		}
		SushiRunLoop loop = Loops[lane.Loop];
		List<int> slots = new List<int>(2);
		loop.SlotsOnPiece(lane.Piece, margin, slots);
		SushiSlotRef best = SushiSlotRef.None;
		float bestD = float.MaxValue;
		foreach (int s in slots)
		{
			SushiSlotRef r = new SushiSlotRef(lane.Loop, s);
			if (accept != null && !accept(r))
			{
				continue;
			}
			float d = (loop.SlotPose(s).Position - reference).SqrLength;
			if (d < bestD)
			{
				bestD = d;
				best = r;
			}
		}
		return best;
	}

	/// <summary>Carriers physically inside <paramref name="lane" />'s piece right now (customers' grab points).</summary>
	public void SlotsInLane(SushiLane lane, List<SushiSlotRef> into)
	{
		if (lane.Loop < 0 || lane.Loop >= Loops.Count)
		{
			return;
		}
		List<int> slots = new List<int>(2);
		Loops[lane.Loop].SlotsOnPiece(lane.Piece, 0f, slots);
		foreach (int s in slots)
		{
			into.Add(new SushiSlotRef(lane.Loop, s));
		}
	}
}
