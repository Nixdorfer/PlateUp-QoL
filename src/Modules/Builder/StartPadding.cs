using System;
using Kitchen;
using Kitchen.Layouts;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder;

/// <summary>
/// WP09 (design §I3, user U2 "新开局外圈 +4"): a brand-new restaurant gets <c>builder.map.startPadding</c> outdoor tiles on the left,
/// right and back (street side unchanged, capped by the max lot), once, on its first night. No save data: the restaurant is marked in
/// memory when <c>CreateNewKitchen</c> builds it (<see cref="StartPaddingMarker"/>, same test as Picker's TrimOriginalFurniture: the
/// scene has no SKitchenLayout yet), and <see cref="ConstructionSystem"/> applies the padded lot as a silent layout job (the F8 "+"
/// path: exterior decorations, camera bounds, navigation and clients follow). Loading a saved run never pads.
/// </summary>
public static class StartPadding
{
	/// <summary>Layout entity of the new restaurant waiting for its padding (Entity.Null = none).</summary>
	private static Entity PendingLayout;

	/// <summary>When the new restaurant was marked (stop waiting for its view after a while).</summary>
	private static float MarkedAt;

	/// <summary>Self-test: lots padded on this host since launch, and the last one (before → after).</summary>
	public static int Applied { get; private set; }

	public static string LastChange { get; private set; } = "";

	/// <summary>Self-test: the last padded lot before / after and its indoor box (unchanged by the padding).</summary>
	public static Lot LastBefore { get; private set; } = new Lot(0, 0, -1, -1);

	public static Lot LastAfter { get; private set; } = new Lot(0, 0, -1, -1);

	public static Lot LastIndoor { get; private set; } = new Lot(0, 0, -1, -1);

	/// <summary>Self-test: new restaurants marked on this host since launch.</summary>
	public static int Marked { get; private set; }

	/// <summary>Seconds a marked restaurant may wait for its layout view before the padding is dropped.</summary>
	public const float ViewWaitSeconds = 30f;

	internal static void Mark(Entity layout)
	{
		PendingLayout = layout;
		MarkedAt = Time.realtimeSinceStartup;
		Marked++;
	}

	/// <summary>The layout entity is a new restaurant whose padding has not been applied yet.</summary>
	public static bool Wants(Entity layout)
	{
		return layout != Entity.Null && layout == PendingLayout && Time.realtimeSinceStartup - MarkedAt < ViewWaitSeconds;
	}

	/// <summary>Self-test: mark a layout as new (the real mark happens before CreateNewKitchen).</summary>
	public static void MarkForTest(Entity layout) => Mark(layout);

	/// <summary>
	/// When <paramref name="layout"/> is the marked new restaurant: grows <paramref name="bp"/> by the F1 padding (pure rule
	/// <see cref="MapRules.Pad"/>) and returns true. The mark is used up either way.
	/// </summary>
	public static bool TryPad(Entity layout, LayoutBlueprint bp)
	{
		if (!Wants(layout))
		{
			return false;
		}
		PendingLayout = Entity.Null;
		int pad = global::PlateUpQoL.Core.Settings.Registry.BuilderMapSettings.StartPaddingTiles;
		Lot lot = Shape.LotOf(bp);
		if (lot.IsEmpty || !MapRules.Pad(lot.MinX, lot.MinY, lot.MaxX, lot.MaxY, pad, Shape.MaxSize, out int minX, out int minY, out int maxX, out int maxY))
		{
			return false;
		}
		try
		{
			Lot next = new Lot(minX, minY, maxX, maxY);
			Lot indoor = Shape.IndoorLot(bp);
			Shape.SetLot(bp, next);
			Applied++;
			LastChange = lot + " -> " + next;
			LastBefore = lot;
			LastAfter = next;
			LastIndoor = indoor;
			return true;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Builder] Start padding skipped: " + ex.Message);
			return false;
		}
	}
}

/// <summary>Host: marks a brand-new restaurant right before <c>CreateNewKitchen</c> builds it (see <see cref="StartPadding"/>).</summary>
[UpdateInGroup(typeof(ChangeModeGroup))]
[UpdateBefore(typeof(CreateNewKitchen))]
public class StartPaddingMarker : GenericSystemBase, IModSystem
{
	protected override void Initialise()
	{
		base.Initialise();
		RequireSingletonForUpdate<SCreateScene>();
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (GetSingleton<SCreateScene>().Type != SceneType.Kitchen || !TryGetSingletonEntity<SSceneData>(out Entity scene))
		{
			return;
		}
		// CreateNewKitchen adds SKitchenLayout to the scene data in the same frame: this runs once per new restaurant.
		if (base.EntityManager.HasComponent<SKitchenLayout>(scene) || !base.EntityManager.HasComponent<CLayoutAppliancePlacement>(scene))
		{
			return;
		}
		if (global::PlateUpQoL.Core.Settings.Registry.BuilderMapSettings.StartPaddingTiles > 0)
		{
			StartPadding.Mark(scene);
		}
	}
}
