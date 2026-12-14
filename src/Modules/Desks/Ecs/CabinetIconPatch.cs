using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Desks.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Desks.Ecs;

/// <summary>
/// Blueprint cabinet indicators (research flask / copier / discount, desks.md §4.3). Vanilla
/// <c>BlueprintStoreView.UpdateView</c> copies the cabinet's <c>CCabinetModifier</c> (lit by <c>ApplyCabinetModifiers</c>
/// from the desks in effect range) into the view data. While QoL decides the desks' targets, a desk it manages lights a
/// cabinet exactly when it would respond to it (scope, priority &gt; 0, eligible); other sources keep vanilla's range.
/// View-side only: the view data sent by the host is changed, the component is not (DisablesDeskAfterImprovement and
/// the save stay vanilla). Clients get the host's view data, so they see the same indicators.
/// </summary>
internal static class CabinetIconPatch
{
	private delegate void SendDelegate(IncrementalViewSystemBase<BlueprintStoreView.ViewData> self, ViewIdentifier id, BlueprintStoreView.ViewData update, MessageType type, int nonce);

	private static SendDelegate _send;

	private static bool _warned;

	/// <summary>The transpiler found and replaced the view's SendUpdate call (self-test).</summary>
	public static bool Installed { get; private set; }

	/// <summary>Indicators per cabinet entity, rebuilt by the host every frame while QoL manages any desk kind (empty otherwise).</summary>
	private static readonly Dictionary<Entity, CabIcon> Icons = new Dictionary<Entity, CabIcon>();

	private static World _iconsWorld;

	private static World _queriesWorld;

	private static EntityQuery _deskQuery;

	private static EntityQuery _cabQuery;

	private static readonly List<IconSource> Sources = new List<IconSource>();

	private struct ManagedDesk
	{
		public IconSource Source;

		public Vector3 Position;

		public int Room;
	}

	private static readonly List<ManagedDesk> Managed = new List<ManagedDesk>();

	private static readonly HashSet<Entity> ManagedSet = new HashSet<Entity>();

	public static void Apply(Harmony harmony)
	{
		try
		{
			MethodInfo lambda = AccessTools.Method(typeof(BlueprintStoreView.UpdateView), "<OnUpdate>b__0_0");
			// The base ViewSystemBase has SendUpdate overloads too: take the generic one by its parameters.
			MethodInfo send = AccessTools.DeclaredMethod(typeof(IncrementalViewSystemBase<BlueprintStoreView.ViewData>), "SendUpdate", new[]
			{
				typeof(ViewIdentifier),
				typeof(BlueprintStoreView.ViewData),
				typeof(MessageType),
				typeof(int)
			});
			if (lambda == null || send == null)
			{
				DesksModule.Warn("BlueprintStoreView.UpdateView not found: cabinet indicators stay vanilla");
				return;
			}
			_send = AccessTools.MethodDelegate<SendDelegate>(send);
			harmony.Patch(lambda, transpiler: new HarmonyMethod(typeof(CabinetIconPatch), nameof(Transpiler)));
		}
		catch (Exception ex)
		{
			DesksModule.Warn("cabinet indicator patch failed, they stay vanilla: " + ex.Message);
		}
	}

