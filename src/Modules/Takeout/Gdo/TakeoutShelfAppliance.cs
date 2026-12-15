using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Takeout.Ecs;
using PlateUpQoL.Takeout.View;
using UnityEngine;

namespace PlateUpQoL.Takeout.Gdo;

/// <summary>
/// The Edge Riders takeout shelf (WP15, design §2 G, user U1 / U7): a KitchenLib custom appliance with vanilla behaviour of a
/// Countertop (CItemHolder) + <see cref="CTakeoutShelf"/> + CFixedRotation (vanilla rotate keeps away; <see cref="TakeoutRotateShelf"/>
/// turns it between outer walls). Saved as a vanilla Countertop by the save swap (without QoL it loads as a working counter).
/// Module off: placed shelves stay and work as counters (CItemHolder), not sold any more.
/// </summary>
public sealed class TakeoutShelfAppliance : CustomAppliance
{
	public override string UniqueNameID => "QoL.TakeoutShelf";

	public override GameObject Prefab => TakeoutShelfPrefab.Get();

	public override List<IApplianceProperty> Properties => new List<IApplianceProperty>
	{
		new CItemHolder(),
		new CTakeoutShelf { Version = 1 },
		new CFixedRotation()
	};

	public override bool IsPurchasable => true;

	public override ShoppingTags ShoppingTags => ShoppingTags.FrontOfHouse | ShoppingTags.Misc;

	public override RarityTier RarityTier => RarityTier.Common;

	public override PriceTier PriceTier => PriceTier.Medium;

	public override List<(Locale, ApplianceInfo)> InfoList => TakeoutShelfGdo.BuildInfo();

	public override void OnRegister(Appliance gdo)
	{
		base.OnRegister(gdo);
		TakeoutShelfGdo.Registered = gdo;
	}
}

/// <summary>Build-time and runtime helpers of the shelf GDO (texts, price).</summary>
public static class TakeoutShelfGdo
{
	/// <summary>The shelf's GDO id (KitchenLib hash; fixed per build), 0 before registration.</summary>
	public static int Id;

	public static Appliance Registered;

	/// <summary>Shop card texts in the 4 QoL languages (no Italian / Russian).</summary>
	public static List<(Locale, ApplianceInfo)> BuildInfo()
	{
		List<(Locale, ApplianceInfo)> list = new List<(Locale, ApplianceInfo)>();
		foreach ((Locale locale, QolLang lang) in new[] { (Locale.English, QolLang.En), (Locale.ChineseSimplified, QolLang.ZhHans), (Locale.ChineseTraditional, QolLang.ZhHant), (Locale.German, QolLang.De) })
		{
			List<Appliance.Section> sections = new List<Appliance.Section>
			{
				new Appliance.Section { Title = QolText.T("takeout.info.orders", lang), Description = QolText.T("takeout.info.orders.text", lang) },
				new Appliance.Section { Title = QolText.T("takeout.info.wall", lang), Description = QolText.T("takeout.info.wall.text", lang) }
			};
			list.Add((locale, LocalisationUtils.CreateApplianceInfo(QolText.T("takeout.name", lang), QolText.T("takeout.desc", lang), sections, new List<string>())));
		}
		return list;
	}

	/// <summary>Applies <c>takeout.price</c> to the GDO (vanilla Appliance.SetupForGame set it from the price tier). Returns the price.</summary>
	public static int ApplyPrice()
	{
		Appliance gdo = Registered;
		if (gdo == null)
		{
			return -1;
		}
		int price = Math.Max(0, TakeoutSettings.PriceValue);
		if (gdo.PurchaseCost != price)
		{
			gdo.PurchaseCost = price;
		}
		return gdo.PurchaseCost;
	}
}

/// <summary>
/// Prefab of the shelf: a copy of the vanilla Countertop prefab (keeps ApplianceView, the item holder view, outline / highlight), its
/// renderers hidden, the model <c>takeout_shelf</c> attached on the wall line (local z +0.5: the model straddles the wall, half inside),
/// its colliders replaced by one box over the inner half (user U1: logically the whole tile, physically half of it), the hold point
/// moved into a cell, and <see cref="TakeoutShelfView"/> (riders, wall hiding) on the root.
/// </summary>
public static class TakeoutShelfPrefab
{
	public const string Model = "takeout_shelf";

	public const string RiderModel = "takeout_rider";

	/// <summary>Model offset under the prefab root: the wall line is half a tile towards local +Z (the shelf's outside).</summary>
	public static readonly Vector3 ModelOffset = new Vector3(0f, 0f, 0.5f);

	private static GameObject _prefab;

	public static bool ModelAttached { get; private set; }

	public static int CollidersReplaced { get; private set; }

	public static bool HoldPointMoved { get; private set; }

	public static string Problem { get; private set; } = "";

	public static GameObject Get()
	{
		if (_prefab == null)
		{
			_prefab = Build();
		}
		return _prefab;
	}

	private static GameObject Build()
	{
		GameObject prefab = QolPrefabKit.CloneVanilla(TakeoutGame.CountertopId, "Takeout Shelf (QoL)");
		if (prefab == null)
		{
			Problem = "no Countertop prefab";
			Debug.LogWarning(TakeoutModule.LogPrefix + "Countertop prefab missing: shelf has an empty prefab");
			prefab = QolPrefabKit.NewPrefab("Takeout Shelf (QoL, empty)");
			prefab.AddComponent<TakeoutShelfView>();
			return prefab;
		}
		try
		{
			GameObject shown = null;
			if (QolObjLoader.Exists(Model))
			{
				QolPrefabKit.HideRenderers(prefab);
				shown = QolPrefabKit.Attach(prefab, Model, ModelOffset, 0f, Model);
			}
			ModelAttached = shown != null;
			if (!ModelAttached)
			{
				Problem = "model " + Model + " missing: vanilla Countertop look";
				Debug.LogWarning(TakeoutModule.LogPrefix + Problem);
			}
			else
			{
				ReplaceColliders(prefab);
				Transform hold = QolPrefabKit.Find(prefab, "HoldPoint");
				Transform slot = shown.transform.Find("slot2");
				if (hold != null && slot != null)
				{
					hold.position = slot.position;
					HoldPointMoved = true;
				}
			}
			TakeoutShelfView view = prefab.AddComponent<TakeoutShelfView>();
			view.Model = shown;
		}
		catch (Exception ex)
		{
			Problem = "prefab build failed: " + ex.Message;
			Debug.LogError(TakeoutModule.LogPrefix + "prefab build failed: " + ex);
		}
		return prefab;
	}

	/// <summary>Turns the copied full-tile colliders off and adds one box over the model's footprint (same layer).</summary>
	private static void ReplaceColliders(GameObject prefab)
	{
		int layer = prefab.layer;
		bool found = false;
		foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true))
		{
			if (c.isTrigger)
			{
				continue;
			}
			if (!found)
			{
				layer = c.gameObject.layer;
				found = true;
			}
			c.enabled = false;
			CollidersReplaced++;
		}
		GameObject box = new GameObject("takeout collider");
		box.layer = layer;
		box.transform.SetParent(prefab.transform, false);
		BoxCollider bc = box.AddComponent<BoxCollider>();
		bc.center = new Vector3(0f, 0.7f, ModelOffset.z);
		bc.size = new Vector3(1f, 1.4f, 0.5f);
	}
}
