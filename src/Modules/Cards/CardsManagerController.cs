using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.ShopBuilder;
using PlateUpQoL.Cards.Helpers;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Cards;

public partial class CardsManagerController : GameSystemBase, IModSystem
{
	private sealed class RemovalPlan
	{
		internal readonly HashSet<Entity> Entities = new HashSet<Entity>();

		internal SKitchenParameters Parameters;

		internal SGlobalStatusList Statuses;

		internal Entity StatusEntity;

		internal bool ChangesStatuses;
	}

	protected static Queue<int> UnlocksToAdd = new Queue<int>();

	protected static Queue<int> UnlocksToRemove = new Queue<int>();

	private static readonly HashSet<int> CurrentUnlockIDsTemp = new HashSet<int>();

	private static CardsManagerController ActiveController;

	private static bool ResettingQueue;

	private static readonly HashSet<Type> SupportedEffects = new HashSet<Type>
	{
		typeof(ParameterEffect),
		typeof(StatusEffect),
		typeof(ThemeAddEffect),
		typeof(ShopEffect),
		typeof(StartBonusEffect),
		typeof(EnableGroupEffect),
		typeof(CustomerSpawnEffect),
		typeof(GlobalEffect)
	};

	private static readonly HashSet<Type> SupportedRemoveEffectTypes = new HashSet<Type>
	{
		typeof(CCabinetModifier),
		typeof(CApplianceSpeedModifier),
		typeof(CAppliesStatus),
		typeof(CTableModifier),
		typeof(CQueueModifier)
	};

	private static readonly HashSet<Type> SupportedRemoveEffectConditions = new HashSet<Type>
	{
		typeof(CEffectAlways),
		typeof(CEffectWhileBeingUsed),
		typeof(CEffectAtNight)
	};

	private readonly Dictionary<Type, EntityQuery> Queries = new Dictionary<Type, EntityQuery>();

	private readonly Dictionary<Type, NativeArray<Entity>> Snapshots = new Dictionary<Type, NativeArray<Entity>>();

	private readonly Dictionary<Type, MethodInfo> ComponentReaders = new Dictionary<Type, MethodInfo>();

	private MethodInfo EntityManagerGetComponentData;

	private Entity RestaurantEntity;

	private Entity ParametersEntity;

	private bool HasRestaurantContext;

	private int? AddingID;

	private Entity AddingEntity;

	private int MissingAddUpdates;

	internal static bool IsInKitchen => GameInfo.CurrentScene == SceneType.Kitchen;

	internal static SceneType CurrentScene => GameInfo.CurrentScene;

	internal static HashSet<int> CurrentUnlockIDs => new HashSet<int>(from card in GameInfo.AllCurrentCards ?? new List<ICard>()
		where card != null
		select card.CardID);

	internal static event Action<int, bool, string> OperationCompleted;

	/// <summary>Same as <see cref="OperationCompleted" />, with the message in both languages (for the request channel).</summary>
	internal static event Action<int, bool, string> OperationCompletedRaw;

	internal static bool TryGetCurrentUnlockIds(out HashSet<int> ids)
	{
		ids = new HashSet<int>();
		if (ResettingQueue || ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.BindRestaurantContext())
		{
			return false;
		}
		ids = ActiveController.ReadUnlockIDs(out var _);
		return true;
	}

	private HashSet<int> ReadUnlockIDs(out HashSet<int> allIDs)
	{
		HashSet<int> hashSet = new HashSet<int>();
		allIDs = new HashSet<int>();
		using NativeArray<CProgressionUnlock> nativeArray = Queries[typeof(CProgressionUnlock)].ToComponentDataArray<CProgressionUnlock>(Allocator.Temp);
		foreach (CProgressionUnlock item in nativeArray)
		{
			allIDs.Add(item.ID);
			if (item.IsActive)
			{
				hashSet.Add(item.ID);
			}
		}
		return hashSet;
	}

	protected override void Initialise()
	{
		base.Initialise();
		if (ActiveController != null && ActiveController != this)
		{
			ActiveController.ResetQueue();
		}
		ActiveController = this;
		EntityManagerGetComponentData = typeof(EntityManager).GetMethods(BindingFlags.Instance | BindingFlags.Public).Single((MethodInfo method) => method.Name == "GetComponentData" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType == typeof(Entity));
		RegisterQuery<CProgressionUnlock>();
		RegisterQuery<CMenuItem>();
		RegisterQuery<CAvailableIngredient>();
		RegisterQuery<CBlockedIngredient>();
		RegisterQuery<CPossibleExtra>();
		RegisterQuery<CShopStaple>();
		RegisterQuery<CRemovesShopBlueprint>();
		RegisterQuery<CGrantsShopDiscount>();
		RegisterQuery<CBlueprintGrantDuplicator>();
		RegisterQuery<CRandomiseShopPrices>();
		RegisterQuery<CUpgradedShopChance>();
		RegisterQuery<CBlueprintRefreshChance>();
		RegisterQuery<CBlueprintRebuyableChance>();
		RegisterQuery<CCustomerSpawnModifier>();
		RegisterQuery<CAppliance>();
		Queries[typeof(CCustomerType)] = GetEntityQuery(typeof(CCustomerType), typeof(CCustomerSpawnDefinition));
		Queries[typeof(GlobalEffect)] = GetEntityQuery(new QueryHelper().All(typeof(CAppliesEffect), typeof(CEffectRangeGlobal)).None(typeof(CAppliance), typeof(CAttachedEffect)));
		InitialiseEssentials();
	}

	private void RegisterQuery<T>() where T : struct, IComponentData
	{
		Queries[typeof(T)] = GetEntityQuery(typeof(T));
	}

	protected virtual void BeforeRun()
	{
		AfterRun();
	}

	protected virtual void AfterRun()
	{
		foreach (NativeArray<Entity> value in Snapshots.Values)
		{
			if (value.IsCreated)
			{
				value.Dispose();
			}
		}
		Snapshots.Clear();
	}

	private NativeArray<Entity> Snapshot(Type type)
	{
		if (!Snapshots.TryGetValue(type, out var value))
		{
			value = Queries[type].ToEntityArray(Allocator.Temp);
			Snapshots.Add(type, value);
		}
		return value;
	}

	protected override void OnStopRunning()
	{
		ResetQueue();
		base.OnStopRunning();
	}

	protected override void OnDestroy()
	{
		ResetQueue();
		AfterRun();
		if (ActiveController == this)
		{
			ActiveController = null;
		}
		base.OnDestroy();
	}

	private bool BindRestaurantContext()
	{
		if (!IsInKitchen || !NetworkHelper.IsHost() || !Has<SGameplayMarker>() || Has<SPerformSceneTransition>() || !RequireEntity<SLayout>(out var comp) || !RequireEntity<SKitchenParameters>(out var comp2))
		{
			ResetQueue();
			return false;
		}
		if (HasRestaurantContext && (RestaurantEntity != comp || ParametersEntity != comp2))
		{
			ResetQueue();
		}
		RestaurantEntity = comp;
		ParametersEntity = comp2;
		HasRestaurantContext = true;
		return true;
	}

