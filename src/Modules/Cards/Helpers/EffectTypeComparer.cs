using Kitchen;

namespace KitchenCardsManager.Helpers;

internal static class EffectTypeComparer
{
	public static class CCabinetModifierComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CCabinetModifier)x, (CCabinetModifier)y);
		}

		public static bool IsEqual(CCabinetModifier x, CCabinetModifier y)
		{
			if (x.Upgrades == y.Upgrades && x.Duplicates == y.Duplicates && x.MakesFree == y.MakesFree && x.DisablesDeskAfterImprovement == y.DisablesDeskAfterImprovement && x.DefaultUpgrades == y.DefaultUpgrades && x.DefaultDuplicates == y.DefaultDuplicates && x.DefaultMakesFree == y.DefaultMakesFree)
			{
				return x.DefaultDisablesDeskAfterImprovement == y.DefaultDisablesDeskAfterImprovement;
			}
			return false;
		}

		public static int GetHashCode(CCabinetModifier obj)
		{
			return (((((((17 * 31 + obj.Upgrades.GetHashCode()) * 31 + obj.Duplicates.GetHashCode()) * 31 + obj.MakesFree.GetHashCode()) * 31 + obj.DisablesDeskAfterImprovement.GetHashCode()) * 31 + obj.DefaultUpgrades.GetHashCode()) * 31 + obj.DefaultDuplicates.GetHashCode()) * 31 + obj.DefaultMakesFree.GetHashCode()) * 31 + obj.DefaultDisablesDeskAfterImprovement.GetHashCode();
		}
	}

	public static class CApplianceSpeedModifierComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CApplianceSpeedModifier)x, (CApplianceSpeedModifier)y);
		}

		public static bool IsEqual(CApplianceSpeedModifier x, CApplianceSpeedModifier y)
		{
			if (x.AffectsAllProcesses == y.AffectsAllProcesses && x.Process == y.Process && x.Speed == y.Speed)
			{
				return x.BadSpeed == y.BadSpeed;
			}
			return false;
		}

		public static int GetHashCode(CApplianceSpeedModifier obj)
		{
			return (((17 * 31 + obj.AffectsAllProcesses.GetHashCode()) * 31 + obj.Process.GetHashCode()) * 31 + obj.Speed.GetHashCode()) * 31 + obj.BadSpeed.GetHashCode();
		}
	}

	public static class CAppliesStatusComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CAppliesStatus)x, (CAppliesStatus)y);
		}

		public static bool IsEqual(CAppliesStatus x, CAppliesStatus y)
		{
			return x.Bonus == y.Bonus;
		}

		public static int GetHashCode(CAppliesStatus obj)
		{
			return obj.Bonus.GetHashCode();
		}
	}

	public static class CTableModifierComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CTableModifier)x, (CTableModifier)y);
		}

		public static bool IsEqual(CTableModifier x, CTableModifier y)
		{
			if (x.PatienceModifiers.Equals(y.PatienceModifiers) && x.OrderingModifiers.Equals(y.OrderingModifiers) && x.DecorationModifiers.Equals(y.DecorationModifiers))
			{
				return x.Attractiveness == y.Attractiveness;
			}
			return false;
		}

		public static int GetHashCode(CTableModifier obj)
		{
			return ((((((((((((((((((((((((((((((((((((17 * 31 + obj.PatienceModifiers.Eating.GetHashCode()) * 31 + obj.PatienceModifiers.Thinking.GetHashCode()) * 31 + obj.PatienceModifiers.Seating.GetHashCode()) * 31 + obj.PatienceModifiers.Service.GetHashCode()) * 31 + obj.PatienceModifiers.WaitForFood.GetHashCode()) * 31 + obj.PatienceModifiers.GetFoodDelivered.GetHashCode()) * 31 + obj.PatienceModifiers.DrinkDeliverBonus.GetHashCode()) * 31 + obj.PatienceModifiers.ItemDeliverBonus.GetHashCode()) * 31 + obj.PatienceModifiers.FoodDeliverBonus.GetHashCode()) * 31 + obj.PatienceModifiers.SkipWaitPhase.GetHashCode()) * 31 + obj.PatienceModifiers.InfinitePatienceIfQueue.GetHashCode()) * 31 + obj.PatienceModifiers.DestroyTableIfLeave.GetHashCode()) * 31 + obj.PatienceModifiers.BonusPatienceWhenNearby.GetHashCode()) * 31 + obj.PatienceModifiers.ResetPatienceOption.GetHashCode()) * 31 + obj.PatienceModifiers.ProvidesQueuePatienceBoost.GetHashCode()) * 31 + obj.OrderingModifiers.StarterModifier.GetHashCode()) * 31 + obj.OrderingModifiers.DessertModifier.GetHashCode()) * 31 + obj.OrderingModifiers.SidesModifier.GetHashCode()) * 31 + obj.OrderingModifiers.ChangeMindModifier.GetHashCode()) * 31 + obj.OrderingModifiers.RepeatCourseModifier.GetHashCode()) * 31 + obj.OrderingModifiers.GroupOrdersSame.GetHashCode()) * 31 + obj.OrderingModifiers.SidesOptional.GetHashCode()) * 31 + obj.OrderingModifiers.IsOnlyFlatFee.GetHashCode()) * 31 + obj.OrderingModifiers.BonusPerDelivery.GetHashCode()) * 31 + obj.OrderingModifiers.ConsumableReuseChance.GetHashCode()) * 31 + obj.OrderingModifiers.MessFactor.GetHashCode()) * 31 + obj.OrderingModifiers.PreventMess.GetHashCode()) * 31 + obj.OrderingModifiers.MinimumShare.GetHashCode()) * 31 + obj.OrderingModifiers.PriceModifier.GetHashCode()) * 31 + obj.OrderingModifiers.FlatFee.GetHashCode()) * 31 + obj.OrderingModifiers.SeatWithoutClear.GetHashCode()) * 31 + obj.DecorationModifiers.Exclusive.GetHashCode()) * 31 + obj.DecorationModifiers.Affordable.GetHashCode()) * 31 + obj.DecorationModifiers.Charming.GetHashCode()) * 31 + obj.DecorationModifiers.Formal.GetHashCode()) * 31 + obj.DecorationModifiers.Kitchen.GetHashCode()) * 31 + obj.Attractiveness.GetHashCode();
		}
	}

	public class CQueueModifierComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CQueueModifier)x, (CQueueModifier)y);
		}

		public static bool IsEqual(CQueueModifier x, CQueueModifier y)
		{
			return x.PatienceFactor.Value == y.PatienceFactor.Value;
		}

		public static int GetHashCode(CQueueModifier obj)
		{
			return obj.PatienceFactor.Value.GetHashCode();
		}
	}
}
