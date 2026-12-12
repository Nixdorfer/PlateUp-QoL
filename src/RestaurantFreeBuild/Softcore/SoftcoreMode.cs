using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kitchen;
using RestaurantFreeBuild.Options;
using UnityEngine;

namespace RestaurantFreeBuild.Softcore;

/// <summary>
/// Softcore mode: a lost day can be retried on every day, exactly like vanilla's early-day
/// protection (days 1–3). Vanilla flow, unchanged: <c>CheckGameOverFromLife</c> sees no lives left,
/// <c>RescuedByDay</c> adds <c>COfferRestartDay</c> and refills the lives, <c>RestartDayPopup</c> asks
/// "retry?"; accept → <c>RestartDay</c> loads the full autosave written by <c>StartNewDay</c> when the
/// day began (written every day outside practice mode); decline → normal game over.
/// The only change is the constant 3 in <c>SDay.Day &lt;= 3</c> (see <see cref="DayLimitPatch"/>).
/// The host's option decides (the check runs only in the host's simulation); clients see the host's
/// value in their menu and may switch it (request "fb.softcore.set").
/// </summary>
public static class SoftcoreMode
{
	/// <summary>Self-test override of the host's option (null = use the option).</summary>
	public static bool? TestOverride;

	/// <summary>Number of patched comparisons (1 when the game matches the expected code).</summary>
	public static int PatchSites { get; internal set; } = -1;

	private static bool Initialized;

	private static float NextPush;

	private static bool? LastPushed;

	private static bool? HostValue;

	private static float HostReceived = -100f;

	private static readonly SoftcoreMirror Mirror = new SoftcoreMirror();

	/// <summary>The local option (on the host this is the value that applies).</summary>
	public static bool LocalOption => PointerOptions.GetOption(SoftcoreRules.Key, SoftcoreRules.Default);

	/// <summary>Value used by the host's simulation.</summary>
	public static bool Enabled => TestOverride ?? LocalOption;

	/// <summary>Host's value as last pushed, if fresh (clients); null otherwise.</summary>
	public static bool? FreshHostValue => HostValue.HasValue && Time.realtimeSinceStartup - HostReceived < SoftcoreRules.HostValueTtl ? HostValue : null;

	/// <summary>The value that applies to the current game, as far as this player knows.</summary>
	public static bool Effective => NetChannel.IsAuthority ? Enabled : (FreshHostValue ?? Enabled);

	/// <summary>Called by the patched <c>RescuedByDay</c> instead of the constant 3.</summary>
	public static int LastRetryDay()
	{
		try
		{
			return SoftcoreRules.LastRetryDay(Enabled);
		}
		catch
		{
			return SoftcoreRules.VanillaLastRetryDay;
		}
	}

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		NetChannel.RegisterHandler(SoftcoreRules.SetOp, HandleSet);
		NetChannel.Subscribe(SoftcoreRules.Topic, OnHostValue);
		Application.onBeforeRender += Tick;
		Debug.Log("[FreeBuild] Softcore mode ready (patched comparisons: " + PatchSites + ").");
	}

	/// <summary>Host: a player switched the option.</summary>
	private static void HandleSet(NetRequest req)
	{
		bool? value = SoftcoreRules.Decode(req.Payload);
		if (!value.HasValue)
		{
			req.Reply(ok: false, null, "bad value");
			return;
		}
		PointerOptions.SetOption(SoftcoreRules.Key, value.Value);
		Debug.Log("[FreeBuild] Softcore mode set to " + SoftcoreRules.Encode(value.Value) + " by a player request.");
		PushNow();
		req.Reply(ok: true, SoftcoreRules.Encode(Enabled));
	}

	private static void OnHostValue(string payload)
	{
		bool? value = SoftcoreRules.Decode(payload);
		if (value.HasValue)
		{
			HostValue = value;
			HostReceived = Time.realtimeSinceStartup;
		}
	}

	private static void PushNow()
	{
		NextPush = 0f;
		LastPushed = null;
	}

	private static void Tick()
	{
		try
		{
			// Options are built on the first frame, after every mod (PreferenceSystem included) has activated.
			PointerOptions.Register();
			float now = Time.realtimeSinceStartup;
			if (NetChannel.IsAuthority)
			{
				bool value = Enabled;
				if (now >= NextPush || LastPushed != value)
				{
					NextPush = now + SoftcoreRules.PushInterval;
					LastPushed = value;
					NetChannel.Push(SoftcoreRules.Topic, SoftcoreRules.Encode(value));
				}
			}
			else
			{
				LastPushed = null;
			}
			if (!PointerOptions.PreferenceSystemAvailable)
			{
				return;
			}
			bool remote = !NetChannel.IsAuthority && NetChannel.Connected;
			SoftcoreAction action = Mirror.Step(remote, remote ? FreshHostValue : null, LocalOption, now);
			if (action.SetLocal.HasValue)
			{
				PointerOptions.SetOption(SoftcoreRules.Key, action.SetLocal.Value);
			}
			if (action.Request.HasValue)
			{
				NetChannel.Send(SoftcoreRules.SetOp, SoftcoreRules.Encode(action.Request.Value), delegate(NetMessage m)
				{
					if (m.Ok)
					{
						OnHostValue(m.Payload);
					}
				});
			}
		}
		catch (Exception ex)
		{
			if (Time.realtimeSinceStartup - LastError > 30f)
			{
				LastError = Time.realtimeSinceStartup;
				Debug.LogWarning("[FreeBuild] Softcore tick: " + ex.Message);
			}
		}
	}

	private static float LastError = -100f;
}

/// <summary>
/// <c>CheckGameOverFromLife.RescuedByDay</c>: <c>if (SDay.Day &lt;= 3)</c> becomes
/// <c>if (SDay.Day &lt;= SoftcoreMode.LastRetryDay())</c> (3 when softcore is off).
/// </summary>
[HarmonyPatch(typeof(CheckGameOverFromLife), "RescuedByDay")]
public static class DayLimitPatch
{
	/// <summary>A renamed method after a game update only disables softcore, not the whole mod.</summary>
	public static bool Prepare()
	{
		bool found = AccessTools.DeclaredMethod(typeof(CheckGameOverFromLife), "RescuedByDay") != null;
		if (!found)
		{
			SoftcoreMode.PatchSites = 0;
			Debug.LogError("[FreeBuild] Softcore: CheckGameOverFromLife.RescuedByDay not found; softcore mode has no effect.");
		}
		return found;
	}

	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> code = new List<CodeInstruction>(instructions);
		FieldInfo dayField = AccessTools.Field(typeof(SDay), nameof(SDay.Day));
		MethodInfo limit = AccessTools.Method(typeof(SoftcoreMode), nameof(SoftcoreMode.LastRetryDay));
		int sites = 0;
		for (int i = 1; i < code.Count; i++)
		{
			if (code[i - 1].LoadsField(dayField) && code[i].LoadsConstant(SoftcoreRules.VanillaLastRetryDay))
			{
				CodeInstruction call = new CodeInstruction(OpCodes.Call, limit);
				call.labels.AddRange(code[i].labels);
				call.blocks.AddRange(code[i].blocks);
				code[i] = call;
				sites++;
			}
		}
		SoftcoreMode.PatchSites = sites;
		if (sites != 1)
		{
			Debug.LogError("[FreeBuild] Softcore: expected 1 day-limit comparison in CheckGameOverFromLife.RescuedByDay, found " + sites + (sites == 0 ? "; softcore mode has no effect." : "."));
		}
		return code;
	}
}
