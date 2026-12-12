using HarmonyLib;
using UnityEngine.EventSystems;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(StandaloneInputModule), "SendSubmitEventToSelectedObject")]
public static class DoNotSubmitBuilderFromGamepad
{
	public static bool Prefix(StandaloneInputModule __instance, ref bool __result)
	{
		EventSystem component = __instance.GetComponent<EventSystem>();
		if (component != null && BuilderPanel.OwnsSelection(component.currentSelectedGameObject))
		{
			__result = false;
			return false;
		}
		return true;
	}
}
