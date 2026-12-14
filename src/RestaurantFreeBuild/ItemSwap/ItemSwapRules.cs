namespace RestaurantFreeBuild.ItemSwap;

/// <summary>What the host knows about one grab / look attempt before it tries a swap (pure data).</summary>
public struct SwapFacts
{
	/// <summary>The option is on (host's value: the swap runs where the interaction runs).</summary>
	public bool FeatureOn;

	/// <summary>Grab button pressed this frame (not held).</summary>
	public bool GrabPress;

	/// <summary>Look frame (no button): only reports "possible" so highlights / pointer targeting keep the target.</summary>
	public bool Look;

	/// <summary>Interaction mode is Items (day / practice; night = appliances).</summary>
	public bool ItemsMode;

	/// <summary>Automated interactors only move items (grabbers, conveyors).</summary>
	public bool TransferOnly;

	/// <summary>Something already handled this attempt (pick up, put down, merge, any vanilla interaction).</summary>
	public bool VanillaPerformed;

	/// <summary>The game is paused.</summary>
	public bool Paused;

	/// <summary>The interactor is a player chef (not an automated appliance).</summary>
	public bool IsPlayer;

	/// <summary>The chef holds an item in the hand slot.</summary>
	public bool HoldsItem;

	/// <summary>The chef's hand item is a tool or a tray.</summary>
	public bool HeldIsTool;

	/// <summary>The chef carries a tray (equipped tool with item storage).</summary>
	public bool TrayEquipped;

	/// <summary>The attempt has a target.</summary>
	public bool HasTarget;

	/// <summary>The target is another chef.</summary>
	public bool TargetIsPlayer;

	/// <summary>The target has an item slot (<c>CItemHolder</c>); pure dispensers (dish washer, prep station) have none.</summary>
	public bool TargetHasSlot;

	/// <summary>The target's single item slot holds a real item.</summary>
	public bool TargetHoldsItem;

	/// <summary>The item in the target is a tool or a tray (tools go to the tool slot, never to the hand).</summary>
	public bool TargetItemIsTool;

	/// <summary>The target is part of a customer table set (table, chair, table place).</summary>
	public bool TargetIsTable;

	/// <summary>The target is a buffet counter (customers serve themselves from it).</summary>
	public bool TargetIsBuffet;

	/// <summary>
	/// The target is a stack (slot + stored items of the same kind behind it, the next one moves up when the
	/// slot empties) that still holds items behind the slot: a swap would mix the hand item into the stack.
	/// </summary>
	public bool TargetStoresMore;

	/// <summary>The target refuses transfers or use outright (locked, in use, preview, on fire, crate inbox).</summary>
	public bool TargetBlocked;
}

/// <summary>
/// Pure rules of the item swap (no Unity / game references, also compiled by tests/PointerMathTests).
/// Grab with something in the hand at a target that holds something, where the game did nothing:
/// the target's item goes to the hand and the hand's item goes into the target - only if the game's own
/// "take" and "put down" checks both accept it (see <see cref="ItemSwapSystem"/>). Lowest priority:
/// pick up and put down / merge always win, the swap only fills "nothing would happen".
/// </summary>
public static class ItemSwapRules
{
	/// <summary>PreferenceSystem key of the on / off option (default on).</summary>
	public const string OptionKey = "itemSwap";

	public const bool DefaultOn = true;

	/// <summary>A look frame re-checks a feasible / infeasible swap at most this often (frames).</summary>
	public const int LookRecheckFrames = 10;

	/// <summary>
	/// Cheap checks before the host asks the game's transfer systems. Returns null when the attempt may
	/// become a swap, otherwise a short reason (self-test / debugging).
	/// </summary>
	public static string Precheck(in SwapFacts f)
	{
		if (!f.FeatureOn)
		{
			return "off";
		}
		if (!f.GrabPress && !f.Look)
		{
			return "not a grab";
		}
		if (f.Paused)
		{
			return "paused";
		}
		if (!f.ItemsMode || f.TransferOnly || !f.IsPlayer)
		{
			return "not a chef item interaction";
		}
		if (f.VanillaPerformed)
		{
			return "game handled it";
		}
		if (f.TrayEquipped)
		{
			return "tray";
		}
		if (!f.HoldsItem)
		{
			return "empty hand";
		}
		if (f.HeldIsTool)
		{
			return "tool in hand";
		}
		if (!f.HasTarget || f.TargetIsPlayer)
		{
			return "no target";
		}
		if (f.TargetIsTable)
		{
			return "table";
		}
		if (f.TargetIsBuffet)
		{
			return "buffet";
		}
		if (f.TargetBlocked)
		{
			return "target blocked";
		}
		if (!f.TargetHasSlot)
		{
			return "no item slot";
		}
		if (!f.TargetHoldsItem)
		{
			return "target empty";
		}
		if (f.TargetItemIsTool)
		{
			return "tool in target";
		}
		if (f.TargetStoresMore)
		{
			return "target stack";
		}
		return null;
	}

	/// <summary>
	/// Acceptors that do not simply put the hand item into the freed slot: they hand an item back to the
	/// giver (refill merge, bins, customer orders), consume it (dispensers) or put it somewhere else
	/// (storage, tool slots). A swap is "hand item into the slot, slot item into the hand", so a put down any
	/// of them would accept is refused. Compared by system type name (the game's <c>SystemReference</c> hash
	/// is the type name's hash).
	/// </summary>
	public static readonly string[] NonSlotAcceptors = new string[9] { "AcceptRefillMergeIntoHolder", "AcceptIntoBin", "AcceptIntoOrderSatisfaction", "AcceptIntoExtraSatisfaction", "AcceptIntoPiecemealSatisfaction", "AcceptIntoProvider", "AcceptIntoStorage", "AcceptIntoToolStorage", "AcceptIntoIntoToolUser" };

	/// <summary>Late-prune systems that also steer customers (buffets); a swap re-check must not re-run them.</summary>
	public static bool SkipInSwapPass(string systemTypeName)
	{
		return systemTypeName != null && systemTypeName.Contains("Buffet");
	}
}