	private void ResetQueue()
	{
		HasRestaurantContext = false;
		if (ActiveController != this || ResettingQueue)
		{
			return;
		}
		ResettingQueue = true;
		try
		{
			HashSet<int> hashSet = new HashSet<int>(UnlocksToAdd.Concat(UnlocksToRemove).Concat(CurrentUnlockIDsTemp));
			UnlocksToAdd.Clear();
			UnlocksToRemove.Clear();
			CurrentUnlockIDsTemp.Clear();
			if (AddingID.HasValue)
			{
				hashSet.Add(AddingID.Value);
				if (base.World.IsCreated && base.EntityManager.Exists(AddingEntity) && base.EntityManager.HasComponent<SAddingByCardsManager>(AddingEntity))
				{
					base.EntityManager.DestroyEntity(AddingEntity);
				}
			}
			AddingID = null;
			AddingEntity = default(Entity);
			MissingAddUpdates = 0;
			// Called from several places (scene change, window reads, state push): always build the message in
			// both languages, so a client that asked for the operation reads it in its own language.
			using (CMText.CaptureBoth())
			{
				foreach (int item in hashSet)
				{
					NotifyCompleted(item, success: false, CMText.Choose("Card operation cancelled because the restaurant changed.", "餐厅已切换，卡片操作已取消。", "Kartenaktion abgebrochen, weil das Restaurant gewechselt hat."));
				}
			}
		}
		finally
		{
			ResettingQueue = false;
		}
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		// Messages are produced in both languages: a client that asked for the operation reads it in its own language.
		using (CMText.CaptureBoth())
		{
			UpdateQueue();
		}
	}

	private void UpdateQueue()
	{
		if (!BindRestaurantContext() || (UnlocksToAdd.Count == 0 && UnlocksToRemove.Count == 0 && !AddingID.HasValue))
		{
			return;
		}
		if (AddingID.HasValue)
		{
			int value = AddingID.Value;
			HashSet<int> allIDs;
			if (base.EntityManager.Exists(AddingEntity) || HasPendingApplication())
			{
				MissingAddUpdates = 0;
			}
			else if (ReadUnlockIDs(out allIDs).Contains(value))
			{
				CurrentUnlockIDsTemp.Remove(value);
				AddingID = null;
				if (!Has<CRequireStartDayWarningRecalculation>())
				{
					Set<CRequireStartDayWarningRecalculation>(base.EntityManager.CreateEntity());
				}
				string delivered = DeliverEssentials(value);
				NotifyCompleted(value, success: true, CMText.Choose("Added ", "已添加：", "Hinzugefügt: ") + CardName(value) + delivered);
			}
			else if (++MissingAddUpdates >= 5)
			{
				CurrentUnlockIDsTemp.Remove(value);
				AddingID = null;
				NotifyCompleted(value, success: false, CMText.Choose("The game did not apply this card: ", "游戏未能应用此卡片：", "Das Spiel hat diese Karte nicht angewendet: ") + CardName(value));
			}
		}
		else
		{
			if (HasPendingApplication() || Has<SAddingByCardsManager>())
			{
				return;
			}
			if (UnlocksToAdd.Count > 0)
			{
				int num = UnlocksToAdd.Dequeue();
				if (CanBeAddedToRun(num, out var statusMessage))
				{
					Entity entity = default(Entity);
					try
					{
						RememberLettersBeforeAdd();
						entity = base.EntityManager.CreateEntity();
						Set(entity, new CProgressionOption
						{
							ID = num,
							FromFranchise = UnlockHelpers.IsFranchiseCard(num)
						});
						Set<CSkipShowingRecipe>(entity);
						Set<SAddingByCardsManager>(entity);
						// Temporary marker entity: never written into a save (a reload mid-add would otherwise keep it forever).
						Set<CDoNotPersist>(entity);
						Set<CProgressionOption.Selected>(entity);
						AddingEntity = entity;
						AddingID = num;
						MissingAddUpdates = 0;
						CurrentUnlockIDsTemp.Add(num);
						return;
					}
					catch (Exception ex)
					{
						if (entity != default(Entity) && base.EntityManager.Exists(entity))
						{
							base.EntityManager.DestroyEntity(entity);
						}
						CardsModule.LogInfo("Could not queue card " + num + ": " + ex);
						NotifyCompleted(num, success: false, CMText.Choose("Could not add ", "无法添加：", "Hinzufügen fehlgeschlagen: ") + CardName(num));
						return;
					}
				}
				NotifyCompleted(num, success: false, statusMessage);
			}
			else
			{
				if (UnlocksToRemove.Count == 0)
				{
					return;
				}
				int num2 = UnlocksToRemove.Dequeue();
				if (!CanBeRemovedFromRun(num2, out var statusMessage2))
				{
					NotifyCompleted(num2, success: false, statusMessage2);
					return;
				}
				bool success = false;
				try
				{
					BeforeRun();
					success = TryRemoveActiveUnlock(num2, out statusMessage2);
				}
				catch (Exception ex2)
				{
					CardsModule.LogInfo("Card removal failed for " + num2 + ": " + ex2);
					statusMessage2 = CMText.Choose("The game could not finish removing this card; check the log: ", "游戏未能完成删卡，请查看日志：", "Das Spiel konnte das Entfernen dieser Karte nicht abschließen; siehe Log: ") + CardName(num2);
				}
				finally
				{
					AfterRun();
				}
				NotifyCompleted(num2, success, statusMessage2);
			}
		}
	}

	private bool HasPendingApplication()
	{
		if (!Has<CNewDish>() && !Has<CNewEffectUnlock>() && !Has<CNewParameterChange>())
		{
			return Has<CProgressionOption.Selected>();
		}
		return true;
	}

