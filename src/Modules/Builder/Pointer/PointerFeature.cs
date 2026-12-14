using System;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Builder.CameraControl;
using UnityEngine;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// Entry point of the pointer / reach / walk-through / camera features (formerly planned as the
/// separate "WatchPointer" mod). Called once from BuilderModule.PostActivate. Every patch is applied on its
/// own, so a game update that breaks one target only disables that feature.
/// Integration with the layout editor: pointer facing / targeting are off while
/// <see cref="EditMode.IsActive"/>; the camera ignores the wheel and X while
/// <see cref="EditMode.CapturesMouse"/> and returns to the building framing during edit mode;
/// pointer state travels on the shared <see cref="NetChannel"/>.
/// </summary>
public static class PointerFeature
{
	public const string HarmonyId = "nixdorfer.plateup.qol.builder.pointer";

	private static bool Initialized;

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		Harmony harmony = new Harmony(HarmonyId);
		Patch(harmony, "PlayerView.Update", () => AccessTools.Method(typeof(PlayerView), "Update"), postfix: Method(typeof(LocalPlayers), nameof(LocalPlayers.Postfix)));
		Patch(harmony, "PlayerWalkingComponent.UpdateMovement", () => AccessTools.Method(typeof(PlayerWalkingComponent), nameof(PlayerWalkingComponent.UpdateMovement)), prefix: Method(typeof(FacingPatch), nameof(FacingPatch.Prefix)));
		Patch(harmony, "AttemptInteraction.OnUpdate", () => AccessTools.Method(typeof(AttemptInteraction), "OnUpdate"), prefix: Method(typeof(PointerFeature), nameof(AttemptInteractionPrefix)), postfix: Method(typeof(PointerFeature), nameof(AttemptInteractionPostfix)));
		Patch(harmony, "TileManager.CanReach", () => AccessTools.DeclaredMethod(typeof(TileManager), nameof(TileManager.CanReach), new Type[3] { typeof(IntVector3), typeof(IntVector3), typeof(bool) }), prefix: Method(typeof(PointerReach), nameof(PointerReach.CanReachPrefix)));
		foreach ((string type, string method) in new (string, string)[4]
		{
			("Kitchen.PickUpAndDropAppliance", "PerformDrop"),
			("Kitchen.PickUpAndDropAppliance", "PerformPickUp"),
			("Kitchen.PickUpAppliance", "PerformPickUp"),
			("Kitchen.ManageApplianceGhosts", "OnUpdate")
		})
		{
			Patch(harmony, type + "." + method, delegate
			{
				Type t = AccessTools.TypeByName(type);
				return t != null ? AccessTools.DeclaredMethod(t, method) : null;
			}, prefix: Method(typeof(PointerReach), nameof(PointerReach.ScopePrefix)), finalizer: Method(typeof(PointerReach), nameof(PointerReach.ScopeFinalizer)));
		}
		PointerNet.RegisterHandler();
		ItemSwap.ItemSwapSettings.RegisterHandler();
		Crane.CraneAutoPref.RegisterHandler();
		LocalPointer.Create();
		UiBlockers.Extra.Add(() => EditMode.CapturesMouse);
		// Ping route (WP10): handlers may ask whether the L key was aimed with the pointer; no module window while F8 is open.
		global::PlateUpQoL.Core.Interact.QolPingRouter.ViaPointer = PointerInteractionSystem.PingViaPointer;
		global::PlateUpQoL.Core.Interact.QolPingRouter.RemoteUsesGamepad = global::PlateUpQoL.Builder.Crane.CraneHost.RemoteUsesGamepad;
		global::PlateUpQoL.Core.Interact.QolPingRouter.AddClientBlocker(PingBlockedByEditor);
		Debug.Log("[FreeBuild] Pointer facing, reach, walk-through and camera features loaded.");
	}

	/// <summary>No ping window while the F8 layout editor is open on this machine.</summary>
	public static bool PingBlockedByEditor()
	{
		return EditMode.IsActive;
	}

	public static void AttemptInteractionPrefix(AttemptInteraction __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		PointerInteractionSystem.BeforeAttemptInteraction(__instance);
	}

	public static void AttemptInteractionPostfix(AttemptInteraction __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		PointerInteractionSystem.AfterAttemptInteraction(__instance);
	}

	private static HarmonyMethod Method(Type type, string name)
	{
		return new HarmonyMethod(AccessTools.Method(type, name));
	}

	private static void Patch(Harmony harmony, string label, Func<MethodBase> target, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
	{
		// Resolve inside a try: an ambiguous or renamed target after a game update only disables this feature.
		MethodBase original = null;
		try
		{
			original = target();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Pointer: could not resolve " + label + ": " + ex.Message);
			return;
		}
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
