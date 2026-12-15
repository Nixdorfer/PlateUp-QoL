using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Builder.Options;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder.GameMode;

/// <summary>
/// Game modes (F1 › Gameplay › General, setting <c>builder.gameMode</c>, the host's value applies; replaces the batch 1/2 softcore Bool).
/// Everything runs in the host's simulation and reads the setting every frame (hot switch); clients only show texts
/// (<see cref="RetryPopupText"/>, negative money popups) and read the host's value from Core's <c>cfg.snapshot</c>.
/// <list type="bullet">
/// <item>vanilla: untouched (<c>RescuedByDay</c> sees 3, every other patch returns at once);</item>
/// <item>softcore: <see cref="DayLimitPatch"/> makes every day retryable (unchanged from batch 1/2);</item>
/// <item>long run: <see cref="LongRunPatches"/> — no life is ever lost, impatient groups and the queue's front group just leave,
/// <see cref="LongRunPenaltySystem"/> charges ceil(meal price × k) coins (k = <c>builder.gameMode.longRunPenalty</c>, 0 = none).</item>
/// </list>
/// Builder module off (QolGate) = vanilla in every mode.
/// </summary>
public static class GameModeRuntime
{
	/// <summary>Self-test override of the host's mode (null = setting).</summary>
	public static GameModeKind? TestOverride;

	/// <summary>Self-test override of the penalty factor (null = setting).</summary>
	public static float? TestPenalty;

	/// <summary>Number of patched comparisons in <c>RescuedByDay</c> (1 when the game matches the expected code).</summary>
	public static int PatchSites { get; internal set; } = -1;

	private static bool Initialized;

	private static float LastError = -100f;

	/// <summary>Mode of the host's simulation (setting or test override; vanilla when the Builder module is off).</summary>
	public static GameModeKind Mode
	{
		get
		{
			if (!QolGate.Builder)
			{
				return GameModeKind.Vanilla;
			}
			if (TestOverride.HasValue)
			{
				return TestOverride.Value;
			}
			return BuilderSettings.GameMode == null ? GameModeKind.Vanilla : GameModeRules.Parse(BuilderSettings.GameMode.Value);
		}
	}

	/// <summary>Raw penalty factor (setting or test override).</summary>
	public static float PenaltyFactor => TestPenalty ?? (BuilderSettings.LongRunPenalty?.Value ?? GameModeRules.PenaltyDefault);

	/// <summary>Called by the patched <c>RescuedByDay</c> instead of the constant 3.</summary>
	[QolPatchCallback]
	public static int LastRetryDay()
	{
		if (!QolGate.Builder)
		{
			return GameModeRules.VanillaLastRetryDay;
		}
		try
		{
			return GameModeRules.LastRetryDay(GameModeRules.Current);
		}
		catch
		{
			return GameModeRules.VanillaLastRetryDay;
		}
	}

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		GameModeRules.CurrentProvider = () => Mode;
		GameModeRules.PenaltyFactorProvider = () => PenaltyFactor;
		try
		{
			DayLimitPatch.Apply();
			LongRunPatches.Apply();
			Application.onBeforeRender += Tick;
			Debug.Log("[QoL/GameMode] ready (day-limit sites " + PatchSites + ", long-run patches " + string.Join(", ", LongRunPatches.Installed) + ").");
		}
		catch (Exception ex)
		{
			Debug.LogError("[QoL/GameMode] unavailable: " + ex);
		}
	}

	/// <summary>Every frame on every player: the retry popup's text follows the effective mode (host's value on clients).</summary>
	private static void Tick()
	{
		try
		{
			// Options are built on the first frame, after every mod (PreferenceSystem included) has activated (idempotent; LocalPointer
			// also calls it, but only exists when the pointer feature initialised: day-end, item swap, collision and camera options need it anyway).
			PointerOptions.Register();
			RetryPopupText.Update(GameModeRules.ModPopupText(GameModeRules.Current));
		}
		catch (Exception ex)
		{
			if (Time.realtimeSinceStartup - LastError > 30f)
			{
				LastError = Time.realtimeSinceStartup;
				Debug.LogWarning("[QoL/GameMode] tick: " + ex.Message);
			}
		}
	}
}

