using HarmonyLib;
using UnityEngine.EventSystems;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(StandaloneInputModule), "SendSubmitEventToSelectedObject")]
public static class DoNotSubmitBuilderFromGamepad
{
	public static bool Prefix(StandaloneInputModule __instance, ref bool __result)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		EventSystem component = __instance.GetComponent<EventSystem>();
		if (component != null && EditHud.OwnsSelection(component.currentSelectedGameObject))
		{
			__result = false;
			return false;
		}
		return true;
	}
}
