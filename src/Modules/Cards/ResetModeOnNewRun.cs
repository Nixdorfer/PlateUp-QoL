using Kitchen;

namespace KitchenCardsManager;

internal class ResetModeOnNewRun : RestaurantInitialisationSystem
{
	protected override void OnUpdate()
	{
		if (Main.PrefManager.Get<int>("ResetMode") == 1)
		{
			Main.LogInfo("ResetModeOnNewRun Enabled");
			Main.ResetModeToVanilla();
		}
	}
}
