using System;
using System.Collections.Generic;
using System.IO;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Desks.Logic;
using PlateUpQoL.Desks.Net;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Desks.Ecs;

/// <summary>Host-only runtime state. Managed memory only: no entity, no component, nothing reaches the save.</summary>
internal static class DeskHost
{
	public static DeskModel Model = new DeskModel();

	public static readonly Dictionary<Entity, int> CabOf = new Dictionary<Entity, int>();

	public static readonly Dictionary<int, Entity> EntityOf = new Dictionary<int, Entity>();

	/// <summary>
	/// Cabinets whose entity is gone, by id, with the time they went. The game destroys and recreates every appliance
	/// at the start of the day and of the night: a new cabinet entity on the same tile within
	/// <see cref="OrphanGrace" /> seconds takes the old id back (priority, greyed state, chosen result); after that the
	/// cabinet is removed from the model.
	/// </summary>
	public static readonly Dictionary<int, float> Orphans = new Dictionary<int, float>();

	public const float OrphanGrace = 10f;

	/// <summary>True while a simulating (host / single player) world runs this module and the model matches it.</summary>
	public static bool Live;

	public static int CabIdOf(Entity e)
	{
		return CabOf.TryGetValue(e, out var id) ? id : 0;
	}

	public static void Reset()
	{
		Model = new DeskModel();
		CabOf.Clear();
		EntityOf.Clear();
		Orphans.Clear();
	}
}

internal static class DeskClassifier
{
	/// <summary>The desk kind, or null for a desk this module doesn't know (another mod's): that one keeps vanilla targeting.</summary>
	public static DeskKind? KindOf(EntityManager em, Entity desk, in CDeskTarget target)
	{
		if (em.HasComponent<CDeskRequiresEnchantment>(desk))
		{
			return DeskKind.Enchant;
		}
		if (target.RequireUpgrade)
		{
			return DeskKind.Research;
		}
		if (target.RequireCopyable)
		{
			return DeskKind.Copy;
		}
		if (target.RequireMakeFree)
		{
			return DeskKind.Discount;
		}
		return null;
	}

	public static Appliance Appliance(int id)
	{
		if (id == 0 || GameData.Main == null)
		{
			return null;
		}
		return GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false) ? appliance : null;
	}
}

/// <summary>
/// Host: mirrors every blueprint cabinet into <see cref="DeskHost.Model" /> (new / removed / moved / contents),
/// records which desks exist and what they target, publishes snapshots, and keeps the side file
/// (BeforeSaving writes, AfterLoading / a new restaurant re-reads). It reads vanilla components only.
/// </summary>
public class DeskWorld : GenericSystemBase, IModSystem
{
	private EntityQuery _cabinets;

	private EntityQuery _desks;

	private bool _resetPending = true;

	private string _fingerprint;

	private int _published = int.MinValue;

	protected override void Initialise()
	{
		base.Initialise();
		_cabinets = GetEntityQuery(typeof(CBlueprintStore), typeof(CPosition));
		_desks = GetEntityQuery(typeof(CDeskTarget));
		_resetPending = true;
	}

	private bool Simulates => base.World.GetExistingSystem<PlayerManager>() != null;

	protected override void OnUpdate()
	{
		if (!DesksModule.Active || !Simulates)
		{
			DeskHost.Live = false;
			if (Simulates)
			{
				CabinetIconPatch.Clear();
			}
			return;
		}
		try
		{
			string fingerprint = Fingerprint();
			if (fingerprint != _fingerprint)
			{
				_fingerprint = fingerprint;
				_resetPending = true;
			}
			bool reset = _resetPending;
			if (reset)
			{
				DeskHost.Reset();
			}
			Sync();
			if (reset)
			{
				_resetPending = false;
				DeskPersist.TryRestore(_fingerprint, Day(), DeskHost.Model);
				_published = int.MinValue;
			}
			DeskHost.Live = true;
			CabinetIconPatch.Refresh(base.World, base.EntityManager);
			if (DeskHost.Model.Version != _published)
			{
				_published = DeskHost.Model.Version;
				DeskNet.PublishFromHost(DeskHost.Model);
			}
		}
		catch (Exception ex)
		{
			DeskHost.Live = false;
			CabinetIconPatch.Clear();
			DesksModule.Warn("sync failed: " + ex);
		}
	}

