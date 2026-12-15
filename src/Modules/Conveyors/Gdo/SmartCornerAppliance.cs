using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Models;
using UnityEngine;

namespace PlateUpQoL.Conveyors.Gdo;

/// <summary>
/// The smart filter corner grabber (design §2 B3, conveyors.md §3.5): a KitchenLib custom appliance whose properties are a copy of
/// the vanilla corner grabber (<c>GrabberRotatable</c>) with <c>GrabSpecificType = true</c>, so the vanilla systems do everything
/// (grab from behind, push to <c>Rotation ⊗ Target</c>, filter by <c>SpecificType / SpecificComponents</c>, the interact key turns the
/// output, putting an item in sets the filter). Prefab = the corner grabber's prefab with the smart grabber's display objects
/// (<c>SmartActive / SmartInactive / TypeContainer</c> of <see cref="ConveyItemsView"/>) grafted on, plus the WP04 colour stripes
/// (<c>smart_corner_stripe</c>, gpt-6.3-astra). The id is fixed (it is in saves); <see cref="ConveyorsModule"/> registers the
/// QoL save swap that stores it as a vanilla corner grabber.
/// </summary>
public sealed class SmartCornerAppliance : CustomAppliance
{
	/// <summary>Fixed id (FNV-1a of "PlateUpQoL.Conveyors.SmartCornerGrabber"); never change it, saves hold it.</summary>
	public const int FixedId = -681688697;

	public const int GrabberRotatable = -331651461;

	public const int GrabberSmart = -1238047163;

	public const string StripeModel = "smart_corner_stripe";

	/// <summary>Names of the private <see cref="ConveyItemsView"/> fields grafted from the smart grabber.</summary>
	internal static readonly string[] GraftFields = { "SmartActive", "SmartInactive", "TypeContainer" };

	private static GameObject _prefab;

	/// <summary>Prefab build report (self-test / log): grafted fields, stripe, fallbacks.</summary>
	internal static string PrefabReport = "";

	/// <summary>Grafted view fields set on the prefab's ConveyItemsView (0..3).</summary>
	internal static int GraftedFields;

	internal static bool StripeAttached;

	public override string UniqueNameID => "SmartCornerGrabber";

	public override int ID => FixedId;

	public override GameObject Prefab
	{
		get
		{
			if (_prefab == null)
			{
				_prefab = BuildPrefab();
			}
			return _prefab;
		}
	}

	public override List<IApplianceProperty> Properties => BuildProperties();

	public override bool IsPurchasable => true;

	public override ShoppingTags ShoppingTags => ShoppingTags.Automation;

	public override PriceTier PriceTier => Smart()?.PriceTier ?? PriceTier.Medium;

	public override RarityTier RarityTier => Smart()?.RarityTier ?? RarityTier.Uncommon;

	public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
	{
		(Locale.English, MakeInfo(QolLang.En)),
		(Locale.ChineseSimplified, MakeInfo(QolLang.ZhHans)),
		(Locale.ChineseTraditional, MakeInfo(QolLang.ZhHant)),
		(Locale.German, MakeInfo(QolLang.De))
	};

	private static ApplianceInfo MakeInfo(QolLang lang)
	{
		List<Appliance.Section> sections = new List<Appliance.Section>
		{
			new Appliance.Section
			{
				Title = QolText.T("conv.app.section", lang),
				Description = QolText.T("conv.app.section.desc", lang)
			}
		};
		return LocalisationUtils.CreateApplianceInfo(QolText.T("conv.app.name", lang), QolText.T("conv.app.desc", lang), sections, new List<string>());
	}

	private static Appliance Smart() => QolPrefabKit.GDOUtilsLookup(GrabberSmart) as Appliance;

