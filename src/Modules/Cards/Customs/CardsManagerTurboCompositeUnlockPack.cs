using System.Collections.Generic;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;

namespace PlateUpQoL.Cards.Customs;

internal class CardsManagerTurboCompositeUnlockPack : CustomCompositeUnlockPack
{
	protected const int FRANCHISE_CARDS_PACK_ID = 1355831133;

	protected const int THEME_CARDS_PACK_ID = 786043106;

	public override string UniqueNameID => "IcedMilo.PlateUp.CardsManager:CardsManagerTurboCompositeUnlockPack";

	/// <summary>Keeps the Cards Manager (com.icedmilo.cardmanagerfix) id: whitelist saves store it in CUnlockPack.ActiveUnlockPack.</summary>
	public override int ID => KitchenLib.Utils.StringUtils.GetInt32HashCode("com.icedmilo.cardmanagerfix:" + UniqueNameID);

	public override List<UnlockPack> Packs => new List<UnlockPack>
	{
		(ModularUnlockPack)GDOUtils.GetExistingGDO(1355831133),
		(ModularUnlockPack)GDOUtils.GetExistingGDO(786043106),
		(ModularUnlockPack)GDOUtils.GetCustomGameDataObject<CardsManagerTurboModularUnlockPack>().GameDataObject
	};

	public override void OnRegister(CompositeUnlockPack gameDataObject)
	{
		CardsModule.LogInfo("Registered: " + UniqueNameID);
	}
}
