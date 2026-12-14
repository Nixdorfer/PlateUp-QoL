using HarmonyLib;
using Kitchen;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(PlayerView), "Update")]
public static class PlayerUITick
{
	public static void Postfix()
	{
		EditMode.Tick();
	}
}
