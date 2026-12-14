using System;
using System.Collections.Generic;

namespace PlateUpQoL.Takeout.Logic;

/// <summary>A side of a tile, in the game's preferred drop order (vanilla OrientationHelpers.PreferredRotations: Up, Right, Left, Down).</summary>
public enum TakeoutSide
{
	Up = 0,
	Right = 1,
	Left = 2,
	Down = 3
}

/// <summary>What the shelf needs to know about one side of its tile.</summary>
public struct TakeoutEdge
{
	/// <summary>The neighbour across this side is outside the building (vanilla RoomType.NoRoom).</summary>
	public bool NeighbourOutside;

	/// <summary>A solid wall stands on this side (vanilla CLayoutRoomTile.CanReach false: no door, no hatch).</summary>
	public bool Wall;
}

/// <summary>The tile a shelf stands on (or is dropped onto).</summary>
public struct TakeoutTileFacts
{
	/// <summary>The tile is inside the restaurant (vanilla LayoutHelpers.IsInside: not outside, not the garden, not the front entrance).</summary>
	public bool Inside;

	public TakeoutEdge Up;

	public TakeoutEdge Right;

	public TakeoutEdge Left;

	public TakeoutEdge Down;

	public TakeoutEdge Edge(TakeoutSide side)
	{
		switch (side)
		{
		case TakeoutSide.Up:
			return Up;
		case TakeoutSide.Right:
			return Right;
		case TakeoutSide.Left:
			return Left;
		default:
			return Down;
		}
	}

	public void SetEdge(TakeoutSide side, TakeoutEdge edge)
	{
		switch (side)
		{
		case TakeoutSide.Up:
			Up = edge;
			break;
		case TakeoutSide.Right:
			Right = edge;
			break;
		case TakeoutSide.Left:
			Left = edge;
			break;
		default:
			Down = edge;
			break;
		}
	}
}

/// <summary>What happens when a takeout order runs out of patience (design §2 G "超时").</summary>
public enum TakeoutTimeoutOutcome
{
	/// <summary>Vanilla / softcore: one life event (vanilla CLoseLifeEvent; softcore's day limit handles it as for a customer).</summary>
	LoseLife,

	/// <summary>Long run: the long-run coin penalty on the order's price (WP07 LongRunPenalty.Charge); no life.</summary>
	LongRunCharge
}

/// <summary>A main dish of the menu as the order spawner sees it (vanilla CMenuItem).</summary>
public struct TakeoutMenuDish
{
	public int ItemId;

	public float Weight;

	public TakeoutMenuDish(int itemId, float weight)
	{
		ItemId = itemId;
		Weight = weight;
	}
}

/// <summary>
/// Pure rules of the Edge Riders takeout shelf (WP15, design §2 G, user U1 / U7). No Unity or game types: linked into the offline tests
/// and repeated on Mono by the in-game self-test (<see cref="TakeoutRuleChecks"/>).
/// </summary>
public static class TakeoutRules
{
	/// <summary>Orders (and riders) one shelf holds at most (4 cells of the model).</summary>
	public const int SlotsPerShelf = 4;

	public const float RateDefault = 0.25f;

	public const int PatienceDefault = 90;

	public const int PriceDefault = 80;

	/// <summary>Window of the day the orders come in when the day has no schedule to read (fraction of the day).</summary>
	public const float FallbackStart = 0.1f;

	public const float FallbackEnd = 0.85f;

	/// <summary>A failed spawn (all shelves full, nothing to order) tries again this much later (fraction of the day).</summary>
	public const float RetryDelay = 0.02f;

	/// <summary>Seconds a rider takes to drive in / out (client tween).</summary>
	public const float RiderTweenSeconds = 1.2f;

	/// <summary>How far behind its waiting spot a rider starts / ends its drive (tiles, away from the shelf).</summary>
	public const float RiderTravel = 2.5f;

	/// <summary>The four sides in the game's preferred drop order.</summary>
	public static readonly TakeoutSide[] PreferredOrder = { TakeoutSide.Up, TakeoutSide.Right, TakeoutSide.Left, TakeoutSide.Down };

	/// <summary>Grid offset of a side (x, z): Up = +z (vanilla Orientation.Up = Vector3.forward).</summary>
	public static (int dx, int dz) Offset(TakeoutSide side)
	{
		switch (side)
		{
		case TakeoutSide.Up:
			return (0, 1);
		case TakeoutSide.Right:
			return (1, 0);
		case TakeoutSide.Left:
			return (-1, 0);
		default:
			return (0, -1);
		}
	}

	/// <summary>The side of a unit offset (rounded), or null for a zero / diagonal-ish vector.</summary>
	public static TakeoutSide? SideOf(float dx, float dz)
	{
		if (Math.Abs(dx) < 0.5f && Math.Abs(dz) < 0.5f)
		{
			return null;
		}
		if (Math.Abs(dx) >= Math.Abs(dz))
		{
			return dx > 0f ? TakeoutSide.Right : TakeoutSide.Left;
		}
		return dz > 0f ? TakeoutSide.Up : TakeoutSide.Down;
	}

