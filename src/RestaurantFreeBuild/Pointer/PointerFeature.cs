using System;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace RestaurantFreeBuild.Pointer;

/// <summary>
/// Entry point of the pointer / reach / walk-through / camera features (formerly planned as the
/// separate "WatchPointer" mod). Called once from Main.PostActivate. Every patch is applied on its
/// own, so a game update that breaks one target only disables that feature.
/// </summary>
public static class PointerFeature
{
	public const string HarmonyId = "local.restaurant.freebuild.pointer";

	private static bool Initialized;

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		Harmony harmony = new Harmony(HarmonyId);
		Patch(harmony, "PlayerView.Update", AccessTools.Method(typeof(PlayerView), "Update"), postfix: Method(typeof(LocalPlayers), nameof(LocalPlayers.Postfix)));
		Patch(harmony, "PlayerWalkingComponent.UpdateMovement", AccessTools.Method(typeof(PlayerWalkingComponent), nameof(PlayerWalkingComponent.UpdateMovement)), prefix: Method(typeof(FacingPatch), nameof(FacingPatch.Prefix)));
		Patch(harmony, "LocalViewRouter.GetPrefab", AccessTools.Method(typeof(LocalViewRouter), "GetPrefab"), prefix: Method(typeof(PointerChannelPrefabPatch), nameof(PointerChannelPrefabPatch.Prefix)));
		Patch(harmony, "AttemptInteraction.OnUpdate", AccessTools.Method(typeof(AttemptInteraction), "OnUpdate"), postfix: Method(typeof(PointerFeature), nameof(AttemptInteractionPostfix)));
		Patch(harmony, "TileManager.CanReach", AccessTools.Method(typeof(TileManager), nameof(TileManager.CanReach)), prefix: Method(typeof(PointerReach), nameof(PointerReach.CanReachPrefix)));
		foreach ((string type, string method) in new (string, string)[4]
		{
			("Kitchen.PickUpAndDropAppliance", "PerformDrop"),
			("Kitchen.PickUpAndDropAppliance", "PerformPickUp"),
			("Kitchen.PickUpAppliance", "PerformPickUp"),
			("Kitchen.ManageApplianceGhosts", "OnUpdate")
		})
		{
			Type t = AccessTools.TypeByName(type);
			MethodBase original = t != null ? AccessTools.DeclaredMethod(t, method) : null;
			Patch(harmony, type + "." + method, original, prefix: Method(typeof(PointerReach), nameof(PointerReach.ScopePrefix)), finalizer: Method(typeof(PointerReach), nameof(PointerReach.ScopeFinalizer)));
		}
		LocalPointer.Create();
		PointerSelfTest.StartIfRequested();
		Debug.Log("[FreeBuild] Pointer facing, reach, walk-through and camera features loaded.");
	}

	public static void AttemptInteractionPostfix(AttemptInteraction __instance)
	{
		PointerInteractionSystem.AfterAttemptInteraction(__instance);
	}

	private static HarmonyMethod Method(Type type, string name)
	{
		return new HarmonyMethod(AccessTools.Method(type, name));
	}

	private static void Patch(Harmony harmony, string label, MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
	{
		if (original == null)
		{
			Debug.LogWarning("[FreeBuild] Pointer: patch target not found: " + label);
			return;
		}
		try
		{
			harmony.Patch(original, prefix: prefix, postfix: postfix, finalizer: finalizer);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Pointer: could not patch " + label + ": " + ex.Message);
		}
	}
}
