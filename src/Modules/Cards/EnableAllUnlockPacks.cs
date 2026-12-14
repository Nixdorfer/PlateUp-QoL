using Kitchen;
using PlateUpQoL.Cards.Customs;
using PlateUpQoL.Cards.Helpers;
using KitchenData;
using KitchenMods;
using KitchenLib.Utils;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Cards;

[UpdateBefore(typeof(EndOfDayProgressionGroup))]
internal class EnableAllUnlockPacks : RestaurantSystem, IModSystem
{
	private bool? prevWhiteListMode;

	private EntityQuery UnlockPacks;

	protected override void Initialise()
	{
		base.Initialise();
		UnlockPacks = GetEntityQuery(typeof(CUnlockPack));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		RepairDuplicateUnlockPacks();
		if (!CardsModule.WhitelistModeEnabled)
		{
			if (RequireEntity<SLayout>(out var comp) && Require<CSetting>(comp, out CSetting comp2) && GameData.Main.TryGet<RestaurantSetting>(comp2.RestaurantSetting, out var output) && RequireEntity<CreateCardSetsFromSetting.SSettingUnlockPack>(out var comp3))
			{
				if (output.UnlockPack == null)
				{
					Set(comp3, new CUnlockPack
					{
						ActiveUnlockPack = AssetReference.DefaultUnlockPack
					});
					base.EntityManager.RemoveComponent<CreateCardSetsFromSetting.SSettingUnlockPack>(comp3);
				}
				else
				{
					Set(comp3, new CUnlockPack
					{
						ActiveUnlockPack = output.UnlockPack.ID
					});
				}
			}
		}
		else if (GetOrDefault<SDay>().Day > 0 && Has<CreateCardSetsFromSetting.CHasCreated>())
		{
			if (!TurboModeResolver.TryGetSettingId(out var id))
			{
				RestoreOriginalPack();
				return;
			}
			if (!RequireEntity<SKitchenLayout>(out var comp4) || !Require<CSetting>(comp4, out CSetting comp5))
			{
				return;
			}
			if (!RequireEntity<CreateCardSetsFromSetting.SSettingUnlockPack>(out var comp6))
			{
				if (RequireEntity<CUnlockPack>(out comp6))
				{
					Set<CreateCardSetsFromSetting.SSettingUnlockPack>(comp6);
					CardsModule.LogInfo("Reusing existing unlock pack for Whitelist mode.");
				}
				else
				{
					comp6 = base.EntityManager.CreateEntity(typeof(CreateCardSetsFromSetting.SSettingUnlockPack), typeof(CUnlockPack));
				}
			}
			if (comp5.RestaurantSetting == id)
			{
				Set(comp6, new CUnlockPack
				{
					ActiveUnlockPack = GDOUtils.GetCustomGameDataObject<CardsManagerTurboCompositeUnlockPack>().ID
				});
			}
			else
			{
				Set(comp6, new CUnlockPack
				{
					ActiveUnlockPack = GDOUtils.GetCustomGameDataObject<CardsManagerCompositeUnlockPack>().ID
				});
			}
		}
		if (!prevWhiteListMode.HasValue || CardsModule.WhitelistModeEnabled != prevWhiteListMode)
		{
			string text = (CardsModule.WhitelistModeEnabled ? "Enabled" : "Disabled");
			CardsModule.LogInfo("Whitelist Mode " + text);
			int activeUnlockPack = GetOrDefault<CUnlockPack>().ActiveUnlockPack;
			if (activeUnlockPack != 0)
			{
				string text2 = activeUnlockPack + ((activeUnlockPack == GDOUtils.GetCustomGameDataObject<CardsManagerCompositeUnlockPack>().ID) ? " (CardsManagerCompositeUnlockPack)" : "");
				CardsModule.LogInfo("activeUnlockPack = " + text2);
			}
			else
			{
				CardsModule.LogInfo("No Unlock Pack for this Setting");
			}
			prevWhiteListMode = CardsModule.WhitelistModeEnabled;
		}
	}

	private void RestoreOriginalPack()
	{
		if (RequireEntity<SLayout>(out var comp) && Require<CSetting>(comp, out CSetting comp2) && GameData.Main.TryGet<RestaurantSetting>(comp2.RestaurantSetting, out var output) && RequireEntity<CUnlockPack>(out var comp3) && Require<CUnlockPack>(comp3, out CUnlockPack comp4))
		{
			int iD = GDOUtils.GetCustomGameDataObject<CardsManagerCompositeUnlockPack>().ID;
			int iD2 = GDOUtils.GetCustomGameDataObject<CardsManagerTurboCompositeUnlockPack>().ID;
			if (comp4.ActiveUnlockPack == iD || comp4.ActiveUnlockPack == iD2)
			{
				comp4.ActiveUnlockPack = ((output.UnlockPack == null) ? AssetReference.DefaultUnlockPack : output.UnlockPack.ID);
				Set(comp3, comp4);
			}
		}
	}

	private void RepairDuplicateUnlockPacks()
	{
		int num = UnlockPacks.CalculateEntityCount();
		if (num <= 1)
		{
			return;
		}
		using NativeArray<Entity> nativeArray = UnlockPacks.ToEntityArray(Allocator.Temp);
		int num2 = 0;
		for (int i = 1; i < nativeArray.Length; i++)
		{
			bool flag = base.EntityManager.HasComponent<FindBonusUnlocks.SIsShowing>(nativeArray[i]);
			bool flag2 = base.EntityManager.HasComponent<FindBonusUnlocks.SIsShowing>(nativeArray[num2]);
			if ((flag && !flag2) || (flag == flag2 && nativeArray[i].Index < nativeArray[num2].Index))
			{
				num2 = i;
			}
		}
		for (int j = 0; j < nativeArray.Length; j++)
		{
			if (j != num2)
			{
				base.EntityManager.DestroyEntity(nativeArray[j]);
			}
		}
		CardsModule.LogWarning($"Repaired {num} CUnlockPack entities; removed {num - 1} duplicate(s).");
	}
}
