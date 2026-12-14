using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using PlateUpQoL.Core.Models;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.Gdo;

/// <summary>
/// QoL-assembly property of the self-test probe appliance: stands for a custom GDO's own component (CTakeoutShelf, ...), which
/// must never reach a save. Exists in game data only in a <c>--qol-gdo-selftest</c> launch.
/// </summary>
public struct CQolGdoProbe : IApplianceProperty, IAttachableProperty, IComponentData
{
	public int Marker;
}

/// <summary>
/// Self-test-only custom appliance (registered only with <c>--qol-gdo-selftest</c>): a Countertop clone
/// (<see cref="QolPrefabKit.CloneVanilla" /> while KitchenLib builds game data) with the asymmetric axis probe model on top,
/// saved as a vanilla Countertop by <see cref="QolGdoSaveSwap" />.
/// </summary>
internal sealed class QolGdoProbeAppliance : CustomAppliance
{
	internal const int Countertop = -1248669347;

	internal const int DefaultMarker = 7;

	private static GameObject _prefab;

	public override string UniqueNameID => "QolGdoSwapProbe";

	public override GameObject Prefab
	{
		get
		{
			if (_prefab == null)
			{
				_prefab = QolPrefabKit.CloneVanilla(Countertop, "QoL GDO probe");
				if (_prefab != null)
				{
					QolPrefabKit.Attach(_prefab, QolModelPreviewNames.AxisProbe, new Vector3(0f, 0.9f, 0f), 0f, "qol-axis-probe");
				}
			}
			return _prefab;
		}
	}

	public override List<IApplianceProperty> Properties => new List<IApplianceProperty>
	{
		new CItemHolder(),
		new CQolGdoProbe { Marker = DefaultMarker }
	};

	public override bool IsPurchasable => false;

	public override PriceTier PriceTier => PriceTier.Free;

	[System.Obsolete("KitchenLib legacy name (the probe exists only in a self-test launch)")]
	public override string Name => "QoL GDO probe";

	[System.Obsolete("KitchenLib legacy description")]
	public override string Description => "Self-test appliance (QoL save swap)";
}

/// <summary>Resource names shared by the self-test and the probe.</summary>
internal static class QolModelPreviewNames
{
	/// <summary>The asymmetric axis probe (models/tools/fixtures/axis_probe.obj, embedded as a fixture).</summary>
	public const string AxisProbe = "Fixtures.axis_probe";
}
