using System.Reflection;
using PlateUpQoL.Picker.Net;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace PlateUpQoL.Picker;

[HarmonyPatch(typeof(PlayerView), "Update")]
internal class PlayerUpdatePatch
{
	// Field references instead of FieldInfo.GetValue: reading them every frame then allocates nothing (no boxing).
	private static readonly AccessTools.FieldRef<PlayerView, bool> _isMyPlayer = TryFieldRef<bool>("IsMyPlayer");

	private static readonly AccessTools.FieldRef<PlayerView, PlayerView.ViewData> _data = TryFieldRef<PlayerView.ViewData>("Data");

	private static AccessTools.FieldRef<PlayerView, T> TryFieldRef<T>(string name)
	{
		try
		{
			return AccessTools.FieldRefAccess<PlayerView, T>(name);
		}
		catch (System.Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] PlayerView." + name + " not found: " + ex.Message);
			return null;
		}
	}

	public static Vector3 LocalPlayerPosition { get; private set; }

	/// <summary>CPlayer.ID of the local player (sent with requests, so the host spawns at the right player).</summary>
	public static int LocalPlayerId { get; private set; }

	/// <summary>True once a local player has been seen (the picker can spawn).</summary>
	public static bool HasLocalPlayer { get; private set; }

	private static bool IsMyPlayer(PlayerView view)
	{
		return _isMyPlayer != null && _isMyPlayer(view);
	}

	/// <summary>Deleter key pressed this frame and not typed into a focused text field.</summary>
	private static bool DeleterKey(global::PlateUpQoL.Core.Input.QolAction action)
	{
		KeyCode code = global::PlateUpQoL.Core.Input.QolKeys.CodeOf(action);
		return code != KeyCode.None && global::PlateUpQoL.Core.Input.QolKeys.KeyDown(code) && !global::PlateUpQoL.Core.Input.QolKeys.TextBlocks(code);
	}

	[HarmonyPrefix]
	public static void Prefix(PlayerView __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (!IsMyPlayer(__instance))
		{
			return;
		}
		LocalPlayerPosition = __instance.transform.position;
		HasLocalPlayer = true;
		if (_data != null)
		{
			LocalPlayerId = _data(__instance).PlayerID;
		}

		ApplianceGUI.EnsureInstance();
		FreeBuy.FreeBuyWindow.EnsureInstance();
		if (!NativeMenu.IsBuilt)
		{
			NativeMenu.Build();
		}
		// QoL windows too (F1 settings, F5 desks): Home / Delete typed into their text fields or pressed while they
		// are open must never move the trash zone or clear it.
		if (InputBlocker.IsBlocking || global::PlateUpQoL.Core.UI.QolInputBlocker.IsBlocking)
		{
			return;
		}
		if (DeleterKey(global::PlateUpQoL.Core.Input.QolAction.DeleterZone))
		{
			if (!NativeMenu.IsDeleterEnabled)
			{
				Debug.Log("[Dory's Appliance Picker] Appliance Deleter is off: enable it in F1 → Appliances → Deleter.");
			}
			else
			{
				TrashZone.SetAtPosition(__instance.transform.position);
			}
		}
		if (!DeleterKey(global::PlateUpQoL.Core.Input.QolAction.DeleterDelete))
		{
			return;
		}
		if (!NativeMenu.IsDeleterEnabled)
		{
			Debug.Log("[Dory's Appliance Picker] Appliance Deleter is off: enable it in F1 → Appliances → Deleter.");
		}
		else if (!TrashZone.IsSet)
		{
			Debug.Log("[Dory's Appliance Picker] Trash zone isn't set yet — press Home while standing at the corner you want first.");
		}
		else if (PickerNet.IsClient)
		{
			if (SpawnService.RequestTrash(TrashZone.Corner, TrashZone.Size, NativeMenu.IsRefundEnabled) == SpawnService.Outcome.NoChannel)
			{
				Debug.Log("[Dory's Appliance Picker] The host doesn't run the same version of this mod, so the trash zone can't be cleared.");
			}
		}
		else
		{
			TrashZone.DeleteRequested = true;
		}
	}
}
