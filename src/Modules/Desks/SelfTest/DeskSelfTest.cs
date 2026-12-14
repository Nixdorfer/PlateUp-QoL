using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Desks.Ecs;
using PlateUpQoL.Desks.Logic;
using PlateUpQoL.Desks.Net;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Desks.SelfTest;

/// <summary>
/// In-game self-test of the blueprint cabinet indicators (flask / copier / discount), inert unless the game is started
/// with <c>--qol-desks-selftest</c> (<c>--qol-desks-selftest-quit</c> quits afterwards, <c>--qol-desks-selftest-out=DIR</c>
/// sets the result folder). Title -> HQ -> random restaurant, then it spawns a research, a copying and a discount desk
/// around cabinet A and two far cabinets F1 / F2, sets their priorities through <see cref="DeskNet.Request" /> (what
/// the F5 window does) and checks the indicator GameObjects of the real cabinet views against the expected state:
/// QoL rules, live toggles, kind / targeting / module off = vanilla, desks removed / placed, and that the cabinets'
/// components stay vanilla. Writes PASS / FAIL lines and "SELFTEST DONE" to result.txt plus offscreen screenshots.
/// </summary>
internal sealed partial class DeskSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-desks-selftest";

	internal const string QuitArgument = "--qol-desks-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-desks-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-desk-icons/result";

	private static bool _armed;

	private static bool _runnerStarted;

	private static bool _finished;

	private static float _nextTick;

	private static DeskSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private TileManager _tiles;

	private Appliance _cabinetGdo;

	private Appliance _researchGdo;

	private Appliance _copyGdo;

	private Appliance _discountGdo;

	private Appliance _enchantGdo;

	private Appliance _upgradable;

	private Appliance _plain;

	private readonly List<Entity> _spawned = new List<Entity>();

	private Entity _cabA;

	private Entity _cabF1;

	private Entity _cabF2;

	private Entity _research;

	private Vector2Int _researchTile;

	private int _idA;

	private int _idF1;

	private int _idF2;

	private static readonly FieldInfo FieldUpgrading = AccessTools.Field(typeof(BlueprintStoreView), "IsUpgrading");

	private static readonly FieldInfo FieldCopying = AccessTools.Field(typeof(BlueprintStoreView), "IsCopying");

	private static readonly FieldInfo FieldMakingFree = AccessTools.Field(typeof(BlueprintStoreView), "IsMakingFree");

	private const CabIcon All = CabIcon.Upgrade | CabIcon.Copy | CabIcon.MakeFree;

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any((string a) => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string ArgValue(string prefix)
	{
		try
		{
			string arg = Environment.GetCommandLineArgs().FirstOrDefault((string a) => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
			return arg?.Substring(prefix.Length + 1);
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		// HOWTO §1: a MonoBehaviour created during mod activation is destroyed by the boot sequence.
		Application.onBeforeRender += EnsureRunner;
		DesksModule.Log("self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		if (_runnerStarted)
		{
			DesksModule.Warn("self-test runner was destroyed, restarting it");
		}
		GameObject go = new GameObject("QoL desks self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<DeskSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Log(string line)
	{
		DesksModule.Log("[selftest] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception ex)
		{
			DesksModule.Warn("self-test log failed: " + ex.Message);
		}
	}

	private void Info(string text)
	{
		Log("INFO " + text);
	}

	private void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_passed++;
		}
		else
		{
			_failed++;
		}
		Log((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" - " + detail)));
	}

	private IEnumerator Start()
	{
		_runnerStarted = true;
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		DesksModule.Log("SELFTEST START");
		Log("QoL desks self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		yield return StartRun();
		bool savedTargeting = DesksSettings.Targeting;
		DeskScope savedScope = DesksSettings.Scope;
		bool[] savedKinds = (bool[])DesksSettings.KindEnabled.Clone();
		bool savedGate = QolGate.Desks;
		NewCabinetPolicy savedPolicy = DesksSettings.NewCabinets;
		bool savedChoice = DesksSettings.UpgradeChoice;
		bool savedPriority = DesksSettings.UsePriority;
		bool savedAvoid = DesksSettings.AvoidSameCabinet;
		yield return HasArgument(UpgradesArgument) ? RunUpgrades() : Run();
		DesksSettings.UpgradeChoice = savedChoice;
		DesksSettings.UsePriority = savedPriority;
		DesksSettings.AvoidSameCabinet = savedAvoid;
		DesksSettings.Targeting = savedTargeting;
		DesksSettings.Scope = savedScope;
		Array.Copy(savedKinds, DesksSettings.KindEnabled, savedKinds.Length);
		QolGate.Desks = savedGate;
		DesksSettings.NewCabinets = savedPolicy;
		Log("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	// ---------------------------------------------------------------- the checks

	private IEnumerator Run()
	{
		float until = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < until && (FindWorld() == null || !DeskHost.Live))
		{
			yield return null;
		}
		_world = FindWorld();
		Check("setup.restaurant", _world != null && DeskHost.Live, "scene=" + GameInfo.CurrentScene + " live=" + DeskHost.Live);
		if (_world == null)
		{
			yield break;
		}
		_em = _world.EntityManager;
		_tiles = _world.GetExistingSystem<TileManager>();
		Check("patch.installed", CabinetIconPatch.Installed, "transpiler replaced the SendUpdate call of BlueprintStoreView.UpdateView");
		Check("view.fields", FieldUpgrading != null && FieldCopying != null && FieldMakingFree != null);
		if (!FindGdos())
		{
			yield break;
		}
		DesksSettings.Targeting = true;
		DesksSettings.Scope = DeskScope.Restaurant;
		DesksSettings.NewCabinets = NewCabinetPolicy.AppendEnabled;
		for (int k = 0; k < DesksSettings.KindEnabled.Length; k++)
		{
			DesksSettings.KindEnabled[k] = true;
		}
		QolGate.Desks = true;
		if (!PlanTiles(out Vector2Int a, out List<Vector2Int> deskTiles, out Vector2Int f1, out Vector2Int f2, out Vector2Int f3))
		{
			yield break;
		}
		_cabA = Spawn(_cabinetGdo, a);
		_cabF1 = Spawn(_cabinetGdo, f1);
		_cabF2 = Spawn(_cabinetGdo, f2);
		_research = Spawn(_researchGdo, deskTiles[0]);
		_researchTile = deskTiles[0];
		Spawn(_copyGdo, deskTiles[1]);
		Spawn(_discountGdo, deskTiles[2]);
		if (_enchantGdo != null && deskTiles.Count > 3)
		{
			Spawn(_enchantGdo, deskTiles[3]);
		}
		until = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < until && !_spawned.All((Entity e) => _em.Exists(e) && _em.HasComponent<CAppliance>(e)))
		{
			yield return null;
		}
		Check("setup.spawned", _spawned.All((Entity e) => _em.Exists(e) && _em.HasComponent<CAppliance>(e)), _spawned.Count + " appliances");
		FillStores(_upgradable);
		until = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < until && (Id(_cabA) == 0 || Id(_cabF1) == 0 || Id(_cabF2) == 0 || ViewOf(_cabA) == null || ViewOf(_cabF1) == null || ViewOf(_cabF2) == null))
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(1f);
		_idA = Id(_cabA);
		_idF1 = Id(_cabF1);
		_idF2 = Id(_cabF2);
		Check("setup.model", _idA != 0 && _idF1 != 0 && _idF2 != 0, "ids A=" + _idA + " F1=" + _idF1 + " F2=" + _idF2);
		Check("setup.views", ViewOf(_cabA) != null && ViewOf(_cabF1) != null && ViewOf(_cabF2) != null);
		Check("setup.eligible", Eligible(_idA) && Eligible(_idF1) && Eligible(_idF2), "flags A=" + DeskHost.Model.Get(_idA)?.Flags + " F1=" + DeskHost.Model.Get(_idF1)?.Flags);
		HashSet<ComponentType> typesA = Types(_cabA);
		DescribeDesks();
		Log("PHASE vanilla (module off)");
		QolGate.Desks = false;
		yield return ExpectVanilla("vanilla.off");
		Check("vanilla.layout.adjacent-lit", Component(_cabA) == All, "A component " + Component(_cabA) + " (all three desks next to A)");
		Check("vanilla.layout.far-dark", Component(_cabF1) == CabIcon.None && Component(_cabF2) == CabIcon.None, "F1 " + Component(_cabF1) + " F2 " + Component(_cabF2));
		yield return Capture("desk_icons_vanilla");
		Log("PHASE QoL priorities (A greyed, F1 enabled, F2 greyed)");
		QolGate.Desks = true;
		yield return WaitLive();
		foreach (DeskKind kind in new[] { DeskKind.Research, DeskKind.Copy, DeskKind.Discount })
		{
			DeskNet.Request(DeskOp.Enable(kind, _idA, on: false));
			DeskNet.Request(DeskOp.Enable(kind, _idF1, on: true));
			DeskNet.Request(DeskOp.Enable(kind, _idF2, on: false));
		}
		// Enchanting desks (ours, or one the setting starts with) also light the flask: greyed for all three here,
		// their own phase below.
		foreach (int id in new[] { _idA, _idF1, _idF2 })
		{
			DeskNet.Request(DeskOp.Enable(DeskKind.Enchant, id, on: false));
		}
		Check("qol.model", !DeskHost.Model.IsEnabled(DeskKind.Research, _idA) && DeskHost.Model.Number(DeskKind.Research, _idF1) > 0 && DeskHost.Model.Number(DeskKind.Research, _idA) == 0 && DeskHost.Model.Number(DeskKind.Copy, _idF2) == 0);
		DescribeDesks();
		yield return Expect("qol.greyed-far", CabIcon.None, All, CabIcon.None);
		Check("qol.component-untouched", Component(_cabA) == All && Component(_cabF1) == CabIcon.None, "A " + Component(_cabA) + " F1 " + Component(_cabF1) + " (view-side only)");
		Check("qol.disables-desk-untouched", DisablesDesk(_cabA) == VanillaDisablesDesk(_cabA), "A DisablesDeskAfterImprovement=" + DisablesDesk(_cabA));
		yield return Capture("desk_icons_qol");
		Log("PHASE live toggles (as the F5 window)");
		DeskNet.Request(DeskOp.Enable(DeskKind.Research, _idA, on: true));
		yield return Expect("toggle.research-A-on", CabIcon.Upgrade, All, CabIcon.None);
		DeskNet.Request(DeskOp.Enable(DeskKind.Research, _idF1, on: false));
		yield return Expect("toggle.research-F1-off", CabIcon.Upgrade, CabIcon.Copy | CabIcon.MakeFree, CabIcon.None);
		DeskNet.Request(DeskOp.Enable(DeskKind.Copy, _idF2, on: true));
		yield return Expect("toggle.copy-F2-on", CabIcon.Upgrade, CabIcon.Copy | CabIcon.MakeFree, CabIcon.Copy);
		DeskNet.Request(DeskOp.Enable(DeskKind.Copy, _idF2, on: false));
		DeskNet.Request(DeskOp.Enable(DeskKind.Research, _idF1, on: true));
		yield return Expect("toggle.back", CabIcon.Upgrade, All, CabIcon.None);
		DeskNet.Request(DeskOp.Move(DeskKind.Research, _idF1, _idA));
		yield return Expect("toggle.priority-order-irrelevant", CabIcon.Upgrade, All, CabIcon.None);
		if (EnchantDesks() > 0)
		{
			bool canEnchant = DeskHost.Model.Get(_idF2)?.Has(CabFlags.CanEnchant) ?? false;
			Info("enchanting desks " + EnchantDesks() + ", F2 blueprint can be enchanted: " + canEnchant);
			DeskNet.Request(DeskOp.Enable(DeskKind.Enchant, _idF2, on: true));
			yield return Expect("enchant.F2-on", CabIcon.Upgrade, All, canEnchant ? CabIcon.Upgrade : CabIcon.None);
			DeskNet.Request(DeskOp.Enable(DeskKind.Enchant, _idF2, on: false));
			yield return Expect("enchant.F2-off", CabIcon.Upgrade, All, CabIcon.None);
		}
		else
		{
			Log("SKIP enchant.* - no enchanting desk");
		}
		Log("PHASE eligibility");
		SetStore(_cabF1, _plain);
		yield return Expect("eligible.not-upgradable-no-flask", CabIcon.Upgrade, CabIcon.Copy | CabIcon.MakeFree, CabIcon.None);
		SetStore(_cabF1, _upgradable, price: 1);
		yield return Expect("eligible.price-1-no-discount", CabIcon.Upgrade, CabIcon.Upgrade | CabIcon.Copy, CabIcon.None);
		SetStore(_cabF1, _upgradable, upgraded: true);
		yield return Expect("eligible.upgraded-tonight-no-flask", CabIcon.Upgrade, CabIcon.Copy | CabIcon.MakeFree, CabIcon.None);
		SetStore(_cabF1, _upgradable, copied: true);
		yield return Expect("eligible.copied-no-copier", CabIcon.Upgrade, CabIcon.Upgrade | CabIcon.MakeFree, CabIcon.None);
		SetStore(_cabF1, _upgradable, madeFree: true);
		yield return Expect("eligible.made-free-no-discount", CabIcon.Upgrade, CabIcon.Upgrade | CabIcon.Copy, CabIcon.None);
		SetStore(_cabF1, _upgradable);
		if (!_em.HasComponent<CBlueprintStoreOriginalIsCopy>(_cabF1))
		{
			_em.AddComponent<CBlueprintStoreOriginalIsCopy>(_cabF1);
			yield return Expect("eligible.original-is-copy-no-copier", CabIcon.Upgrade, CabIcon.Upgrade | CabIcon.MakeFree, CabIcon.None);
			_em.RemoveComponent<CBlueprintStoreOriginalIsCopy>(_cabF1);
		}
		yield return Expect("eligible.back", CabIcon.Upgrade, All, CabIcon.None);
		Log("PHASE settings");
		DesksSettings.KindEnabled[(int)DeskKind.Copy] = false;
		yield return Expect("kind.copy-off-vanilla-copier", CabIcon.Upgrade | CabIcon.Copy, CabIcon.Upgrade | CabIcon.MakeFree, CabIcon.None);
		DesksSettings.KindEnabled[(int)DeskKind.Copy] = true;
		yield return Expect("kind.copy-on", CabIcon.Upgrade, All, CabIcon.None);
		DesksSettings.Scope = DeskScope.Adjacent;
		yield return Expect("scope.adjacent", CabIcon.Upgrade, CabIcon.None, CabIcon.None);
		DesksSettings.Scope = DeskScope.Restaurant;
		yield return Expect("scope.restaurant", CabIcon.Upgrade, All, CabIcon.None);
		DesksSettings.Targeting = false;
		yield return ExpectVanilla("targeting.off-vanilla");
		DesksSettings.Targeting = true;
		yield return Expect("targeting.on", CabIcon.Upgrade, All, CabIcon.None);
		Log("PHASE desks removed / placed");
		DestroyResearch();
		yield return null;
		yield return null;
		DescribeDesks();
		yield return Expect("desk.research-removed", CabIcon.None, CabIcon.Copy | CabIcon.MakeFree, CabIcon.None);
		_research = Spawn(_researchGdo, _researchTile);
		yield return Expect("desk.research-placed", CabIcon.Upgrade, All, CabIcon.None);
		if (f3 != a)
		{
			Entity f3Cab = Spawn(_cabinetGdo, f3);
			until = Time.realtimeSinceStartup + 5f;
			while (Time.realtimeSinceStartup < until && (Id(f3Cab) == 0 || ViewOf(f3Cab) == null))
			{
				yield return null;
			}
			SetStore(f3Cab, _upgradable);
			yield return ExpectOne("cabinet.placed-far-lit", f3Cab, All);
		}
		else
		{
			Log("SKIP cabinet.placed-far-lit - no fourth free tile");
		}
		Log("PHASE module off again");
		QolGate.Desks = false;
		yield return ExpectVanilla("module.off-vanilla");
		QolGate.Desks = true;
		yield return WaitLive();
		yield return Expect("module.on-again", CabIcon.Upgrade, All, CabIcon.None);
		HashSet<ComponentType> typesAfter = Types(_cabA);
		Check("save.no-new-components", typesAfter.SetEquals(typesA), "before " + typesA.Count + " after " + typesAfter.Count + " " + string.Join(",", typesAfter.Except(typesA).Select((ComponentType t) => t.ToString())));
		Check("save.no-qol-components", !typesAfter.Any((ComponentType t) => (t.GetManagedType()?.Namespace ?? "").StartsWith("PlateUpQoL", StringComparison.Ordinal)));
	}

	private void DescribeDesks()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CDeskTarget));
		using NativeArray<Entity> desks = q.ToEntityArray(Allocator.Temp);
		foreach (Entity d in desks)
		{
			CDeskTarget t = _em.GetComponentData<CDeskTarget>(d);
			string pos = _em.HasComponent<CPosition>(d) ? _em.GetComponentData<CPosition>(d).Position.ToString() : "-";
			string effect = _em.HasComponent<CCabinetModifier>(d) ? Component(d).ToString() : "no modifier";
			string active = _em.HasComponent<CAppliesEffect>(d) ? _em.GetComponentData<CAppliesEffect>(d).IsActive.ToString() : "-";
			string gdo = _em.HasComponent<CAppliance>(d) ? _em.GetComponentData<CAppliance>(d).ID.ToString() : "-";
			Info("desk " + d + " gdo=" + gdo + " pos=" + pos + " kind=" + DeskClassifier.KindOf(_em, d, in t) + " up=" + t.RequireUpgrade + " copy=" + t.RequireCopyable + " free=" + t.RequireMakeFree + " ench=" + _em.HasComponent<CDeskRequiresEnchantment>(d) + " effect=" + effect + " active=" + active + " target=" + t.Target);
		}
		Info("research desk " + _research + " exists=" + _em.Exists(_research) + " spawned=" + string.Join(",", _spawned.Select((Entity e) => e.ToString())));
	}

	private int EnchantDesks()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CDeskTarget), typeof(CDeskRequiresEnchantment));
		return q.CalculateEntityCount();
	}

	private IEnumerator WaitLive()
	{
		float until = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < until && !DeskHost.Live)
		{
			yield return null;
		}
		yield return null;
	}

	private World FindWorld()
	{
		for (int i = 0; i < World.All.Count; i++)
		{
			World w = World.All[i];
			if (w != null && w.IsCreated && w.GetExistingSystem<DeskWorld>() != null && w.GetExistingSystem<PlayerManager>() != null && w.GetExistingSystem<TileManager>() != null)
			{
				using EntityQuery q = w.EntityManager.CreateEntityQuery(typeof(SKitchenMarker));
				if (q.CalculateEntityCount() > 0)
				{
					return w;
				}
			}
		}
		return null;
	}

	private bool FindGdos()
	{
		List<Appliance> all = GameData.Main.Get<Appliance>().ToList();
		_cabinetGdo = all.FirstOrDefault((Appliance x) => Has<CBlueprintStore>(x));
		_researchGdo = all.FirstOrDefault((Appliance x) => Desk(x, (CDeskTarget t) => t.RequireUpgrade) && !Has<CDeskRequiresEnchantment>(x));
		_copyGdo = all.FirstOrDefault((Appliance x) => Desk(x, (CDeskTarget t) => t.RequireCopyable) && !Has<CDeskRequiresEnchantment>(x));
		_discountGdo = all.FirstOrDefault((Appliance x) => Desk(x, (CDeskTarget t) => t.RequireMakeFree) && !Has<CDeskRequiresEnchantment>(x));
		_enchantGdo = all.FirstOrDefault((Appliance x) => Has<CDeskTarget>(x) && Has<CDeskRequiresEnchantment>(x));
		_upgradable = all.FirstOrDefault((Appliance x) => x.name == "Hob" && x.HasUpgrades) ?? all.FirstOrDefault((Appliance x) => x.HasUpgrades && x.PurchaseCost > 1 && !Has<CDeskTarget>(x));
		_plain = all.FirstOrDefault((Appliance x) => !x.HasUpgrades && x.PurchaseCost > 1 && !Has<CDeskTarget>(x) && !Has<CBlueprintStore>(x));
		Info("gdos cabinet=" + Name(_cabinetGdo) + " research=" + Name(_researchGdo) + " copy=" + Name(_copyGdo) + " discount=" + Name(_discountGdo) + " enchant=" + Name(_enchantGdo) + " upgradable=" + Name(_upgradable) + " plain=" + Name(_plain));
		bool ok = _cabinetGdo != null && _researchGdo != null && _copyGdo != null && _discountGdo != null && _upgradable != null && _plain != null;
		Check("setup.gdos", ok);
		return ok;
	}

	private static string Name(Appliance a)
	{
		return (a == null) ? "-" : (a.name + "#" + a.ID);
	}

	private static bool Has<T>(Appliance a) where T : struct, IApplianceProperty
	{
		return a?.Properties != null && a.Properties.Any((IApplianceProperty p) => p is T);
	}

	private static bool Desk(Appliance a, Func<CDeskTarget, bool> pred)
	{
		return a?.Properties != null && a.Properties.Any((IApplianceProperty p) => p is CDeskTarget t && pred(t));
	}

	private bool Free(Vector2Int t)
	{
		IntVector3 p = new IntVector3(t.x, 0, t.y);
		return _tiles.GetOccupant(p) == Entity.Null && _tiles.IsSuitableEmptyTile(p, allow_oob: false, allow_outside: false, allow_features: false);
	}

	private int Room(Vector2Int t)
	{
		return _tiles.GetRoom(new IntVector3(t.x, 0, t.y));
	}

	private static int Cheb(Vector2Int p, Vector2Int q)
	{
		return Math.Max(Math.Abs(p.x - q.x), Math.Abs(p.y - q.y));
	}

	/// <summary>A: free tile with three free orthogonal neighbours in its room (the desks); F1..F3: free tiles at least 3 tiles away from all of them.</summary>
	private bool PlanTiles(out Vector2Int a, out List<Vector2Int> desks, out Vector2Int f1, out Vector2Int f2, out Vector2Int f3)
	{
		a = default(Vector2Int);
		f1 = f2 = f3 = default(Vector2Int);
		desks = null;
		Vector2Int centre = new Vector2Int(0, 0);
		using (EntityQuery q = _em.CreateEntityQuery(typeof(CPlayer), typeof(CPosition)))
		{
			using NativeArray<Entity> players = q.ToEntityArray(Allocator.Temp);
			if (players.Length > 0)
			{
				Vector3 p = _em.GetComponentData<CPosition>(players[0]).Position;
				centre = new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
			}
		}
		List<Vector2Int> free = new List<Vector2Int>();
		for (int dx = -20; dx <= 20; dx++)
		{
			for (int dz = -20; dz <= 20; dz++)
			{
				Vector2Int t = new Vector2Int(centre.x + dx, centre.y + dz);
				if (Free(t))
				{
					free.Add(t);
				}
			}
		}
		HashSet<Vector2Int> freeSet = new HashSet<Vector2Int>(free);
		Vector2Int[] orth = { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };
		// First pass: A must also have a fourth neighbour (enchanting desk); second pass: three are enough.
		for (int pass = 0; pass < 2; pass++)
		foreach (Vector2Int t in free.OrderBy((Vector2Int t) => (t - centre).sqrMagnitude))
		{
			List<Vector2Int> around = orth.Select((Vector2Int d) => t + d).Where((Vector2Int n) => freeSet.Contains(n) && Room(n) == Room(t)).Take(3).ToList();
			if (around.Count < 3)
			{
				continue;
			}
			// A fourth neighbour (any of the 8) for the enchanting desk, when there is one.
			Vector2Int[] ring = { new Vector2Int(-1, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1), new Vector2Int(-1, -1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(1, 1) };
			List<Vector2Int> extra = ring.Select((Vector2Int d) => t + d).Where((Vector2Int n) => !around.Contains(n) && freeSet.Contains(n) && Room(n) == Room(t)).Take(1).ToList();
			if (pass == 0 && (extra.Count == 0 || _enchantGdo == null))
			{
				continue;
			}
			around.AddRange(extra);
			List<Vector2Int> used = new List<Vector2Int>(around) { t };
			List<Vector2Int> far = free.Where((Vector2Int f) => used.All((Vector2Int u) => Cheb(f, u) >= 3)).OrderBy((Vector2Int f) => (f - t).sqrMagnitude).ToList();
			// Far cabinets not next to each other either (keeps them independent).
			List<Vector2Int> picked = new List<Vector2Int>();
			foreach (Vector2Int f in far)
			{
				if (picked.All((Vector2Int g) => Cheb(f, g) >= 2))
				{
					picked.Add(f);
					if (picked.Count == 3)
					{
						break;
					}
				}
			}
			if (picked.Count < 2)
			{
				continue;
			}
			a = t;
			desks = around;
			f1 = picked[0];
			f2 = picked[1];
			f3 = (picked.Count > 2) ? picked[2] : t;
			Info("tiles A=" + a + " desks=" + string.Join(" ", desks) + " F1=" + f1 + " F2=" + f2 + " F3=" + ((f3 == a) ? "-" : f3.ToString()) + " rooms A=" + Room(a) + " F1=" + Room(f1) + " F2=" + Room(f2));
			Check("setup.tiles", true);
			return true;
		}
		Check("setup.tiles", false, free.Count + " free tiles, no spot with 3 free neighbours and 2 far tiles");
		return false;
	}

	private Entity Spawn(Appliance gdo, Vector2Int t)
	{
		Entity e = _em.CreateEntity(typeof(CCreateAppliance), typeof(CPosition));
		_em.SetComponentData(e, new CCreateAppliance
		{
			ID = gdo.ID
		});
		_em.SetComponentData(e, new CPosition(new Vector3(t.x, 0f, t.y)));
		_spawned.Add(e);
		return e;
	}

	private void DestroyResearch()
	{
		if (_em.Exists(_research))
		{
			_em.DestroyEntity(_research);
		}
	}

	private void FillStores(Appliance blueprint)
	{
		foreach (Entity cab in new[] { _cabA, _cabF1, _cabF2 })
		{
			SetStore(cab, blueprint);
		}
	}

	private void SetStore(Entity cab, Appliance blueprint, int price = 60, bool upgraded = false, bool copied = false, bool madeFree = false)
	{
		if (!_em.Exists(cab) || !_em.HasComponent<CBlueprintStore>(cab))
		{
			Info("cabinet " + cab + " has no CBlueprintStore yet");
			return;
		}
		CBlueprintStore store = _em.GetComponentData<CBlueprintStore>(cab);
		store.InUse = true;
		store.ApplianceID = blueprint.ID;
		store.Price = price;
		store.HasBeenUpgraded = upgraded;
		store.HasBeenCopied = copied;
		store.HasBeenMadeFree = madeFree;
		_em.SetComponentData(cab, store);
	}

	private static int Id(Entity cab)
	{
		return DeskHost.CabIdOf(cab);
	}

	private static bool Eligible(int id)
	{
		CabinetInfo info = DeskHost.Model.Get(id);
		return info != null && CabinetIcons.Eligible(DeskKind.Research, info) && CabinetIcons.Eligible(DeskKind.Copy, info) && CabinetIcons.Eligible(DeskKind.Discount, info);
	}

	private HashSet<ComponentType> Types(Entity e)
	{
		using NativeArray<ComponentType> types = _em.GetComponentTypes(e, Allocator.Temp);
		return new HashSet<ComponentType>(types);
	}

	/// <summary>The cabinet's vanilla component (what vanilla's view would show).</summary>
	private CabIcon Component(Entity cab)
	{
		if (!_em.Exists(cab) || !_em.HasComponent<CCabinetModifier>(cab))
		{
			return CabIcon.None;
		}
		CCabinetModifier m = _em.GetComponentData<CCabinetModifier>(cab);
		return CabinetIcons.Of(m.Upgrades, m.Duplicates, m.MakesFree);
	}

	private bool DisablesDesk(Entity cab)
	{
		return _em.Exists(cab) && _em.HasComponent<CCabinetModifier>(cab) && _em.GetComponentData<CCabinetModifier>(cab).DisablesDeskAfterImprovement;
	}

	/// <summary>Vanilla ApplyCabinetModifiers' DisablesDeskAfterImprovement: defaults or any active source in range.</summary>
	private bool VanillaDisablesDesk(Entity cab)
	{
		CCabinetModifier own = _em.GetComponentData<CCabinetModifier>(cab);
		bool value = own.DefaultDisablesDeskAfterImprovement;
		if (_em.HasComponent<CAffectedBy>(cab))
		{
			DynamicBuffer<CAffectedBy> buffer = _em.GetBuffer<CAffectedBy>(cab);
			for (int i = 0; i < buffer.Length; i++)
			{
				Entity s = buffer[i].Entity;
				if (_em.Exists(s) && _em.HasComponent<CAppliesEffect>(s) && _em.GetComponentData<CAppliesEffect>(s).IsActive && _em.HasComponent<CCabinetModifier>(s))
				{
					value |= _em.GetComponentData<CCabinetModifier>(s).DisablesDeskAfterImprovement;
				}
			}
		}
		return value;
	}

	private BlueprintStoreView ViewOf(Entity cab)
	{
		if (!_em.Exists(cab) || !_em.HasComponent<CPosition>(cab))
		{
			return null;
		}
		Vector3 pos = _em.GetComponentData<CPosition>(cab).Position;
		BlueprintStoreView best = null;
		float bestDist = 0.75f;
		foreach (BlueprintStoreView view in UnityEngine.Object.FindObjectsOfType<BlueprintStoreView>())
		{
			Vector3 v = view.transform.position;
			float d = new Vector2(v.x - pos.x, v.z - pos.z).magnitude;
			if (d < bestDist)
			{
				bestDist = d;
				best = view;
			}
		}
		return best;
	}

	/// <summary>What the cabinet's view shows: the indicator GameObjects vanilla's UpdateData switches.</summary>
	private CabIcon? Visual(Entity cab)
	{
		BlueprintStoreView view = ViewOf(cab);
		if (view == null)
		{
			return null;
		}
		return CabinetIcons.Of(Active(view, FieldUpgrading), Active(view, FieldCopying), Active(view, FieldMakingFree));
	}

	private static bool Active(BlueprintStoreView view, FieldInfo field)
	{
		GameObject go = field?.GetValue(view) as GameObject;
		return go != null && go.activeSelf;
	}

	private IEnumerator Expect(string name, CabIcon a, CabIcon f1, CabIcon f2)
	{
		Dictionary<Entity, CabIcon> expected = new Dictionary<Entity, CabIcon>
		{
			[_cabA] = a,
			[_cabF1] = f1,
			[_cabF2] = f2
		};
		yield return ExpectAll(name, expected, vanilla: false);
	}

	private IEnumerator ExpectOne(string name, Entity cab, CabIcon icons)
	{
		yield return ExpectAll(name, new Dictionary<Entity, CabIcon> { [cab] = icons }, vanilla: false);
	}

	/// <summary>Vanilla: every cabinet's view shows exactly its CCabinetModifier component, and QoL computes nothing.</summary>
	private IEnumerator ExpectVanilla(string name)
	{
		yield return ExpectAll(name, null, vanilla: true);
	}

	private IEnumerator ExpectAll(string name, Dictionary<Entity, CabIcon> expected, bool vanilla)
	{
		Entity[] cabs = (expected != null) ? expected.Keys.ToArray() : new[] { _cabA, _cabF1, _cabF2 };
		float start = Time.realtimeSinceStartup;
		float until = start + 4f;
		int frames = 0;
		// At least a few frames so a stale view can't pass; then until it matches or the timeout.
		while (true)
		{
			frames++;
			bool match = frames > 3 && cabs.All((Entity c) => Visual(c) == (vanilla ? Component(c) : expected[c]));
			if (match || Time.realtimeSinceStartup > until)
			{
				break;
			}
			yield return null;
		}
		foreach (Entity cab in cabs)
		{
			string label = (cab == _cabA) ? "A" : (cab == _cabF1) ? "F1" : (cab == _cabF2) ? "F2" : ("cab" + cab.Index);
			CabIcon want = vanilla ? Component(cab) : expected[cab];
			CabIcon? got = Visual(cab);
			bool computed = CabinetIconPatch.TryGetIcons(cab, out var qol);
			bool ok = got == want && (vanilla ? !computed : (computed && qol == want));
			Check(name + "." + label, ok, "view=" + (got?.ToString() ?? "no view") + " want=" + want + " qol=" + (computed ? qol.ToString() : "-") + " component=" + Component(cab) + " after " + (int)((Time.realtimeSinceStartup - start) * 1000f) + " ms");
		}
	}

	private IEnumerator Capture(string name)
	{
		yield return new WaitForEndOfFrame();
		Camera main = Camera.main;
		if (main == null || !_em.Exists(_cabA))
		{
			Info("capture " + name + ": no camera");
			yield break;
		}
		Vector3 a = _em.GetComponentData<CPosition>(_cabA).Position;
		Vector3 f = _em.GetComponentData<CPosition>(_cabF1).Position;
		Vector3 focus = (a + f) / 2f;
		Info("capture " + name + " focus " + focus + " main camera at " + main.transform.position + " fov " + main.fieldOfView + " ortho " + main.orthographic);
		float spread = Mathf.Max(6f, (a - f).magnitude);
		GameObject go = new GameObject("desk self-test camera");
		RenderTexture rt = new RenderTexture(1280, 720, 24);
		try
		{
			Camera camera = go.AddComponent<Camera>();
			camera.CopyFrom(main);
			camera.orthographic = false;
			camera.fieldOfView = 45f;
			camera.nearClipPlane = 0.3f;
			camera.farClipPlane = 200f;
			camera.transform.position = focus + new Vector3(0f, spread * 1.3f, -spread * 0.9f);
			camera.transform.LookAt(focus);
			camera.ResetWorldToCameraMatrix();
			camera.ResetProjectionMatrix();
			camera.ResetCullingMatrix();
			camera.rect = new Rect(0f, 0f, 1f, 1f);
			camera.aspect = (float)rt.width / rt.height;
			camera.targetTexture = rt;
			camera.Render();
			RenderTexture.active = rt;
			Texture2D texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, mipChain: false);
			texture.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
			texture.Apply();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), texture.EncodeToPNG());
			UnityEngine.Object.Destroy(texture);
			Info("screenshot " + name + ".png");
		}
		catch (Exception ex)
		{
			Info("capture " + name + " failed: " + ex.Message);
		}
		finally
		{
			RenderTexture.active = null;
			rt.Release();
			UnityEngine.Object.Destroy(rt);
			UnityEngine.Object.Destroy(go);
		}
	}

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3)

	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 90f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		Info("title screen reached, scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(3f);
		IDictionary players = null;
		try
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
			Controllers.InputSource source = Controllers.InputSourceIdentifier.Default;
			players = typeof(Controllers.BaseInputSource).GetField("Players", flags)?.GetValue(source) as IDictionary;
			if (players != null && players.Count == 0)
			{
				Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
				IEnumerable devices = inputSystem?.GetProperty("devices")?.GetValue(null) as IEnumerable;
				object keyboard = devices?.Cast<object>().FirstOrDefault((object d) => (d.GetType().GetProperty("path")?.GetValue(d) as string) == "/Keyboard");
				typeof(Controllers.InputSource).GetMethod("AssignController", flags)?.Invoke(source, new object[1] { keyboard });
			}
		}
		catch (Exception ex)
		{
			Info("pair keyboard failed: " + ex.Message);
		}
		until = Time.realtimeSinceStartup + 15f;
		while (players != null && players.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		try
		{
			if (players == null || players.Count == 0)
			{
				Info("create game: no local input player");
				yield break;
			}
			int playerId = (int)players.Keys.Cast<object>().First();
			ProfileIdentifier profile = default(ProfileIdentifier);
			bool found = false;
			foreach (ProfileIdentifier candidate in ProfileStore.Main.AvailableProfiles())
			{
				if (ProfileStore.Main.TryGetProfile(candidate, out var data) && !data.RequiresTutorial)
				{
					profile = candidate;
					found = true;
					break;
				}
			}
			if (!found)
			{
				profile = ProfileAccessor.EnsureProfile(Controllers.InputSourceIdentifier.Default.GetPlatformUser(playerId)).Identifier;
			}
			Session.RetainedPlayers.Clear();
			Session.RetainedPlayers.Add(new RetainedPlayer
			{
				PlayerProfile = profile,
				InputPlayerID = playerId
			});
			Session.CreateGame(allow_networking: false, retain_players: false);
			Info("create game: player=" + playerId + " existing profile=" + found);
		}
		catch (Exception ex2)
		{
			Info("create game failed: " + ex2);
		}
	}

	private IEnumerator StartRun()
	{
		yield return StartGameFromMenu();
		float until = Time.realtimeSinceStartup + 180f;
		while (GameInfo.CurrentScene != SceneType.Franchise && GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			yield return new WaitForSecondsRealtime(5f);
			IEnumerator routine = null;
			try
			{
				Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
				object instance = type?.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
				routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
				Info("start run: scene=" + GameInfo.CurrentScene + " routine=" + (routine != null));
			}
			catch (Exception ex)
			{
				Info("start run failed: " + ex.Message);
			}
			if (routine != null)
			{
				StartCoroutine(routine);
			}
			until = Time.realtimeSinceStartup + 120f;
			while (GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		Info("after start run: scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(8f);
	}
}
