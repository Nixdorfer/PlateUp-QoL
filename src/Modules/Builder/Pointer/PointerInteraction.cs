using System;
using System.Collections.Generic;
using Controllers;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// Host: replaces the vanilla interaction target of keyboard + mouse players with the object
/// under their pointer. Runs as a postfix of the vanilla AttemptInteraction system (right after it
/// wrote CAttemptingInteraction and the CBeing* markers), so the rest of the interaction pipeline,
/// highlights included, sees the new target. Players without a fresh, active pointer state
/// (gamepad, option off, silent client) keep the vanilla target.
///
/// Rules: the object under the pointer (counter-top plane first, then floor plane), only if within
/// the player's arm length (Chebyshev tiles) and, when obstacles count, reachable along an
/// 8-connected line using the game's own adjacent reach test (walls, hatches; FreeBuild's
/// ReachPatch still applies to that test). Empty floor under the pointer = no target; the
/// interaction location then becomes the pointed tile (or the farthest reachable tile towards it)
/// so held appliances are put down where the player points.
/// <para>
/// L key (WP10, design §2.D2, option builder.pointer.pingAtPointer): the press frame (Notify) skips the arm length / obstacle
/// checks, targets the object under the pointer at any distance (through walls; nothing under the pointer = no target) and sets
/// the location to the pointed floor point; the release frame moves the location there too, so the vanilla MakePing marker
/// appears under the pointer. PointerReach is not widened for it (pinging only looks). Notify systems (vanilla info card,
/// QolPingSystem and its module handlers) then see the far target.
/// </para>
/// </summary>
public class PointerInteractionSystem : GenericSystemBase, IModSystem
{
	public struct Decision
	{
		public int PlayerId;

		public bool Overridden;

		public Entity Picked;

		public Entity Target;

		/// <summary>What vanilla facing chose this frame (before any override).</summary>
		public Entity VanillaTarget;

		public Vector3 Location;

		public InteractionChoice Choice;

		public long Key;

		/// <summary>Retry of an expired rejection: attempt rewritten, highlight left on the vanilla target.</summary>
		public bool Probe;

		public int Frame;
	}

	/// <summary>Latest decision per player (self-test / debugging).</summary>
	public static readonly Dictionary<int, Decision> LastDecisions = new Dictionary<int, Decision>();

	private EntityQuery Players;

	private EntityQuery Interactives;

	private static bool LoggedError;

	protected override void Initialise()
	{
		base.Initialise();
		Players = GetEntityQuery(new QueryHelper().All(typeof(CPlayer), typeof(CPosition), typeof(CIsInteractor), typeof(CInputData)));
		Interactives = GetEntityQuery(new QueryHelper().All(typeof(CIsInteractive), typeof(CPosition)).None(typeof(CDemoLock), typeof(CHeldAppliance)));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
	}

	/// <summary>Pointer first, vanilla fallback: remembers pointer choices the game found impossible.</summary>
	public static readonly PointerFallback Fallback = new PointerFallback();

	/// <summary>
	/// Prefix of the vanilla AttemptInteraction: the players still carry last frame's attempt, whose
	/// Result says whether any interaction system accepted it (Possible on look frames, Performed on
	/// presses). A pointer choice that nothing accepted falls back to vanilla.
	/// </summary>
	public static void BeforeAttemptInteraction(ComponentSystemBase vanilla)
	{
		try
		{
			vanilla.World.GetExistingSystem<PointerInteractionSystem>()?.ObserveResults();
		}
		catch (Exception ex)
		{
			if (!LoggedError)
			{
				LoggedError = true;
				Debug.LogError("[FreeBuild] Pointer interaction feedback failed: " + ex);
			}
		}
	}

	public static void AfterAttemptInteraction(ComponentSystemBase vanilla)
	{
		try
		{
			vanilla.World.GetExistingSystem<PointerInteractionSystem>()?.ApplyOverrides();
		}
		catch (Exception ex)
		{
			if (!LoggedError)
			{
				LoggedError = true;
				Debug.LogError("[FreeBuild] Pointer interaction override failed: " + ex);
			}
		}
	}

	/// <summary>Self-test: ignore the game's results (reach checks look at the pointer choice alone).</summary>
	public static bool TestNoFeedback;