/// <summary>
/// <c>CheckGameOverFromLife.RescuedByDay</c>: <c>if (SDay.Day &lt;= 3)</c> becomes <c>if (SDay.Day &lt;= GameModeRuntime.LastRetryDay())</c>
/// (3 unless softcore). Own Harmony instance: a failure after a game update only disables softcore.
/// </summary>
public static class DayLimitPatch
{
	public const string HarmonyId = "nixdorfer.plateup.qol.builder.gamemode.daylimit";

	public static void Apply()
	{
		try
		{
			MethodInfo target = AccessTools.DeclaredMethod(typeof(CheckGameOverFromLife), "RescuedByDay");
			if (target == null)
			{
				GameModeRuntime.PatchSites = 0;
				Debug.LogError("[QoL/GameMode] CheckGameOverFromLife.RescuedByDay not found; softcore has no effect.");
				return;
			}
			new Harmony(HarmonyId).Patch(target, transpiler: new HarmonyMethod(AccessTools.Method(typeof(DayLimitPatch), nameof(Transpiler))));
		}
		catch (Exception ex)
		{
			GameModeRuntime.PatchSites = 0;
			Debug.LogError("[QoL/GameMode] patching CheckGameOverFromLife.RescuedByDay failed; softcore has no effect. " + ex);
		}
	}

	[QolGateExempt("Runs once at patch time; the call it inserts (GameModeRuntime.LastRetryDay) checks the gate on every use.")]
	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> code = new List<CodeInstruction>(instructions);
		FieldInfo dayField = AccessTools.Field(typeof(SDay), nameof(SDay.Day));
		MethodInfo limit = AccessTools.Method(typeof(GameModeRuntime), nameof(GameModeRuntime.LastRetryDay));
		int sites = 0;
		for (int i = 1; i < code.Count; i++)
		{
			if (code[i - 1].LoadsField(dayField) && code[i].LoadsConstant(GameModeRules.VanillaLastRetryDay))
			{
				CodeInstruction call = new CodeInstruction(OpCodes.Call, limit);
				call.labels.AddRange(code[i].labels);
				call.blocks.AddRange(code[i].blocks);
				code[i] = call;
				sites++;
			}
		}
		GameModeRuntime.PatchSites = sites;
		if (sites != 1)
		{
			Debug.LogError("[QoL/GameMode] expected 1 day-limit comparison in CheckGameOverFromLife.RescuedByDay, found " + sites + (sites == 0 ? "; softcore has no effect." : "."));
		}
		return code;
	}
}

/// <summary>
/// Long-run patches (host simulation; each one returns at once unless the Builder gate is open and the mode is long run).
/// <list type="table">
/// <item>L1 <c>HandleLifeLoseEvent.OnUpdate</c> prefix: destroy the <c>CLoseLifeEvent</c>s, skip vanilla (lives never drop).</item>
/// <item>L2 <c>CheckGameOverFromLife.OnUpdate</c> prefix: lives ≤ 0 anyway (another mod / a direct write) → refill, skip vanilla (no game over, no retry).</item>
/// <item>L3 <c>UpdateCustomerImpatience</c> lambda postfix: the group whose patience ran out this frame → <see cref="LongRunPenaltySystem.Pending"/>.</item>
/// <item>L5 <c>UpdateQueuePatience.OnUpdate</c> prefix + postfix: the queue ran out (vanilla made a <c>CLoseLifeEvent</c>) → the front group leaves
/// (<c>CGroupStartLeaving</c>, the same path vanilla's game over uses) and is charged like a group that never ordered.</item>
/// <item><c>MoneyPopupView.UpdateData</c> postfix (every player): vanilla prints "-" + amount, which reads "--5" for a negative amount → "-5".</item>
/// </list>
/// Each patch is installed on its own: a missing target only disables that part (L3 falls back to a query in the system).
/// </summary>
public static class LongRunPatches
{
	public const string HarmonyId = "nixdorfer.plateup.qol.builder.gamemode.longrun";

	public static readonly List<string> Installed = new List<string>();

	public static readonly List<string> Failed = new List<string>();

