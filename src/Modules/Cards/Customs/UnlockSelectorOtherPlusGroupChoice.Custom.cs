using System;
using System.Collections.Generic;
using KitchenData;

namespace KitchenCardsManager.Customs;

[Serializable]
internal class UnlockSelectorOtherPlusGroupChoice : UnlockSelector
{
	internal UnlockGroup Group;

	public override UnlockOptions GetOptions(List<Unlock> candidates, HashSet<int> current_cards, UnlockRequest request, int skip_choices)
	{
		List<Unlock> list = candidates.FindAll((Unlock unlock) => unlock.UnlockGroup == Group);
		List<Unlock> list2 = candidates.FindAll((Unlock unlock) => unlock.UnlockGroup != Group);
		if (list.Count > 0 && list2.Count > 0)
		{
			return new UnlockOptions
			{
				Unlock1 = GetOffsetChoice(list2, skip_choices),
				Unlock2 = GetOffsetChoice(list, skip_choices)
			};
		}
		List<Unlock> candidates2 = ((list.Count > 0) ? list : list2);
		return new UnlockOptions
		{
			Unlock1 = GetOffsetChoice(candidates2, skip_choices * 2),
			Unlock2 = GetOffsetChoice(candidates2, skip_choices * 2 + 1)
		};
	}
}