	public void ObserveResults()
	{
		if (TestNoFeedback || !PointerNet.Simulates(base.World) || base.Time.IsPaused)
		{
			return;
		}
		EntityManager em = base.EntityManager;
		NativeArray<Entity> players = Players.ToEntityArray(Allocator.Temp);
		try
		{
			foreach (Entity player in players)
			{
				if (!em.HasComponent<CAttemptingInteraction>(player))
				{
					continue;
				}
				CAttemptingInteraction attempt = em.GetComponentData<CAttemptingInteraction>(player);
				Fallback.Observe(em.GetComponentData<CPlayer>(player).ID, attempt.Result != InteractionResult.None, UnityEngine.Time.frameCount);
			}
		}
		finally
		{
			players.Dispose();
		}
	}

	private static Entity HeldItem(EntityManager em, Entity player)
	{
		if (!em.HasComponent<CItemHolder>(player))
		{
			return Entity.Null;
		}
		Entity held = em.GetComponentData<CItemHolder>(player).HeldItem;
		return (held != Entity.Null && em.Exists(held)) ? held : Entity.Null;
	}

	public void ApplyOverrides()
	{
		PointerReach.Clear();
		if (!PointerNet.Simulates(base.World) || !HasSingleton<SLayout>() || !HasSingleton<SGameTime>() || base.Time.IsPaused)
		{
			return;
		}
		TileManager tiles = base.World.GetExistingSystem<TileManager>();
		if (tiles == null)
		{
			return;
		}
		float now = UnityEngine.Time.realtimeSinceStartup;
		EntityManager em = base.EntityManager;
		NativeArray<Entity> players = Players.ToEntityArray(Allocator.Temp);
		NativeArray<Entity> interactives = default(NativeArray<Entity>);
		PingReleases.Clear();
		try
		{
			foreach (Entity player in players)
			{
				CPlayer cPlayer = em.GetComponentData<CPlayer>(player);
				if (!PointerRegistry.TryGetFresh(cPlayer.ID, now, out var state) || !state.Active)
				{
					Fallback.KeptVanilla(cPlayer.ID);
					continue;
				}
				CInputData input = em.GetComponentData<CInputData>(player);
				if (input.IsCaptured || !em.HasComponent<CAttemptingInteraction>(player))
				{
					Fallback.KeptVanilla(cPlayer.ID);
					continue;
				}
				Vector3 position = em.GetComponentData<CPosition>(player).Position;
				int px = PointerMath.RoundTile(position.x);
				int pz = PointerMath.RoundTile(position.z);
				if (!interactives.IsCreated)
				{
					interactives = Interactives.ToEntityArray(Allocator.Temp);
				}
				Entity picked = Pick(em, interactives, state);
				CAttemptingInteraction attempt = em.GetComponentData<CAttemptingInteraction>(player);
				PingOverride ping = PointerMath.ChoosePing(pointerActive: true, state.PingAtPointer, attempt.Type == InteractionType.Notify, input.State.SecondaryAction2 == ButtonState.Released, attempt.Type == InteractionType.Look);
				if (ping == PingOverride.TargetAndLocation)
				{
					ApplyPing(em, player, cPlayer.ID, attempt, picked, state);
					continue;
				}
				if (ping == PingOverride.LocationOnly)
				{
					// The look-frame logic below still runs; the marker location is moved after the loop.
					PingReleases.Add((player, new Vector3(state.GroundX, 0f, state.GroundZ)));
				}
				Func<int, int, int, int, bool> step = (int ax, int ay, int bx, int by) => PointerReach.VanillaCanReach(tiles, ax, ay, bx, by);
				Entity held = HeldItem(em, player);
				bool holdingAppliance = held != Entity.Null && em.HasComponent<CHeldAppliance>(held);
				Entity pointerTarget = Entity.Null;
				Vector3 pointerLocation = attempt.Location;
				bool reachable = false;
				if (picked != Entity.Null)
				{
					Vector3 tp = em.GetComponentData<CPosition>(picked).Position;
					int tx = PointerMath.RoundTile(tp.x);
					int tz = PointerMath.RoundTile(tp.z);
					// U9: belt lanes between the chef and the target do not count against the arm length (ReachOver hook)
					if (PointerMath.CanReachTile(px, pz, tx, tz, state.Arm + ReachOverBonus(em, px, pz, tx, tz), state.Obstacles, step))
					{
						reachable = true;
						pointerTarget = Redirect(em, picked);
						pointerLocation = tp;
					}
				}
				bool tileUsable = false;
				if (!reachable && holdingAppliance)
				{
					tileUsable = EmptyLocation(px, pz, state, step, out pointerLocation);
				}
				int heldIndex = held.Index;
				long key = reachable ? PointerMath.ChoiceKey(1, pointerTarget.Index, pointerTarget.Version, heldIndex) : (tileUsable ? PointerMath.ChoiceKey(2, PointerMath.RoundTile(pointerLocation.x), PointerMath.RoundTile(pointerLocation.z), heldIndex) : 0L);
				Fallback.Forget(cPlayer.ID, key);
				// A rejection that just expired is retried as a probe: the attempt carries the pointer
				// choice so the game judges it, but the highlight stays on the vanilla target (no blink
				// while the choice is still impossible).
				bool wasRejected = key != 0L && Fallback.IsRejected(cPlayer.ID, key);
				bool rejected = key != 0L && Fallback.IsRejected(cPlayer.ID, key, UnityEngine.Time.frameCount, attempt.Type == InteractionType.Look);
				bool probe = wasRejected && !rejected;
				InteractionChoice choice = PointerMath.ChooseInteraction(reachable, holdingAppliance, tileUsable, rejected);
				if (choice == InteractionChoice.Vanilla)
				{
					Fallback.KeptVanilla(cPlayer.ID);
					LastDecisions[cPlayer.ID] = new Decision
					{
						PlayerId = cPlayer.ID,
						Overridden = false,
						Picked = picked,
						Target = attempt.Target,
						VanillaTarget = attempt.Target,
						Location = attempt.Location,
						Choice = choice,
						Frame = UnityEngine.Time.frameCount
					};
					continue;
				}
				// Only pointer choices widen the reach inside the appliance pick-up / drop systems.
				PointerReach.Register(px, pz, state);
				Entity target = (choice == InteractionChoice.PointerTarget) ? pointerTarget : Entity.Null;
				long vanillaKey = PointerMath.ChoiceKey(1, attempt.Target.Index, attempt.Target.Version, heldIndex);
				Replace(em, player, attempt, target, pointerLocation, markers: !probe);
				Fallback.Wrote(cPlayer.ID, key, vanillaKey);
				LastDecisions[cPlayer.ID] = new Decision
				{
					PlayerId = cPlayer.ID,
					Overridden = true,
					Picked = picked,
					Target = target,
					VanillaTarget = attempt.Target,
					Location = pointerLocation,
					Choice = choice,
					Key = key,
					Probe = probe,
					Frame = UnityEngine.Time.frameCount
				};
			}
		}
		finally
		{
			players.Dispose();
			if (interactives.IsCreated)
			{
				interactives.Dispose();
			}
		}
		foreach ((Entity player, Vector3 location) in PingReleases)
		{
			if (em.Exists(player) && em.HasComponent<CAttemptingInteraction>(player))
			{
				CAttemptingInteraction attempt = em.GetComponentData<CAttemptingInteraction>(player);
				attempt.Location = location;
				em.SetComponentData(player, attempt);
				LastPingRelease = (em.GetComponentData<CPlayer>(player).ID, location, UnityEngine.Time.frameCount);
			}
		}
		PingReleases.Clear();
	}

