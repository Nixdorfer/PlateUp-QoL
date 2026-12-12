using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Controllers;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using KitchenMods;
using RestaurantFreeBuild.CameraControl;
using RestaurantFreeBuild.Pointer;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild.Crane;

/// <summary>
/// Build mode = the game's own "advanced build mode" (crane; vanilla PlateUp, unlocked by the HQ
/// franchise upgrade <c>CUpgradeAdvancedBuildMode</c>; players with <c>CIsCraneMode</c> get the
/// <c>PlayerCrane</c> view and move appliances with the mouse). Not provided by any mod: vanilla
/// <c>ActivateCraneModeViaPing</c> toggles it by holding the ping key (L) for 0.5 s and
/// <c>CreateCraneExplainer</c> puts the explainer appliance (the "excavator",
/// <c>AssetReference.AdvancedBuildModeIndicatorIngame</c>) next to the front door every night.
/// This feature changes it like this:
/// - every player starts each preparation phase (night in the restaurant, not practice) in build mode
///   (host, <see cref="CraneModeSystem"/>; no upgrade needed);
/// - Tab toggles character / build mode (keyboard; request on the shared channel, so clients too);
///   holding L no longer toggles for keyboard players (gamepad players keep the vanilla hold);
/// - K (ready) in build mode leaves build mode and readies up (<see cref="ConsentQueue"/>);
/// - the excavator is never created and existing ones (old saves) are removed;
/// - in build mode WASD pans the camera (<see cref="PointerCamera"/>) and the crane follows the mouse.
/// Every patch is applied on its own; a missing target only disables that part.
/// </summary>
public static class CraneFeature
{
	public const string HarmonyId = "local.restaurant.freebuild.crane";

	/// <summary>Channel op: toggle build mode of the listed player ids (request with reply).</summary>
	public const string OpToggle = "bm.toggle";

	/// <summary>Channel op: heartbeat listing the sender's keyboard + mouse player ids (notification).</summary>
	public const string OpKeyboard = "bm.kb";

	private static bool Initialized;

	/// <summary>Labels of the patches that were applied (self-test).</summary>
	public static readonly HashSet<string> Patched = new HashSet<string>();

	public static void Initialize()
	{
		if (Initialized)
		{
			return;
		}
		Initialized = true;
		Harmony harmony = new Harmony(HarmonyId);
		Patch(harmony, "CreateCraneExplainer.OnUpdate", () => AccessTools.DeclaredMethod(typeof(CreateCraneExplainer), "OnUpdate"), prefix: Method(nameof(SkipExplainer)));
		Patch(harmony, "ActivateCraneModeViaPing.OnUpdate", () => AccessTools.DeclaredMethod(typeof(ActivateCraneModeViaPing), "OnUpdate"), prefix: Method(nameof(HoldPrefix)));
		Patch(harmony, "PlayerCraneMovementComponent.UpdateMovement", () => AccessTools.DeclaredMethod(typeof(PlayerCraneMovementComponent), nameof(PlayerCraneMovementComponent.UpdateMovement)), prefix: Method(nameof(CraneMovementPrefix)));
		Patch(harmony, "StartDayWarningView.UpdateData", () => AccessTools.DeclaredMethod(typeof(StartDayWarningView), "UpdateData", new Type[1] { typeof(StartDayWarningView.ViewData) }), prefix: Method(nameof(ReadyPrefix)), postfix: Method(nameof(ReadyPostfix)));
		NetChannel.RegisterHandler(OpToggle, delegate(NetRequest request)
		{
			float now = Time.realtimeSinceStartup;
			foreach (int id in CraneMath.ParseIds(request.Payload))
			{
				CraneHost.Keyboard.Mark(id, now);
				CraneHost.RequestToggle(id);
			}
			if (!request.IsNotification)
			{
				request.Reply(ok: true);
			}
		});
		NetChannel.RegisterHandler(OpKeyboard, delegate(NetRequest request)
		{
			float now = Time.realtimeSinceStartup;
			foreach (int id in CraneMath.ParseIds(request.Payload))
			{
				CraneHost.Keyboard.Mark(id, now);
			}
		});
		Debug.Log("[FreeBuild] Build mode features loaded (" + Patched.Count + "/4 patches).");
	}

