using System;

namespace PlateUpQoL.Builder.ItemSwap;

/// <summary>What the host knows about one grab / look attempt before it tries a swap (pure data).</summary>
public struct SwapFacts
{
	/// <summary>The option is on for this chef's player (each player's own value, sent to the host).</summary>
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

	/// <summary>
	/// This chef's put down / pick up lost a same-frame conflict with another chef (vanilla reports that as
	/// "possible", not "performed"): something did happen at the target this frame, so no swap.
	/// </summary>
	public bool LostConflict;

	/// <summary>The target or the hand already took part in a transfer this frame (another chef, an earlier swap).</summary>
	public bool TouchedThisFrame;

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

	/// <summary>The hand portion can be put back into the target's splittable item (conveniences module, "put it back", WP05).</summary>
	public bool CanPutBack;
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

	/// <summary>Request-channel op: a client tells the host its own players' option value (no reply).</summary>
	public const string PrefOp = "swap.pref";

	public const string PrefTag = "FBS1";

	/// <summary>Seconds between repeats of an unchanged value (so a host still learns it after a lost message).</summary>
	public const float PrefRepeatSeconds = 1f;

	/// <summary>"FBS1|3|0" = player 3 has the swap off.</summary>
	public static string FormatPref(int playerId, bool on)
	{
		return PrefTag + "|" + playerId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (on ? "1" : "0");
	}

	public static bool TryParsePref(string text, out int playerId, out bool on)
	{
		playerId = 0;
		on = DefaultOn;
		if (string.IsNullOrEmpty(text) || text.Length > 40)
		{
			return false;
		}
		string[] p = text.Split('|');
		if (p.Length != 3 || p[0] != PrefTag || (p[2] != "0" && p[2] != "1") || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out playerId))
		{
			playerId = 0;
			return false;
		}
		on = p[2] == "1";
		return true;
	}

	/// <summary>The value that applies to a player: what that player sent, otherwise the default (on).</summary>
	public static bool EffectivePref(bool known, bool sent)
	{
		return known ? sent : DefaultOn;
	}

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
		if (f.CanPutBack)
		{
			return "put back";
		}
		if (f.LostConflict)
		{
			return "lost to another chef";
		}
		if (f.TouchedThisFrame)
		{
			return "target changed this frame";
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

	/// <summary>
	/// The vanilla late-prune systems that also steer customers to buffets (they write CGoingToBuffet / CMoveToLocation): a swap
	/// re-check must not re-run them. Listed by name (WP18): the buffet override's own systems (QolBuffet*) are not late-prune
	/// systems and never steer anyone there, so a name merely containing "Buffet" is no longer enough.
	/// </summary>
	public static readonly string[] SwapPassSkipped = { "PruneBuffetsByDistance", "MarkBuffetUsersAsUnconfirmed", "HandleBuffetUsers", "HandleInvalidBuffetUsers" };

	/// <summary>Late-prune systems that also steer customers (buffets); a swap re-check must not re-run them.</summary>
	public static bool SkipInSwapPass(string systemTypeName)
	{
		return systemTypeName != null && Array.IndexOf(SwapPassSkipped, systemTypeName) >= 0;
	}
}