	private bool TryRemoveActiveUnlock(int unlockID, out string message)
	{
		if (!UnlockHelpers.TryGetUnlock(unlockID, out var unlock))
		{
			message = CMText.Choose("This card no longer exists.", "此卡片已不存在。", "Diese Karte existiert nicht mehr.");
			return false;
		}
		if (!CanUndoUnlock(unlock, out message))
		{
			return false;
		}
		RemovalPlan removalPlan = new RemovalPlan();
		List<Unlock> list = new List<Unlock>();
		HashSet<RestaurantStatus> hashSet = new HashSet<RestaurantStatus>();
		DecorationType themes = DecorationType.Null;
		int num = 0;
		bool flag = true;
		foreach (Entity item in Snapshot(typeof(CProgressionUnlock)))
		{
			if (!Require<CProgressionUnlock>(item, out CProgressionUnlock comp))
			{
				continue;
			}
			Unlock output;
			Contract output2;
			if (comp.ID == unlockID)
			{
				if (!IsStandaloneEffect(item))
				{
					message = CMText.Choose("This card is attached to a game object and cannot be safely removed.", "此卡片附着于游戏物件，无法安全移除。", "Diese Karte hängt an einem Spielobjekt und kann nicht sicher entfernt werden.");
					return false;
				}
				num++;
				removalPlan.Entities.Add(item);
				flag = comp.Type != CardType.FranchiseTier || comp.FromFranchise;
			}
			else if (GameData.Main.TryGet<Unlock>(comp.ID, out output))
			{
				if (comp.IsActive)
				{
					list.Add(output);
					CollectSharedEffects(output, hashSet, ref themes);
				}
			}
			else if (GameData.Main.TryGet<Contract>(comp.ID, out output2))
			{
				hashSet.Add(output2.Status);
			}
		}
		if (num != 1)
		{
			message = CMText.Choose("The active card state changed or contains duplicates. Nothing was removed.", "当前卡片状态已改变或存在重复，未执行删除。", "Der Kartenstand hat sich geändert oder enthält Duplikate. Nichts wurde entfernt.");
			return false;
		}
		if (!CheckDependents(unlockID, list, out message))
		{
			return false;
		}
		if (!Require<SKitchenParameters>(ParametersEntity, out removalPlan.Parameters))
		{
			message = CMText.Choose("Restaurant parameters are not ready.", "餐厅参数尚未就绪。", "Die Restaurantparameter sind noch nicht bereit.");
			return false;
		}
		if (flag)
		{
			if (HasStatusOrTheme(unlock))
			{
				foreach (Entity item2 in Snapshot(typeof(CAppliance)))
				{
					if (Require<CAppliance>(item2, out CAppliance comp2) && GameData.Main.TryGet<Appliance>(comp2.ID, out var output3))
					{
						CollectSharedEffects(output3.AppliesEffects, hashSet, ref themes);
					}
				}
				if (!RequireEntity<SGlobalStatusList>(out removalPlan.StatusEntity) || !Require<SGlobalStatusList>(removalPlan.StatusEntity, out removalPlan.Statuses))
				{
					message = CMText.Choose("Restaurant status is not ready.", "餐厅状态尚未就绪。", "Der Restaurantstatus ist noch nicht bereit.");
					return false;
				}
			}
			removalPlan.Parameters.Parameters.CustomersPerHourReduction -= unlock.CustomerMultiplier.Value();
			if (unlock is Dish dish)
			{
				if (!PlanDishRemoval(dish, removalPlan, out message))
				{
					return false;
				}
				if (dish.AddsStatuses != null)
				{
					foreach (RestaurantStatus addsStatus in dish.AddsStatuses)
					{
						PlanStatusRemoval(addsStatus, hashSet, removalPlan);
					}
				}
			}
			else if (unlock is UnlockCard unlockCard)
			{
				if (!ValidateGroupParameterInverse(unlockCard, list, removalPlan.Parameters.Parameters, out message))
				{
					return false;
				}
				foreach (UnlockEffect effect in unlockCard.Effects)
				{
					if (!PlanEffectRemoval(effect, removalPlan, hashSet, themes, out message))
					{
						return false;
					}
				}
			}
		}
		if (!Finite(removalPlan.Parameters.Parameters.CustomersPerHour) || !Finite(removalPlan.Parameters.Parameters.CustomersPerHourReduction) || removalPlan.Parameters.Parameters.MinimumGroupSize < 1 || removalPlan.Parameters.Parameters.MaximumGroupSize < removalPlan.Parameters.Parameters.MinimumGroupSize)
		{
			message = CMText.Choose("The resulting restaurant parameters are invalid. Nothing was removed.", "移除后的餐厅参数无效，未执行删除。", "Die Restaurantparameter wären danach ungültig. Nichts wurde entfernt.");
			return false;
		}
		using (EntityCommandBuffer entityCommandBuffer = new EntityCommandBuffer(Allocator.TempJob))
		{
			entityCommandBuffer.SetComponent(ParametersEntity, removalPlan.Parameters);
			if (removalPlan.ChangesStatuses)
			{
				entityCommandBuffer.SetComponent(removalPlan.StatusEntity, removalPlan.Statuses);
			}
			foreach (Entity entity in removalPlan.Entities)
			{
				if (!base.EntityManager.Exists(entity))
				{
					message = CMText.Choose("The card effects changed during validation. Nothing was removed.", "校验期间卡片效果发生变化，未执行删除。", "Die Karteneffekte haben sich während der Prüfung geändert. Nichts wurde entfernt.");
					return false;
				}
				entityCommandBuffer.DestroyEntity(entity);
			}
			if (!Has<SRequireEffectUpdate>())
			{
				entityCommandBuffer.AddComponent<SRequireEffectUpdate>(entityCommandBuffer.CreateEntity());
			}
			if (!Has<CRequireStartDayWarningRecalculation>())
			{
				entityCommandBuffer.AddComponent<CRequireStartDayWarningRecalculation>(entityCommandBuffer.CreateEntity());
			}
			entityCommandBuffer.Playback(base.EntityManager);
		}
		message = CMText.Choose("Removed ", "已移除：", "Entfernt: ") + CardName(unlockID);
		return true;
	}

	private bool Reserve<T>(RemovalPlan plan, Func<T, bool> predicate) where T : struct, IComponentData
	{
		foreach (Entity item in Snapshot(typeof(T)))
		{
			if (!plan.Entities.Contains(item) && IsStandaloneEffect(item) && Require<T>(item, out T comp) && predicate(comp))
			{
				plan.Entities.Add(item);
				return true;
			}
		}
		return false;
	}

	private bool IsStandaloneEffect(Entity entity)
	{
		if (!base.EntityManager.HasComponent<CAppliance>(entity))
		{
			return !base.EntityManager.HasComponent<CAttachedEffect>(entity);
		}
		return false;
	}

