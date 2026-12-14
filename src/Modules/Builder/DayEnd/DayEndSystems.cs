using System;
using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder.DayEnd;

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
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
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
/// list here. After the closed banner is gone its view keeps answering until its destruction reaches it
/// (in multiplayer for a client's latency); those late answers are taken out for
/// <see cref="RetireSeconds"/> so vanilla's list never keeps them (vanilla only clears its own ids).
/// Always updates: the clean-up must run on the frames after the closed entity is gone.
/// </summary>
[AlwaysUpdateSystem]
public class DayEndViewSystem : IncrementalViewSystemBase<StartDayWarningView.ViewData>, IModSystem
{
	/// <summary>How long late answers of a gone closed banner are removed (real seconds).</summary>
	public const float RetireSeconds = 10f;

	private EntityQuery Views;

	private EntityQuery HoldingSomething;

	private EntityQuery VanillaWarnings;

	private HashSet<int> ClearReady = new HashSet<int>();

	/// <summary>Closed banners' view ids served by this system -> last real time they were live.</summary>
	private readonly Dictionary<ViewIdentifier, float> Served = new Dictionary<ViewIdentifier, float>();

	private readonly List<ViewIdentifier> Retire = new List<ViewIdentifier>();

	private static FieldInfo UpdatesField;

	private static bool UpdatesBroken;

	/// <summary>Self-test: view id of the last closed banner, and late answers removed after it was gone.</summary>
	public static ViewIdentifier LastClosedView;

	public static int LateAnswersRemoved;

	protected override void Initialise()
	{
		base.Initialise();
		Views = GetEntityQuery(typeof(SDayEndClosed), typeof(CLinkedView), typeof(CCapturedUserInput));
		HoldingSomething = GetEntityQuery(typeof(CHeldAppliance), typeof(CHeldBy));
		VanillaWarnings = GetEntityQuery(typeof(SStartDayWarnings), typeof(CLinkedView));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (Views.IsEmpty && HoldingSomething.IsEmpty && Served.Count == 0)
		{
			return;
		}
		UpdateClosed();
	}

	private void UpdateClosed()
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
		float now = UnityEngine.Time.realtimeSinceStartup;
		using (NativeArray<Entity> entities = Views.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in entities)
			{
				CLinkedView linked = base.EntityManager.GetComponentData<CLinkedView>(e);
				Served[linked.Identifier] = now;
				LastClosedView = linked.Identifier;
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
		RemoveLateAnswers(now);
	}

	/// <summary>
	/// Late answers of closed banners that are gone (released, dropped, night began): removed from vanilla's
	/// list for <see cref="RetireSeconds"/>. View ids only grow, so a gone id is never vanilla's own; the
	/// ids of vanilla's live start-day entities are skipped anyway.
	/// </summary>
	private void RemoveLateAnswers(float now)
	{
		if (Served.Count == 0)
		{
			return;
		}
		HashSet<ViewIdentifier> live = new HashSet<ViewIdentifier>();
		using (NativeArray<CLinkedView> linked = Views.ToComponentDataArray<CLinkedView>(Allocator.Temp))
		{
			foreach (CLinkedView l in linked)
			{
				live.Add(l.Identifier);
			}
		}
		using (NativeArray<CLinkedView> linked = VanillaWarnings.ToComponentDataArray<CLinkedView>(Allocator.Temp))
		{
			foreach (CLinkedView l in linked)
			{
				live.Add(l.Identifier);
			}
		}
		Retire.Clear();
		foreach (KeyValuePair<ViewIdentifier, float> s in Served)
		{
			if (live.Contains(s.Key))
			{
				continue;
			}
			LateAnswersRemoved += RemoveAnswers(s.Key, out _);
			if (now - s.Value > RetireSeconds)
			{
				Retire.Add(s.Key);
			}
		}
		foreach (ViewIdentifier id in Retire)
		{
			Served.Remove(id);
		}
	}

	/// <summary>Takes the closed banner's answers out of vanilla's answer list (last one wins, as in vanilla).</summary>
	private bool TakeAnswer(ViewIdentifier id, out bool complete)
	{
		return RemoveAnswers(id, out complete) > 0;
	}

	/// <summary>Removes every answer of a view from vanilla's list; <paramref name="complete"/> = the last one's IsComplete.</summary>
	private int RemoveAnswers(ViewIdentifier id, out bool complete)
	{
		complete = false;
		List<KeyValuePair<ViewIdentifier, StartDayWarningView.ResponseData>> updates = VanillaAnswers(base.World);
		if (updates == null)
		{
			return 0;
		}
		int removed = 0;
		for (int i = updates.Count - 1; i >= 0; i--)
		{
			if (updates[i].Key == id)
			{
				if (removed == 0)
				{
					complete = updates[i].Value.IsComplete;
				}
				updates.RemoveAt(i);
				removed++;
			}
		}
		return removed;
	}

	/// <summary>Answers of vanilla's <c>StartDayWarningView.UpdateView</c> (its protected list), null when unreadable.</summary>
	public static List<KeyValuePair<ViewIdentifier, StartDayWarningView.ResponseData>> VanillaAnswers(World world)
	{
		if (UpdatesBroken || world == null)
		{
			return null;
		}
		try
		{
			StartDayWarningView.UpdateView vanilla = world.GetExistingSystem<StartDayWarningView.UpdateView>();
			if (vanilla == null)
			{
				return null;
			}
			if (UpdatesField == null)
			{
				UpdatesField = typeof(ResponsiveViewSystemBase<StartDayWarningView.ViewData, StartDayWarningView.ResponseData>).GetField("Updates", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			}
			if (!(UpdatesField?.GetValue(vanilla) is List<KeyValuePair<ViewIdentifier, StartDayWarningView.ResponseData>> updates))
			{
				throw new MissingFieldException("ResponsiveViewSystemBase.Updates");
			}
			return updates;
		}
		catch (Exception ex)
		{
			UpdatesBroken = true;
			Debug.LogError("[FreeBuild] Day end: cannot read the ready answers, the closed state ends at once: " + ex.Message);
			DayEndMode.AnswersBroken = true;
			return null;
		}
	}
}
