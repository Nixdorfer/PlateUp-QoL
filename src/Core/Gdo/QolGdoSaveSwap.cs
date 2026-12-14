using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core.Settings;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.Gdo;

/// <summary>A registered custom GDO with its optional owner hooks (returned by <see cref="QolGdoSaveSwap.Register" />).</summary>
public sealed class QolGdoSwapEntry
{
	public QolGdoSwapRule Rule;

	public int CustomId => Rule.CustomId;

	public int VanillaId => Rule.VanillaId;

	public string SidecarKey => Rule.SidecarKey;

	/// <summary>Optional: state of a placed appliance to keep (called in BeforeSaving, before its QoL components are stripped).</summary>
	public Func<EntityManager, Entity, string> SaveExtra;

	/// <summary>Optional: puts that state back (called in AfterLoading, after the id and the GDO's QoL components are restored).</summary>
	public Action<EntityManager, Entity, string> LoadExtra;
}

/// <summary>
/// Custom GDO save swap (design §1 contract, WP03; decision: no new save components). A KitchenLib custom appliance would put
/// its custom id (and QoL component types) into the save, which then fails to load without QoL. So, on every full-world save:
/// <list type="number">
/// <item>BeforeSaving: every persisted id-carrying value of a registered custom id (placed / held appliance <c>CAppliance</c>,
/// <c>CCreateAppliance</c>, blueprint, blueprint cabinet, crate, letters, shop staple) is set to the rule's vanilla id; a placed
/// appliance also loses its QoL-assembly components (kept in memory) after the owner's <see cref="QolGdoSwapEntry.SaveExtra" />;</item>
/// <item>AfterSaving: the records go to the side file <c>PlateUpQoL/gdo-swap.json</c> keyed by the world signature
/// (<see cref="QolGdoSignature" />), and the live world gets its custom ids / components back;</item>
/// <item>AfterLoading: the loaded world's signature finds its snapshot (exact, or a near match of the same restaurant whose every
/// record finds its value), ids are set back to custom, missing QoL properties of the custom GDO are added, then
/// <see cref="QolGdoSwapEntry.LoadExtra" />.</item>
/// </list>
/// Without QoL the save loads with the vanilla stand-ins. Core: never gated (the save format must not depend on a switch); with
/// no rule registered nothing happens at all. Host only (only the host saves).
/// <para>Hook order (integrators, WP03 review #4): nothing orders other systems' IPersist hooks against this system's. Another
/// system's <c>BeforeSaving</c> may already see vanilla ids and stripped components, its <c>AfterLoading</c> may still see them.
/// So do all save / load work of a custom appliance in <see cref="QolGdoSwapEntry.SaveExtra" /> /
/// <see cref="QolGdoSwapEntry.LoadExtra" />, or subscribe to <see cref="AfterLoadRestored" /> (raised after every full-world load
/// once the custom ids are back), never in an own IPersist hook keyed on the custom id.</para>
/// <para>Saved set: the 8 slot kinds below are rewritten. <c>CShopBuilderOption.Appliance</c> also persists a purchasable custom
/// id; it is left as is because vanilla <c>CreateShopOptions.AfterLoading</c> requests a rebuild that destroys every option
/// before use (checked by the gdo self-test, <c>load.real.shop-option-dropped</c>).</para>
/// </summary>
public static class QolGdoSaveSwap
{
	private static readonly QolGdoSwapRegistry Table = new QolGdoSwapRegistry();

	private static readonly Dictionary<int, QolGdoSwapEntry> Entries = new Dictionary<int, QolGdoSwapEntry>();

	/// <summary>Registers custom GDO <paramref name="customId" /> to be saved as vanilla <paramref name="vanillaId" /> (see <see cref="QolGdoSwapRegistry.Register" />).</summary>
	public static QolGdoSwapEntry Register(int customId, int vanillaId, string sidecarKey)
	{
		QolGdoSwapRule rule = Table.Register(customId, vanillaId, sidecarKey);
		QolGdoSwapEntry entry = new QolGdoSwapEntry { Rule = rule };
		Entries[customId] = entry;
		Debug.Log("[QoL/Gdo] save swap registered: " + rule);
		return entry;
	}

	public static bool Unregister(int customId)
	{
		Entries.Remove(customId);
		return Table.Unregister(customId);
	}

