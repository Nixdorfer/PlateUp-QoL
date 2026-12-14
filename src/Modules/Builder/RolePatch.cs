using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(RouterManager), "SetupRouters")]
public static class RolePatch
{
	public static void Prefix(INetworkTarget __0)
	{
		NetworkRole.Known = true;
		NetworkRole.IsHost = __0?.IsHostMode ?? false;
		Debug.Log("[FreeBuild] Network role: " + (NetworkRole.IsHost ? "host" : "guest"));
	}
}
