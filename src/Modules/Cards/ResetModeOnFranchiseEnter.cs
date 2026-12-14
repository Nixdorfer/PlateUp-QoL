using Kitchen;
using KitchenMods;

namespace PlateUpQoL.Cards;

internal class ResetModeOnFranchiseEnter : FranchiseFirstFrameSystem, IModSystem
{
	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		CardsModule.LogInfo("ResetModeOnFranchiseEnter Enabled");
		if (CardsModule.PrefManager.Get<int>("ResetMode") == 2)
		{
			CardsModule.ResetModeToVanilla();
		}
	}
}