	private string Fingerprint()
	{
		return TryGetSingleton<SFixedSeed>(out var seed) ? (seed.Seed.StrValue ?? "") : "";
	}

	private int Day()
	{
		return TryGetSingleton<SDay>(out var day) ? day.Day : 0;
	}

	private void Sync()
	{
		DeskModel model = DeskHost.Model;
		EntityManager em = base.EntityManager;
		int present = 0;
		Dictionary<Entity, int> targetedBy = new Dictionary<Entity, int>();
		using (NativeArray<Entity> desks = _desks.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity desk in desks)
			{
				CDeskTarget target = em.GetComponentData<CDeskTarget>(desk);
				DeskKind? kind = DeskClassifier.KindOf(em, desk, in target);
				if (!kind.HasValue)
				{
					continue;
				}
				int bit = DeskKinds.Bit(kind.Value);
				present |= bit;
				if (target.Target != default(Entity))
				{
					targetedBy.TryGetValue(target.Target, out var mask);
					targetedBy[target.Target] = mask | bit;
				}
			}
		}
		if (model.DesksPresent != present)
		{
			model.DesksPresent = present;
			model.Touch();
		}
		HashSet<int> seen = new HashSet<int>();
		float now = UnityEngine.Time.realtimeSinceStartup;
		// Cabinets whose entity was destroyed become orphans first, so a recreated entity in this frame finds them.
		if (DeskHost.EntityOf.Count > 0)
		{
			List<int> lost = null;
			foreach (KeyValuePair<int, Entity> pair in DeskHost.EntityOf)
			{
				if (!em.Exists(pair.Value) || !em.HasComponent<CBlueprintStore>(pair.Value) || !em.HasComponent<CPosition>(pair.Value))
				{
					(lost ?? (lost = new List<int>())).Add(pair.Key);
				}
			}
			if (lost != null)
			{
				foreach (int id in lost)
				{
					Orphan(id, now);
				}
			}
		}
		using (NativeArray<Entity> cabinets = _cabinets.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in cabinets)
			{
				CBlueprintStore store = em.GetComponentData<CBlueprintStore>(e);
				Vector3 pos = em.GetComponentData<CPosition>(e).Position;
				int x = Mathf.RoundToInt(pos.x);
				int z = Mathf.RoundToInt(pos.z);
				if (!DeskHost.CabOf.TryGetValue(e, out var id))
				{
					id = OrphanAt(model, x, z);
					if (id != 0)
					{
						DeskHost.Orphans.Remove(id);
						DesksModule.Log("cabinet " + id + " at (" + x + ", " + z + ") re-bound to its recreated entity " + e);
					}
					else
					{
						id = model.AddCabinet(x, z, DesksSettings.NewCabinets);
					}
					DeskHost.CabOf[e] = id;
					DeskHost.EntityOf[id] = e;
				}
				seen.Add(id);
				CabFlags flags = CabFlags.None;
				if (store.InUse)
				{
					flags |= CabFlags.InUse;
				}
				if (store.HasBeenUpgraded)
				{
					flags |= CabFlags.Upgraded;
				}
				if (store.HasBeenMadeFree)
				{
					flags |= CabFlags.MadeFree;
				}
				if (store.HasBeenCopied)
				{
					flags |= CabFlags.Copied;
				}
				if (em.HasComponent<CBlueprintStoreOriginalIsCopy>(e))
				{
					flags |= CabFlags.OrigIsCopy;
				}
				if (em.HasComponent<CHeldBy>(e))
				{
					flags |= CabFlags.Held;
				}
				Appliance appliance = store.InUse ? DeskClassifier.Appliance(store.ApplianceID) : null;
				if (appliance != null && appliance.HasUpgrades)
				{
					flags |= CabFlags.CanUpgrade;
				}
				if (appliance != null && appliance.HasEnchantments)
				{
					flags |= CabFlags.CanEnchant;
				}
				targetedBy.TryGetValue(e, out var by);
				model.Observe(id, x, z, store.InUse ? store.ApplianceID : 0, store.Price, flags, by);
			}
		}
		if (seen.Count != DeskHost.EntityOf.Count)
		{
			List<int> gone = new List<int>();
			foreach (KeyValuePair<int, Entity> pair in DeskHost.EntityOf)
			{
				if (!seen.Contains(pair.Key))
				{
					gone.Add(pair.Key);
				}
			}
			foreach (int id in gone)
			{
				Orphan(id, now);
			}
		}
		if (DeskHost.Orphans.Count > 0)
		{
			List<int> expired = null;
			foreach (KeyValuePair<int, float> pair in DeskHost.Orphans)
			{
				if (now - pair.Value > DeskHost.OrphanGrace)
				{
					(expired ?? (expired = new List<int>())).Add(pair.Key);
				}
			}
			if (expired != null)
			{
				foreach (int id in expired)
				{
					DeskHost.Orphans.Remove(id);
					model.RemoveCabinet(id);
				}
			}
		}
	}

	private static void Orphan(int id, float now)
	{
		if (DeskHost.EntityOf.TryGetValue(id, out var e))
		{
			DeskHost.CabOf.Remove(e);
			DeskHost.EntityOf.Remove(id);
		}
		if (!DeskHost.Orphans.ContainsKey(id))
		{
			DeskHost.Orphans[id] = now;
		}
	}

	/// <summary>The orphaned cabinet that stood on this tile (0 = none).</summary>
	private static int OrphanAt(DeskModel model, int x, int z)
	{
		foreach (int id in DeskHost.Orphans.Keys)
		{
			CabinetInfo cab = model.Get(id);
			if (cab != null && cab.PosX == x && cab.PosZ == z)
			{
				return id;
			}
		}
		return 0;
	}

	public override void BeforeSaving(SaveSystemType system_type)
	{
		base.BeforeSaving(system_type);
		try
		{
			if (system_type == SaveSystemType.FullWorld && DesksModule.Active && DeskHost.Live && !string.IsNullOrEmpty(_fingerprint))
			{
				DeskPersist.Save(_fingerprint, Day(), DeskHost.Model);
			}
		}
		catch (Exception ex)
		{
			DesksModule.Warn("side file not written: " + ex.Message);
		}
	}

	public override void AfterLoading(SaveSystemType system_type)
	{
		base.AfterLoading(system_type);
		// Entities were recreated: drop the entity map and re-read the side file next frame.
		_resetPending = true;
	}
}