	private bool PlanDishRemoval(Dish dish, RemovalPlan plan, out string message)
	{
		message = MissingEffectMessage();
		foreach (Dish.MenuItem menu in dish.UnlocksMenuItems)
		{
			if (!Reserve(plan, (CMenuItem cMenuItem) => cMenuItem.SourceDish == dish.ID && cMenuItem.Item == menu.Item.ID && cMenuItem.Phase == menu.Phase))
			{
				return false;
			}
			if (!PlanDerivedIngredients(menu.Item as ItemGroup, plan))
			{
				return false;
			}
			if (GameData.Main.TryGet<ItemGroup>(menu.Item.AlwaysOrderAdditionalItem, out var output) && !PlanDerivedIngredients(output, plan))
			{
				return false;
			}
		}
		if (dish.BlockProviders != null)
		{
			foreach (Item item in dish.BlockProviders)
			{
				if (!Reserve(plan, (CBlockedIngredient blocked) => blocked.Item == item.ID))
				{
					return false;
				}
			}
		}
		if (dish.UnlocksIngredients != null)
		{
			foreach (Dish.IngredientUnlock ingredient in dish.UnlocksIngredients)
			{
				if (!Reserve(plan, (CAvailableIngredient cAvailableIngredient) => cAvailableIngredient.MenuItem == ingredient.MenuItem.ID && cAvailableIngredient.Ingredient == ingredient.Ingredient.ID))
				{
					return false;
				}
			}
		}
		if (dish.ExtraOrderUnlocks != null)
		{
			foreach (Dish.IngredientUnlock extra in dish.ExtraOrderUnlocks)
			{
				if (!Reserve(plan, (CPossibleExtra cPossibleExtra) => cPossibleExtra.MenuItem == extra.MenuItem.ID && cPossibleExtra.Ingredient == extra.Ingredient.ID))
				{
					return false;
				}
			}
		}
		return true;
	}

	private bool PlanDerivedIngredients(ItemGroup group, RemovalPlan plan)
	{
		if ((object)group == null)
		{
			return true;
		}
		foreach (ItemGroup.ItemSet derivedSet in group.DerivedSets)
		{
			if (derivedSet.RequiresUnlock)
			{
				continue;
			}
			foreach (Item item in derivedSet.Items)
			{
				if ((object)item == null || !Reserve(plan, (CAvailableIngredient value) => value.MenuItem == group.ID && value.Ingredient == item.ID))
				{
					return false;
				}
			}
		}
		return true;
	}

	private bool PlanEffectRemoval(UnlockEffect effect, RemovalPlan plan, HashSet<RestaurantStatus> sharedStatuses, DecorationType sharedThemes, out string message)
	{
		message = MissingEffectMessage();
		if (!(effect is ParameterEffect parameterEffect))
		{
			if (!(effect is StatusEffect statusEffect))
			{
				if (!(effect is ThemeAddEffect themeAddEffect))
				{
					if (!(effect is GlobalEffect globalEffect))
					{
						if (!(effect is ShopEffect effect2))
						{
							if (!(effect is EnableGroupEffect enableGroupEffect))
							{
								CustomerSpawnEffect customerSpawnEffect = effect as CustomerSpawnEffect;
								if (customerSpawnEffect != null)
								{
									return Reserve(plan, (CCustomerSpawnModifier value) => value.BaseCustomerMultiplier.Value == customerSpawnEffect.Base.Value && value.PerDayCustomerMultiplier.Value == customerSpawnEffect.PerDay.Value);
								}
								return false;
							}
							foreach (Entity item in Snapshot(typeof(CCustomerType)))
							{
								if (!plan.Entities.Contains(item) && IsStandaloneEffect(item) && Require<CCustomerType>(item, out CCustomerType comp) && comp.Type == enableGroupEffect.EnableType.ID && Require<CCustomerSpawnDefinition>(item, out CCustomerSpawnDefinition comp2) && comp2.Probability == enableGroupEffect.Probability)
								{
									plan.Entities.Add(item);
									return true;
								}
							}
							return false;
						}
						return PlanShopRemoval(effect2, plan);
					}
					object obj = globalEffect.EffectCondition ?? ((object)default(CEffectAlways));
					foreach (Entity item2 in Snapshot(typeof(GlobalEffect)))
					{
						if (!plan.Entities.Contains(item2) && Require(item2, obj.GetType(), out var component) && IsEqualCondition(component, obj) && Require(item2, globalEffect.EffectType.GetType(), out var component2) && IsEqualType(component2, globalEffect.EffectType))
						{
							plan.Entities.Add(item2);
							return true;
						}
					}
					return false;
				}
				plan.Statuses.Theme &= ~(themeAddEffect.AddsTheme & ~sharedThemes);
				plan.ChangesStatuses = true;
				return true;
			}
			PlanStatusRemoval(statusEffect.Status, sharedStatuses, plan);
			return true;
		}
		KitchenParameters parameters = plan.Parameters.Parameters;
		parameters.CustomersPerHour -= parameterEffect.Parameters.CustomersPerHour;
		parameters.CustomersPerHourReduction -= parameterEffect.Parameters.CustomersPerHourReduction;
		checked
		{
			parameters.MinimumGroupSize -= parameterEffect.Parameters.MinimumGroupSize;
			parameters.MaximumGroupSize -= parameterEffect.Parameters.MaximumGroupSize;
			plan.Parameters.Parameters = parameters;
			return true;
		}
	}

	private bool PlanShopRemoval(ShopEffect effect, RemovalPlan plan)
	{
		if ((object)effect.AddStaple != null && !Reserve(plan, (CShopStaple item) => item.Appliance == effect.AddStaple.ID))
		{
			return false;
		}
		for (int num = 0; num < effect.BlueprintDeskAddition; num++)
		{
			if (!Reserve(plan, (CBlueprintGrantDuplicator value) => true))
			{
				return false;
			}
		}
		if (effect.ExtraShopBlueprints != 0 && !Reserve(plan, (CRemovesShopBlueprint value) => value.Count == -effect.ExtraShopBlueprints))
		{
			return false;
		}
		if (effect.ShopCostDecrease != 0f && !Reserve(plan, (CGrantsShopDiscount value) => value.Amount == effect.ShopCostDecrease))
		{
			return false;
		}
		if (effect.RandomiseShopPrices && !Reserve(plan, (CRandomiseShopPrices value) => true))
		{
			return false;
		}
		if (effect.UpgradedShopChance > 0f && !Reserve(plan, (CUpgradedShopChance value) => value.Chance == effect.UpgradedShopChance))
		{
			return false;
		}
		if (effect.BlueprintRefreshChance > 0f && !Reserve(plan, (CBlueprintRefreshChance value) => value.Chance == effect.BlueprintRefreshChance))
		{
			return false;
		}
		if (effect.BlueprintRebuyableChance > 0f && !Reserve(plan, (CBlueprintRebuyableChance value) => value.Chance == effect.BlueprintRebuyableChance))
		{
			return false;
		}
		return true;
	}

	private static void PlanStatusRemoval(RestaurantStatus status, HashSet<RestaurantStatus> shared, RemovalPlan plan)
	{
		if (!shared.Contains(status))
		{
			plan.Statuses.Remove(status);
			plan.ChangesStatuses = true;
		}
	}

	private static bool HasStatusOrTheme(Unlock unlock)
	{
		if (!(unlock is Dish { AddsStatuses: not null } dish) || dish.AddsStatuses.Count <= 0)
		{
			if (unlock is UnlockCard unlockCard)
			{
				return unlockCard.Effects.Any((UnlockEffect effect) => effect is StatusEffect || effect is ThemeAddEffect);
			}
			return false;
		}
		return true;
	}