	public static bool IsCustom(int id) => Table.IsCustom(id);

	/// <summary>The id as it is saved (vanilla stand-in of a registered custom id, else the id).</summary>
	public static int ToVanilla(int id) => Table.ToVanilla(id);

	public static bool TryGet(int customId, out QolGdoSwapEntry entry) => Entries.TryGetValue(customId, out entry);

	public static IEnumerable<QolGdoSwapEntry> All => Entries.Values;

	internal static QolGdoSwapRegistry Registry => Table;

	/// <summary>Raised after every full-world load (host) once registered custom ids and their properties are back (also when none were).</summary>
	public static event Action<EntityManager> AfterLoadRestored;

	internal static void RaiseAfterLoadRestored(EntityManager em)
	{
		Action<EntityManager> handlers = AfterLoadRestored;
		if (handlers == null)
		{
			return;
		}
		foreach (Action<EntityManager> h in handlers.GetInvocationList())
		{
			try
			{
				h(em);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[QoL/Gdo] AfterLoadRestored handler failed: " + ex.Message);
			}
		}
	}

	/// <summary>Self-test only: side file somewhere else (the result folder), so a test run never touches the player's side file.</summary>
	public static string SidecarOverride;

	/// <summary>Side file path (QoL folder, or <see cref="SidecarOverride" />).</summary>
	public static string SidecarPath => !string.IsNullOrEmpty(SidecarOverride) ? SidecarOverride : SettingsStore.Folder != null ? Path.Combine(SettingsStore.Folder, "gdo-swap.json") : Path.Combine(Application.persistentDataPath, "PlateUpQoL", "gdo-swap.json");

	/// <summary>Self-test switch: also count custom ids / QoL component types left in the saved set (slow, off in play).</summary>
	public static bool Diagnostics;

	/// <summary>Counters and the last save / load (self-test, logs).</summary>
	public static class Stats
	{
		public static int Saves;

		public static int Loads;

		public static int LastSwapped;

		public static int LastStripped;

		public static int LastExtras;

		/// <summary>
		/// QoL custom GDO ids (registered for the swap, or a KitchenLib custom of the QoL assembly) still in any int field of any
		/// persisted component after the swap, independent of the slot list; components vanilla rebuilds after loading are counted
		/// in <see cref="LastCustomRebuilt" /> instead (Diagnostics only).
		/// </summary>
		public static int LastCustomLeft = -1;

		/// <summary>Where <see cref="LastCustomLeft" /> found them ("Type.field=id").</summary>
		public static List<string> LastCustomLeftWhere = new List<string>();

		/// <summary>QoL custom ids in persisted components rebuilt after loading (<c>CShopBuilderOption</c>) (Diagnostics only).</summary>
		public static int LastCustomRebuilt = -1;

		/// <summary>QoL component type names on saved entities (Diagnostics only; IModComponent singletons excluded).</summary>
		public static List<string> LastQolTypesSaved = new List<string>();

		public static int LastRestoredAfterSave;

		/// <summary>"exact" / "near:&lt;diff&gt;" / "none" / "empty" (no snapshot needed: no vanilla stand-in in the world).</summary>
		public static string LastLoadMatch = "";

		public static int LastLoadRestored;

		public static int LastLoadUnmatched;

		public static ulong LastSaveSignature;

		public static ulong LastLoadSignature;

		public static string LastError = "";
	}
}

/// <summary>The id-carrying component kinds the swap rewrites.</summary>
internal abstract class QolGdoSlot
{
	public string Kind;

	public ComponentType Type;

	public abstract int Get(EntityManager em, Entity e);

	public abstract void Set(EntityManager em, Entity e, int id);

	internal static readonly QolGdoSlot[] All =
	{
		Make<CAppliance>("app", c => c.ID, (c, id) => { c.ID = id; return c; }),
		Make<CCreateAppliance>("create", c => c.ID, (c, id) => { c.ID = id; return c; }),
		Make<CApplianceBlueprint>("bp", c => c.Appliance, (c, id) => { c.Appliance = id; return c; }),
		Make<CBlueprintStore>("store", c => c.ApplianceID, (c, id) => { c.ApplianceID = id; return c; }),
		Make<CCrateAppliance>("crate", c => c.Appliance, (c, id) => { c.Appliance = id; return c; }),
		Make<CLetterAppliance>("lapp", c => c.ApplianceID, (c, id) => { c.ApplianceID = id; return c; }),
		Make<CLetterBlueprint>("lbp", c => c.ApplianceID, (c, id) => { c.ApplianceID = id; return c; }),
		Make<CShopStaple>("staple", c => c.Appliance, (c, id) => { c.Appliance = id; return c; })
	};

