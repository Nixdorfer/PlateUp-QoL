using System.Collections.Generic;

namespace PlateUpQoL.Cards.Pick;

/// <summary>How a candidate pair compares with the pair on screen.</summary>
internal enum PairDiff
{
	/// <summary>Invalid (a missing or a doubled card) or the same two cards.</summary>
	Same,
	/// <summary>One card is new, the other one is already on screen.</summary>
	Partial,
	/// <summary>Both cards are new.</summary>
	Disjoint
}

/// <summary>
/// Pure rules of the card choice screen's paid reroll (the grey middle card): cost range, which candidate pair
/// replaces the current one, and why a reroll is not possible. No game types: linked into tests/Cards.
/// </summary>
internal static class CardPickRules
{
	internal const int DefaultCost = 10;

	internal const int MinCost = 10;

	internal const int MaxCost = 50;

	internal const int CostStep = 5;

	/// <summary>Skips tried per reroll (the vanilla selectors wrap around with "skip % pool size").</summary>
	internal const int MaxTries = 40;

	// Reason keys (QolText). null = a reroll is possible.
	internal const string ReasonOff = "pick.reason.off";

	internal const string ReasonNone = "pick.reason.none";

	internal const string ReasonSingle = "pick.reason.single";

	internal const string ReasonSpecial = "pick.reason.special";

	internal const string ReasonNoCards = "pick.reason.nocards";

	internal const string ReasonMoney = "pick.reason.money";

	internal const string ReasonStale = "pick.reason.stale";

	internal const string ReasonBusy = "pick.reason.busy";

	internal const string ReasonNoHost = "pick.reason.nohost";

	/// <summary>Clamps to [10, 50] and rounds to the 5-coin step (what the F1 slider stores).</summary>
	internal static int NormaliseCost(int value)
	{
		if (value < MinCost)
		{
			return MinCost;
		}
		if (value > MaxCost)
		{
			return MaxCost;
		}
		int steps = (value - MinCost + CostStep / 2) / CostStep;
		int r = MinCost + steps * CostStep;
		return r > MaxCost ? MaxCost : r;
	}

	internal static PairDiff Compare(int current1, int current2, int candidate1, int candidate2)
	{
		if (candidate1 == 0 || candidate2 == 0 || candidate1 == candidate2)
		{
			return PairDiff.Same;
		}
		bool new1 = candidate1 != current1 && candidate1 != current2;
		bool new2 = candidate2 != current1 && candidate2 != current2;
		if (new1 && new2)
		{
			return PairDiff.Disjoint;
		}
		return (new1 || new2) ? PairDiff.Partial : PairDiff.Same;
	}

	/// <summary>
	/// Index of the pair that replaces (<paramref name="current1" />, <paramref name="current2" />): the first one with two new
	/// cards, otherwise the first one with at least one new card (tiny pools, e.g. a group with a single card left), otherwise -1.
	/// </summary>
	internal static int Choose(IList<(int a, int b)> candidates, int current1, int current2)
	{
		int partial = -1;
		for (int i = 0; i < candidates.Count; i++)
		{
			PairDiff d = Compare(current1, current2, candidates[i].a, candidates[i].b);
			if (d == PairDiff.Disjoint)
			{
				return i;
			}
			if (d == PairDiff.Partial && partial < 0)
			{
				partial = i;
			}
		}
		return partial;
	}

	/// <summary>True when both pairs hold the same two cards (in any order).</summary>
	internal static bool SamePair(int a1, int a2, int b1, int b2)
	{
		return (a1 == b1 && a2 == b2) || (a1 == b2 && a2 == b1);
	}

	/// <summary>Why the reroll card is disabled (QolText key), or null when it can be used. Checked in this order.</summary>
	internal static string Reason(bool gateOpen, bool popupShown, int optionCount, bool standardReward, bool packKnown, bool alternativeFound, int money, int cost)
	{
		if (!gateOpen)
		{
			return ReasonOff;
		}
		if (!popupShown)
		{
			return ReasonNone;
		}
		if (optionCount != 2)
		{
			return ReasonSingle;
		}
		if (!standardReward || !packKnown)
		{
			return ReasonSpecial;
		}
		if (!alternativeFound)
		{
			return ReasonNoCards;
		}
		if (money < cost)
		{
			return ReasonMoney;
		}
		return null;
	}
}