	private static readonly List<(Entity player, Vector3 location)> PingReleases = new List<(Entity, Vector3)>();

	/// <summary>Last press frame of the L key at the pointer, any player (self-test).</summary>
	public static Decision LastPingDecision;

	/// <summary>Last release frame whose ping marker location was moved to the pointer (player id, location, frame; self-test).</summary>
	public static (int player, Vector3 location, int frame) LastPingRelease;

	/// <summary>
	/// Press frame of the L key at the pointer: target = object under the pointer (any distance, through walls; proxies redirected),
	/// location = pointed floor point. Never widens <see cref="PointerReach"/> and never feeds the pointer fallback (a Notify that
	/// nothing handles is normal).
	/// </summary>
	private static void ApplyPing(EntityManager em, Entity player, int playerId, CAttemptingInteraction attempt, Entity picked, PointerState state)
	{
		Fallback.KeptVanilla(playerId);
		Entity target = picked != Entity.Null ? Redirect(em, picked) : Entity.Null;
		Vector3 location = new Vector3(state.GroundX, 0f, state.GroundZ);
		Entity vanilla = attempt.Target;
		Replace(em, player, attempt, target, location);
		LastDecisions[playerId] = LastPingDecision = new Decision
		{
			PlayerId = playerId,
			Overridden = true,
			Picked = picked,
			Target = target,
			VanillaTarget = vanilla,
			Location = location,
			Choice = InteractionChoice.PointerPing,
			Frame = UnityEngine.Time.frameCount
		};
	}

