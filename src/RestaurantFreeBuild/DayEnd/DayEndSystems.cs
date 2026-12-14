using System;
using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild.DayEnd;

/// <summary>
/// Closed state of the day (host only, never saved: the day has no saves and the entity carries
/// <c>CDoNotPersist</c>). The entity also requests vanilla's start-day message view (the top-of-screen
/// ready bar) and captures every player's input with pass-through, exactly like vanilla's start-day
/// warning entity at night (<c>CreateStartDayWarning</c>), so players keep moving and K readies up.
/// </summary>
public struct SDayEndClosed : IComponentData
{
	public int Day;
}

/// <summary>Everyone readied in the closed state: vanilla <c>AdvanceTime</c> runs again and ends the day.</summary>
public struct SDayEndReleased : IComponentData
{
	public int Day;
}

/// <summary>
/// Host: decides every frame, right before vanilla <c>AdvanceTime</c> (Harmony prefix in
/// <see cref="DayEndMode"/>), whether vanilla runs (<see cref="DayEndRules.Decide"/>). While the day is
/// closed vanilla <c>AdvanceTime</c> is skipped: the time stays where it was (no scheduled customer can
/// arrive, the clock stays at closing time) and the night is not started. Everything else of the day
/// keeps running by vanilla rules (fires, cooking, burning, cleaning, mess).
/// </summary>
public class DayEndHoldSystem : RestaurantSystem, IModSystem
{
	public static DayEndHoldSystem Current;

	private EntityQuery Closed;

	private EntityQuery Released;

	private EntityQuery CustomerGroups;

	private EntityQuery RestartedDay;

	private EntityQuery NightFirstUpdate;

	private EntityQuery DayFirstUpdate;

	protected override void Initialise()
	{
		base.Initialise();
		Closed = GetEntityQuery(typeof(SDayEndClosed));
		Released = GetEntityQuery(typeof(SDayEndReleased));
		CustomerGroups = GetEntityQuery(typeof(CCustomerGroup));
		RestartedDay = GetEntityQuery(typeof(SIsRestartedDay));
		NightFirstUpdate = GetEntityQuery(typeof(SIsNightFirstUpdate));
		DayFirstUpdate = GetEntityQuery(typeof(SIsDayFirstUpdate));
	}

	protected override void OnUpdate()
	{
		Current = this;
		// The night began (or the day was left another way): the closed state is over.
		if (!Has<SIsDayTime>() && (!Closed.IsEmpty || !Released.IsEmpty))
		{
			Remove("not daytime");
		}
	}

	public bool IsClosed => !Closed.IsEmpty;

	public bool IsReleased => !Released.IsEmpty;

	private int Day() => Require(out SDay day) ? day.Day : -1;

	/// <summary>Called by the prefix of vanilla <c>AdvanceTime.OnUpdate</c>; true = run vanilla.</summary>
	public bool BeforeAdvanceTime()
	{
		Current = this;
		bool closed = !Closed.IsEmpty || !Released.IsEmpty;
		bool released = !Released.IsEmpty;
		bool isDay = Has<SIsDayTime>();
		bool wouldEnd = false;
		if (!closed && isDay && Require(out STime time))
		{
			float next = DayEndRules.NextTime(time.TimeOfDayUnbounded, base.Time.DeltaTime, time.DayLength, time.ForcePause, isDay);
			wouldEnd = DayEndRules.DayWouldEnd(next, CustomerGroups.IsEmpty);
		}
		DayEndStep step = DayEndRules.Decide(DayEndMode.Enabled, isDay, Has<SGameOver>(), Has<SPracticeMode>(), Has<SIsDebugSpeedrun>(), closed, released, wouldEnd);
		DayEndMode.LastStep = step;
		switch (step)
		{
		case DayEndStep.Enter:
			Enter();
			SkipVanilla();
			return false;
		case DayEndStep.Hold:
			SkipVanilla();
			return false;
		case DayEndStep.Drop:
			Remove(DayEndMode.Enabled ? "no longer applies" : "option switched off");
			DayEndMode.Dropped++;
			return true;
		case DayEndStep.Release:
			DayEndMode.ReleasedRuns++;
			return true;
		default:
			return true;
		}
	}

	/// <summary>The part of vanilla <c>AdvanceTime</c> that must run every frame: one-frame flags end.</summary>
	private void SkipVanilla()
	{
		base.EntityManager.DestroyEntity(RestartedDay);
		base.EntityManager.DestroyEntity(NightFirstUpdate);
		base.EntityManager.DestroyEntity(DayFirstUpdate);
	}

	private void Enter()
	{
		Entity e = base.EntityManager.CreateEntity(typeof(SDayEndClosed), typeof(CDoNotPersist), typeof(CRequiresView), typeof(CPosition), typeof(CCaptureInput), typeof(CCapturePassthrough));
		int day = Day();
		base.EntityManager.SetComponentData(e, new SDayEndClosed
		{
			Day = day
		});
		base.EntityManager.SetComponentData(e, new CCaptureInput
		{
			AllUsers = true
		});
		base.EntityManager.SetComponentData(e, new CRequiresView
		{
			Type = ViewType.StartDayMessage,
			ViewMode = ViewMode.Screen
		});
		base.EntityManager.SetComponentData(e, new CPosition(new Vector3(0.5f, 0.95f, 0f)));
		DayEndMode.Entered++;
		DayEndMode.EnteredDay = day;
		Debug.Log("[FreeBuild] Day end: closed for today (day " + day + "); ready up (K) to end the day.");
	}

