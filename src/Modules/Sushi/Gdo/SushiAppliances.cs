using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Sushi.View;
using UnityEngine;

namespace PlateUpQoL.Sushi.Gdo;

/// <summary>
/// The sushi belt console (design §H "控制台"): the vanilla Ordering Terminal look with the astra topper
/// (<c>sushi_console_topper</c> at <c>topperRoot</c>). Ping (L) at it at night opens the belt editor. Saved as the Ordering
/// Terminal (<see cref="Core.Gdo.QolGdoSaveSwap"/>): its properties are vanilla only (no order machine, so it does not take
/// orders). Sold once per restaurant while the module is on.
/// </summary>
public sealed class SushiConsoleAppliance : CustomAppliance
{
	public override string UniqueNameID => "QoL.SushiConsole";

	public override GameObject Prefab => SushiGdo.ConsolePrefab();

	public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CFixedRotation() };

	public override bool IsPurchasable => true;

	public override bool SellOnlyAsUnique => true;

	public override PriceTier PriceTier => PriceTier.Medium;

	public override RarityTier RarityTier => RarityTier.Uncommon;

	public override ShoppingTags ShoppingTags => ShoppingTags.Automation;

	public override List<(Locale, ApplianceInfo)> InfoList => SushiGdo.ConsoleInfo();

	public override void OnRegister(Appliance gdo)
	{
		base.OnRegister(gdo);
		SushiGdo.Console = gdo;
	}
}

/// <summary>
/// One belt tile (never sold, never saved: CDoNotPersist): occupies the tile (nobody walks through the belt), is the target of
/// players' take / place, pushers and grabbers, and draws the lanes of its tile (<see cref="SushiTileView"/>). Its look is the
/// procedural belt; the cloned counter only keeps colliders / nav obstacle (renderers hidden).
/// </summary>
public sealed class SushiTileAppliance : CustomAppliance
{
	public override string UniqueNameID => "QoL.SushiBeltTile";

	public override GameObject Prefab => SushiGdo.TilePrefab();

	public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CImmovable(), new CFixedRotation() };

	public override bool IsPurchasable => false;

	public override bool PreventSale => true;

	public override bool SkipRotationAnimation => true;

	public override List<(Locale, ApplianceInfo)> InfoList => SushiGdo.Info("sushi.tile.name", "sushi.console.takeInfo");

	public override void OnRegister(Appliance gdo)
	{
		base.OnRegister(gdo);
		SushiGdo.Tile = gdo;
	}
}

/// <summary>
/// A belt plate (one per tile lane, U5): an item holder that does not occupy its tile and cannot be targeted itself. Its entity
/// stays at its rest position; the view moves the plate (and the food on it) along the loop (<see cref="SushiCarrierMotion"/>).
/// </summary>
public sealed class SushiCarrierAppliance : CustomAppliance
{
	public override string UniqueNameID => "QoL.SushiBeltPlate";

	public override GameObject Prefab => SushiGdo.CarrierPrefab();

	public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CItemHolder() };

	public override bool IsNonInteractive => true;

	public override bool IsPurchasable => false;

	public override bool PreventSale => true;

	public override bool SkipRotationAnimation => true;

	public override List<(Locale, ApplianceInfo)> InfoList => SushiGdo.Info("sushi.carrier.name", "sushi.console.takeInfo");

	public override void OnRegister(Appliance gdo)
	{
		base.OnRegister(gdo);
		SushiGdo.Carrier = gdo;
	}
}

/// <summary>Ids, prefabs and texts of the sushi GDOs.</summary>
public static class SushiGdo
{
	public const int OrderingTerminalId = -1610332021;

	public const int CountertopId = -1248669347;

	public const string TopperModel = "sushi_console_topper";

	/// <summary>Where the topper sits on the terminal (models/README.md: top of its screen box).</summary>
	public static readonly Vector3 TopperRoot = new Vector3(0f, 0.821f, 0.01f);

	/// <summary>Height of the food on a plate (a little above the belt surface).</summary>
	public const float HoldHeight = 0.74f;

	public static int ConsoleId;

	public static int TileId;

	public static int CarrierId;

	public static Appliance Console;

	public static Appliance Tile;

	public static Appliance Carrier;

	public static bool TopperAttached { get; private set; }

	public static string Problem { get; private set; } = "";

	private static GameObject _console;

	private static GameObject _tile;

	private static GameObject _carrier;

