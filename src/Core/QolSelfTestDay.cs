using System;
using System.Collections.Generic;
using Kitchen;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Core;

/// <summary>
/// Self-test helper: starts the day the way a host pressing "start" would, past what blocks vanilla StartNewDay on a fresh
/// run's night 0 (the starting parcels' CPreventStartDayPost, open popups). Batch test: several suites never left night 0.
/// </summary>
internal static class QolSelfTestDay
{
	/// <summary>One nudge (call every frame or so until SIsDayTime exists).</summary>
	public static void Nudge(EntityManager em)
	{
		try
		{
			using (EntityQuery prevent = em.CreateEntityQuery(ComponentType.ReadOnly<CPreventStartDayPost>()))
			{
				em.RemoveComponent<CPreventStartDayPost>(prevent);
			}
			using (EntityQuery trigger = em.CreateEntityQuery(ComponentType.ReadOnly<StartNewDay.STriggerStartDay>()))
			{
				if (trigger.CalculateEntityCount() == 0)
				{
					em.CreateEntity(typeof(StartNewDay.STriggerStartDay));
				}
			}
			using (EntityQuery q = em.CreateEntityQuery(typeof(CPopup)))
			using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in all)
				{
					if (em.HasComponent<CGenericChoicePopup>(e))
					{
						CGenericChoicePopup c = em.GetComponentData<CGenericChoicePopup>(e);
						if (c.Decision == GenericChoiceDecision.None)
						{
							c.Decision = GenericChoiceDecision.Accept;
							em.SetComponentData(e, c);
						}
					}
				}
			}
			using (EntityQuery cards = em.CreateEntityQuery(typeof(CUnlockSelectPopup)))
			using (NativeArray<Entity> popups = cards.ToEntityArray(Allocator.Temp))
			{
				foreach (Entity e in popups)
				{
					if (!em.HasComponent<CUnlockSelectPopupResult>(e) && em.HasComponent<CUnlockSelectPopupOption>(e))
					{
						DynamicBuffer<CUnlockSelectPopupOption> options = em.GetBuffer<CUnlockSelectPopupOption>(e);
						if (options.Length > 0)
						{
							em.AddComponentData(e, new CUnlockSelectPopupResult { Selection = options[0].Entity });
						}
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}

	/// <summary>What still blocks vanilla StartNewDay (for a FAIL detail).</summary>
	public static string Blockers(EntityManager em)
	{
		List<string> b = new List<string>();
		try
		{
			Add(em, b, typeof(SGameOver), "game over");
			Add(em, b, typeof(CHeldAppliance), "carried appliances");
			Add(em, b, typeof(CPreventStartDayPost), "unopened start parcels");
			Add(em, b, typeof(CRequireStartDayWarningRecalculation), "warnings recalculating");
			Add(em, b, typeof(CPopup), "popups");
			Add(em, b, typeof(StartNewDay.STriggerStartDay), "start triggers");
			using (EntityQuery w = em.CreateEntityQuery(ComponentType.ReadOnly<SStartDayWarnings>()))
			{
				if (w.CalculateEntityCount() == 0)
				{
					b.Add("no SStartDayWarnings");
				}
				else
				{
					SStartDayWarnings s = w.GetSingleton<SStartDayWarnings>();
					b.Add("post " + s.PostUnopened + " popups " + s.PopupsOpen);
				}
			}
		}
		catch (Exception ex)
		{
			b.Add("? " + ex.Message);
		}
		return string.Join(", ", b);
	}

	private static void Add(EntityManager em, List<string> b, Type t, string what)
	{
		using EntityQuery q = em.CreateEntityQuery(t);
		int n = q.CalculateEntityCount();
		if (n > 0)
		{
			b.Add(what + " " + n);
		}
	}
}
