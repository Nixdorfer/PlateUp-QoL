using Kitchen;
using KitchenData;
using Unity.Entities;

namespace PlateUpQoL.Takeout.Ecs;

/// <summary>
/// Marks an Edge Riders takeout shelf (GDO property of <see cref="Gdo.TakeoutShelfAppliance"/>). The side it faces (its outer wall) is
/// its vanilla CPosition rotation (the shelf's local +Z points outside). QoL-assembly component: the save swap strips it before every
/// save and puts it back after loading (the save holds a vanilla Countertop).
/// </summary>
public struct CTakeoutShelf : IApplianceProperty, IAttachableProperty, IComponentData
{
	/// <summary>Layout version of the component (1); never 0 so the component is not zero-sized.</summary>
	public int Version;
}

/// <summary>
/// One open takeout order (an entity of its own, host only, never saved: <c>CDoNotPersist</c>, cancelled at night). The requested dish
/// is kept as a vanilla <see cref="CItem"/> value, so vanilla <c>OrderingHelpers.IsRequestSatisfied</c> matches deliveries without a
/// request item entity (vanilla destroys request items whose group is not a customer group).
/// </summary>
public struct CTakeoutOrder : IComponentData
{
	public Entity Shelf;

	/// <summary>Cell / rider 0..3 of the shelf.</summary>
	public int Slot;

	/// <summary>The requested dish (id, components) as vanilla orders it.</summary>
	public CItem Request;

	/// <summary>Vanilla reward of the dish (the long-run penalty base).</summary>
	public int BaseReward;

	/// <summary>Dish credited in the day's money summary (vanilla CreditSourceDish / menu SourceDish).</summary>
	public int CreditDish;

	public float Total;

	public float Remaining;

	/// <summary>Running number of the order (id on the wire).</summary>
	public int Serial;
}

/// <summary>On an acceptance of <see cref="QolTakeoutAccept"/>: the order the delivered dish satisfies.</summary>
public struct CTakeoutAcceptance : IComponentData
{
	public Entity Order;
}
