using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(RouterManager), "SetupRouters")]
public static class RolePatch
{
	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: records host/guest role at router setup (needed if the module is switched on later in the session).")]
	public static void Prefix(INetworkTarget __0)
	{
		NetworkRole.Known = true;
		NetworkRole.IsHost = __0?.IsHostMode ?? false;
		Debug.Log("[FreeBuild] Network role: " + (NetworkRole.IsHost ? "host" : "guest"));
	}
}
