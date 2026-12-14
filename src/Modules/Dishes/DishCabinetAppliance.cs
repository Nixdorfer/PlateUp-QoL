using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Dishes.Logic;
using UnityEngine;

namespace PlateUpQoL.Dishes;

/// <summary>
/// The Dish Cabinet (WP19, design §2.K.3): a KitchenLib custom appliance built from the vanilla Dish Washer (-823922901). Its
/// properties are a copy of the Dish Washer's with 4 changes (<see cref="DishCabinetGdo.BuildProperties"/>): provider maximum 8,
/// + CDisplayDuration (vanilla progress bar), + CApplianceSinkBin (tip leftovers like the Wash Basin), no CCausesSpills. Every
/// component is vanilla, so a save holds nothing of QoL beyond the id, which <see cref="Core.Gdo.QolGdoSaveSwap"/> turns into
/// the Dish Washer id (without QoL the cabinet loads as a Dish Washer with 8 plates, which vanilla handles).
/// Shop: the Dish Washer's flags, one price tier higher, and the Dish Washer's upgrade (blueprint upgrade desk) while the module is on.
/// </summary>
public sealed class DishCabinetAppliance : CustomAppliance
{
	public override string UniqueNameID => "QoL.DishCabinet";

	public override GameObject Prefab => DishCabinetPrefab.Get();

	public override List<IApplianceProperty> Properties => DishCabinetGdo.BuildProperties();

	public override List<Appliance.ApplianceProcesses> Processes => DishCabinetGdo.Washer?.Processes != null ? new List<Appliance.ApplianceProcesses>(DishCabinetGdo.Washer.Processes) : new List<Appliance.ApplianceProcesses>();

	public override bool IsPurchasable => DishCabinetGdo.Washer?.IsPurchasable ?? true;

	public override bool IsPurchasableAsUpgrade => DishCabinetGdo.Washer?.IsPurchasableAsUpgrade ?? false;

	public override bool SellOnlyIfPlatesNeeded => DishCabinetGdo.Washer?.SellOnlyIfPlatesNeeded ?? true;

	public override ShoppingTags ShoppingTags => DishCabinetGdo.Washer?.ShoppingTags ?? ShoppingTags.Automation;

	public override RarityTier RarityTier => DishCabinetGdo.Washer?.RarityTier ?? RarityTier.Uncommon;

	public override PriceTier PriceTier => DishCabinetGdo.CabinetPriceTier();

	public override ShopRequirementFilter ShopRequirementFilter => DishCabinetGdo.Washer?.ShopRequirementFilter ?? default(ShopRequirementFilter);

	public override bool IsAnUpgrade => true;

	public override List<(Locale, ApplianceInfo)> InfoList => DishCabinetGdo.BuildInfo();

	public override void OnRegister(Appliance gdo)
	{
		base.OnRegister(gdo);
		DishCabinetGdo.Registered = gdo;
	}
}

/// <summary>Build-time helpers of the cabinet GDO (properties, price, texts, the Dish Washer upgrade link).</summary>
public static class DishCabinetGdo
{
	public const int DishWasherId = -823922901;

	public const int PlateId = 793377380;

	public const int PlateDirtyId = 1517992271;

	/// <summary>Process "Clean" (progress bar icon).</summary>
	public const int CleanProcessId = 620897674;

	/// <summary>The cabinet's GDO id (KitchenLib hash of the QoL mod id and <c>QoL.DishCabinet</c>; fixed per build), 0 before registration.</summary>
	public static int Id;

	/// <summary>The cabinet GDO once KitchenLib registered it.</summary>
	public static Appliance Registered;

	/// <summary>Vanilla Dish Washer CTakesDuration.Total read at build time (<see cref="DishCabinetRules.FallbackVanillaTotal"/> until then).</summary>
	public static float VanillaTotal = DishCabinetRules.FallbackVanillaTotal;

	/// <summary>Properties came from the hard-coded list (the Dish Washer GDO could not be read at build time).</summary>
	public static bool UsedFallback;

	/// <summary>The vanilla Dish Washer GDO (KitchenLib index during the build, then GameData), or null.</summary>
	public static Appliance Washer => QolPrefabKit.GDOUtilsLookup(DishWasherId) as Appliance;

	public static PriceTier CabinetPriceTier()
	{
		Appliance washer = Washer;
		string tier = DishCabinetRules.NextPriceTier((washer?.PriceTier ?? PriceTier.Medium).ToString());
		return Enum.TryParse(tier, out PriceTier parsed) ? parsed : PriceTier.Expensive;
	}