	// ---- vanilla systems ----

	/// <summary>Counts skipped explainer updates (self-test: the excavator is never created).</summary>
	public static int ExplainerSkips;

	public static bool SkipExplainer()
	{
		ExplainerSkips++;
		return false;
	}

	private static World HoldWorld;

	private static EntityQuery HoldQuery;

	/// <summary>
	/// Before vanilla's hold-to-toggle runs: keyboard players' hold progress is kept "deactivated", so
	/// holding L only pings (Tab toggles instead). Gamepad players are untouched (vanilla hold).
	/// </summary>
	public static void HoldPrefix(ComponentSystemBase __instance)
	{
		try
		{
			EntityManager em = __instance.EntityManager;
			if (HoldWorld != __instance.World)
			{
				HoldWorld = __instance.World;
				HoldQuery = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadWrite<CActivatingCraneMode>());
			}
			float now = Time.realtimeSinceStartup;
			using NativeArray<Entity> entities = HoldQuery.ToEntityArray(Allocator.Temp);
			foreach (Entity e in entities)
			{
				if (!CraneHost.Keyboard.IsKeyboard(em.GetComponentData<CPlayer>(e).ID, now))
				{
					continue;
				}
				CActivatingCraneMode c = em.GetComponentData<CActivatingCraneMode>(e);
				if (!c.IsDeactivated)
				{
					c.Deactivate();
					em.SetComponentData(e, c);
				}
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: hold-L filter failed: " + ex.Message);
		}
	}

	// ---- crane movement (every game instance, own players) ----

	private static class MoveRefs
	{
		public static readonly AccessTools.FieldRef<PlayerCraneMovementComponent, Vector2> RecentMouse = AccessTools.FieldRefAccess<PlayerCraneMovementComponent, Vector2>("RecentMousePosition");
	}

	private static bool MoveRefsBroken;

	/// <summary>
	/// Own crane: frozen while the layout editor (F8) owns the input; for keyboard + mouse players the
	/// crane always follows the mouse (vanilla only does so while the mouse moves, otherwise WASD moves
	/// it): WASD pans the camera instead, and the crane stays under the pointer while the view moves.
	/// </summary>
	public static bool CraneMovementPrefix(PlayerCraneMovementComponent __instance, bool is_my_player, int player_id)
	{
		if (!is_my_player)
		{
			return true;
		}
		CraneClient.MarkCrane(player_id);
		// The editor / channel / Tab tick normally runs from PlayerView.Update; this keeps it alive
		// even if a crane view is not a PlayerView (EditMode.Tick runs once per frame).
		EditMode.Tick();
		if (EditMode.IsActive || InputBlocker.IsBlocking)
		{
			__instance.IsMoving = false;
			return false;
		}
		if (!MoveRefsBroken && CraneClient.MouseDrives(player_id))
		{
			try
			{
				// Vanilla re-targets the mouse only after it moved a few pixels; pretend it always did.
				MoveRefs.RecentMouse(__instance) = EditInput.MousePosition + new Vector2(1000f, 1000f);
			}
			catch (Exception ex)
			{
				MoveRefsBroken = true;
				Debug.LogWarning("[FreeBuild] Build mode: crane mouse field not found: " + ex.Message);
			}
		}
		return true;
	}

	// ---- ready (K) in build mode (every game instance's copy of the start-day view) ----

	private static readonly ConditionalWeakTable<StartDayWarningView, ConsentQueue> Queues = new ConditionalWeakTable<StartDayWarningView, ConsentQueue>();

	private static class ViewRefs
	{
		public static readonly AccessTools.FieldRef<StartDayWarningView, ConsentElement> Consent = AccessTools.FieldRefAccess<StartDayWarningView, ConsentElement>("ConsentElement");
	}

	/// <summary>Players marked ready after leaving build mode with K (self-test).</summary>
	public static int ReadyApplied;

	/// <summary>Last start-day view seen (self-test).</summary>
	public static StartDayWarningView LastView;

