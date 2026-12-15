using System;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Core;
using UnityEngine;

namespace PlateUpQoL.Conveyors.Ecs;

/// <summary>
/// Clearing a smart filter (design §2 B1 "必修 bug", conveyors.md §1.4 #2): vanilla <c>ConveyItemsView.UpdateData</c> shows a new
/// filter with <c>SetPrefab(GameData.Main.GetPrefab(SmartFilter))</c>, and <c>GetPrefab(0)</c> throws (vanilla never sets the filter
/// back to 0). When the filter goes to 0, this prefix swaps the shown item for an empty placeholder (same transform, same active
/// state, so a later filter is placed where vanilla places it) and tells the view it already shows "nothing", so the vanilla body
/// skips SetPrefab. Every player runs it (the views are local).
/// </summary>
[HarmonyPatch(typeof(ConveyItemsView), "UpdateData")]
public static class ConveyItemsViewClearPatch
{
	private static readonly AccessTools.FieldRef<ConveyItemsView, ConveyItemsView.ViewData> DataRef = AccessTools.FieldRefAccess<ConveyItemsView, ConveyItemsView.ViewData>("Data");

	private static readonly AccessTools.FieldRef<ConveyItemsView, GameObject> TypeContainerRef = AccessTools.FieldRefAccess<ConveyItemsView, GameObject>("TypeContainer");

	/// <summary>Clears handled (self-test).</summary>
	public static int Cleared;

	private static bool _logged;

	[QolGateExempt("crash fix, not a feature: vanilla throws on a filter of 0, which only QoL's clear produces; a conveyor cleared while the module was on must not crash every view after the module is switched off")]
	public static void Prefix(ConveyItemsView __instance, ConveyItemsView.ViewData view_data)
	{
		try
		{
			if (view_data.SmartFilter != 0)
			{
				return;
			}
			ref ConveyItemsView.ViewData data = ref DataRef(__instance);
			if (data.SmartFilter == 0)
			{
				return;
			}
			GameObject old = TypeContainerRef(__instance);
			if (old != null)
			{
				GameObject empty = new GameObject("TypeContainer");
				empty.transform.SetParent(old.transform.parent, worldPositionStays: false);
				empty.transform.position = old.transform.position;
				empty.transform.rotation = old.transform.rotation;
				empty.transform.localScale = old.transform.localScale;
				empty.SetActive(old.activeSelf);
				TypeContainerRef(__instance) = empty;
				UnityEngine.Object.Destroy(old);
			}
			// The vanilla body compares the old data with the new one: make them equal, so SetPrefab(GetPrefab(0)) never runs.
			data.SmartFilter = 0;
			data.SmartFilterComponents = view_data.SmartFilterComponents;
			Cleared++;
		}
		catch (Exception ex)
		{
			if (!_logged)
			{
				_logged = true;
				ConveyorsModule.Warn("filter clear view fix failed: " + ex);
			}
		}
	}
}
