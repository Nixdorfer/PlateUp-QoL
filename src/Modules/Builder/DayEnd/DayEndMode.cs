using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Builder.Options;
using UnityEngine;

namespace PlateUpQoL.Builder.DayEnd;

/// <summary>
/// "End the day manually" (option <see cref="DayEndRules.Key"/>, default on, the host's value applies).
/// When the day's service is over, vanilla goes straight into the night (preparation). With this
/// option the restaurant is "closed for today" first: a banner at the top (vanilla's start-day ready
/// bar), everyone keeps working in the kitchen, and the night starts once every player readied up
/// with the ready key (K) - the same key, ticks and bar as at the start of a day. Then vanilla's own
/// end of day runs unchanged (end-of-day popup and money, cards, autosave, build mode, ...).
/// Switching the option off while closed ends the day at once (vanilla). Self-contained module:
/// <see cref="DayEndHoldSystem"/> (host decision), <see cref="DayEndViewSystem"/> (banner + answers),
/// <see cref="DayEndBanner"/> (texts on every game instance).
/// </summary>
public static class DayEndMode
{
	/// <summary>Self-test override of the host's option (null = use the option).</summary>
	public static bool? TestOverride;

	public static readonly List<string> Patched = new List<string>();

	public const int PatchCount = 3;

	private static bool Initialized;

	/// <summary>Counters for the self-test.</summary>
	public static int Entered;

	public static int EnteredDay = -1;

	public static int ReleasedCount;

	public static int ReleasedRuns;

	public static int Dropped;

	public static int BannerUpdates;

	public static int Answers;

	public static int LastInputs;

	public static DayEndStep LastStep;

	/// <summary>The view's answers could not be read: never hold (a closed day could not end).</summary>
	public static bool AnswersBroken;

	public static bool LocalOption => PointerOptions.GetOption(DayEndRules.Key, DayEndRules.Default);

	/// <summary>Value used by the host's simulation (hot: read every frame).</summary>
	public static bool Enabled => !AnswersBroken && (TestOverride ?? LocalOption);

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		Harmony harmony = new Harmony("nixdorfer.plateup.qol.builder.dayend");
		Patch(harmony, "AdvanceTime.OnUpdate", () => AccessTools.DeclaredMethod(typeof(AdvanceTime), "OnUpdate"), prefix: Method(nameof(AdvanceTimePrefix)));
		Patch(harmony, "StartDayWarningView.UpdateData", () => AccessTools.DeclaredMethod(typeof(StartDayWarningView), "UpdateData", new Type[1] { typeof(StartDayWarningView.ViewData) }), postfix: new HarmonyMethod(AccessTools.Method(typeof(DayEndBanner), nameof(DayEndBanner.UpdateDataPostfix))));
		Patch(harmony, "StartDayWarningView.SetNextWarning", () => AccessTools.DeclaredMethod(typeof(StartDayWarningView), "SetNextWarning"), postfix: new HarmonyMethod(AccessTools.Method(typeof(DayEndBanner), nameof(DayEndBanner.SetNextWarningPostfix))));
		Application.onBeforeRender += DayEndBanner.Tick;
		Debug.Log("[FreeBuild] Day end ready (patches " + Patched.Count + "/" + PatchCount + ", option " + (LocalOption ? "on" : "off") + ").");
	}

	/// <summary>Host's <c>AdvanceTime</c>: false = skipped this frame (the day is closed).</summary>
	public static bool AdvanceTimePrefix(AdvanceTime __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		try
		{
			DayEndHoldSystem hold = __instance.World.GetExistingSystem<DayEndHoldSystem>();
			return hold == null || hold.BeforeAdvanceTime();
		}
		catch (Exception ex)
		{
			// Never block the day's end because of this mod.
			Debug.LogError("[FreeBuild] Day end: " + ex);
			AnswersBroken = true;
			return true;
		}
	}

	private static HarmonyMethod Method(string name)
	{
		return new HarmonyMethod(AccessTools.Method(typeof(DayEndMode), name));
	}

	private static void Patch(Harmony harmony, string label, Func<MethodBase> target, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
	{
		try
		{
			MethodBase original = target();
			if (original == null)
			{
				Debug.LogWarning("[FreeBuild] Day end: patch target not found: " + label);
				return;
			}
			harmony.Patch(original, prefix: prefix, postfix: postfix);
			Patched.Add(label);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Day end: could not patch " + label + ": " + ex.Message);
		}
	}
}