	public const int PatchCount = 5;

	/// <summary>L3 is installed (otherwise <see cref="LongRunPenaltySystem"/> uses its query fallback).</summary>
	public static bool ImpatienceHooked { get; private set; }

	/// <summary>Self-test counters.</summary>
	public static int LifeEventsSwallowed;

	public static int LivesRefilled;

	public static int QueueLeaves;

	/// <summary>The group the last queue timeout sent away (self-test).</summary>
	public static Entity LastQueueLeaver;

	public static int PopupsFixed;

	private static AccessTools.FieldRef<HandleLifeLoseEvent, EntityQuery> LifeQuery;

	private static AccessTools.FieldRef<MoneyPopupView, TextMeshPro> PopupValue;

	private static readonly WorldQueries Queries = new WorldQueries();

	private static bool Active => QolGate.Builder && GameModeRules.Current == GameModeKind.LongRun;

	public static void Apply()
	{
		Harmony harmony = new Harmony(HarmonyId);
		Patch(harmony, "HandleLifeLoseEvent.OnUpdate", () => AccessTools.DeclaredMethod(typeof(HandleLifeLoseEvent), "OnUpdate"), prefix: nameof(LifeLosePrefix), before: () => LifeQuery = AccessTools.FieldRefAccess<HandleLifeLoseEvent, EntityQuery>("Query"));
		Patch(harmony, "CheckGameOverFromLife.OnUpdate", () => AccessTools.DeclaredMethod(typeof(CheckGameOverFromLife), "OnUpdate"), prefix: nameof(GameOverPrefix));
		Patch(harmony, "UpdateCustomerImpatience.lambda", ImpatienceBody, postfix: nameof(ImpatiencePostfix));
		ImpatienceHooked = Installed.Contains("UpdateCustomerImpatience.lambda");
		Patch(harmony, "UpdateQueuePatience.OnUpdate", () => AccessTools.DeclaredMethod(typeof(UpdateQueuePatience), "OnUpdate"), prefix: nameof(QueuePrefix), postfix: nameof(QueuePostfix));
		Patch(harmony, "MoneyPopupView.UpdateData", () => AccessTools.DeclaredMethod(typeof(MoneyPopupView), "UpdateData", new Type[1] { typeof(MoneyPopupView.ViewData) }), postfix: nameof(MoneyPopupPostfix), before: () => PopupValue = AccessTools.FieldRefAccess<MoneyPopupView, TextMeshPro>("Value"));
	}

	private static MethodInfo ImpatienceBody()
	{
		Type job = AccessTools.FirstInner(typeof(UpdateCustomerImpatience), t => t.Name.Contains("LambdaJob0"));
		return job == null ? null : AccessTools.Method(job, "OriginalLambdaBody");
	}

	private static void Patch(Harmony harmony, string name, Func<MethodInfo> target, string prefix = null, string postfix = null, Action before = null)
	{
		try
		{
			MethodInfo m = target();
			if (m == null)
			{
				throw new MissingMethodException(name);
			}
			before?.Invoke();
			harmony.Patch(m, prefix: prefix == null ? null : new HarmonyMethod(AccessTools.Method(typeof(LongRunPatches), prefix)), postfix: postfix == null ? null : new HarmonyMethod(AccessTools.Method(typeof(LongRunPatches), postfix)));
			Installed.Add(name);
		}
		catch (Exception ex)
		{
			Failed.Add(name);
			Debug.LogError("[QoL/GameMode] long run: " + name + " not patched (" + ex.Message + "); that part of long run is off.");
		}
	}

	// ------------------------------------------------------------------ L1