	/// <summary>True when this frame's Notify of the player was aimed with the pointer (QolPingRouter.ViaPointer).</summary>
	public static bool PingViaPointer(int playerId)
	{
		return LastDecisions.TryGetValue(playerId, out Decision d) && d.Overridden && d.Choice == InteractionChoice.PointerPing && d.Frame == UnityEngine.Time.frameCount;
	}

	/// <summary>
	/// Appliances the counter-top pick looks through (set by a module, e.g. Sushi: its belt proxies, U9). Null = none. The module
	/// returns false while it is switched off.
	/// </summary>
	public static Func<EntityManager, Entity, bool> TopTransparent;

	/// <summary>
	/// For a <see cref="TopTransparent"/> entity: whether the counter-top hit (x, z) lies on its solid part (Sushi: a lane runs over
	/// that quarter of the belt tile, U9) - then it is a normal counter-top candidate, so aiming at the belt surface picks the belt
	/// and never what stands behind it. Null = transparent everywhere.
	/// </summary>
	public static Func<EntityManager, Entity, float, float, bool> TopSolidAt;

	private static bool SeeThroughAt(EntityManager em, Entity e, float x, float z)
	{
		if (TopTransparent == null || !TopTransparent(em, e))
		{
			return false;
		}
		try
		{
			return TopSolidAt == null || !TopSolidAt(em, e, x, z);
		}
		catch (Exception)
		{
			return true;
		}
	}

	/// <summary>
	/// Extra arm length for a pointer target behind tiles the player may reach over (set by a module, e.g. Sushi: up to two belt
	/// lanes between the player and the target do not count, U9). Arguments: player tile x / z, target tile x / z. Null = none;
	/// the module returns 0 while it is switched off.
	/// </summary>
	public static Func<EntityManager, int, int, int, int, int> ReachOver;

	public static int ReachOverBonus(EntityManager em, int px, int pz, int tx, int tz)
	{
		if (ReachOver == null)
		{
			return 0;
		}
		try
		{
			return Math.Max(0, ReachOver(em, px, pz, tx, tz));
		}
		catch (Exception)
		{
			return 0;
		}
	}

	/// <summary>The interactive under the pointer: a table-height appliance on the counter-top hit tile, else anything on the floor hit tile.</summary>
	public static Entity Pick(EntityManager em, NativeArray<Entity> interactives, PointerState state)
	{
		int gx = PointerMath.RoundTile(state.GroundX);
		int gz = PointerMath.RoundTile(state.GroundZ);
		int tx = PointerMath.RoundTile(state.TopX);
		int tz = PointerMath.RoundTile(state.TopZ);
		Entity bestTop = Entity.Null;
		Entity bestGround = Entity.Null;
		float topScore = float.MaxValue;
		float groundScore = float.MaxValue;
		foreach (Entity e in interactives)
		{
			Vector3 p = em.GetComponentData<CPosition>(e).Position;
			int ex = PointerMath.RoundTile(p.x);
			int ez = PointerMath.RoundTile(p.z);
			// Objects off the tile grid (HQ location choices sit on half tiles) also count when the pointer is close.
			bool onTop = (ex == tx && ez == tz) || Flat(p, state.TopX, state.TopZ) < 0.45f;
			bool onGround = (ex == gx && ez == gz) || Flat(p, state.GroundX, state.GroundZ) < 0.45f;
			if (!onTop && !onGround)
			{
				continue;
			}
			bool low = em.GetComponentData<CIsInteractive>(e).IsLowPriority;
			bool isAppliance = em.HasComponent<CAppliance>(e);
			OccupancyLayer layer = isAppliance ? em.GetComponentData<CAppliance>(e).Layer : OccupancyLayer.Default;
			// Batch 3 U9: a see-through appliance (the sushi belt) never wins the counter-top pick, so the pointer reaches what
			// stands behind it; it is still picked by the floor hit (the lane under the pointer).
			if (onTop && isAppliance && layer == OccupancyLayer.Default && !SeeThroughAt(em, e, state.TopX, state.TopZ))
			{
				float score = (low ? 1f : 0f) + Flat(p, state.TopX, state.TopZ) * 0.01f;
				if (score < topScore)
				{
					topScore = score;
					bestTop = e;
				}
			}
			if (onGround)
			{
				float score = LayerRank(layer) * 10f + (low ? 1f : 0f) + Flat(p, state.GroundX, state.GroundZ) * 0.01f;
				if (score < groundScore)
				{
					groundScore = score;
					bestGround = e;
				}
			}
		}
		return bestTop != Entity.Null ? bestTop : bestGround;
	}

