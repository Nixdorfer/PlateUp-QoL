using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Entities;

namespace PlateUpQoL.Cards;

[UpdateInGroup(typeof(ChangeModeGroup))]
[UpdateBefore(typeof(CreateCardSetsFromSetting))]
internal class CardsManagerStartingCardController : GameSystemBase, IModSystem
{
	public class StartingUnlockData
	{
		public RestaurantSetting RestaurantSetting;

		public Unlock StartingUnlock;
	}

	public static StartingUnlockData Output;

	protected override void Initialise()
	{
		base.Initialise();
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (!Has<CreateCardSetsFromSetting.CHasCreated>() && RequireEntity<SLayout>(out var comp) && Require<CSetting>(comp, out CSetting comp2) && GameData.Main.TryGet<RestaurantSetting>(comp2.RestaurantSetting, out var output))
		{
			if (GameData.Main.TryGet<RestaurantSetting>(comp2.RestaurantSetting, out var _))
			{
				Output = new StartingUnlockData
				{
					RestaurantSetting = output,
					StartingUnlock = output.StartingUnlock
				};
			}
		}
		else
		{
			Output = null;
		}
	}
}