	public static bool LifeLosePrefix(HandleLifeLoseEvent __instance)
	{
		if (!QolGate.Builder || !Active)
		{
			return true;
		}
		try
		{
			EntityQuery q = LifeQuery(__instance);
			int n = q.CalculateEntityCount();
			if (n > 0)
			{
				__instance.EntityManager.DestroyEntity(q);
				LifeEventsSwallowed += n;
			}
			return false;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/GameMode] long run: life events not swallowed: " + ex.Message);
			return true;
		}
	}

	// ------------------------------------------------------------------ L2

	public static bool GameOverPrefix(CheckGameOverFromLife __instance)
	{
		if (!QolGate.Builder || !Active)
		{
			return true;
		}
		try
		{
			EntityQuery q = Queries.Get(__instance.World, typeof(SKitchenStatus));
			if (q.CalculateEntityCount() != 1)
			{
				return true;
			}
			SKitchenStatus status = q.GetSingleton<SKitchenStatus>();
			if (status.RemainingLives > 0)
			{
				return true;
			}
			status.RemainingLives = Math.Max(1, status.TotalLives);
			q.SetSingleton(status);
			LivesRefilled++;
			return false;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/GameMode] long run: game-over guard failed: " + ex.Message);
			return true;
		}
	}

	// ------------------------------------------------------------------ L3

	/// <summary>Same condition vanilla uses right after this body ran: active patience at or below 0 → the group starts leaving.</summary>
	public static void ImpatiencePostfix(Entity e, ref CPatience patience)
	{
		if (!QolGate.Builder || !Active)
		{
			return;
		}
		if (patience.Active && patience.RemainingTime <= 0f)
		{
			LongRunPenaltySystem.Enqueue(e, LeaveReason.Impatient);
		}
	}

	// ------------------------------------------------------------------ L5

	public static void QueuePrefix(UpdateQueuePatience __instance, out int __state)
	{
		__state = -1;
		if (!QolGate.Builder || !Active)
		{
			return;
		}
		try
		{
			__state = Queries.Get(__instance.World, typeof(CLoseLifeEvent)).CalculateEntityCount();
		}
		catch
		{
			__state = -1;
		}
	}

	public static void QueuePostfix(UpdateQueuePatience __instance, int __state)
	{
		if (!QolGate.Builder || __state < 0 || !Active)
		{
			return;
		}
		try
		{
			World world = __instance.World;
			if (Queries.Get(world, typeof(CLoseLifeEvent)).CalculateEntityCount() <= __state)
			{
				return;
			}
			EntityManager em = __instance.EntityManager;
			EntityQuery marker = Queries.Get(world, typeof(SQueueMarker));
			if (marker.CalculateEntityCount() != 1)
			{
				return;
			}
			Entity m = marker.GetSingletonEntity();
			if (!em.HasComponent<CQueue>(m))
			{
				return;
			}
			DynamicBuffer<CQueue> queue = em.GetBuffer<CQueue>(m);
			for (int i = 0; i < queue.Length; i++)
			{
				Entity group = queue[i].Member;
				if (em.Exists(group) && em.HasComponent<CCustomerGroup>(group) && !em.HasComponent<CGroupStartLeaving>(group) && !em.HasComponent<CGroupLeaving>(group))
				{
					em.AddComponent<CGroupStartLeaving>(group);
					QueueLeaves++;
					LastQueueLeaver = group;
					LongRunPenaltySystem.Enqueue(group, LeaveReason.Queue);
					break;
				}
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/GameMode] long run: queue front group not sent away: " + ex.Message);
		}
	}

	// ------------------------------------------------------------------ money popup

	public static void MoneyPopupPostfix(MoneyPopupView __instance, MoneyPopupView.ViewData view_data)
	{
		if (!QolGate.Builder || view_data.Amount >= 0 || PopupValue == null)
		{
			return;
		}
		try
		{
			TextMeshPro value = PopupValue(__instance);
			if (value != null)
			{
				value.text = "-" + (-(long)view_data.Amount);
				PopupsFixed++;
			}
		}
		catch
		{
		}
	}
}

/// <summary>Cached singleton/count queries per world (patches have no query fields of their own).</summary>
internal sealed class WorldQueries
{
	private World World;

	private readonly Dictionary<Type, EntityQuery> Cache = new Dictionary<Type, EntityQuery>();

	public EntityQuery Get(World world, Type component)
	{
		if (!ReferenceEquals(world, World))
		{
			World = world;
			Cache.Clear();
		}
		if (!Cache.TryGetValue(component, out EntityQuery q))
		{
			q = Cache[component] = world.EntityManager.CreateEntityQuery(component);
		}
		return q;
	}
}