	/// <summary>Everyone readied up: the banner goes, vanilla <c>AdvanceTime</c> ends the day next frame.</summary>
	public void Release()
	{
		if (Closed.IsEmpty)
		{
			return;
		}
		int day = Day();
		base.EntityManager.DestroyEntity(Closed);
		if (Released.IsEmpty)
		{
			Entity e = base.EntityManager.CreateEntity(typeof(SDayEndReleased), typeof(CDoNotPersist));
			base.EntityManager.SetComponentData(e, new SDayEndReleased
			{
				Day = day
			});
		}
		DayEndMode.ReleasedCount++;
		Debug.Log("[FreeBuild] Day end: everyone is ready, ending day " + day + ".");
	}

	private void Remove(string why)
	{
		bool had = !Closed.IsEmpty;
		base.EntityManager.DestroyEntity(Closed);
		base.EntityManager.DestroyEntity(Released);
		if (had)
		{
			Debug.Log("[FreeBuild] Day end: closed state removed (" + why + ").");
		}
	}
}

/// <summary>
/// Host: sends the closed banner to vanilla's start-day view on every game instance (the same view
/// data vanilla's <c>StartDayWarningView.UpdateView</c> sends at night: every player's input, pause,
/// players holding an appliance) and reads the view's "everyone ready, bar full" answer.
/// The warning is vanilla's <c>PlayersNotReady</c> (so the view runs its own ready logic unchanged:
/// K toggles a player's tick, the bar fills while every player is ticked); <c>WarningLevel</c> carries
/// <see cref="DayEndRules.ClosedMarker"/> so <see cref="DayEndBanner"/> shows the closed texts.
/// The view's answers arrive at vanilla's <c>UpdateView</c> (the only handler of that answer type);
/// vanilla only reads answers of its own entities, the ones of the closed banner are taken from its
/// list here.
/// </summary>
public class DayEndViewSystem : IncrementalViewSystemBase<StartDayWarningView.ViewData>, IModSystem
{
	private EntityQuery Views;

	private EntityQuery HoldingSomething;

	private HashSet<int> ClearReady = new HashSet<int>();

	private static FieldInfo UpdatesField;

	private static bool UpdatesBroken;

	protected override void Initialise()
	{
		base.Initialise();
		Views = GetEntityQuery(typeof(SDayEndClosed), typeof(CLinkedView), typeof(CCapturedUserInput));
		HoldingSomething = GetEntityQuery(typeof(CHeldAppliance), typeof(CHeldBy));
	}

	protected override void OnUpdate()
	{
		HashSet<int> clear = new HashSet<int>();
		using (NativeArray<CHeldBy> held = HoldingSomething.ToComponentDataArray<CHeldBy>(Allocator.Temp))
		{
			foreach (CHeldBy h in held)
			{
				if (Require(h.Holder, out CPlayer player))
				{
					clear.Add(player.ID);
				}
			}
		}
		if (!clear.SetEquals(ClearReady))
		{
			ClearReady = clear;
		}
		bool release = false;
		using (NativeArray<Entity> entities = Views.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in entities)
			{
				CLinkedView linked = base.EntityManager.GetComponentData<CLinkedView>(e);
				DynamicBuffer<CCapturedUserInput> captured = base.EntityManager.GetBuffer<CCapturedUserInput>(e);
				List<PlayerInputData> inputs = base.EntityManager.GatherInputs(captured);
				SendUpdate(linked.Identifier, new StartDayWarningView.ViewData
				{
					Warning = StartDayWarning.PlayersNotReady,
					WarningLevel = (WarningLevel)DayEndRules.ClosedMarker,
					Inputs = inputs,
					Paused = base.Time.IsPaused,
					IsNight = true,
					ClearReadyState = ClearReady
				});
				DayEndMode.BannerUpdates++;
				DayEndMode.LastInputs = inputs.Count;
				if (TakeAnswer(linked.Identifier, out bool complete))
				{
					DayEndMode.Answers++;
					release |= complete;
				}
			}
		}
		if (release)
		{
			(DayEndHoldSystem.Current ?? base.World.GetExistingSystem<DayEndHoldSystem>())?.Release();
		}
	}

	/// <summary>Takes the closed banner's answers out of vanilla's answer list (last one wins, as in vanilla).</summary>
	private bool TakeAnswer(ViewIdentifier id, out bool complete)
	{
		complete = false;
		if (UpdatesBroken)
		{
			return false;
		}
		try
		{
			StartDayWarningView.UpdateView vanilla = base.World.GetExistingSystem<StartDayWarningView.UpdateView>();
			if (vanilla == null)
			{
				return false;
			}
			if (UpdatesField == null)
			{
				UpdatesField = typeof(ResponsiveViewSystemBase<StartDayWarningView.ViewData, StartDayWarningView.ResponseData>).GetField("Updates", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			}
			if (!(UpdatesField?.GetValue(vanilla) is List<KeyValuePair<ViewIdentifier, StartDayWarningView.ResponseData>> updates))
			{
				throw new MissingFieldException("ResponsiveViewSystemBase.Updates");
			}
			bool found = false;
			for (int i = updates.Count - 1; i >= 0; i--)
			{
				if (updates[i].Key == id)
				{
					if (!found)
					{
						complete = updates[i].Value.IsComplete;
						found = true;
					}
					updates.RemoveAt(i);
				}
			}
			return found;
		}
		catch (Exception ex)
		{
			UpdatesBroken = true;
			Debug.LogError("[FreeBuild] Day end: cannot read the ready answers, the closed state ends at once: " + ex.Message);
			DayEndMode.AnswersBroken = true;
			return false;
		}
	}
}