	public static void ReadyPrefix(StartDayWarningView __instance, StartDayWarningView.ViewData view_data, out List<int> __state)
	{
		__state = null;
		try
		{
			LastView = __instance;
			if (view_data.Paused || view_data.Inputs == null)
			{
				return;
			}
			List<int> pressed = new List<int>();
			foreach (PlayerInputData input in view_data.Inputs)
			{
				if (input.Input.State.SecondaryAction1 == ButtonState.Pressed && !input.Input.IsCaptured)
				{
					pressed.Add(input.PlayerID);
				}
			}
			bool crane = view_data.Warning == StartDayWarning.PlayersInCraneMode;
			bool ready = view_data.Warning == StartDayWarning.PlayersNotReady || view_data.Warning == StartDayWarning.Ready;
			__state = Queues.GetOrCreateValue(__instance).Step(crane, ready, pressed);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: ready queue failed: " + ex.Message);
		}
	}

	public static void ReadyPostfix(StartDayWarningView __instance, StartDayWarningView.ViewData view_data, List<int> __state)
	{
		if (__state == null || __state.Count == 0 || view_data.Inputs == null)
		{
			return;
		}
		try
		{
			ConsentElement consent = ViewRefs.Consent(__instance);
			foreach (int id in __state)
			{
				if (view_data.Inputs.Exists(i => i.PlayerID == id))
				{
					consent.SetConsent(id, value: true);
					ReadyApplied++;
				}
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Build mode: ready after build mode failed: " + ex.Message);
		}
	}

	/// <summary>Ready tick of a player on a start-day view (self-test).</summary>
	public static bool IsReady(StartDayWarningView view, int playerId)
	{
		return view != null && ViewRefs.Consent(view).GetConsent(playerId);
	}

	public static void SetReady(StartDayWarningView view, int playerId, bool value)
	{
		if (view != null)
		{
			ViewRefs.Consent(view).SetConsent(playerId, value);
		}
	}

	private static HarmonyMethod Method(string name)
	{
		return new HarmonyMethod(AccessTools.Method(typeof(CraneFeature), name));
	}

	private static void Patch(Harmony harmony, string label, Func<MethodBase> target, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
	{
		MethodBase original;
		try
		{
			original = target();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Build mode: could not resolve " + label + ": " + ex.Message);
			return;
		}
		if (original == null)
		{
			Debug.LogWarning("[FreeBuild] Build mode: patch target not found: " + label);
			return;
		}
		try
		{
			harmony.Patch(original, prefix: prefix, postfix: postfix);
			Patched.Add(label);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Build mode: could not patch " + label + ": " + ex.Message);
		}
	}
}

/// <summary>Host-side state shared by the channel handlers and <see cref="CraneModeSystem"/>.</summary>
public static class CraneHost
{
	public static readonly KeyboardRegistry Keyboard = new KeyboardRegistry();

	public static readonly AutoEntry Auto = new AutoEntry();

	private static readonly List<int> Toggles = new List<int>();

	/// <summary>True while the host is in a preparation phase (self-test / diagnostics).</summary>
	public static bool Preparation;

	public static int AutoEntered;

	public static int ToggledByRequest;

	public static int LeftByReady;

	public static int ExplainersRemoved;

	public static void RequestToggle(int playerId)
	{
		if (Toggles.Count < 64)
		{
			Toggles.Add(playerId);
		}
	}

	internal static List<int> TakeToggles()
	{
		List<int> list = new List<int>(Toggles);
		Toggles.Clear();
		return list;
	}
}

/// <summary>
/// Host: automatic build mode at the start of each preparation phase, Tab requests, K leaves build
/// mode, removes the explainer appliance ("excavator") at the door. Preparation phase = restaurant,
/// night (<c>SIsNightTime</c>, not <c>SIsDayTime</c>), not practice mode: the same window in which
/// vanilla <c>SetCraneStatus</c> keeps build mode alive.
/// </summary>
public class CraneModeSystem : RestaurantSystem, IModSystem
{
	public static CraneModeSystem Current;

	private EntityQuery Players;

	private EntityQuery Appliances;

	private readonly Dictionary<Entity, bool> KeyDown = new Dictionary<Entity, bool>();

	private int Frames;

	protected override void Initialise()
	{
		base.Initialise();
		Players = GetEntityQuery(typeof(CPlayer), typeof(CInputData));
		Appliances = GetEntityQuery(typeof(CAppliance));
	}

	protected override void OnUpdate()
	{
		Current = this;
		if (Frames++ % 15 == 0)
		{
			RemoveExplainers();
		}
		bool practice = Has<SPracticeMode>();
		bool prep = Has<SIsNightTime>() && !Has<SIsDayTime>() && !practice;
		CraneHost.Preparation = prep;
		List<int> toggles = CraneHost.TakeToggles();
		if (!prep)
		{
			// Practice mode is part of the same night: nobody is put back into build mode after it.
			if (!practice)
			{
				CraneHost.Auto.Reset();
			}
			KeyDown.Clear();
			return;
		}
		using NativeArray<Entity> entities = Players.ToEntityArray(Allocator.Temp);
		using NativeArray<CPlayer> players = Players.ToComponentDataArray<CPlayer>(Allocator.Temp);
		using NativeArray<CInputData> inputs = Players.ToComponentDataArray<CInputData>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			Entity e = entities[i];
			int id = players[i].ID;
			bool crane = Has<CIsCraneMode>(e);
			if (CraneHost.Auto.ShouldEnter(id, prep) && !crane)
			{
				Set<CIsCraneMode>(e);
				crane = true;
				CraneHost.AutoEntered++;
			}
			foreach (int t in toggles)
			{
				if (t != id)
				{
					continue;
				}
				if (crane)
				{
					Unset<CIsCraneMode>(e);
				}
				else
				{
					Set<CIsCraneMode>(e);
				}
				crane = !crane;
				CraneHost.ToggledByRequest++;
			}
			ButtonState k = inputs[i].State.SecondaryAction1;
			bool down = k == ButtonState.Pressed || k == ButtonState.Held;
			bool was = KeyDown.TryGetValue(e, out bool w) && w;
			KeyDown[e] = down;
			if (crane && !inputs[i].IsCaptured && (k == ButtonState.Pressed || CraneMath.PressEdge(was, down)))
			{
				// Ready key in build mode: back to the chef; the start-day view readies the player
				// (CraneFeature.ReadyPrefix/Postfix), exactly as if K had been pressed as the chef.
				Unset<CIsCraneMode>(e);
				CraneHost.LeftByReady++;
			}
		}
	}

	/// <summary>The explainer next to the front door (also from saves made before this version).</summary>
	private void RemoveExplainers()
	{
		int id = AssetReference.AdvancedBuildModeIndicatorIngame;
		using NativeArray<Entity> entities = Appliances.ToEntityArray(Allocator.Temp);
		using NativeArray<CAppliance> appliances = Appliances.ToComponentDataArray<CAppliance>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			if (appliances[i].ID == id)
			{
				base.EntityManager.DestroyEntity(entities[i]);
				CraneHost.ExplainersRemoved++;
			}
		}
	}