	private static void CollectSharedEffects(Unlock unlock, HashSet<RestaurantStatus> statuses, ref DecorationType themes)
	{
		if (unlock is Dish { AddsStatuses: not null } dish)
		{
			statuses.UnionWith(dish.AddsStatuses);
		}
		if (unlock is UnlockCard unlockCard)
		{
			CollectSharedEffects(unlockCard.Effects, statuses, ref themes);
		}
	}

	private static void CollectSharedEffects(IEnumerable<UnlockEffect> effects, HashSet<RestaurantStatus> statuses, ref DecorationType themes)
	{
		if (effects == null)
		{
			return;
		}
		foreach (UnlockEffect effect in effects)
		{
			if (effect is StatusEffect statusEffect)
			{
				statuses.Add(statusEffect.Status);
			}
			else if (effect is ThemeAddEffect themeAddEffect)
			{
				themes |= themeAddEffect.AddsTheme;
			}
		}
	}

	private static bool ValidateGroupParameterInverse(UnlockCard card, IEnumerable<Unlock> remaining, KitchenParameters current, out string message)
	{
		message = CMText.Choose("Group sizes have been clamped or changed by another source; they cannot be safely reversed.", "组人数曾被限制或被其他来源修改，无法安全还原。", "Die Gruppengrößen wurden begrenzt oder von anderer Stelle geändert; sie lassen sich nicht sicher zurücksetzen.");
		if (!card.Effects.OfType<ParameterEffect>().Any((ParameterEffect effect) => effect.Parameters.MinimumGroupSize != 0 || effect.Parameters.MaximumGroupSize != 0))
		{
			return true;
		}
		int num = KitchenParameters.Defaults.MinimumGroupSize;
		int num2 = KitchenParameters.Defaults.MaximumGroupSize;
		checked
		{
			foreach (ParameterEffect item in remaining.OfType<UnlockCard>().Concat(new UnlockCard[1] { card }).SelectMany((UnlockCard unlock) => unlock.Effects ?? new List<UnlockEffect>())
				.OfType<ParameterEffect>())
			{
				if (item.Parameters.MinimumGroupSize < 0 || item.Parameters.MaximumGroupSize < 0)
				{
					return false;
				}
				num += item.Parameters.MinimumGroupSize;
				num2 += item.Parameters.MaximumGroupSize;
			}
			if (num == current.MinimumGroupSize)
			{
				return num2 == current.MaximumGroupSize;
			}
			return false;
		}
	}

	private bool Require(Entity entity, Type type, out object component)
	{
		component = null;
		if (!base.EntityManager.Exists(entity) || !base.EntityManager.HasComponent(entity, type))
		{
			return false;
		}
		if (!ComponentReaders.TryGetValue(type, out var value))
		{
			value = EntityManagerGetComponentData.MakeGenericMethod(type);
			ComponentReaders[type] = value;
		}
		component = value.Invoke(base.EntityManager, new object[1] { entity });
		return true;
	}

	private static bool IsEqualCondition(object value, object expected)
	{
		if (value == null || expected == null || value.GetType() != expected.GetType())
		{
			return false;
		}
		if (value is CEffectAlways)
		{
			return EffectConditionComparer.CEffectAlwaysComparer.CompareEqual(value, expected);
		}
		if (value is CEffectWhileBeingUsed)
		{
			return EffectConditionComparer.CEffectWhileBeingUsedComparer.CompareEqual(value, expected);
		}
		if (value is CEffectAtNight)
		{
			return EffectConditionComparer.CEffectAtNightComparer.CompareEqual(value, expected);
		}
		return false;
	}

	private static bool IsEqualType(object value, object expected)
	{
		if (value == null || expected == null || value.GetType() != expected.GetType())
		{
			return false;
		}
		if (value is CCabinetModifier)
		{
			return EffectTypeComparer.CCabinetModifierComparer.CompareEqual(value, expected);
		}
		if (value is CApplianceSpeedModifier)
		{
			return EffectTypeComparer.CApplianceSpeedModifierComparer.CompareEqual(value, expected);
		}
		if (value is CAppliesStatus)
		{
			return EffectTypeComparer.CAppliesStatusComparer.CompareEqual(value, expected);
		}
		if (value is CTableModifier)
		{
			return EffectTypeComparer.CTableModifierComparer.CompareEqual(value, expected);
		}
		if (value is CQueueModifier)
		{
			return EffectTypeComparer.CQueueModifierComparer.CompareEqual(value, expected);
		}
		return false;
	}

	internal static bool AddProgressionUnlock(int unlockID, out string statusMessage)
	{
		if (!CanBeAddedToRun(unlockID, out statusMessage))
		{
			return false;
		}
		UnlocksToAdd.Enqueue(unlockID);
		statusMessage = CMText.Choose("Queued adding ", "已加入添加队列：", "Hinzufügen eingereiht: ") + CardName(unlockID);
		return true;
	}

	internal static bool RemoveProgressionUnlock(int unlockID, out string statusMessage)
	{
		if (!CanBeRemovedFromRun(unlockID, out statusMessage))
		{
			return false;
		}
		UnlocksToRemove.Enqueue(unlockID);
		statusMessage = CMText.Choose("Queued removing ", "已加入移除队列：", "Entfernen eingereiht: ") + CardName(unlockID);
		return true;
	}

	private static bool ValidateRequest(int unlockID, out Unlock unlock, out string message)
	{
		unlock = null;
		if (!NetworkHelper.IsHost())
		{
			message = CMText.Choose("Only the host can change cards in this restaurant.", "只有房主可以修改餐厅卡片。", "Nur der Host kann die Karten dieses Restaurants ändern.");
			return false;
		}
		if (!IsInKitchen)
		{
			message = CMText.Choose("You must be in a restaurant to change cards.", "请进入餐厅后再修改卡片。", "Karten lassen sich nur in einem Restaurant ändern.");
			return false;
		}
		if (ResettingQueue || ActiveController == null || !ActiveController.World.IsCreated || !ActiveController.BindRestaurantContext())
		{
			message = CMText.Choose("The restaurant is loading or changing. Try again when it is ready.", "餐厅正在加载或切换，请就绪后重试。", "Das Restaurant lädt oder wechselt gerade. Bitte erneut versuchen, wenn es bereit ist.");
			return false;
		}
		if (!UnlockHelpers.TryGetUnlock(unlockID, out unlock))
		{
			message = CMText.Choose("Invalid card ID: ", "无效卡片 ID：", "Ungültige Karten-ID: ") + unlockID;
			return false;
		}
		if (UnlocksToAdd.Contains(unlockID) || UnlocksToRemove.Contains(unlockID) || CurrentUnlockIDsTemp.Contains(unlockID))
		{
			message = CMText.Choose("An operation is already pending for ", "此卡片已有操作等待完成：", "Für diese Karte wartet bereits eine Aktion: ") + CardName(unlockID);
			return false;
		}
		message = "";
		return true;
	}