	private static QolGdoSlot Make<T>(string kind, Func<T, int> get, Func<T, int, T> set) where T : struct, IComponentData
	{
		return new Slot<T> { Kind = kind, Type = ComponentType.ReadWrite<T>(), Getter = get, Setter = set };
	}

	private sealed class Slot<T> : QolGdoSlot where T : struct, IComponentData
	{
		public Func<T, int> Getter;

		public Func<T, int, T> Setter;

		public override int Get(EntityManager em, Entity e) => Getter(em.GetComponentData<T>(e));

		public override void Set(EntityManager em, Entity e, int id) => em.SetComponentData(e, Setter(em.GetComponentData<T>(e), id));
	}
}

/// <summary>The ECS side of <see cref="QolGdoSaveSwap" />: IPersist hooks of the world (Core, ungated, host only).</summary>
public class QolGdoSaveSwapSystem : GenericSystemBase, IModSystem
{
	/// <summary>A live value found in the world (entity + slot + entry).</summary>
	private struct Found
	{
		public Entity Entity;

		public QolGdoSlot Slot;

		public QolGdoSlotEntry Entry;
	}

	/// <summary>Components stripped from one placed appliance for the save (type, boxed value or null for a tag).</summary>
	private sealed class Stripped
	{
		public readonly List<(ComponentType type, object value)> Parts = new List<(ComponentType, object)>();
	}

	private EntityQuery[] _queries;

	private List<QolGdoRecord> _pending;

	private Dictionary<int, Stripped> _strippedByRecord;

	private ulong _sigBefore;

	private static readonly Assembly Own = typeof(QolGdoSaveSwap).Assembly;

	private static MethodInfo _getData;

	private static MethodInfo _addData;

	protected override void Initialise()
	{
		base.Initialise();
		_queries = new EntityQuery[QolGdoSlot.All.Length];
		for (int i = 0; i < _queries.Length; i++)
		{
			_queries[i] = GetEntityQuery(new EntityQueryDesc
			{
				All = new[] { QolGdoSlot.All[i].Type },
				None = new[] { ComponentType.ReadOnly<CDoNotPersist>() }
			});
		}
	}

	protected override void OnUpdate()
	{
		// Everything happens in the IPersist hooks (Core: never gated, nothing per frame).
	}

	// ---------------------------------------------------------------- world scan

	private List<Found> Scan()
	{
		List<Found> list = new List<Found>();
		EntityManager em = base.EntityManager;
		for (int i = 0; i < _queries.Length; i++)
		{
			QolGdoSlot slot = QolGdoSlot.All[i];
			using NativeArray<Entity> entities = _queries[i].ToEntityArray(Allocator.Temp);
			foreach (Entity e in entities)
			{
				string pos = QolGdoPos.None;
				if (em.HasComponent<CPosition>(e))
				{
					Vector3 p = em.GetComponentData<CPosition>(e).Position;
					pos = QolGdoPos.Key(p.x, p.y, p.z);
				}
				list.Add(new Found { Entity = e, Slot = slot, Entry = new QolGdoSlotEntry(slot.Kind, pos, slot.Get(em, e)) });
			}
		}
		// Stable order: by entry text, then entity index (records pair with candidates in this order).
		list.Sort((a, b) =>
		{
			int c = string.CompareOrdinal(a.Entry.Text, b.Entry.Text);
			return c != 0 ? c : a.Entity.Index.CompareTo(b.Entity.Index);
		});
		return list;
	}

	/// <summary>World signature: every id-carrying value plus the day (two saves of one restaurant differ at least by day).</summary>
	private ulong Signature(List<Found> found, out uint[] hashes)
	{
		int day;
		try
		{
			day = TryGetSingleton<SDay>(out SDay d) ? d.Day : -1;
		}
		catch (Exception)
		{
			day = -1;
		}
		return QolGdoSignature.Compute(found.Select(f => f.Entry).Concat(new[] { new QolGdoSlotEntry("day", QolGdoPos.None, day) }), out hashes);
	}