	/// <summary>Copy of the vanilla corner grabber's properties (each struct boxed anew) with the filter switched on.</summary>
	internal static List<IApplianceProperty> BuildProperties()
	{
		List<IApplianceProperty> list = new List<IApplianceProperty>();
		bool push = false;
		if (QolPrefabKit.GDOUtilsLookup(GrabberRotatable) is Appliance corner && corner.Properties != null)
		{
			foreach (IApplianceProperty p in corner.Properties)
			{
				if (p is CConveyPushItems items)
				{
					items.GrabSpecificType = true;
					items.SpecificType = 0;
					items.SpecificComponents = default(ItemList);
					list.Add(items);
					push = true;
				}
				else if (p != null)
				{
					// GetObjectValue boxes a fresh copy of a value type: the vanilla GDO's property boxes stay untouched.
					list.Add((IApplianceProperty)RuntimeHelpers.GetObjectValue(p));
				}
			}
		}
		if (!push)
		{
			// Fallback = the extracted vanilla values (design batch3/tools/gdo-extract appliances-props.txt).
			list.Clear();
			list.Add(new CItemHolder());
			list.Add(new CConveyCooldown());
			list.Add(new CApplianceGrabPoint());
			list.Add(new CConveyPushItems { Delay = 1f, Push = true, Grab = true, GrabSpecificType = true, IgnoreProcessingItems = true });
			list.Add(new CConveyPushRotatable { Target = Orientation.Up });
			ConveyorsModule.Warn("corner grabber properties not found while building game data; using the extracted defaults");
		}
		return list;
	}

	/// <summary>Corner grabber clone + the smart grabber's display + stripes. Never null when the corner grabber exists.</summary>
	internal static GameObject BuildPrefab()
	{
		GameObject corner = QolPrefabKit.CloneVanilla(GrabberRotatable, "QoL Smart Corner Grabber");
		if (corner == null)
		{
			PrefabReport = "no corner grabber prefab";
			return null;
		}
		List<string> report = new List<string>();
		GameObject smart = null;
		GraftedFields = 0;
		try
		{
			smart = QolPrefabKit.CloneVanilla(GrabberSmart, "QoL smart graft source");
			ConveyItemsView source = smart?.GetComponentInChildren<ConveyItemsView>(true);
			ConveyItemsView target = corner.GetComponentInChildren<ConveyItemsView>(true);
			if (source == null || target == null)
			{
				report.Add("no ConveyItemsView (smart " + (source != null) + ", corner " + (target != null) + ")");
			}
			else
			{
				List<(Transform from, Transform copy)> grafted = new List<(Transform, Transform)>();
				foreach (string field in GraftFields)
				{
					if (!QolPrefabKit.TryGetPrivate(source, field, out GameObject from) || from == null)
					{
						report.Add(field + ": none on the smart grabber");
						continue;
					}
					GameObject copy = null;
					foreach ((Transform f, Transform c) in grafted)
					{
						if (from.transform.IsChildOf(f))
						{
							// Already copied with an earlier field's sub-tree: use that copy.
							Transform inside = from.transform == f ? c : c.Find(PathOf(f, from.transform));
							copy = inside != null ? inside.gameObject : null;
							break;
						}
					}
					if (copy == null)
					{
						copy = QolPrefabKit.Graft(smart, PathOf(smart.transform, from.transform), corner);
						if (copy != null)
						{
							grafted.Add((from.transform, copy.transform));
						}
					}
					if (copy != null && QolPrefabKit.SetPrivate(target, field, copy))
					{
						GraftedFields++;
						report.Add(field + ": ok");
					}
					else
					{
						report.Add(field + ": graft failed");
					}
				}
			}
		}
		catch (Exception ex)
		{
			report.Add("graft exception " + ex.Message);
		}
		finally
		{
			if (smart != null)
			{
				UnityEngine.Object.Destroy(smart);
			}
		}
		try
		{
			StripeAttached = QolPrefabKit.Attach(corner, StripeModel, Vector3.zero, 0f, "qol-smart-stripe") != null;
			report.Add("stripe " + (StripeAttached ? "ok" : "missing"));
		}
		catch (Exception ex)
		{
			report.Add("stripe exception " + ex.Message);
		}
		PrefabReport = string.Join("; ", report);
		ConveyorsModule.Log("smart corner prefab: " + PrefabReport);
		return corner;
	}

	private static string PathOf(Transform root, Transform t)
	{
		string path = t.name;
		for (Transform p = t.parent; p != null && p != root; p = p.parent)
		{
			path = p.name + "/" + path;
		}
		return path;
	}

	[Obsolete("KitchenLib legacy name; InfoList is used")]
	public override string Name => "Smart Corner Grabber";

	[Obsolete("KitchenLib legacy description; InfoList is used")]
	public override string Description => "Corner grabber with a filter";
}