	/// <summary>
	/// The Dish Washer's properties with the cabinet's changes. Every value-type property is copied (unboxed and boxed again),
	/// so the vanilla GDO's boxes are never changed. Falls back to the extracted Dish Washer list (tools/gdo-extract) when the
	/// GDO is missing.
	/// </summary>
	public static List<IApplianceProperty> BuildProperties()
	{
		List<IApplianceProperty> list = new List<IApplianceProperty>();
		Appliance washer = Washer;
		UsedFallback = washer?.Properties == null || washer.Properties.Count == 0;
		IEnumerable<IApplianceProperty> source = UsedFallback ? Fallback() : washer.Properties;
		bool display = false;
		bool sinkBin = false;
		foreach (IApplianceProperty p in source)
		{
			if (p == null || Array.IndexOf(DishCabinetRules.DroppedProperties, p.GetType().Name) >= 0)
			{
				continue;
			}
			switch (p)
			{
			case CItemProvider provider:
				provider.Maximum = DishCabinetRules.Capacity;
				provider.Available = 0;
				list.Add(provider);
				break;
			case CTakesDuration duration:
				if (duration.Total > 0f)
				{
					VanillaTotal = duration.Total;
				}
				duration.Remaining = 0f;
				duration.Active = false;
				list.Add(duration);
				break;
			case CDisplayDuration d:
				display = true;
				list.Add(d);
				break;
			case CApplianceSinkBin b:
				sinkBin = true;
				list.Add(b);
				break;
			default:
				list.Add(Copy(p));
				break;
			}
		}
		if (!display)
		{
			list.Add(new CDisplayDuration { Process = CleanProcessId, IsBad = false, ShowWhenEmpty = false });
		}
		if (!sinkBin)
		{
			list.Add(new CApplianceSinkBin());
		}
		if (UsedFallback)
		{
			Debug.LogWarning(DishesModule.LogPrefix + "Dish Washer GDO not readable at build time: cabinet uses the hard-coded property list");
		}
		return list;
	}

	/// <summary>A fresh box of a value-type property (reference types are shared as they are).</summary>
	private static IApplianceProperty Copy(IApplianceProperty p)
	{
		Type t = p.GetType();
		if (!t.IsValueType)
		{
			return p;
		}
		object fresh = Activator.CreateInstance(t);
		foreach (System.Reflection.FieldInfo f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
		{
			f.SetValue(fresh, f.GetValue(p));
		}
		return (IApplianceProperty)fresh;
	}

	/// <summary>The vanilla Dish Washer as extracted from the game assets (tools/gdo-extract/appliances-props.txt, 2026-12-14).</summary>
	private static IEnumerable<IApplianceProperty> Fallback()
	{
		CItemProvider provider = new CItemProvider
		{
			Available = 0,
			Maximum = 4,
			EmptyAtNight = true
		};
		object boxed = provider;
		HarmonyLib.AccessTools.Field(typeof(CItemProvider), "Item")?.SetValue(boxed, PlateDirtyId);
		return new IApplianceProperty[]
		{
			new CRequiresActivation(),
			new CIsInactive(),
			new CItemTransferRestrictions { AllowWhenActive = false, AllowWhenInactive = true },
			(CItemProvider)boxed,
			new CChangeProviderAfterDuration { ReplaceItem = PlateId },
			new CChangeProviderWhenEmpty { ReplaceItem = PlateDirtyId },
			new CTakesDuration { Total = DishCabinetRules.FallbackVanillaTotal },
			new CLockedWhileDuration(),
			new CSetEnabledAfterDuration { Activate = false },
			new CDeactivateAtNight()
		};
	}

	/// <summary>Shop / info card texts in the 4 QoL languages (user U3: no Italian; the vanilla Locale has none anyway).</summary>
	public static List<(Locale, ApplianceInfo)> BuildInfo()
	{
		List<(Locale, ApplianceInfo)> list = new List<(Locale, ApplianceInfo)>();
		foreach ((Locale locale, QolLang lang) in new[] { (Locale.English, QolLang.En), (Locale.ChineseSimplified, QolLang.ZhHans), (Locale.ChineseTraditional, QolLang.ZhHant), (Locale.German, QolLang.De) })
		{
			List<Appliance.Section> sections = new List<Appliance.Section>
			{
				new Appliance.Section { Title = QolText.T("dishes.cabinet.section.wash", lang), Description = QolText.T("dishes.cabinet.section.wash.text", lang) },
				new Appliance.Section { Title = QolText.T("dishes.cabinet.section.unload", lang), Description = QolText.T("dishes.cabinet.section.unload.text", lang) }
			};
			list.Add((locale, LocalisationUtils.CreateApplianceInfo(QolText.T("dishes.cabinet.name", lang), QolText.T("dishes.cabinet.description", lang), sections, new List<string>())));
		}
		return list;
	}

	/// <summary>
	/// Keeps the cabinet in the Dish Washer's upgrade list exactly while the module is on (blueprint upgrade desk: Dish Washer →
	/// cabinet). Module off = the vanilla list (decision 7). Idempotent; host and clients share GameData, only the host upgrades.
	/// </summary>
	public static void SyncUpgrade(bool on)
	{
		Appliance washer = Washer;
		Appliance cabinet = Registered;
		if (washer == null || cabinet == null)
		{
			return;
		}
		if (washer.Upgrades == null)
		{
			washer.Upgrades = new List<Appliance>();
		}
		bool has = washer.Upgrades.Contains(cabinet);
		if (on && !has)
		{
			washer.Upgrades.Add(cabinet);
		}
		else if (!on && has)
		{
			washer.Upgrades.Remove(cabinet);
		}
	}

	public static bool UpgradeLinked => Washer?.Upgrades != null && Registered != null && Washer.Upgrades.Contains(Registered);
}
