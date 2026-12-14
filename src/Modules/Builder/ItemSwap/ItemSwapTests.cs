using System;

namespace PlateUpQoL.Builder.ItemSwap;

/// <summary>Pure checks of <see cref="ItemSwapRules"/> (offline tests and the in-game self-test).</summary>
public static class ItemSwapTests
{
	/// <summary>A grab press with an item in the hand at a target holding an item, nothing handled it.</summary>
	public static SwapFacts Eligible()
	{
		return new SwapFacts
		{
			FeatureOn = true,
			GrabPress = true,
			ItemsMode = true,
			IsPlayer = true,
			HoldsItem = true,
			HasTarget = true,
			TargetHasSlot = true,
			TargetHoldsItem = true
		};
	}

	public static void Run(Action<string, bool> check)
	{
		SwapFacts f = Eligible();
		check("swap rules: eligible press passes", ItemSwapRules.Precheck(f) == null);
		f.GrabPress = false;
		f.Look = true;
		check("swap rules: look frame may be judged", ItemSwapRules.Precheck(f) == null);
		check("swap rules: option off", Reason(x => x.FeatureOn = false) == "off");
		check("swap rules: act / hold is not a grab", Reason(x => x.GrabPress = false) == "not a grab");
		check("swap rules: pick up / put down / merge win (lowest priority)", Reason(x => x.VanillaPerformed = true) == "game handled it");
		check("swap rules: tray never swaps", Reason(x => x.TrayEquipped = true) == "tray");
		check("swap rules: empty hand", Reason(x => x.HoldsItem = false) == "empty hand");
		check("swap rules: empty target", Reason(x => x.TargetHoldsItem = false) == "target empty");
		check("swap rules: dispensers without a slot (dish washer, prep station) refused", Reason(x => x.TargetHasSlot = false) == "no item slot");
		check("swap rules: night (appliance mode) / automation", Reason(x => x.ItemsMode = false) != null && Reason(x => x.TransferOnly = true) != null && Reason(x => x.IsPlayer = false) != null);
		check("swap rules: customer tables excluded", Reason(x => x.TargetIsTable = true) == "table");
		check("swap rules: buffets excluded", Reason(x => x.TargetIsBuffet = true) == "buffet");
		check("swap rules: stacks with items behind the slot refused", Reason(x => x.TargetStoresMore = true) == "target stack");
		check("swap rules: tools never swap", Reason(x => x.HeldIsTool = true) == "tool in hand" && Reason(x => x.TargetItemIsTool = true) == "tool in target");
		check("swap rules: other chefs / no target", Reason(x => x.TargetIsPlayer = true) == "no target" && Reason(x => x.HasTarget = false) == "no target");
		check("swap rules: blocked target / pause", Reason(x => x.TargetBlocked = true) == "target blocked" && Reason(x => x.Paused = true) == "paused");
		check("swap rules: non-slot acceptors listed", Array.IndexOf(ItemSwapRules.NonSlotAcceptors, "AcceptIntoBin") >= 0 && Array.IndexOf(ItemSwapRules.NonSlotAcceptors, "AcceptIntoOrderSatisfaction") >= 0 && Array.IndexOf(ItemSwapRules.NonSlotAcceptors, "AcceptIntoProvider") >= 0);
		check("swap rules: buffet late-prune systems skipped", ItemSwapRules.SkipInSwapPass("HandleBuffetUsers") && ItemSwapRules.SkipInSwapPass("MarkBuffetUsersAsUnconfirmed") && ItemSwapRules.SkipInSwapPass("PruneBuffetsByDistance") && ItemSwapRules.SkipInSwapPass("HandleInvalidBuffetUsers") && !ItemSwapRules.SkipInSwapPass("PruneByInteraction"));
		check("swap rules: buffet override systems not skipped (WP18)", !ItemSwapRules.SkipInSwapPass("QolBuffetPlacePrune") && !ItemSwapRules.SkipInSwapPass("QolBuffetPieceAccept") && !ItemSwapRules.SkipInSwapPass(null));
		check("swap rules: option on by default", ItemSwapRules.DefaultOn && ItemSwapRules.OptionKey == "itemSwap");
		check("swap rules: same-frame conflict loser never swaps", Reason(x => x.LostConflict = true) == "lost to another chef" && Reason(x => x.TouchedThisFrame = true) == "target changed this frame");
		check("swap rules: performed beats the conflict checks", Reason(x =>
		{
			x.VanillaPerformed = true;
			x.LostConflict = true;
		}) == "game handled it");
		bool parsed = ItemSwapRules.TryParsePref(ItemSwapRules.FormatPref(3, on: false), out int id, out bool on) && id == 3 && !on;
		bool parsedOn = ItemSwapRules.TryParsePref(ItemSwapRules.FormatPref(-7, on: true), out int id2, out bool on2) && id2 == -7 && on2;
		bool rejects = !ItemSwapRules.TryParsePref(null, out _, out _) && !ItemSwapRules.TryParsePref("FBS1|3", out _, out _) && !ItemSwapRules.TryParsePref("FBS1|x|1", out _, out _) && !ItemSwapRules.TryParsePref("FBS1|3|2", out _, out _) && !ItemSwapRules.TryParsePref("FBP1|3|1", out _, out _);
		check("swap rules: per-player option wire format", parsed && parsedOn && rejects);
		check("swap rules: unknown player gets the default, known player its own value", ItemSwapRules.EffectivePref(known: false, sent: false) == ItemSwapRules.DefaultOn && !ItemSwapRules.EffectivePref(known: true, sent: false) && ItemSwapRules.EffectivePref(known: true, sent: true));
	}

	private static string Reason(Action<Box> change)
	{
		Box b = new Box
		{
			F = Eligible()
		};
		change(b);
		return ItemSwapRules.Precheck(b.F);
	}

	/// <summary>Mutable holder so the checks can change one field in a lambda.</summary>
	private sealed class Box
	{
		public SwapFacts F;

		public bool FeatureOn { set => F.FeatureOn = value; }

		public bool GrabPress { set => F.GrabPress = value; }

		public bool VanillaPerformed { set => F.VanillaPerformed = value; }

		public bool TrayEquipped { set => F.TrayEquipped = value; }

		public bool HoldsItem { set => F.HoldsItem = value; }

		public bool TargetHoldsItem { set => F.TargetHoldsItem = value; }

		public bool TargetHasSlot { set => F.TargetHasSlot = value; }

		public bool ItemsMode { set => F.ItemsMode = value; }

		public bool TransferOnly { set => F.TransferOnly = value; }

		public bool IsPlayer { set => F.IsPlayer = value; }

		public bool TargetIsTable { set => F.TargetIsTable = value; }

		public bool TargetIsBuffet { set => F.TargetIsBuffet = value; }

		public bool TargetStoresMore { set => F.TargetStoresMore = value; }

		public bool HeldIsTool { set => F.HeldIsTool = value; }

		public bool TargetItemIsTool { set => F.TargetItemIsTool = value; }

		public bool TargetIsPlayer { set => F.TargetIsPlayer = value; }

		public bool HasTarget { set => F.HasTarget = value; }

		public bool TargetBlocked { set => F.TargetBlocked = value; }

		public bool Paused { set => F.Paused = value; }

		public bool LostConflict { set => F.LostConflict = value; }

		public bool TouchedThisFrame { set => F.TouchedThisFrame = value; }
	}
}