	/// <summary>Explainer appliances currently in the world (self-test).</summary>
	public int CountExplainers()
	{
		int id = AssetReference.AdvancedBuildModeIndicatorIngame;
		int n = 0;
		using NativeArray<CAppliance> appliances = Appliances.ToComponentDataArray<CAppliance>(Allocator.Temp);
		foreach (CAppliance a in appliances)
		{
			if (a.ID == id)
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>Build mode of a player entity by player id (self-test); null when the player is unknown.</summary>
	public bool? IsCrane(int playerId)
	{
		using NativeArray<Entity> entities = Players.ToEntityArray(Allocator.Temp);
		using NativeArray<CPlayer> players = Players.ToComponentDataArray<CPlayer>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			if (players[i].ID == playerId)
			{
				return Has<CIsCraneMode>(entities[i]);
			}
		}
		return null;
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			Current = null;
		}
		base.OnDestroy();
	}
}

/// <summary>
/// Every game instance: Tab requests, keyboard heartbeats, and which own players are cranes right now
/// (from the crane movement updates; used by the camera and to switch the pointer features off).
/// </summary>
public static class CraneClient
{
	private static readonly Dictionary<int, int> CraneFrames = new Dictionary<int, int>();

	private static float NextBeat;

	/// <summary>Tab presses sent to the host (self-test).</summary>
	public static int TabRequests;

