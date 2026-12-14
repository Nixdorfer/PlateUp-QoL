using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Builder.Options;
using UnityEngine;

namespace PlateUpQoL.Builder.Softcore;

/// <summary>
/// Softcore mode: a lost day can be retried on every day, exactly like vanilla's early-day
/// protection (days 1–3). Vanilla flow, unchanged: <c>CheckGameOverFromLife</c> sees no lives left,
/// <c>RescuedByDay</c> adds <c>COfferRestartDay</c> and refills the lives, <c>RestartDayPopup</c> asks
/// "retry?"; accept → <c>RestartDay</c> loads the full autosave written by <c>StartNewDay</c> when the
/// day began (written every day outside practice mode); decline → normal game over.
/// The only change is the constant 3 in <c>SDay.Day &lt;= 3</c> (see <see cref="DayLimitPatch"/>).
/// The host's option decides (the check runs only in the host's simulation); clients see the host's
/// value in their menu and may switch it (request "fb.softcore.set"). The client's own value is kept
/// in <see cref="OwnBackupPath"/> while it mirrors the host and put back afterwards (also at the next
/// start if the game was closed in the host's game).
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

	private static bool StartupChecked;

	/// <summary>The player's own value while their menu shows the host's (see <see cref="SoftcoreMirror"/>).</summary>
	private static string OwnBackupPath => Path.Combine(Application.persistentDataPath, "FreeBuildSoftcoreOwn.txt");

	/// <summary>The local option (on the host this is the value that applies).</summary>
	public static bool LocalOption => PointerOptions.GetOption(SoftcoreRules.Key, SoftcoreRules.Default);

	/// <summary>Value used by the host's simulation.</summary>
	public static bool Enabled => TestOverride ?? LocalOption;

	/// <summary>Host's value as last pushed, if fresh (clients); null otherwise.</summary>
	public static bool? FreshHostValue => HostValue.HasValue && Time.realtimeSinceStartup - HostReceived < SoftcoreRules.HostValueTtl ? HostValue : null;

	/// <summary>Whether the retry popup shows the softcore text: host's own value, or on a client the host's pushed value.</summary>
	public static bool PopupSoftcore => NetChannel.IsAuthority ? Enabled : FreshHostValue ?? false;

	/// <summary>Called by the patched <c>RescuedByDay</c> instead of the constant 3.</summary>
	[global::PlateUpQoL.Core.QolPatchCallback]
	public static int LastRetryDay()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return SoftcoreRules.VanillaLastRetryDay;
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
		try
		{
			DayLimitPatch.Apply();
			NetChannel.RegisterHandler(SoftcoreRules.SetOp, HandleSet);
			NetChannel.Subscribe(SoftcoreRules.Topic, OnHostValue);
			Application.onBeforeRender += Tick;
			Debug.Log("[FreeBuild] Softcore mode ready (patched comparisons: " + PatchSites + ").");
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Softcore mode unavailable: " + ex);
		}
	}

	/// <summary>Start-up: put back the own value saved when the game was closed while mirroring a host.</summary>
	private static void RestoreOwnAfterRestart()
	{
		if (StartupChecked)
		{
			return;
		}
		StartupChecked = true;
		if (!File.Exists(OwnBackupPath))
		{
			return;
		}
		bool? own = SoftcoreRules.StartupRestore(File.ReadAllText(OwnBackupPath).Trim(), LocalOption);
		if (own.HasValue)
		{
			PointerOptions.SetOption(SoftcoreRules.Key, own.Value);
			Debug.Log("[FreeBuild] Softcore: own option restored (" + SoftcoreRules.Encode(own.Value) + ") after the game was closed in a host's game.");
		}
		File.Delete(OwnBackupPath);
	}

	private static void SaveOwn(bool value)
	{
		try
		{
			File.WriteAllText(OwnBackupPath, SoftcoreRules.Encode(value));
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Softcore: could not save own option: " + ex.Message);
		}
	}

	private static void ClearOwn()
	{
		try
		{
			File.Delete(OwnBackupPath);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Softcore: could not delete own option backup: " + ex.Message);
		}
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
			RetryPopupText.Update(PopupSoftcore);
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
			if (!remote && !Mirror.IsMirroring)
			{
				RestoreOwnAfterRestart();
			}
			SoftcoreAction action = Mirror.Step(remote, remote ? FreshHostValue : null, LocalOption, now);
			if (action.SaveOwn.HasValue)
			{
				SaveOwn(action.SaveOwn.Value);
			}
			if (action.ClearOwn)
			{
				ClearOwn();
			}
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
/// Applied by <see cref="Apply"/> with its own Harmony instance (not <c>PatchAll</c>), so any failure
/// after a game update (method renamed, IL changed, patching throws) only disables softcore mode.
/// </summary>
public static class DayLimitPatch
{
	public const string HarmonyId = "nixdorfer.plateup.qol.builder.softcore";

	public static void Apply()
	{
		try
		{
			MethodInfo target = AccessTools.DeclaredMethod(typeof(CheckGameOverFromLife), "RescuedByDay");
			if (target == null)
			{
				SoftcoreMode.PatchSites = 0;
				Debug.LogError("[FreeBuild] Softcore: CheckGameOverFromLife.RescuedByDay not found; softcore mode has no effect.");
				return;
			}
			new Harmony(HarmonyId).Patch(target, transpiler: new HarmonyMethod(AccessTools.Method(typeof(DayLimitPatch), nameof(Transpiler))));
		}
		catch (Exception ex)
		{
			SoftcoreMode.PatchSites = 0;
			Debug.LogError("[FreeBuild] Softcore: patching CheckGameOverFromLife.RescuedByDay failed; softcore mode has no effect. " + ex);
		}
	}

	[global::PlateUpQoL.Core.QolGateExempt("Runs once at patch time; the call it inserts (SoftcoreMode.LastRetryDay) checks the gate on every use.")]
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