	/// <summary>Clockwise turn as vanilla OrientationHelpers.RotateCW (Right → Down → Left → Up → Right).</summary>
	public static TakeoutSide RotateCW(TakeoutSide side)
	{
		switch (side)
		{
		case TakeoutSide.Right:
			return TakeoutSide.Down;
		case TakeoutSide.Down:
			return TakeoutSide.Left;
		case TakeoutSide.Left:
			return TakeoutSide.Up;
		default:
			return TakeoutSide.Right;
		}
	}

	// ---------------------------------------------------------------- placement (user U1: inner tile, real outer wall)

	/// <summary>
	/// The sides a shelf may face on this tile, in preferred order: the tile is inside, the neighbour across the side is outside
	/// (NoRoom) and a solid wall separates them (no door, no hatch; a garden fence never qualifies because a garden tile is not inside).
	/// </summary>
	public static List<TakeoutSide> ValidSides(TakeoutTileFacts tile)
	{
		List<TakeoutSide> list = new List<TakeoutSide>(2);
		if (!tile.Inside)
		{
			return list;
		}
		foreach (TakeoutSide side in PreferredOrder)
		{
			TakeoutEdge e = tile.Edge(side);
			if (e.NeighbourOutside && e.Wall)
			{
				list.Add(side);
			}
		}
		return list;
	}

	public static bool MayPlace(TakeoutTileFacts tile) => ValidSides(tile).Count > 0;

	/// <summary>A placed shelf serves takeout only inside, facing a real outer wall (user U1): yard / selling-area shelves and ones left
	/// in the middle of a room while the module was off are plain counters that never get orders.</summary>
	public static bool Serves(TakeoutTileFacts tile, TakeoutSide facing) => ValidSides(tile).Contains(facing);

	/// <summary>The side a dropped / validated shelf faces: its current side when still valid, else the first valid one, else null.</summary>
	public static TakeoutSide? ChooseSide(IList<TakeoutSide> valid, TakeoutSide? current)
	{
		if (valid == null || valid.Count == 0)
		{
			return null;
		}
		if (current.HasValue && valid.Contains(current.Value))
		{
			return current;
		}
		return valid[0];
	}

	/// <summary>Rotate (Act) on a placed shelf: the next valid outer wall clockwise; null when there is no other one (a corner has two).</summary>
	public static TakeoutSide? NextSide(IList<TakeoutSide> valid, TakeoutSide current)
	{
		if (valid == null || valid.Count == 0)
		{
			return null;
		}
		TakeoutSide s = current;
		for (int i = 0; i < 4; i++)
		{
			s = RotateCW(s);
			if (valid.Contains(s))
			{
				return s == current ? (TakeoutSide?)null : s;
			}
		}
		return null;
	}

	/// <summary>
	/// The wall segment hidden behind a shelf: the one whose midpoint is half a tile from the shelf tile towards its outside
	/// (world x / z of both; tolerance 0.2).
	/// </summary>
	public static bool IsShelfWall(float shelfX, float shelfZ, TakeoutSide outside, float wallMidX, float wallMidZ)
	{
		(int dx, int dz) = Offset(outside);
		return Math.Abs(shelfX + dx * 0.5f - wallMidX) < 0.2f && Math.Abs(shelfZ + dz * 0.5f - wallMidZ) < 0.2f;
	}

	// ---------------------------------------------------------------- orders

	/// <summary>Orders of a day: groups × rate, the fraction decided by <paramref name="roll"/> (0..1). Never negative.</summary>
	public static int PlannedOrders(int groups, float rate, double roll)
	{
		if (groups <= 0 || !(rate > 0f) || float.IsInfinity(rate))
		{
			return 0;
		}
		double exact = groups * (double)rate;
		int whole = (int)Math.Floor(exact);
		double frac = exact - whole;
		return whole + (roll < frac ? 1 : 0);
	}

	/// <summary><paramref name="count"/> times spread uniformly over [start, end) (fraction of the day), sorted.</summary>
	public static List<float> PlanTimes(int count, float start, float end, Random random)
	{
		List<float> times = new List<float>(Math.Max(0, count));
		if (count <= 0)
		{
			return times;
		}
		if (!(end > start))
		{
			start = FallbackStart;
			end = FallbackEnd;
		}
		for (int i = 0; i < count; i++)
		{
			times.Add(start + (float)random.NextDouble() * (end - start));
		}
		times.Sort();
		return times;
	}

	/// <summary>No new order once the restaurant closed (vanilla STime.TimeOfDayUnbounded ≥ 1).</summary>
	public static bool MaySpawn(float timeOfDayUnbounded) => timeOfDayUnbounded < 1f;

	/// <summary>The day is over for takeout: closed and the last dine-in group left. Open orders are cancelled without a penalty.</summary>
	public static bool ShouldCancelAll(float timeOfDayUnbounded, int customerGroups) => timeOfDayUnbounded >= 1f && customerGroups == 0;