	public static void MarkCrane(int playerId)
	{
		CraneFrames[playerId] = Time.frameCount;
	}

	/// <summary>The own player was updated as a crane in the last few frames.</summary>
	public static bool IsLocalCrane(int playerId)
	{
		return CraneFrames.TryGetValue(playerId, out int f) && Time.frameCount - f <= 5;
	}

	public static bool SpeedrunMode
	{
		get
		{
			try
			{
				Preferences.TryGet<bool>(Pref.SpeedrunMode, out bool value);
				return value;
			}
			catch
			{
				return false;
			}
		}
	}

	/// <summary>Keyboard + mouse crane: the mouse drives it and WASD pans the camera (vanilla mouse targeting is off in speedrun mode).</summary>
	public static bool MouseDrives(int playerId)
	{
		return LocalPointer.IsKeyboard(playerId) && !SpeedrunMode;
	}

	/// <summary>The camera pans with WASD: an own keyboard player is a crane and the layout editor is closed.</summary>
	public static bool CameraPanActive
	{
		get
		{
			if (EditMode.IsActive)
			{
				return false;
			}
			foreach (KeyValuePair<int, int> kv in CraneFrames)
			{
				if (Time.frameCount - kv.Value <= 5 && MouseDrives(kv.Key))
				{
					return true;
				}
			}
			return false;
		}
	}

	public static List<int> LocalKeyboardPlayers()
	{
		List<int> ids = new List<int>();
		foreach (PlayerView view in LocalPlayers.Local())
		{
			int id = LocalPlayers.PlayerId(view);
			if (LocalPointer.IsKeyboard(id) && !ids.Contains(id))
			{
				ids.Add(id);
			}
		}
		foreach (KeyValuePair<int, int> kv in CraneFrames)
		{
			if (Time.frameCount - kv.Value <= 5 && LocalPointer.IsKeyboard(kv.Key) && !ids.Contains(kv.Key))
			{
				ids.Add(kv.Key);
			}
		}
		return ids;
	}

	/// <summary>Tab works in the restaurant during the preparation phase, not while the editor or another UI owns the keyboard.</summary>
	public static bool CanToggle()
	{
		return !EditMode.IsActive && GameInfo.CurrentScene == SceneType.Kitchen && GameInfo.IsPreparationTime && !UiBlockers.OtherUiOpen();
	}

	/// <summary>Called every frame from <see cref="EditMode.Tick"/>.</summary>
	public static void Tick()
	{
		if (!NetChannel.Connected)
		{
			return;
		}
		bool tab = EditInput.KeyDown(KeyCode.Tab) && !EditInput.Ctrl && !EditInput.KeyHeld(KeyCode.LeftShift) && !EditInput.KeyHeld(KeyCode.RightShift) && !EditInput.KeyHeld(KeyCode.LeftAlt) && !EditInput.KeyHeld(KeyCode.RightAlt);
		float now = Time.realtimeSinceStartup;
		if (!tab && now < NextBeat)
		{
			return;
		}
		List<int> ids = LocalKeyboardPlayers();
		if (ids.Count == 0)
		{
			return;
		}
		if (now >= NextBeat)
		{
			NextBeat = now + CraneMath.KeyboardHeartbeat;
			NetChannel.Notify(CraneFeature.OpKeyboard, CraneMath.FormatIds(ids), "kb");
		}
		if (tab && CanToggle())
		{
			RequestToggle(ids);
		}
	}

	public static void RequestToggle(List<int> ids)
	{
		if (ids.Count > 0 && NetChannel.Send(CraneFeature.OpToggle, CraneMath.FormatIds(ids)) != null)
		{
			TabRequests++;
		}
	}
}
