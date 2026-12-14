namespace PlateUpQoL.Extras.Logic;

/// <summary>What the host knows about one grab at a splittable item with a portion in the hand (pure data).</summary>
public struct PutBackFacts
{
	/// <summary>Module gate open and F1 "put it back" on (host).</summary>
	public bool FeatureOn;

	/// <summary>The interactor is a chef (not a grabber / automated interactor).</summary>
	public bool IsPlayer;

	/// <summary>The chef carries a tray (equipped tool with item storage): the hand is not a single portion.</summary>
	public bool TrayEquipped;

	public bool HoldsItem;

	/// <summary><c>CItem.ID</c> of the hand item.</summary>
	public int HeldId;

	/// <summary>The hand item is partial (<c>CItem.IsPartial</c>) or being processed (<c>CItemUndergoingProcess</c>).</summary>
	public bool HeldChanged;

	/// <summary>The hand item carries other components than itself (something was added to it).</summary>
	public bool HeldHasComponents;

	/// <summary>The hand item is itself splittable and not full (a part of it was taken).</summary>
	public bool HeldPartlySplit;

	/// <summary>The target is another chef.</summary>
	public bool TargetIsPlayer;

	/// <summary>The target refuses transfers or use (locked, in use, on fire, crate inbox).</summary>
	public bool TargetBlocked;

	/// <summary>The target's slot holds an item with <c>CSplittableItem</c>.</summary>
	public bool TargetSplittable;

	public int SubItem;

	public int Remaining;

	public int Total;

	public bool SplitByComponents;

	public bool CopySplit;
}

/// <summary>
/// Pure rules of "put it back" (WP05, design §2 A2; behaviour of Put It Back! by IcedMilo, clean-room): grab with a portion in the
/// hand at the item it was taken from (target slot item is splittable, its <c>SubItem</c> == the hand item, not full) destroys the
/// portion and adds one back. Refused for split-by-components / copy splits (putting back would lose components), endless items,
/// changed portions (partial, being processed, something added, itself partly split). No Unity / game references (offline tests).
/// </summary>
public static class PutBackRules
{
	/// <summary>Splits this large are endless (ketchup, oil ...): nothing to put back.</summary>
	public const int EndlessTotal = 999;

	/// <summary>Null when the portion can be put back, otherwise a short reason (self-test / debugging).</summary>
	public static string Check(in PutBackFacts f)
	{
		if (!f.FeatureOn)
		{
			return "off";
		}
		if (!f.IsPlayer)
		{
			return "not a chef";
		}
		if (f.TrayEquipped)
		{
			return "tray";
		}
		if (!f.HoldsItem)
		{
			return "empty hand";
		}
		if (f.TargetIsPlayer)
		{
			return "target is a chef";
		}
		if (f.TargetBlocked)
		{
			return "target blocked";
		}
		if (!f.TargetSplittable)
		{
			return "target not splittable";
		}
		if (f.SubItem == 0 || f.SubItem != f.HeldId)
		{
			return "other item";
		}
		if (f.SplitByComponents || f.CopySplit)
		{
			return "split keeps components";
		}
		if (f.Total >= EndlessTotal)
		{
			return "endless";
		}
		if (f.Remaining >= f.Total || f.Remaining < 0)
		{
			return "full";
		}
		if (f.HeldChanged)
		{
			return "portion changed";
		}
		if (f.HeldHasComponents)
		{
			return "portion has more on it";
		}
		if (f.HeldPartlySplit)
		{
			return "portion partly used";
		}
		return null;
	}

	public static bool Can(in PutBackFacts f) => Check(in f) == null;

	/// <summary>Remaining count after putting one back (never above the total).</summary>
	public static int After(int remaining, int total)
	{
		return remaining < total ? remaining + 1 : total;
	}
}
