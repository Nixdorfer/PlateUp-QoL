using HarmonyLib;
using Kitchen;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(MainMenuView), "Update")]
public static class MenuUITick
{
	public static void Postfix()
	{
		BuilderPanel.Tick();
	}
}
