using HarmonyLib;
using Kitchen;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(PlayerView), "Update")]
public static class PlayerUITick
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