	internal static bool CanBeAddedToRun(int unlockID, out string statusMessage)
	{
		if (!ValidateRequest(unlockID, out var unlock, out statusMessage))
		{
			return false;
		}
		HashSet<int> allIDs;
		HashSet<int> current = ActiveController.ReadUnlockIDs(out allIDs);
		if (allIDs.Contains(unlockID))
		{
			statusMessage = (current.Contains(unlockID) ? CMText.Choose("Already active: ", "已在本局启用：", "Bereits aktiv: ") : CMText.Choose("Already earned for franchising: ", "已作为特许经营卡片获得：", "Bereits durch Franchise erhalten: ")) + CardName(unlockID);
			return false;
		}
		string text = InvalidAdditionData(unlock);
		if (text != null)
		{
			statusMessage = CMText.Choose("This card contains incomplete or invalid game data: ", "此卡片的游戏数据不完整或无效：", "Diese Karte hat unvollständige oder ungültige Spieldaten: ") + LocaliseAddDataProblem(text);
			return false;
		}
		if (unlock is UnlockCard unlockCard && unlockCard.Effects.OfType<StartBonusEffect>().Any((StartBonusEffect effect) => effect.Money > 0) && !ActiveController.Has<SMoney>())
		{
			statusMessage = CMText.Choose("Restaurant money is not ready for this reward. Try again when loading is complete.", "餐厅资金数据尚未就绪，请加载完成后再添加此奖励。", "Das Restaurantgeld ist für diese Belohnung noch nicht bereit. Nach dem Laden erneut versuchen.");
			return false;
		}
		CardsPrefs prefManager = CardsModule.PrefManager;
		if (prefManager == null || prefManager.Get<bool>("AddRemoveValidityCheck"))
		{
			if (!unlock.IsUnlockable && !CardsModule.StartingUnlocks.Contains(unlock.ID))
			{
				statusMessage = CMText.Choose("This card is not unlockable: ", "此卡片不可解锁：", "Diese Karte ist nicht freischaltbar: ") + CardName(unlockID);
				return false;
			}
			if (unlock.CardType == CardType.FranchiseTier && unlock is UnlockCard unlockCard2 && unlockCard2.Effects.Any((UnlockEffect effect) => effect == null || !SupportedEffects.Contains(effect.GetType())))
			{
				statusMessage = CMText.Choose("This card can only be obtained by franchising: ", "此卡片只能通过特许经营获得：", "Diese Karte gibt es nur durch Franchise: ") + CardName(unlockID);
				return false;
			}
			List<Unlock> list = (unlock.Requires ?? new List<Unlock>()).Where((Unlock required) => (object)required == null || !current.Contains(required.ID)).ToList();
			if (list.Count > 0)
			{
				statusMessage = CMText.Choose("Missing required cards:", "缺少前置卡片：", "Benötigte Karten fehlen:") + FormatCards(list);
				return false;
			}
			List<Unlock> list2 = (unlock.BlockedBy ?? new List<Unlock>()).Where((Unlock blocker) => (object)blocker != null && current.Contains(blocker.ID)).ToList();
			foreach (int item in current)
			{
				if (UnlockHelpers.TryGetUnlock(item, out var other) && other.BlockedBy != null && other.BlockedBy.Any((Unlock blocker) => (object)blocker != null && blocker.ID == unlockID) && !list2.Any((Unlock blocker) => blocker.ID == other.ID))
				{
					list2.Add(other);
				}
			}
			if (list2.Count > 0)
			{
				statusMessage = CMText.Choose("Conflicts with active cards:", "与本局卡片冲突：", "Konflikt mit aktiven Karten:") + FormatCards(list2);
				return false;
			}
		}
		statusMessage = CMText.Choose("Can add ", "可以添加：", "Kann hinzugefügt werden: ") + CardName(unlockID);
		return true;
	}

	internal static bool CanBeRemovedFromRun(int unlockID, out string statusMessage)
	{
		if (!ValidateRequest(unlockID, out var unlock, out statusMessage))
		{
			return false;
		}
		HashSet<int> allIDs;
		HashSet<int> hashSet = ActiveController.ReadUnlockIDs(out allIDs);
		if (!hashSet.Contains(unlockID))
		{
			statusMessage = CMText.Choose("This card is not active: ", "本局尚未启用此卡片：", "Diese Karte ist nicht aktiv: ") + CardName(unlockID);
			return false;
		}
		Unlock unlock2;
		IEnumerable<Unlock> active = from id in hashSet
			select (!UnlockHelpers.TryGetUnlock(id, out unlock2)) ? null : unlock2 into present
			where (object)present != null
			select present;
		if (!CheckDependents(unlockID, active, out statusMessage) || !CanUndoUnlock(unlock, out statusMessage))
		{
			return false;
		}
		statusMessage = CMText.Choose("Can remove ", "可以移除：", "Kann entfernt werden: ") + CardName(unlockID);
		return true;
	}

	private static bool CheckDependents(int unlockID, IEnumerable<Unlock> active, out string message)
	{
		List<Unlock> list = active.Where((Unlock unlock) => (object)unlock != null && unlock.ID != unlockID && RequiresUnlock(unlock, unlockID)).ToList();
		message = ((list.Count == 0) ? "" : (CMText.Choose("Remove these dependent cards first:", "请先移除以下依赖卡片：", "Zuerst diese abhängigen Karten entfernen:") + FormatCards(list)));
		return list.Count == 0;
	}

	internal static bool RequiresUnlock(Unlock unlock, int requiredID)
	{
		HashSet<int> hashSet = new HashSet<int>();
		Stack<Unlock> stack = new Stack<Unlock>();
		if ((object)unlock != null)
		{
			stack.Push(unlock);
		}
		while (stack.Count > 0)
		{
			Unlock unlock2 = stack.Pop();
			if (!hashSet.Add(unlock2.ID) || unlock2.Requires == null)
			{
				continue;
			}
			foreach (Unlock require in unlock2.Requires)
			{
				if ((object)require != null)
				{
					if (require.ID == requiredID)
					{
						return true;
					}
					stack.Push(require);
				}
			}
		}
		return false;
	}