	private string Seed()
	{
		try
		{
			return TryGetSingleton<SFixedSeed>(out SFixedSeed seed) ? (seed.Seed.StrValue ?? "") : "";
		}
		catch (Exception)
		{
			return "";
		}
	}

	// ---------------------------------------------------------------- save

	public override void BeforeSaving(SaveSystemType system_type)
	{
		base.BeforeSaving(system_type);
		_pending = null;
		_strippedByRecord = null;
		if (system_type != SaveSystemType.FullWorld || QolGdoSaveSwap.Registry.Count == 0)
		{
			return;
		}
		try
		{
			EntityManager em = base.EntityManager;
			List<QolGdoRecord> records = new List<QolGdoRecord>();
			Dictionary<int, Stripped> stripped = new Dictionary<int, Stripped>();
			int extras = 0;
			foreach (Found f in Scan())
			{
				if (!QolGdoSaveSwap.TryGet(f.Entry.Id, out QolGdoSwapEntry entry))
				{
					continue;
				}
				QolGdoRecord rec = new QolGdoRecord { Kind = f.Entry.Kind, Pos = f.Entry.Pos, VanillaId = entry.VanillaId, CustomId = entry.CustomId, Key = entry.SidecarKey };
				if (f.Slot.Kind == "app")
				{
					if (entry.SaveExtra != null)
					{
						try
						{
							rec.Extra = entry.SaveExtra(em, f.Entity);
							extras++;
						}
						catch (Exception ex)
						{
							Debug.LogWarning("[QoL/Gdo] save hook of " + entry.SidecarKey + " failed: " + ex.Message);
						}
					}
					Stripped s = Strip(em, f.Entity);
					if (s.Parts.Count > 0)
					{
						stripped[records.Count] = s;
					}
				}
				f.Slot.Set(em, f.Entity, entry.VanillaId);
				records.Add(rec);
			}
			_pending = records;
			_strippedByRecord = stripped;
			_sigBefore = Signature(Scan(), out _);
			QolGdoSaveSwap.Stats.LastSwapped = records.Count;
			QolGdoSaveSwap.Stats.LastStripped = stripped.Values.Sum(s => s.Parts.Count);
			QolGdoSaveSwap.Stats.LastExtras = extras;
			if (QolGdoSaveSwap.Diagnostics)
			{
				Diagnose(em);
			}
			if (records.Count > 0)
			{
				Debug.Log("[QoL/Gdo] save: " + records.Count + " custom values saved as vanilla, " + QolGdoSaveSwap.Stats.LastStripped + " QoL components held back");
			}
		}
		catch (Exception ex)
		{
			QolGdoSaveSwap.Stats.LastError = "before saving: " + ex.Message;
			Debug.LogError("[QoL/Gdo] before saving: " + ex);
		}
	}

