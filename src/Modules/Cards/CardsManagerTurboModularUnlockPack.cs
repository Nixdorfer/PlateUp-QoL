using System.Collections.Generic;
using KitchenData;
using KitchenLib.Customs;

namespace PlateUpQoL.Cards;

internal class CardsManagerTurboModularUnlockPack : CustomModularUnlockPack
{
	public override string UniqueNameID => "IcedMilo.PlateUp.CardsManager:CardsManagerTurboModularUnlockPack";

	/// <summary>Keeps the Cards Manager (com.icedmilo.cardmanagerfix) id: whitelist saves store it in CUnlockPack.ActiveUnlockPack.</summary>
	public override int ID => KitchenLib.Utils.StringUtils.GetInt32HashCode("com.icedmilo.cardmanagerfix:" + UniqueNameID);

	public override List<IUnlockSet> Sets => new List<IUnlockSet>
	{
		new UnlockSetAutomatic()
	};

	public override List<IUnlockFilter> Filter => new List<IUnlockFilter>
	{
		new FilterBasic
		{
			IgnoreUnlockability = false,
			IgnoreFranchiseTier = false,
			IgnoreDuplicateFilter = false,
			IgnoreRequirements = false,
			AllowBaseDishes = true
		},
		new FilterByType
		{
			AllowIfOnList = false,
			Types = new List<CardType>
			{
				CardType.FranchiseTier,
				CardType.ThemeUnlock
			}
		}
	};

	public override List<IUnlockSorter> Sorters => new List<IUnlockSorter>
	{
		new UnlockSorterShuffle(),
		new UnlockSorterPriority
		{
			PriorityProbability = 0.5f,
			PrioritiseRequirements = true,
			Groups = new List<UnlockGroup>(),
			DishTypes = new List<DishType>
			{
				DishType.Main,
				DishType.Extra
			}
		}
	};

	public override List<ConditionalOptions> ConditionalOptions => new List<ConditionalOptions>
	{
		new ConditionalOptions
		{
			Selector = new UnlockSelectorOtherPlusGroupChoice
			{
				Group = UnlockGroup.Dish
			},
			Condition = new UnlockConditionRegular
			{
				DayInterval = 1,
				DayOffset = 0,
				DayMin = 1,
				DayMax = -1,
				TierRequired = -1
			}
		}
	};
}