	[global::PlateUpQoL.Core.QolGateExempt("Only replaces the view's SendUpdate call with SendAdjusted, which reads the gate and sends vanilla's view data unchanged while the module is off.")]
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo adjusted = AccessTools.Method(typeof(CabinetIconPatch), nameof(SendAdjusted));
		int replaced = 0;
		foreach (CodeInstruction ins in instructions)
		{
			if ((ins.opcode == OpCodes.Callvirt || ins.opcode == OpCodes.Call) && ins.operand is MethodInfo m && m.Name == "SendUpdate" && m.DeclaringType == typeof(IncrementalViewSystemBase<BlueprintStoreView.ViewData>) && _send != null)
			{
				// Stack: this, id, update, type, nonce -> push the cabinet entity (arg 1) and call the static wrapper.
				CodeInstruction entity = new CodeInstruction(OpCodes.Ldarg_1);
				entity.labels.AddRange(ins.labels);
				entity.blocks.AddRange(ins.blocks);
				yield return entity;
				yield return new CodeInstruction(OpCodes.Call, adjusted);
				replaced++;
				continue;
			}
			yield return ins;
		}
		Installed = replaced == 1;
		if (replaced != 1)
		{
			DesksModule.Warn("cabinet indicator transpiler replaced " + replaced + " SendUpdate calls (expected 1)");
		}
	}

	[global::PlateUpQoL.Core.QolPatchCallback]
	private static void SendAdjusted(IncrementalViewSystemBase<BlueprintStoreView.ViewData> self, ViewIdentifier id, BlueprintStoreView.ViewData update, MessageType type, int nonce, Entity entity)
	{
		if (DesksModule.Active)
		{
			try
			{
				update = Adjust(self?.World, entity, update);
			}
			catch (Exception ex)
			{
				if (!_warned)
				{
					_warned = true;
					DesksModule.Warn("cabinet indicators failed, vanilla shown: " + ex);
				}
			}
		}
		_send(self, id, update, type, nonce);
	}

	/// <summary>QoL decides the indicators now (module on, targeting on, host model live).</summary>
	public static bool Overriding => DesksModule.Active && DesksSettings.Targeting && DeskHost.Live;

	public static BlueprintStoreView.ViewData Adjust(World world, Entity cabinet, BlueprintStoreView.ViewData data)
	{
		if (!Overriding || world == null || world != _iconsWorld || !Icons.TryGetValue(cabinet, out var icons))
		{
			return data;
		}
		data.IsUpgrading = (icons & CabIcon.Upgrade) != 0;
		data.IsCopying = (icons & CabIcon.Copy) != 0;
		data.IsMakingFree = (icons & CabIcon.MakeFree) != 0;
		return data;
	}

	/// <summary>The indicators QoL computed for a cabinet this frame (self-test); false = vanilla's are shown.</summary>
	public static bool TryGetIcons(Entity cabinet, out CabIcon icons)
	{
		icons = CabIcon.None;
		return Overriding && Icons.TryGetValue(cabinet, out icons);
	}

	public static void Clear()
	{
		Icons.Clear();
		_iconsWorld = null;
	}

	/// <summary>Host, every frame after the model sync: recomputes every cabinet's indicators. Reads vanilla components only.</summary>
	public static void Refresh(World world, EntityManager em)
	{
		Icons.Clear();
		_iconsWorld = world;
		if (!DesksSettings.Targeting)
		{
			return;
		}
		if (_queriesWorld != world)
		{
			_queriesWorld = world;
			_deskQuery = em.CreateEntityQuery(ComponentType.ReadOnly<CDeskTarget>(), ComponentType.ReadOnly<CPosition>());
			_cabQuery = em.CreateEntityQuery(ComponentType.ReadOnly<CBlueprintStore>(), ComponentType.ReadOnly<CCabinetModifier>(), ComponentType.ReadOnly<CPosition>());
		}
		TileManager tiles = world.GetExistingSystem<TileManager>();
		DeskScope scope = DesksSettings.Scope;
		Managed.Clear();
		ManagedSet.Clear();
		using (NativeArray<Entity> desks = _deskQuery.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity desk in desks)
			{
				CDeskTarget target = em.GetComponentData<CDeskTarget>(desk);
				DeskKind? kind = DeskClassifier.KindOf(em, desk, in target);
				if (!kind.HasValue || !DesksSettings.KindOn(kind.Value))
				{
					continue;
				}
				Vector3 pos = em.GetComponentData<CPosition>(desk).Position;
				Managed.Add(new ManagedDesk
				{
					Source = new IconSource
					{
						Kind = kind,
						Managed = true,
						Active = em.HasComponent<CAppliesEffect>(desk) && em.GetComponentData<CAppliesEffect>(desk).IsActive,
						Effect = EffectOf(em, desk)
					},
					Position = pos,
					Room = (tiles != null && scope != DeskScope.Restaurant) ? tiles.GetRoom(pos) : 0
				});
				ManagedSet.Add(desk);
			}
		}
		using NativeArray<Entity> cabinets = _cabQuery.ToEntityArray(Allocator.Temp);
		foreach (Entity cab in cabinets)
		{
			CCabinetModifier own = em.GetComponentData<CCabinetModifier>(cab);
			Vector3 pos = em.GetComponentData<CPosition>(cab).Position;
			Sources.Clear();
			if (em.HasComponent<CAffectedBy>(cab))
			{
				DynamicBuffer<CAffectedBy> affected = em.GetBuffer<CAffectedBy>(cab);
				for (int i = 0; i < affected.Length; i++)
				{
					Entity source = affected[i].Entity;
					if (ManagedSet.Contains(source) || !em.Exists(source) || !em.HasComponent<CAppliesEffect>(source) || !em.HasComponent<CCabinetModifier>(source))
					{
						continue;
					}
					Sources.Add(new IconSource
					{
						Active = em.GetComponentData<CAppliesEffect>(source).IsActive,
						Effect = EffectOf(em, source),
						VanillaInRange = true
					});
				}
			}
			int cabRoom = (tiles != null && scope != DeskScope.Restaurant) ? tiles.GetRoom(pos) : 0;
			foreach (ManagedDesk desk in Managed)
			{
				IconSource source = desk.Source;
				int dx = Mathf.RoundToInt(pos.x - desk.Position.x);
				int dz = Mathf.RoundToInt(pos.z - desk.Position.z);
				source.InScope = CabinetIcons.InScope(scope, dx, dz, desk.Room == cabRoom);
				Sources.Add(source);
			}
			Icons[cab] = CabinetIcons.Compute(CabinetIcons.Of(own.DefaultUpgrades, own.DefaultDuplicates, own.DefaultMakesFree), Sources, DeskHost.Model, DeskHost.CabIdOf(cab));
		}
	}

	private static CabIcon EffectOf(EntityManager em, Entity source)
	{
		if (!em.HasComponent<CCabinetModifier>(source))
		{
			return CabIcon.None;
		}
		CCabinetModifier m = em.GetComponentData<CCabinetModifier>(source);
		return CabinetIcons.Of(m.Upgrades, m.Duplicates, m.MakesFree);
	}
}
