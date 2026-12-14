using HarmonyLib;
using Kitchen;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(MainMenuView), "Update")]
public static class MenuUITick
{
	public static void Postfix()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder)
		{
			EditMode.Exit(null);
			return;
		}
		EditMode.Tick();
	}
}