	internal static string InvalidAdditionData(Unlock unlock)
	{
		if ((object)unlock == null || (!(unlock is Dish) && !(unlock is UnlockCard)))
		{
			return "type";
		}
		if (unlock.ItemRewards != null && unlock.ItemRewards.Any((Unlock.ItemReward reward) => (object)reward.Item == null))
		{
			return "rewards";
		}
		if (unlock.HasSubOptions && ((object)unlock.OptionCard1 == null || (object)unlock.OptionCard2 == null))
		{
			return "choices";
		}
		if (unlock is UnlockCard unlockCard)
		{
			if (unlockCard.Effects == null || unlockCard.Effects.Any((UnlockEffect effect) => effect == null))
			{
				return "effects";
			}
			foreach (UnlockEffect effect in unlockCard.Effects)
			{
				if (effect is EnableGroupEffect enableGroupEffect && ((object)enableGroupEffect.EnableType == null || !Finite(enableGroupEffect.Probability)))
				{
					return "group";
				}
				if (effect is AddCardPackEffect { Pack: null })
				{
					return "pack";
				}
				if (effect is GlobalEffect globalEffect && (!ValidEffectComponent(globalEffect.EffectType) || (globalEffect.EffectCondition != null && !ValidEffectComponent(globalEffect.EffectCondition))))
				{
					return "effects";
				}
				if (effect is ParameterEffect parameterEffect && (!Finite(parameterEffect.Parameters.CustomersPerHour) || !Finite(parameterEffect.Parameters.CustomersPerHourReduction)))
				{
					return "numbers";
				}
				if (effect is CustomerSpawnEffect customerSpawnEffect && (!Finite(customerSpawnEffect.Base.Value) || !Finite(customerSpawnEffect.PerDay.Value)))
				{
					return "numbers";
				}
				if (effect is ShopEffect shopEffect && (!Finite(shopEffect.ShopCostDecrease) || !Finite(shopEffect.UpgradedShopChance) || !Finite(shopEffect.BlueprintRefreshChance) || !Finite(shopEffect.BlueprintRebuyableChance)))
				{
					return "numbers";
				}
			}
		}
		if (unlock is Dish dish)
		{
			if (dish.UnlocksMenuItems == null || dish.MinimumIngredients == null || dish.RequiredProcesses == null || dish.BlockProviders == null)
			{
				return "dish";
			}
			if (dish.MinimumIngredients.Any((Item item) => (object)item == null) || dish.RequiredProcesses.Any((Process process) => (object)process == null) || dish.BlockProviders.Any((Item item) => (object)item == null))
			{
				return "ingredients";
			}
			if ((dish.UnlocksIngredients != null && dish.UnlocksIngredients.Any((Dish.IngredientUnlock item) => (object)item.MenuItem == null || (object)item.Ingredient == null)) || (dish.ExtraOrderUnlocks != null && dish.ExtraOrderUnlocks.Any((Dish.IngredientUnlock item) => (object)item.MenuItem == null || (object)item.Ingredient == null)))
			{
				return "ingredients";
			}
			foreach (Dish.MenuItem unlocksMenuItem in dish.UnlocksMenuItems)
			{
				if ((object)unlocksMenuItem.Item == null || !Finite(unlocksMenuItem.Weight) || (unlocksMenuItem.DynamicMenuType != DynamicMenuType.Static && (object)unlocksMenuItem.DynamicMenuIngredient == null))
				{
					return "menu";
				}
				if (!ValidDerivedIngredients(unlocksMenuItem.Item as ItemGroup))
				{
					return "ingredients";
				}
				if (unlocksMenuItem.Item.AlwaysOrderAdditionalItem != 0 && GameData.Main.TryGet<ItemGroup>(unlocksMenuItem.Item.AlwaysOrderAdditionalItem, out var output) && !ValidDerivedIngredients(output))
				{
					return "ingredients";
				}
			}
		}
		return null;
	}

	private static bool ValidEffectComponent(object value)
	{
		if (value != null && value.GetType().IsValueType)
		{
			return typeof(IComponentData).IsAssignableFrom(value.GetType());
		}
		return false;
	}

	private static bool ValidDerivedIngredients(ItemGroup group)
	{
		if ((object)group != null)
		{
			if (group.DerivedSets != null)
			{
				return group.DerivedSets.All((ItemGroup.ItemSet set) => set.Items != null && set.Items.All((Item item) => (object)item != null));
			}
			return false;
		}
		return true;
	}

	private static string LocaliseAddDataProblem(string problem)
	{
		return problem switch
		{
			"type" => CMText.Choose("unsupported card type.", "不支持此卡片类型。", "Kartentyp wird nicht unterstützt."), 
			"rewards" => CMText.Choose("missing reward item.", "缺少奖励物品。", "Belohnungsgegenstand fehlt."), 
			"choices" => CMText.Choose("missing sub-card choice.", "缺少子卡选项。", "Unterkarten-Auswahl fehlt."), 
			"group" => CMText.Choose("invalid customer group.", "顾客组数据无效。", "ungültige Kundengruppe."), 
			"pack" => CMText.Choose("missing card pack.", "缺少卡包。", "Kartenpaket fehlt."), 
			"numbers" => CMText.Choose("invalid effect numbers.", "效果数值无效。", "ungültige Effektwerte."), 
			"dish" => CMText.Choose("missing dish collections.", "菜品数据不完整。", "Gerichtsdaten unvollständig."), 
			"ingredients" => CMText.Choose("missing ingredient or process.", "缺少食材或工序。", "Zutat oder Arbeitsschritt fehlt."), 
			"menu" => CMText.Choose("invalid menu item.", "菜单条目无效。", "ungültiger Menüeintrag."), 
			_ => CMText.Choose("invalid effect data.", "效果数据无效。", "ungültige Effektdaten."), 
		};
	}

	internal static bool CanUndoUnlock(Unlock unlock, out string message)
	{
		if ((unlock.ItemRewards != null && unlock.ItemRewards.Count > 0) || unlock.HasSubOptions)
		{
			message = CMText.Choose("This card grants rewards or additional choices that cannot be safely taken back.", "此卡片已提供奖励或额外选择，无法安全撤回。", "Diese Karte hat Belohnungen oder Zusatzwahlen vergeben, die sich nicht sicher zurücknehmen lassen.");
			return false;
		}
		if (unlock is Dish dish)
		{
			if (dish.UnlocksMenuItems == null || dish.UnlocksMenuItems.Any((Dish.MenuItem menu) => (object)menu.Item == null) || (dish.UnlocksIngredients != null && dish.UnlocksIngredients.Any((Dish.IngredientUnlock item) => (object)item.MenuItem == null || (object)item.Ingredient == null)) || (dish.ExtraOrderUnlocks != null && dish.ExtraOrderUnlocks.Any((Dish.IngredientUnlock item) => (object)item.MenuItem == null || (object)item.Ingredient == null)) || (dish.BlockProviders != null && dish.BlockProviders.Any((Item item) => (object)item == null)))
			{
				message = CMText.Choose("This dish contains missing ingredient or menu data.", "此菜品缺少食材或菜单数据。", "Diesem Gericht fehlen Zutaten- oder Menüdaten.");
				return false;
			}
		}
		else
		{
			if (!(unlock is UnlockCard { Effects: not null } unlockCard))
			{
				message = CMText.Choose("Removal is not supported for this card type.", "尚不支持移除此类卡片。", "Entfernen wird für diesen Kartentyp nicht unterstützt.");
				return false;
			}
			foreach (UnlockEffect effect in unlockCard.Effects)
			{
				string text = UnsupportedEffectReason(effect);
				if (text != null)
				{
					message = CMText.Choose("This card cannot be safely reversed: ", "此卡片无法安全还原：", "Diese Karte lässt sich nicht sicher zurücknehmen: ") + LocaliseRejection(text);
					return false;
				}
			}
		}
		message = "";
		return true;
	}

