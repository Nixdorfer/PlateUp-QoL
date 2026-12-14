using System;

namespace PlateUpQoL.OrderHud;

/// <summary>Where an order comes from (design §1 "HUD 数据源").</summary>
public enum OrderHudKind
{
	/// <summary>A seated group's dish (vanilla CWaitingForItem).</summary>
	DineIn = 0,

	/// <summary>An Edge Riders takeout order (WP15, through <c>IOrderHudSource</c>).</summary>
	Takeout = 1
}

/// <summary>
/// One cell of the order bar (batch 3 contract, design §1: <c>{id, itemId, components[], remainSec, totalSec, rate, kind, shareCount}</c>).
/// One cell = one dish a cook has to make: a dish shared by several members of a group (vanilla <c>MaxOrderSharers</c>) is one cell
/// (user U4). Pure C# (offline tests, wire format).
/// </summary>
public sealed class OrderHudEntry
{
	public static readonly int[] NoComponents = new int[0];

	/// <summary>Stable id while the order exists (a new id = a new cell). Dine-in: "d&lt;group&gt;.&lt;item entity&gt;"; a source picks its own prefix.</summary>
	public string Id = "";

	/// <summary>Item (dish) id, the icon.</summary>
	public int ItemId;

	/// <summary>Components of the requested item (icon variant: burger toppings, ...). Never null.</summary>
	public int[] Components = NoComponents;

	/// <summary>Seconds of patience left (≥ 0).</summary>
	public float RemainSec;

	/// <summary>Seconds of a full patience bar (&gt; 0).</summary>
	public float TotalSec = 1f;

	/// <summary>Seconds of patience lost per real second right now (0 = paused); clients extrapolate with it between pushes.</summary>
	public float Rate;

	public OrderHudKind Kind;

	/// <summary>How many orders this one dish serves (≥ 1; &gt; 1 = a shared dish).</summary>
	public int ShareCount = 1;

	/// <summary>Dine-in only: an extra the group asked for while eating (vanilla CWaitingForItem.Extra, e.g. a condiment).</summary>
	public bool IsExtra;

	/// <summary>Fraction of patience left, 0..1.</summary>
	public float Ratio => TotalSec > 0f ? Math.Max(0f, Math.Min(1f, RemainSec / TotalSec)) : 1f;

	public OrderHudEntry Clone()
	{
		return new OrderHudEntry
		{
			Id = Id,
			ItemId = ItemId,
			Components = Components ?? NoComponents,
			RemainSec = RemainSec,
			TotalSec = TotalSec,
			Rate = Rate,
			Kind = Kind,
			ShareCount = ShareCount,
			IsExtra = IsExtra
		};
	}

	public override string ToString()
	{
		return Id + "(" + Kind + " item " + ItemId + (Components.Length > 0 ? " [" + string.Join(",", Components) + "]" : "") + " " + RemainSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "/" + TotalSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s" + (ShareCount > 1 ? " x" + ShareCount : "") + (IsExtra ? " extra" : "") + ")";
	}
}
