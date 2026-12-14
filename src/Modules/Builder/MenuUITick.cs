using HarmonyLib;
using Kitchen;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(MainMenuView), "Update")]
public static class MenuUITick
{
	public static void Postfix()
	{
		EditMode.Tick();
	}
}