	internal static string UnsupportedEffectReason(UnlockEffect effect)
	{
		if (effect == null || !SupportedEffects.Contains(effect.GetType()))
		{
			return "unsupported";
		}
		if (effect is StartBonusEffect)
		{
			return "reward";
		}
		if (effect is ShopEffect shopEffect)
		{
			if (shopEffect.ExtraStartingBlueprints != 0)
			{
				return "blueprints";
			}
			if (!Finite(shopEffect.ShopCostDecrease) || !Finite(shopEffect.UpgradedShopChance) || !Finite(shopEffect.BlueprintRefreshChance) || !Finite(shopEffect.BlueprintRebuyableChance))
			{
				return "invalid";
			}
		}
		if (effect is ParameterEffect parameterEffect)
		{
			if (parameterEffect.Parameters.CurrentCourses != 0)
			{
				return "courses";
			}
			if (parameterEffect.Parameters.MinimumGroupSize < 0 || parameterEffect.Parameters.MaximumGroupSize < 0)
			{
				return "clamped";
			}
			if (!Finite(parameterEffect.Parameters.CustomersPerHour) || !Finite(parameterEffect.Parameters.CustomersPerHourReduction))
			{
				return "invalid";
			}
		}
		if (effect is EnableGroupEffect { EnableType: null })
		{
			return "invalid";
		}
		if (effect is CustomerSpawnEffect customerSpawnEffect && (!Finite(customerSpawnEffect.Base.Value) || !Finite(customerSpawnEffect.PerDay.Value)))
		{
			return "invalid";
		}
		if (effect is GlobalEffect globalEffect && (globalEffect.EffectType == null || !SupportedRemoveEffectTypes.Contains(globalEffect.EffectType.GetType()) || !SupportedRemoveEffectConditions.Contains(globalEffect.EffectCondition?.GetType() ?? typeof(CEffectAlways))))
		{
			return "global";
		}
		return null;
	}

	private static string LocaliseRejection(string reason)
	{
		return reason switch
		{
			"reward" => CMText.Choose("starting rewards have already been granted.", "开局奖励已发放。", "Startbelohnungen wurden bereits vergeben."), 
			"blueprints" => CMText.Choose("starting blueprints have already been granted.", "开局蓝图已发放。", "Start-Baupläne wurden bereits vergeben."), 
			"courses" => CMText.Choose("the course count cannot be reliably restored.", "无法可靠还原餐点道数。", "die Anzahl der Gänge lässt sich nicht zuverlässig wiederherstellen."), 
			"clamped" => CMText.Choose("the original group sizes are not recorded.", "未记录修改前的组人数。", "die ursprünglichen Gruppengrößen sind nicht gespeichert."), 
			"invalid" => CMText.Choose("effect data is incomplete or invalid.", "效果数据不完整或无效。", "Effektdaten sind unvollständig oder ungültig."), 
			"global" => CMText.Choose("a global effect or its condition is unsupported.", "包含尚不支持的全局效果或触发条件。", "ein globaler Effekt oder seine Bedingung wird nicht unterstützt."), 
			_ => CMText.Choose("it contains an unsupported effect.", "包含尚不支持的效果。", "sie enthält einen nicht unterstützten Effekt."), 
		};
	}

	private static bool Finite(float value)
	{
		if (!float.IsNaN(value))
		{
			return !float.IsInfinity(value);
		}
		return false;
	}

	private static string MissingEffectMessage()
	{
		return CMText.Choose("An expected card effect is missing or still being applied. Nothing was removed; try again when the game is ready.", "部分卡片效果缺失或尚在应用，未执行删除；请等待游戏处理完成后重试。", "Ein erwarteter Karteneffekt fehlt oder wird noch angewendet. Nichts wurde entfernt; erneut versuchen, wenn das Spiel bereit ist.");
	}

	private static string CardName(int id)
	{
		if (!UnlockHelpers.TryGetUnlock(id, out var unlock))
		{
			return id.ToString();
		}
		return unlock.Name + " (" + id + ")";
	}

	private static string FormatCards(IEnumerable<Unlock> cards)
	{
		return string.Concat(cards.Select((Unlock card) => "\n- " + (((object)card == null) ? CMText.Choose("Missing card data", "卡片数据缺失", "Kartendaten fehlen") : (card.Name + " (" + card.ID + ")"))));
	}

	private static void NotifyCompleted(int id, bool success, string message)
	{
		string local = CMText.Resolve(message);
		CardsModule.LogInfo(local);
		// Another player's "+ Run" / "- Run": the result is shown to that player only; here it just stops being pending.
		bool remote = Net.CardsRequestHandler.IsRemoteOperation(id);
		using (CMText.SuspendCapture())
		{
			Invoke(OperationCompletedRaw, id, success, message);
			if (remote)
			{
				OperationLog.Settle(id);
			}
			else
			{
				Invoke(OperationCompleted, id, success, local);
			}
		}
	}

	/// <summary>Client: a card operation it asked the host for has finished (same listeners as a local operation).</summary>
	internal static void RaiseOperationCompleted(int id, bool success, string message)
	{
		Invoke(OperationCompleted, id, success, message);
	}

	private static void Invoke(Action<int, bool, string> operationCompleted, int id, bool success, string message)
	{
		if (operationCompleted == null)
		{
			return;
		}
		Delegate[] invocationList = operationCompleted.GetInvocationList();
		for (int i = 0; i < invocationList.Length; i++)
		{
			Action<int, bool, string> action = (Action<int, bool, string>)invocationList[i];
			try
			{
				action(id, success, message);
			}
			catch (Exception ex)
			{
				CardsModule.LogInfo("Card operation listener failed: " + ex);
			}
		}
	}

	internal static IEnumerable<ICard> GetPresentUnlockBlockers(Unlock unlock)
	{
		HashSet<int> blocked = new HashSet<int>(from card in unlock.BlockedBy ?? new List<Unlock>()
			where (object)card != null
			select card.ID);
		return GameInfo.AllCurrentCards.Where((ICard card) => card != null && blocked.Contains(card.CardID));
	}

	internal static IEnumerable<ICard> GetMissingUnlockRequirements(Unlock unlock)
	{
		HashSet<int> current = CurrentUnlockIDs;
		return (unlock.Requires ?? new List<Unlock>()).Where((Unlock card) => (object)card != null && !current.Contains(card.ID));
	}
}