	private static float Flat(Vector3 p, float x, float z)
	{
		float dx = p.x - x;
		float dz = p.z - z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static int LayerRank(OccupancyLayer layer)
	{
		return layer switch
		{
			OccupancyLayer.Default => 0,
			OccupancyLayer.Floor => 1,
			OccupancyLayer.Wall => 2,
			OccupancyLayer.Ceiling => 3,
			_ => 4,
		};
	}

	private static Entity Redirect(EntityManager em, Entity e)
	{
		if (!em.HasComponent<CIsOnFire>(e) && em.HasComponent<CInteractionProxy>(e))
		{
			CInteractionProxy proxy = em.GetComponentData<CInteractionProxy>(e);
			if (proxy.IsActive && proxy.Target != Entity.Null && em.Exists(proxy.Target))
			{
				return proxy.Target;
			}
		}
		return e;
	}

	/// <summary>The pointed empty tile (or the farthest reachable tile towards it) for putting a held appliance down.</summary>
	private static bool EmptyLocation(int px, int pz, PointerState state, Func<int, int, int, int, bool> step, out Vector3 location)
	{
		location = default(Vector3);
		int gx = PointerMath.RoundTile(state.GroundX);
		int gz = PointerMath.RoundTile(state.GroundZ);
		if (gx == px && gz == pz)
		{
			return false;
		}
		if (PointerMath.CanReachTile(px, pz, gx, gz, state.Arm, state.Obstacles, step))
		{
			location = new Vector3(gx, 0f, gz);
			return true;
		}
		if (PointerMath.FarthestReachable(px, pz, gx, gz, state.Arm, state.Obstacles, step, out var rx, out var rz) && (rx != px || rz != pz))
		{
			location = new Vector3(rx, 0f, rz);
			return true;
		}
		return false;
	}

	private static void Replace(EntityManager em, Entity player, CAttemptingInteraction attempt, Entity target, Vector3 location, bool markers = true)
	{
		Entity old = attempt.Target;
		if (markers && old != target)
		{
			RemoveMarker(em, player, old, attempt.Type);
		}
		attempt.Target = target;
		attempt.Location = location;
		em.SetComponentData(player, attempt);
		if (markers && old != target)
		{
			AddMarker(em, player, target, attempt.Type);
		}
	}

	private static void RemoveMarker(EntityManager em, Entity player, Entity t, InteractionType type)
	{
		if (t == Entity.Null || !em.Exists(t))
		{
			return;
		}
		switch (type)
		{
		case InteractionType.Act:
			if (em.HasComponent<CBeingActedOnBy>(t))
			{
				DynamicBuffer<CBeingActedOnBy> buffer = em.GetBuffer<CBeingActedOnBy>(t);
				for (int i = buffer.Length - 1; i >= 0; i--)
				{
					if (buffer[i].Interactor == player)
					{
						buffer.RemoveAt(i);
					}
				}
				if (buffer.Length == 0 && em.HasComponent<CBeingActedOn>(t))
				{
					em.RemoveComponent<CBeingActedOn>(t);
				}
			}
			break;
		case InteractionType.Grab:
			if (em.HasComponent<CBeingGrabbed>(t) && em.GetComponentData<CBeingGrabbed>(t).Interactor == player)
			{
				em.RemoveComponent<CBeingGrabbed>(t);
			}
			break;
		default:
			if (em.HasComponent<CBeingLookedAt>(t) && em.GetComponentData<CBeingLookedAt>(t).Interactor == player)
			{
				em.RemoveComponent<CBeingLookedAt>(t);
			}
			break;
		}
	}

	private static void AddMarker(EntityManager em, Entity player, Entity t, InteractionType type)
	{
		if (t == Entity.Null || !em.Exists(t))
		{
			return;
		}
		switch (type)
		{
		case InteractionType.Act:
			if (!em.HasComponent<CBeingActedOn>(t))
			{
				em.AddComponent<CBeingActedOn>(t);
			}
			if (!em.HasComponent<CBeingActedOnBy>(t))
			{
				em.AddBuffer<CBeingActedOnBy>(t);
			}
			em.GetBuffer<CBeingActedOnBy>(t).Add(new CBeingActedOnBy
			{
				Interactor = player
			});
			break;
		case InteractionType.Grab:
			Set(em, t, new CBeingGrabbed
			{
				Interactor = player
			});
			break;
		default:
			Set(em, t, new CBeingLookedAt
			{
				Interactor = player
			});
			break;
		}
	}

	private static void Set<T>(EntityManager em, Entity e, T data) where T : struct, IComponentData
	{
		if (em.HasComponent<T>(e))
		{
			em.SetComponentData(e, data);
		}
		else
		{
			em.AddComponentData(e, data);
		}
	}
}

/// <summary>
/// Extends TileManager.CanReach for pointer players inside the appliance pick-up / put-down
/// systems (which check CanReach(player, interaction location) again): the player's arm length
/// and obstacle setting decide, so a location several tiles away (or behind a wall with obstacles
/// off) is accepted. Outside those systems, and for every other caller, vanilla is untouched.
/// </summary>
public static class PointerReach
{
	private static readonly Dictionary<(int x, int z), PointerState> ByTile = new Dictionary<(int, int), PointerState>();