	public static GameObject ConsolePrefab()
	{
		if (_console != null)
		{
			return _console;
		}
		_console = QolPrefabKit.CloneVanilla(OrderingTerminalId, "Sushi Console (QoL)") ?? QolPrefabKit.NewPrefab("Sushi Console (QoL, empty)");
		try
		{
			QolModel model = QolObjLoader.Exists(TopperModel) ? QolObjLoader.Load(TopperModel) : null;
			Vector3 at = model != null && model.HasAnchor("topperRoot") ? model.Anchor("topperRoot") : TopperRoot;
			TopperAttached = model != null && QolPrefabKit.Attach(_console, TopperModel, at, 0f, TopperModel) != null;
			if (!TopperAttached)
			{
				Problem = "topper model missing";
			}
		}
		catch (Exception ex)
		{
			Problem = "console prefab: " + ex.Message;
			Debug.LogError(SushiModule.LogPrefix + "console prefab failed: " + ex);
		}
		return _console;
	}

	public static GameObject TilePrefab()
	{
		if (_tile != null)
		{
			return _tile;
		}
		_tile = QolPrefabKit.CloneVanilla(CountertopId, "Sushi Belt Tile (QoL)") ?? QolPrefabKit.NewPrefab("Sushi Belt Tile (QoL, empty)");
		try
		{
			QolPrefabKit.HideRenderers(_tile);
			GameObject belt = new GameObject("Sushi belt mesh");
			belt.transform.SetParent(_tile.transform, false);
			belt.AddComponent<MeshFilter>();
			MeshRenderer r = belt.AddComponent<MeshRenderer>();
			r.sharedMaterials = SushiBeltLook.Materials(SushiBeltLook.Speedless);
			belt.AddComponent<SushiTileView>();
		}
		catch (Exception ex)
		{
			Problem = "tile prefab: " + ex.Message;
			Debug.LogError(SushiModule.LogPrefix + "tile prefab failed: " + ex);
		}
		return _tile;
	}

	public static GameObject CarrierPrefab()
	{
		if (_carrier != null)
		{
			return _carrier;
		}
		_carrier = QolPrefabKit.NewPrefab("Sushi Belt Plate (QoL)");
		try
		{
			GameObject moving = new GameObject("Moving");
			moving.transform.SetParent(_carrier.transform, false);
			GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
			plate.name = "Plate";
			UnityEngine.Object.DestroyImmediate(plate.GetComponent<Collider>());
			plate.transform.SetParent(moving.transform, false);
			plate.transform.localPosition = new Vector3(0f, SushiBeltLook.PlateY, 0f);
			plate.transform.localScale = new Vector3(0.34f, 0.006f, 0.34f);
			plate.GetComponent<MeshRenderer>().sharedMaterial = QolMaterials.Get("Plastic - White");
			GameObject hold = new GameObject("HoldPoint");
			hold.transform.SetParent(moving.transform, false);
			hold.transform.localPosition = new Vector3(0f, HoldHeight, 0f);
			HoldPointContainer container = _carrier.AddComponent<HoldPointContainer>();
			container.HoldPoint = hold.transform;
			SushiCarrierMotion motion = _carrier.AddComponent<SushiCarrierMotion>();
			motion.Moving = moving.transform;
		}
		catch (Exception ex)
		{
			Problem = "carrier prefab: " + ex.Message;
			Debug.LogError(SushiModule.LogPrefix + "carrier prefab failed: " + ex);
		}
		return _carrier;
	}

	public static List<(Locale, ApplianceInfo)> ConsoleInfo()
	{
		List<(Locale, ApplianceInfo)> list = new List<(Locale, ApplianceInfo)>();
		foreach ((Locale locale, QolLang lang) in Languages)
		{
			List<Appliance.Section> sections = new List<Appliance.Section>
			{
				new Appliance.Section { Title = QolText.T("sushi.console.edit", lang), Description = QolText.T("sushi.console.editInfo", lang) },
				new Appliance.Section { Title = QolText.T("sushi.console.take", lang), Description = QolText.T("sushi.console.takeInfo", lang) }
			};
			list.Add((locale, LocalisationUtils.CreateApplianceInfo(QolText.T("sushi.console.name", lang), QolText.T("sushi.console.desc", lang), sections, new List<string>())));
		}
		return list;
	}

	public static List<(Locale, ApplianceInfo)> Info(string nameKey, string descKey)
	{
		List<(Locale, ApplianceInfo)> list = new List<(Locale, ApplianceInfo)>();
		foreach ((Locale locale, QolLang lang) in Languages)
		{
			list.Add((locale, LocalisationUtils.CreateApplianceInfo(QolText.T(nameKey, lang), QolText.T(descKey, lang), new List<Appliance.Section>(), new List<string>())));
		}
		return list;
	}

	/// <summary>The 4 QoL languages (user U3: no Italian).</summary>
	private static readonly (Locale, QolLang)[] Languages =
	{
		(Locale.English, QolLang.En),
		(Locale.ChineseSimplified, QolLang.ZhHans),
		(Locale.ChineseTraditional, QolLang.ZhHant),
		(Locale.German, QolLang.De)
	};
}
