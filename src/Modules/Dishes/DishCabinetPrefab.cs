using System;
using System.Collections.Generic;
using Kitchen;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Dishes.Logic;
using UnityEngine;

namespace PlateUpQoL.Dishes;

/// <summary>
/// Prefab of the Dish Cabinet (design §2.K.3 "Prefab"): a copy of the vanilla Dish Washer prefab (keeps ApplianceView, colliders,
/// outline / highlight and the process sound), its renderers hidden, the astra model <c>dish_cabinet</c> attached, and the vanilla
/// <see cref="LimitedItemSourceView"/> given 8 plate slots at the model's <c>plate0..7</c> anchors (private <c>Items</c> list,
/// written by reflection). The model's door is its +Z face; it is turned 180° so the door faces the appliance's local -Z, the side
/// a vanilla appliance shows the camera (counter drawers, the Dish Washer door).
/// Without the model (not built yet / missing): the vanilla Dish Washer look with its own 4 slots (shows at most 4 plates).
/// </summary>
public static class DishCabinetPrefab
{
	public const string Model = "dish_cabinet";

	/// <summary>Yaw of the model under the prefab root (door to local -Z).</summary>
	public const float ModelYaw = 180f;

	/// <summary>Plates stand in the racks leaning back: rotation about the anchor's X axis (degrees).</summary>
	public const float PlateTiltX = 75f;

	/// <summary>Plate scale in the racks (a vanilla plate is ~0.4 wide, the cabinet inside 0.84).</summary>
	public const float PlateScale = 0.75f;

	private static GameObject _prefab;

	/// <summary>Build diagnostics (self-test / log): model attached, slots in the view, renderers hidden.</summary>
	public static bool ModelAttached { get; private set; }

	public static int Slots { get; private set; }

	public static int HiddenRenderers { get; private set; }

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
		GameObject prefab = QolPrefabKit.CloneVanilla(DishCabinetGdo.DishWasherId, "Dish Cabinet (QoL)");
		if (prefab == null)
		{
			Problem = "no Dish Washer prefab";
			Debug.LogWarning(DishesModule.LogPrefix + "Dish Washer prefab missing: cabinet has an empty prefab");
			return QolPrefabKit.NewPrefab("Dish Cabinet (QoL, empty)");
		}
		try
		{
			LimitedItemSourceView view = prefab.GetComponentInChildren<LimitedItemSourceView>(true);
			List<GameObject> items = null;
			if (view == null || !QolPrefabKit.TryGetPrivate(view, "Items", out items) || items == null || items.Count == 0)
			{
				Problem = "no LimitedItemSourceView.Items in the Dish Washer prefab";
				Debug.LogWarning(DishesModule.LogPrefix + Problem + ": plates are not shown");
			}
			Slots = items?.Count ?? 0;
			QolModel model = QolObjLoader.Exists(Model) ? QolObjLoader.Load(Model) : null;
			if (model == null || !HasPlateAnchors(model))
			{
				Problem += (Problem.Length > 0 ? "; " : "") + "model " + Model + (model == null ? " missing" : " lacks plate0..7") + ": vanilla Dish Washer look";
				Debug.LogWarning(DishesModule.LogPrefix + Problem);
				return prefab;
			}
			HiddenRenderers = QolPrefabKit.HideRenderers(prefab);
			GameObject shown = QolPrefabKit.Attach(prefab, Model, Vector3.zero, ModelYaw, Model);
			ModelAttached = shown != null;
			if (!ModelAttached || view == null || items == null || items.Count == 0)
			{
				return prefab;
			}
			List<GameObject> slots = new List<GameObject>();
			for (int i = 0; i < DishCabinetRules.Capacity; i++)
			{
				Transform anchor = shown.transform.Find("plate" + i);
				GameObject slot = new GameObject("plate slot " + i);
				slot.transform.SetParent(anchor != null ? anchor : shown.transform, false);
				slot.transform.localPosition = Vector3.zero;
				slot.transform.localRotation = Quaternion.Euler(PlateTiltX, 0f, 0f);
				slot.transform.localScale = Vector3.one * PlateScale;
				slot.SetActive(false);
				slots.Add(slot);
			}
			if (!QolPrefabKit.SetPrivate(view, "Items", slots))
			{
				Problem = "could not write LimitedItemSourceView.Items: vanilla 4 slots";
				Debug.LogWarning(DishesModule.LogPrefix + Problem);
				foreach (GameObject s in slots)
				{
					UnityEngine.Object.DestroyImmediate(s);
				}
				return prefab;
			}
			// The vanilla placeholders are no longer referenced by the view: drop them (and their hidden plate meshes).
			foreach (GameObject old in items)
			{
				if (old != null)
				{
					UnityEngine.Object.DestroyImmediate(old);
				}
			}
			Slots = slots.Count;
		}
		catch (Exception ex)
		{
			Problem = "prefab build failed: " + ex.Message;
			Debug.LogError(DishesModule.LogPrefix + "prefab build failed: " + ex);
		}
		return prefab;
	}

	private static bool HasPlateAnchors(QolModel model)
	{
		for (int i = 0; i < DishCabinetRules.Capacity; i++)
		{
			if (!model.HasAnchor("plate" + i))
			{
				return false;
			}
		}
		return true;
	}
}