/// <summary>The side file: …/PlateUpQoL/desks/restaurant-&lt;seed&gt;.json (never inside the save; never deleted).</summary>
internal static class DeskPersist
{
	public static string Directory => Path.Combine(Application.persistentDataPath, "PlateUpQoL", "desks");

	public static string PathFor(string fingerprint)
	{
		return Path.Combine(Directory, DeskSidecar.FileNameFor(fingerprint));
	}

	private static DeskSidecar Read(string fingerprint)
	{
		string path = PathFor(fingerprint);
		if (!File.Exists(path))
		{
			return null;
		}
		DeskSidecar file = DeskSidecar.FromJson(File.ReadAllText(path));
		return (file != null && file.Fingerprint == fingerprint) ? file : null;
	}

	public static void Save(string fingerprint, int day, DeskModel model)
	{
		DeskSidecar file = Read(fingerprint) ?? new DeskSidecar { Fingerprint = fingerprint };
		file.Put(DeskSnapshot.Capture(model, day));
		System.IO.Directory.CreateDirectory(Directory);
		string path = PathFor(fingerprint);
		string temp = path + ".tmp";
		File.WriteAllText(temp, file.ToJson());
		if (File.Exists(path))
		{
			File.Delete(path);
		}
		File.Move(temp, path);
	}

	public static void TryRestore(string fingerprint, int day, DeskModel model)
	{
		if (string.IsNullOrEmpty(fingerprint))
		{
			return;
		}
		try
		{
			DeskSnapshot snap = Read(fingerprint)?.Pick(day);
			if (snap != null)
			{
				int matched = snap.RestoreInto(model);
				DesksModule.Log("restored desk settings (day " + snap.Day + ", " + matched + "/" + snap.Cabs.Count + " cabinets matched)");
			}
		}
		catch (Exception ex)
		{
			DesksModule.Warn("side file not read: " + ex.Message);
		}
	}
}
