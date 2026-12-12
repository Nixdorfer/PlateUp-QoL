using HarmonyLib;
using Kitchen;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(PlayerView), "Update")]
public static class PlayerUITick
{
	public static void Postfix()
	{
		BuilderPanel.Tick();
	}
}
