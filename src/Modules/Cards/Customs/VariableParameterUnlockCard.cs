using System.Collections.Generic;
using KitchenData;
using KitchenLib.Customs;

namespace PlateUpQoL.Cards.Customs;

internal class VariableParameterUnlockCard : CustomUnlockCard
{
	public override string UniqueNameID => "IcedMilo.PlateUp.CardsManager:VariableParameterUnlockCard";

	/// <summary>Keeps the Cards Manager (com.icedmilo.cardmanagerfix) id: whitelist saves store it in CUnlockPack.ActiveUnlockPack.</summary>
	public override int ID => KitchenLib.Utils.StringUtils.GetInt32HashCode("com.icedmilo.cardmanagerfix:" + UniqueNameID);

	public override List<UnlockEffect> Effects { get; protected set; } = new List<UnlockEffect>
	{
		new ParameterEffect
		{
			Parameters = default(KitchenParameters)
		}
	};

	public override bool IsUnlockable => false;

	public override List<(Locale, UnlockInfo)> InfoList => new List<(Locale, UnlockInfo)> { (Locale.English, new UnlockInfo
	{
		Name = "",
		Description = "",
		Locale = Locale.English,
		FlavourText = ""
	}) };

	internal void ResetParameterEffect()
	{
		Effects[0] = new ParameterEffect
		{
			Parameters = new KitchenParameters
			{
				CustomersPerHour = 0f,
				CustomersPerHourReduction = 0f,
				MaximumGroupSize = 0,
				MinimumGroupSize = 0,
				CurrentCourses = 0
			}
		};
	}

	internal void AddParameterEffect(KitchenParameters kitchenParameters)
	{
		ParameterEffect parameterEffect = Effects[0] as ParameterEffect;
		KitchenParameters parameters = new KitchenParameters
		{
			CustomersPerHour = parameterEffect.Parameters.CustomersPerHour + kitchenParameters.CustomersPerHour,
			CustomersPerHourReduction = parameterEffect.Parameters.CustomersPerHourReduction + kitchenParameters.CustomersPerHourReduction,
			MaximumGroupSize = parameterEffect.Parameters.MaximumGroupSize + kitchenParameters.MaximumGroupSize,
			MinimumGroupSize = parameterEffect.Parameters.MinimumGroupSize + kitchenParameters.MinimumGroupSize,
			CurrentCourses = 0
		};
		parameterEffect.Parameters = parameters;
		Effects[0] = parameterEffect;
	}
}
