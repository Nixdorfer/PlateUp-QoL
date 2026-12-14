using Kitchen;

namespace KitchenCardsManager;

internal class ResetModeOnFranchiseEnter : FranchiseFirstFrameSystem
{
	protected override void OnUpdate()
	{
		Main.LogInfo("ResetModeOnFranchiseEnter Enabled");
		if (Main.PrefManager.Get<int>("ResetMode") == 2)
		{
			Main.ResetModeToVanilla();
		}
	}
}
