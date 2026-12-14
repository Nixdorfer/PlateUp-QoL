using System;
using Kitchen;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Extras.Logic;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Extras.Ecs;

/// <summary>
/// Host: grab with a portion in the hand at the item it came from puts it back (design §2 A2; behaviour of Put It Back! by IcedMilo,
/// clean-room). The portion is destroyed and the source's <c>CSplittableItem.RemainingCount</c> goes up by one; both are vanilla
/// components, so clients without the mod see it too. A vanilla item interaction (grab, item mode, press): on look frames it only
/// reports "possible" (pointer / highlight keep the target), once performed no later interaction of the frame runs, and the item swap
/// (Builder, left click) skips it ("put back" in <c>ItemSwapRules.Precheck</c>). Module gate or F1 off = never possible (vanilla).
/// </summary>
public class PutBackInteraction : ItemInteractionSystem, IModSystem
{
	/// <summary>Portions put back since start (self-test / diagnostics).</summary>
	public static int PutBackCount;

	/// <summary>Reason of the last refused press with a portion in the hand (self-test / diagnostics).</summary>
	public static string LastRefusal;

	private Entity _held;

	private Entity _targetItem;

	private static bool _loggedError;

	protected override InteractionType RequiredType => InteractionType.Grab;

	protected override bool BeforeRun()
	{
		return QolGate.Extras && PutBackGame.FeatureOn;
	}

	protected override bool IsPossible(ref InteractionData data)
	{
		_held = Entity.Null;
		_targetItem = Entity.Null;
		if (!QolGate.Extras)
		{
			return false;
		}
		try
		{
			PutBackFacts f = PutBackGame.Facts(EntityManager, data.Interactor, data.Target, out _held, out _targetItem);
			string why = PutBackRules.Check(in f);
			if (why != null)
			{
				if (data.ShouldAct && f.HoldsItem && f.TargetSplittable)
				{
					LastRefusal = why;
				}
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			if (!_loggedError)
			{
				_loggedError = true;
				Debug.LogError(ExtrasModule.LogPrefix + "put back failed: " + ex);
			}
			return false;
		}
	}

	protected override void Perform(ref InteractionData data)
	{
		if (!QolGate.Extras || _held == Entity.Null || _targetItem == Entity.Null)
		{
			return;
		}
		EntityContext ctx = data.Context;
		CSplittableItem split = EntityManager.GetComponentData<CSplittableItem>(_targetItem);
		split.RemainingCount = PutBackRules.After(split.RemainingCount, split.TotalCount);
		ctx.Set(_targetItem, split);
		ctx.Set(data.Interactor, default(CItemHolder));
		ctx.Destroy(_held);
		PutBackCount++;
		LastRefusal = null;
	}
}
