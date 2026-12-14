using Kitchen;
using KitchenMods;

namespace PlateUpQoL.Cards;

internal class ResetModeOnNewRun : RestaurantInitialisationSystem, IModSystem
{
	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (CardsModule.PrefManager.Get<int>("ResetMode") == 1)
		{
			CardsModule.LogInfo("ResetModeOnNewRun Enabled");
			CardsModule.ResetModeToVanilla();
		}
	}
}