	/// <summary>The lowest free slot (0..3), or -1 when the shelf is full.</summary>
	public static int FreeSlot(IEnumerable<int> usedSlots)
	{
		bool[] used = new bool[SlotsPerShelf];
		if (usedSlots != null)
		{
			foreach (int s in usedSlots)
			{
				if (s >= 0 && s < SlotsPerShelf)
				{
					used[s] = true;
				}
			}
		}
		for (int i = 0; i < SlotsPerShelf; i++)
		{
			if (!used[i])
			{
				return i;
			}
		}
		return -1;
	}

	/// <summary>
	/// The menu dish a shelf orders: weighted like vanilla AssignMenuRequests.PickRandomMenuItem, leaving out dishes the shelf already
	/// waits for (one dish per id and shelf: "4 different dishes"). Returns the index into <paramref name="menu"/> or -1.
	/// </summary>
	public static int PickDish(IList<TakeoutMenuDish> menu, ICollection<int> alreadyOnShelf, double roll)
	{
		if (menu == null || menu.Count == 0)
		{
			return -1;
		}
		double total = 0;
		for (int i = 0; i < menu.Count; i++)
		{
			if (Eligible(menu[i], alreadyOnShelf))
			{
				total += menu[i].Weight;
			}
		}
		if (!(total > 0))
		{
			return -1;
		}
		double left = Math.Max(0, Math.Min(1, roll)) * total;
		int last = -1;
		for (int i = 0; i < menu.Count; i++)
		{
			if (!Eligible(menu[i], alreadyOnShelf))
			{
				continue;
			}
			last = i;
			left -= menu[i].Weight;
			if (left < 0)
			{
				return i;
			}
		}
		return last;
	}

	private static bool Eligible(TakeoutMenuDish d, ICollection<int> alreadyOnShelf) => d.ItemId != 0 && d.Weight > 0f && (alreadyOnShelf == null || !alreadyOnShelf.Contains(d.ItemId));

	/// <summary>
	/// The shelf a new order goes to: the one with the fewest open orders that is not full and can still take a new dish
	/// (<paramref name="canTake"/>); ties go to the lower index. -1 when none.
	/// </summary>
	public static int PickShelf(IList<int> openOrders, Func<int, bool> canTake)
	{
		int best = -1;
		for (int i = 0; i < openOrders.Count; i++)
		{
			if (openOrders[i] >= SlotsPerShelf || (canTake != null && !canTake(i)))
			{
				continue;
			}
			if (best < 0 || openOrders[i] < openOrders[best])
			{
				best = i;
			}
		}
		return best;
	}

	/// <summary>Patience after <paramref name="dt"/> seconds (never below 0; dt ≤ 0 = paused).</summary>
	public static float Tick(float remaining, float dt) => dt > 0f ? Math.Max(0f, remaining - dt) : remaining;

	public static bool TimedOut(float remaining) => remaining <= 0f;

	/// <summary>Long run charges coins, every other mode loses a life (design §2 G, WP07 contract).</summary>
	public static TakeoutTimeoutOutcome Timeout(bool longRun) => longRun ? TakeoutTimeoutOutcome.LongRunCharge : TakeoutTimeoutOutcome.LoseLife;

	/// <summary>
	/// The price of a delivered order, as vanilla GrantMoneyForSatisfactions.GrantReward for one dish: item reward + the rewards of the
	/// ordered components + unlock boosts, scaled by the patience left when the restaurant pays by patience (ceil). No group bonus,
	/// no flat fee (a rider is not a group). Never negative.
	/// </summary>
	public static int Reward(int itemReward, int componentRewards, int boosts, bool payByPatience, float remaining, float total)
	{
		int r = itemReward + componentRewards + boosts;
		if (payByPatience && total > 0f)
		{
			r = (int)Math.Ceiling(r * (double)Math.Max(0f, Math.Min(1f, remaining / total)));
		}
		return Math.Max(0, r);
	}

	/// <summary>Order bar / bubble colour band (same thresholds as the order bar: &gt; 0.5 green, ≥ 0.25 yellow, else red). 0 green, 1 yellow, 2 red.</summary>
	public static int Band(float ratio) => ratio > 0.5f ? 0 : ratio >= 0.25f ? 1 : 2;

	public static float Ratio(float remain, float total) => total > 0f ? Math.Max(0f, Math.Min(1f, remain / total)) : 1f;

	// ---------------------------------------------------------------- rider tween (client)

	/// <summary>
	/// Where a rider is along its drive, in tiles behind its waiting spot (0 = at the shelf): arriving <paramref name="age"/> seconds after
	/// its order appeared, or leaving <paramref name="age"/> seconds after it vanished. Smooth (ease in / out).
	/// </summary>
	public static float RiderDistance(float age, bool leaving)
	{
		float t = Math.Max(0f, Math.Min(1f, age / RiderTweenSeconds));
		float eased = t * t * (3f - 2f * t);
		return leaving ? eased * RiderTravel : (1f - eased) * RiderTravel;
	}

	/// <summary>A leaving rider is gone (hidden) once its drive is over.</summary>
	public static bool RiderGone(float leavingAge) => leavingAge >= RiderTweenSeconds;
}