	private static bool Guard;

	public static int ScopeDepth;

	public static void Clear()
	{
		ByTile.Clear();
	}

	public static void Register(int x, int z, PointerState state)
	{
		ByTile[(x, z)] = state;
	}

	public static bool VanillaCanReach(TileManager tiles, int ax, int az, int bx, int bz)
	{
		bool previous = Guard;
		Guard = true;
		try
		{
			return tiles.CanReach(new IntVector3(ax, 0, az), new IntVector3(bx, 0, bz));
		}
		finally
		{
			Guard = previous;
		}
	}

	public static bool TryOverride(TileManager tiles, IntVector3 from, IntVector3 to, out bool result)
	{
		result = false;
		if (Guard || ScopeDepth <= 0 || ByTile.Count == 0 || tiles == null)
		{
			return false;
		}
		if (!ByTile.TryGetValue((from.x, from.z), out var state))
		{
			return false;
		}
		// the same arm as the pointer pick (U9: belt lanes in between do not count), else an appliance behind a belt is targeted but
		// its pick-up is refused here
		int arm = state.Arm + PointerInteractionSystem.ReachOverBonus(tiles.EntityManager, from.x, from.z, to.x, to.z);
		result = PointerMath.CanReachTile(from.x, from.z, to.x, to.z, arm, state.Obstacles, (int ax, int ay, int bx, int by) => VanillaCanReach(tiles, ax, ay, bx, by));
		return true;
	}

	// Harmony entry points (patched manually in PointerFeature).
	public static bool CanReachPrefix(TileManager __instance, IntVector3 __0, IntVector3 __1, ref bool __result)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		try
		{
			if (TryOverride(__instance, __0, __1, out var result))
			{
				__result = result;
				return false;
			}
		}
		catch
		{
		}
		return true;
	}

	public static void ScopePrefix()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		ScopeDepth++;
	}

	public static Exception ScopeFinalizer(Exception __exception)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return __exception;
		if (ScopeDepth > 0)
		{
			ScopeDepth--;
		}
		return __exception;
	}
}