	public override void AfterSaving(SaveSystemType system_type)
	{
		base.AfterSaving(system_type);
		if (system_type != SaveSystemType.FullWorld || _pending == null)
		{
			return;
		}
		List<QolGdoRecord> records = _pending;
		Dictionary<int, Stripped> stripped = _strippedByRecord;
		_pending = null;
		_strippedByRecord = null;
		try
		{
			EntityManager em = base.EntityManager;
			List<Found> found = Scan();
			ulong sigAfter = Signature(found, out uint[] hashes);
			QolGdoSaveSwap.Stats.Saves++;
			QolGdoSaveSwap.Stats.LastSaveSignature = sigAfter;
			string seed = Seed();
			HashSet<int> standIns = new HashSet<int>(QolGdoSaveSwap.Registry.Rules.Select(r => r.VanillaId));
			bool hasStandIn = found.Any(f => standIns.Contains(f.Entry.Id));
			string path = QolGdoSaveSwap.SidecarPath;
			QolGdoSidecar file = ReadSidecar(path);
			if (file.ShouldWrite(seed, records.Count, hasStandIn))
			{
				// Also an empty snapshot (review #1): it wins the exact match over an older one of this restaurant, so a vanilla
				// stand-in placed where a custom appliance stood stays vanilla.
				QolGdoSnapshot snap = new QolGdoSnapshot { Seed = seed, Saved = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), World = hashes };
				snap.Signatures.Add(sigAfter);
				if (_sigBefore != sigAfter)
				{
					snap.Signatures.Add(_sigBefore);
				}
				snap.Records.AddRange(records);
				file.Put(snap);
				WriteSidecar(path, file);
			}
			// Live world back to custom (entities moved worlds during the save: match them again).
			List<QolGdoSlotEntry> candidates = found.Select(f => f.Entry).ToList();
			List<(int record, int candidate)> pairs = QolGdoMatcher.Assign(records, candidates, out int unmatched);
			foreach ((int r, int c) in pairs)
			{
				Found f = found[c];
				f.Slot.Set(em, f.Entity, records[r].CustomId);
				if (stripped != null && stripped.TryGetValue(r, out Stripped s))
				{
					Unstrip(em, f.Entity, s);
				}
			}
			QolGdoSaveSwap.Stats.LastRestoredAfterSave = pairs.Count;
			if (unmatched > 0)
			{
				QolGdoSaveSwap.Stats.LastError = "after saving: " + unmatched + " values not found again";
				Debug.LogWarning("[QoL/Gdo] after saving: " + unmatched + " custom values were not found again (left as vanilla)");
			}
		}
		catch (Exception ex)
		{
			QolGdoSaveSwap.Stats.LastError = "after saving: " + ex.Message;
			Debug.LogError("[QoL/Gdo] after saving: " + ex);
		}
	}

	private static void WriteSidecar(string path, QolGdoSidecar file)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string tmp = path + ".tmp";
		File.WriteAllText(tmp, file.ToJson() + "\r\n");
		if (File.Exists(path))
		{
			File.Delete(path);
		}
		File.Move(tmp, path);
	}

	private static QolGdoSidecar ReadSidecar(string path)
	{
		try
		{
			return File.Exists(path) ? QolGdoSidecar.FromJson(File.ReadAllText(path)) : new QolGdoSidecar();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Gdo] side file not read: " + ex.Message);
			return new QolGdoSidecar();
		}
	}

	// ---------------------------------------------------------------- load

	public override void AfterLoading(SaveSystemType system_type)
	{
		base.AfterLoading(system_type);
		if (system_type != SaveSystemType.FullWorld || QolGdoSaveSwap.Registry.Count == 0)
		{
			return;
		}
		try
		{
			EntityManager em = base.EntityManager;
			List<Found> found = Scan();
			ulong sig = Signature(found, out uint[] hashes);
			QolGdoSaveSwap.Stats.Loads++;
			QolGdoSaveSwap.Stats.LastLoadSignature = sig;
			QolGdoSaveSwap.Stats.LastLoadRestored = 0;
			QolGdoSaveSwap.Stats.LastLoadUnmatched = 0;
			HashSet<int> standIns = new HashSet<int>(QolGdoSaveSwap.Registry.Rules.Select(r => r.VanillaId));
			if (!found.Any(f => standIns.Contains(f.Entry.Id)))
			{
				QolGdoSaveSwap.Stats.LastLoadMatch = "empty";
				QolGdoSaveSwap.RaiseAfterLoadRestored(em);
				return;
			}
			QolGdoSidecar file = ReadSidecar(QolGdoSaveSwap.SidecarPath);
			List<QolGdoSlotEntry> candidates = found.Select(f => f.Entry).ToList();
			QolGdoSnapshot snap = file.FindExact(sig);
			string match = "exact";
			List<(int record, int candidate)> pairs = null;
			int unmatched = 0;
			if (snap != null)
			{
				pairs = QolGdoMatcher.Assign(snap.Records, candidates, out unmatched);
			}
			else
			{
				snap = file.FindNear(Seed(), hashes, 4, out int diff);
				match = "near:" + diff;
				if (snap != null)
				{
					pairs = QolGdoMatcher.Assign(snap.Records, candidates, out unmatched);
					if (unmatched > 0)
					{
						// a near match must explain every record, else it is some other save of this restaurant
						snap = null;
						pairs = null;
					}
				}
			}
			if (snap == null)
			{
				QolGdoSaveSwap.Stats.LastLoadMatch = "none";
				Debug.Log("[QoL/Gdo] load: no side-file snapshot for this world (signature " + sig.ToString("x16") + "): vanilla stand-ins stay vanilla");
				QolGdoSaveSwap.RaiseAfterLoadRestored(em);
				return;
			}
			QolGdoSaveSwap.Stats.LastLoadMatch = match;
			int restored = 0;
			foreach ((int r, int c) in pairs)
			{
				QolGdoRecord rec = snap.Records[r];
				Found f = found[c];
				if (!CustomExists(rec.CustomId))
				{
					Debug.LogWarning("[QoL/Gdo] load: custom GDO " + rec.CustomId + " (" + rec.Key + ") does not exist in this game data: left as vanilla " + rec.VanillaId);
					continue;
				}
				f.Slot.Set(em, f.Entity, rec.CustomId);
				if (f.Slot.Kind == "app")
				{
					AddCustomProperties(em, f.Entity, rec.CustomId);
					if (QolGdoSaveSwap.TryGet(rec.CustomId, out QolGdoSwapEntry entry) && entry.LoadExtra != null)
					{
						try
						{
							entry.LoadExtra(em, f.Entity, rec.Extra);
						}
						catch (Exception ex)
						{
							Debug.LogWarning("[QoL/Gdo] load hook of " + rec.Key + " failed: " + ex.Message);
						}
					}
				}
				restored++;
			}
			QolGdoSaveSwap.Stats.LastLoadRestored = restored;
			QolGdoSaveSwap.Stats.LastLoadUnmatched = unmatched;
			Debug.Log("[QoL/Gdo] load (" + match + "): " + restored + "/" + snap.Records.Count + " custom values restored");
			QolGdoSaveSwap.RaiseAfterLoadRestored(em);
		}
		catch (Exception ex)
		{
			QolGdoSaveSwap.Stats.LastError = "after loading: " + ex.Message;
			Debug.LogError("[QoL/Gdo] after loading: " + ex);
		}
	}

	private static bool CustomExists(int id)
	{
		try
		{
			return GameData.Main != null && GameData.Main.TryGet<GameDataObject>(id, out GameDataObject _, warn_if_fail: false);
		}
		catch (Exception)
		{
			return false;
		}
	}

	/// <summary>Adds the custom GDO's QoL-assembly properties the loaded entity lacks (they were stripped for the save).</summary>
	private static void AddCustomProperties(EntityManager em, Entity e, int customId)
	{
		if (!GameData.Main.TryGet<Appliance>(customId, out Appliance appliance, warn_if_fail: false) || appliance?.Properties == null)
		{
			return;
		}
		foreach (IApplianceProperty p in appliance.Properties)
		{
			if (p == null || p.GetType().Assembly != Own)
			{
				continue;
			}
			ComponentType ct = ComponentType.ReadWrite(p.GetType());
			if (!em.HasComponent(e, ct))
			{
				Add(em, e, ct, p);
			}
		}
	}

	// ---------------------------------------------------------------- QoL components out of / into the save

	private static Stripped Strip(EntityManager em, Entity e)
	{
		Stripped s = new Stripped();
		using NativeArray<ComponentType> types = em.GetComponentTypes(e, Allocator.Temp);
		foreach (ComponentType ct in types)
		{
			Type t = ct.GetManagedType();
			if (t == null || t.Assembly != Own)
			{
				continue;
			}
			object value = null;
			if (!ct.IsZeroSized && !ct.IsBuffer && !ct.IsSharedComponent && typeof(IComponentData).IsAssignableFrom(t))
			{
				value = GetBoxed(em, e, t);
			}
			else if (ct.IsBuffer || ct.IsSharedComponent)
			{
				Debug.LogWarning("[QoL/Gdo] " + t.Name + " (buffer / shared) on a custom appliance is dropped from the save and not restored");
			}
			s.Parts.Add((ct, value));
			em.RemoveComponent(e, ct);
		}
		return s;
	}

	private static void Unstrip(EntityManager em, Entity e, Stripped s)
	{
		foreach ((ComponentType ct, object value) in s.Parts)
		{
			if (em.HasComponent(e, ct) || ct.IsBuffer || ct.IsSharedComponent)
			{
				continue;
			}
			Add(em, e, ct, value);
		}
	}

	private static void Add(EntityManager em, Entity e, ComponentType ct, object value)
	{
		if (value == null || ct.IsZeroSized)
		{
			em.AddComponent(e, ct);
			return;
		}
		if (_addData == null)
		{
			_addData = typeof(EntityManager).GetMethods().First(m => m.Name == "AddComponentData" && m.IsGenericMethodDefinition && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(Entity));
		}
		_addData.MakeGenericMethod(value.GetType()).Invoke(em, new[] { (object)e, value });
	}

	private static object GetBoxed(EntityManager em, Entity e, Type t)
	{
		if (_getData == null)
		{
			_getData = typeof(EntityManager).GetMethods().First(m => m.Name == "GetComponentData" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Entity));
		}
		return _getData.MakeGenericMethod(t).Invoke(em, new object[] { e });
	}

	/// <summary>A QoL custom GDO id: registered for the swap, or a KitchenLib custom defined in the QoL assembly.</summary>
	private static bool IsQolCustom(int id)
	{
		if (QolGdoSaveSwap.IsCustom(id))
		{
			return true;
		}
		try
		{
			object custom = KitchenLib.Utils.GDOUtils.GetCustomGameDataObject(id);
			return custom != null && custom.GetType().Assembly == Own;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static readonly Dictionary<Type, FieldInfo[]> IntFields = new Dictionary<Type, FieldInfo[]>();

	private static FieldInfo[] IntFieldsOf(Type t)
	{
		if (!IntFields.TryGetValue(t, out FieldInfo[] fields))
		{
			fields = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.FieldType == typeof(int)).ToArray();
			IntFields[t] = fields;
		}
		return fields;
	}

	/// <summary>Persisted components vanilla destroys and rebuilds after every load (a custom id there never reaches the loaded game).</summary>
	private static readonly HashSet<Type> RebuiltAfterLoad = new HashSet<Type> { typeof(CShopBuilderOption) };

	/// <summary>
	/// Self-test diagnostics over the set that is about to be saved: QoL custom ids in any int field of any persisted
	/// IComponentData (not only the swap's slot kinds, review #2), and QoL component types.
	/// </summary>
	private void Diagnose(EntityManager em)
	{
		int left = 0;
		int rebuilt = 0;
		List<string> where = new List<string>();
		Dictionary<int, bool> isCustom = new Dictionary<int, bool>();
		HashSet<string> qol = new HashSet<string>(StringComparer.Ordinal);
		using (EntityQuery all = em.CreateEntityQuery(new EntityQueryDesc { None = new[] { ComponentType.ReadOnly<CDoNotPersist>() } }))
		using (NativeArray<Entity> entities = all.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in entities)
			{
				using NativeArray<ComponentType> types = em.GetComponentTypes(e, Allocator.Temp);
				foreach (ComponentType ct in types)
				{
					Type t = ct.GetManagedType();
					if (t == null)
					{
						continue;
					}
					if (t.Assembly == Own && !typeof(IModComponent).IsAssignableFrom(t))
					{
						qol.Add(t.FullName);
					}
					if (ct.IsZeroSized || ct.IsBuffer || ct.IsSharedComponent || !t.IsValueType || !typeof(IComponentData).IsAssignableFrom(t))
					{
						continue;
					}
					FieldInfo[] fields = IntFieldsOf(t);
					if (fields.Length == 0)
					{
						continue;
					}
					object value;
					try
					{
						value = GetBoxed(em, e, t);
					}
					catch (Exception)
					{
						continue;
					}
					foreach (FieldInfo field in fields)
					{
						int id = (int)field.GetValue(value);
						if (id == 0)
						{
							continue;
						}
						if (!isCustom.TryGetValue(id, out bool custom))
						{
							custom = IsQolCustom(id);
							isCustom[id] = custom;
						}
						if (!custom)
						{
							continue;
						}
						if (RebuiltAfterLoad.Contains(t))
						{
							rebuilt++;
						}
						else
						{
							left++;
							if (where.Count < 20)
							{
								where.Add(t.Name + "." + field.Name + "=" + id);
							}
						}
					}
				}
			}
		}
		QolGdoSaveSwap.Stats.LastQolTypesSaved = qol.OrderBy(x => x, StringComparer.Ordinal).ToList();
		QolGdoSaveSwap.Stats.LastCustomLeft = left;
		QolGdoSaveSwap.Stats.LastCustomLeftWhere = where;
		QolGdoSaveSwap.Stats.LastCustomRebuilt = rebuilt;
	}
}
