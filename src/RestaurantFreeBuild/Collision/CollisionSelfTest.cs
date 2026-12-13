using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using UnityEngine;

namespace RestaurantFreeBuild.Collision;

/// <summary>
/// In-game checks of the four collision options (part of <c>--freebuild-selftest</c> and
/// <c>--freebuild-pointer-selftest</c>; results in SelfTest's result.txt). Needs host / single player
/// with the local chef in a restaurant (or HQ: door / appliance parts are skipped when absent).
/// Players and customers are tested with stand-in colliders that take the same code path when no
/// second chef / no customer is around; real ones are counted when present.
/// </summary>
public sealed class CollisionSelfTest
{
	private const float PushSeconds = 1.2f;

	private readonly List<GameObject> Fakes = new List<GameObject>();

	public static void PureChecks()
	{
		CollisionTests.Run(delegate(string name, bool ok)
		{
			SelfTest.Check("collision.offline." + name.Replace(' ', '_'), ok);
		});
	}

	public IEnumerator Run()
	{
		SelfTest.Line("PHASE collision (players, customers, doors, building)");
		float deadline = Time.realtimeSinceStartup + 600f;
		while ((!PointerSelfTest.Ready() || CollisionRules.Instance == null) && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!PointerSelfTest.Ready() || CollisionRules.Instance == null)
		{
			Check("game_state_ready", ok: false, "no local chef / collision driver (rules=" + (CollisionRules.Instance != null) + ")");
			yield break;
		}
		IEnumerator[] steps = new IEnumerator[]
		{
			OptionChecks(),
			SyncChecks(),
			PairChecks(),
			FakeBlockChecks(CollisionKind.Players),
			FakeBlockChecks(CollisionKind.Customers),
			ApplianceChecks(),
			WallChecks(),
			DoorPartsChecks(),
			PendingRestoreChecks(),
			ExteriorBlockerChecks(),
			WalkThroughHandoverChecks(),
			DoorChecks()
		};
		foreach (IEnumerator step in steps)
		{
			yield return Guarded(step);
			Cleanup();
		}
		CollisionSync.TestOverride = null;
		CollisionRules.Instance?.Maintain(CollisionSync.Effective, force: true);
		Check("restored_effective", CollisionRules.Instance != null && CollisionRules.Instance.AppliedFlags.Equals(CollisionSync.Effective), CollisionSync.Effective.ToString());
	}

	// ---------------- options / l10n / originals ----------------

	private IEnumerator OptionChecks()
	{
		bool all = PointerOptions.PreferenceSystemAvailable;
		bool defaults = all;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			all &= PointerOptions.GetCollisionPref((CollisionKind)i).HasValue;
			defaults &= PointerOptions.CollisionDefault((CollisionKind)i) == true;
		}
		Check("options_registered", all, "own=" + CollisionSync.OwnFlags());
		Check("options_default_vanilla", defaults, "registered defaults must be on (= vanilla)");
		bool localised = true;
		string missing = "";
		foreach (string key in new[] { "collTitle", "collPlayers", "collCustomers", "collDoors", "collBuilding", "collInfo", "collInfo2", "collOriginal" })
		{
			foreach (PointerL10n.Lang lang in Enum.GetValues(typeof(PointerL10n.Lang)))
			{
				string t = PointerL10n.T(key, lang);
				if (string.IsNullOrEmpty(t) || t == key || (lang != PointerL10n.Lang.English && t == PointerL10n.T(key, PointerL10n.Lang.English)))
				{
					localised = false;
					missing += key + "/" + lang + " ";
				}
			}
		}
		Check("labels_localised_en_zh_ru_de", localised, missing);
		string originals = "";
		bool owned = true;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (CollisionRules.OriginalActive((CollisionKind)i))
			{
				originals += CollisionRules.OriginalNames[i] + "=" + (CollisionKind)i + " ";
				owned &= !CollisionMath.WantIgnored(CollisionFlags.Vanilla.With((CollisionKind)i, false), (CollisionKind)i, originalActive: true);
			}
		}
		SelfTest.Line("INFO original collision mods loaded: " + (originals.Length == 0 ? "none" : originals));
		Check("originals_left_alone", owned, originals);
		PointerL10n.Lang current = PointerL10n.Current;
		PointerOptions.TestRelabel(PointerL10n.Lang.Chinese);
		bool infoZh = PointerOptions.MenuText("collInfo") == PointerL10n.T("collInfo", PointerL10n.Lang.Chinese);
		string buttonZh = PointerOptions.MenuButtonName();
		string originalsZh = CollisionRules.OriginalsInfo(PointerL10n.Lang.Chinese);
		bool lineZh = originalsZh == null || PointerOptions.MenuText("collOriginal") == OptionLayout.OriginalsText(PointerL10n.T("collOriginal", PointerL10n.Lang.Chinese), originalsZh);
		PointerOptions.TestRelabel(PointerL10n.Lang.English);
		bool infoEn = PointerOptions.MenuText("collInfo") == PointerL10n.T("collInfo", PointerL10n.Lang.English);
		string buttonEn = PointerOptions.MenuButtonName();
		string originalsEn = CollisionRules.OriginalsInfo(PointerL10n.Lang.English);
		bool lineEn = originalsEn == null || PointerOptions.MenuText("collOriginal") == OptionLayout.OriginalsText(PointerL10n.T("collOriginal", PointerL10n.Lang.English), originalsEn);
		PointerOptions.TestRelabel(current);
		Check("menu_follows_game_language", infoZh && infoEn, "current=" + current);
		// The mod-list button itself (PreferenceSystem shows the manager's English name unless renamed).
		SelfTest.Check("options.menu-button-follows-game-language", buttonZh == PointerL10n.T("menuName", PointerL10n.Lang.Chinese) && buttonEn == PointerL10n.T("menuName", PointerL10n.Lang.English), "zh=" + (buttonZh ?? "null") + " en=" + (buttonEn ?? "null"));
		// Paged menu: structure, fit, every option once, stored values kept, page texts follow the language.
		OptionsSelfTest.Run();
		if (originalsEn == null)
		{
			SelfTest.Line("INFO no original mod loaded: original-mod line not in the menu");
		}
		Check("original_line_follows_game_language", lineZh && lineEn, PointerOptions.MenuText("collOriginal") ?? "none");
		yield break;
	}

	// ---------------- multiplayer channel ----------------

	private IEnumerator SyncChecks()
	{
		if (!NetChannel.IsAuthority)
		{
			SelfTest.Line("INFO collision sync checks need the host; skipped");
			yield break;
		}
		CollisionSync.TestOverride = null;
		CollisionFlags own = CollisionSync.OwnFlags();
		string pushed = null;
		NetChannel.Subscribe(CollisionSync.Topic, delegate(string p)
		{
			pushed = p;
		});
		int pushesBefore = CollisionSync.PushCount;
		NetMessage reply = null;
		bool target = !own.Building;
		CollisionSync.Request(CollisionKind.Building, target, delegate(NetMessage m)
		{
			reply = m;
		});
		yield return WaitFor(() => reply != null, 5f);
		CollisionFlags expected = CollisionSync.Session.Shared(own.With(CollisionKind.Building, target));
		Check("request_set_replied", reply != null && reply.Ok && reply.Payload == expected.Encode(), reply == null ? "no reply" : (reply.Ok + " " + reply.Payload + " " + reply.Error));
		Check("request_set_applies_on_host", CollisionSync.Effective.Equals(expected) && PointerOptions.GetCollisionPref(CollisionKind.Building) == target, CollisionSync.Effective.ToString());
		Check("request_set_pushed_to_players", CollisionSync.PushCount > pushesBefore && pushed == expected.Encode(), "pushes " + pushesBefore + "->" + CollisionSync.PushCount + " last=" + pushed);
		yield return new WaitForSecondsRealtime(0.3f);
		Check("driver_follows_shared_flags", CollisionRules.Instance.AppliedFlags.Equals(expected), CollisionRules.Instance.AppliedFlags.ToString());
		reply = null;
		CollisionSync.Request(CollisionKind.Building, own.Building, delegate(NetMessage m)
		{
			reply = m;
		});
		yield return WaitFor(() => reply != null, 5f);
		Check("request_set_restored", reply != null && reply.Ok && CollisionSync.Effective.Equals(CollisionSync.Session.Shared(own)), CollisionSync.Effective.ToString());
		reply = null;
		NetChannel.Send(CollisionSync.SetOp, "7=x", delegate(NetMessage m)
		{
			reply = m;
		});
		yield return WaitFor(() => reply != null, 5f);
		Check("request_bad_rejected", reply != null && !reply.Ok && CollisionSync.Effective.Equals(CollisionSync.Session.Shared(own)), reply?.Error ?? "no reply");
		reply = null;
		NetChannel.Send(CollisionSync.GetOp, "", delegate(NetMessage m)
		{
			reply = m;
		});
		yield return WaitFor(() => reply != null, 5f);
		Check("request_get_state", reply != null && reply.Ok && reply.Payload == CollisionSync.SharedFlags().Encode(), reply?.Payload ?? "no reply");
		bool originalShared = true;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			originalShared &= !CollisionRules.OriginalActive((CollisionKind)i) || !CollisionSync.SharedFlags().Get((CollisionKind)i);
		}
		Check("original_groups_shared_as_off", originalShared, CollisionSync.SharedFlags().ToString());
	}

	// ---------------- pair bookkeeping ----------------

	private IEnumerator PairChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		CollisionFlags off = new CollisionFlags();
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		yield return new WaitForSecondsRealtime(1.2f);
		rules.Maintain(off, force: true);
		int chefs = CollisionRules.PlayerColliders().Count;
		int customers = UnityEngine.Object.FindObjectsOfType<CustomerView>().Length;
		int appliances = UnityEngine.Object.FindObjectsOfType<ApplianceView>().Count((ApplianceView v) => v.GetComponentsInChildren<Collider>().Any((Collider c) => !c.isTrigger));
		SelfTest.Line("INFO chefs=" + chefs + " customers=" + customers + " solid appliances=" + appliances + " doors=" + rules.Doors.Entries.Count + " pairs players/customers/doors/appliances=" + rules.PairCount(CollisionKind.Players) + "/" + rules.PairCount(CollisionKind.Customers) + "/" + rules.PairCount(CollisionKind.Doors) + "/" + rules.PairCount(CollisionKind.Building));
		ExpectPairs(CollisionKind.Players, chefs >= 2);
		ExpectPairs(CollisionKind.Customers, customers > 0);
		ExpectPairs(CollisionKind.Doors, rules.Doors.Entries.Any((DoorSwing.Entry e) => e.Colliders.Count > 0));
		ExpectPairs(CollisionKind.Building, appliances > 0);
		int bad = 0;
		int total = 0;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			foreach ((Collider a, Collider b) in rules.Pairs((CollisionKind)i).Take(300))
			{
				if (CollisionRules.Usable(a) && CollisionRules.Usable(b))
				{
					total++;
					bad += Physics.GetIgnoreCollision(a, b) ? 0 : 1;
				}
			}
		}
		Check("pairs_ignored_by_physics", total == 0 || bad == 0, bad + " of " + total + " not ignored");
		(Collider, Collider) sample = rules.Pairs(CollisionKind.Building).Concat(rules.Pairs(CollisionKind.Doors)).FirstOrDefault(((Collider, Collider) p) => CollisionRules.Usable(p.Item1) && CollisionRules.Usable(p.Item2));
		if (sample.Item1 != null)
		{
			sample.Item2.enabled = false;
			sample.Item2.enabled = true;
			bool kept = Physics.GetIgnoreCollision(sample.Item1, sample.Item2);
			rules.Maintain(off, force: true);
			Check("pairs_reapplied_after_collider_toggle", Physics.GetIgnoreCollision(sample.Item1, sample.Item2), "unity kept it by itself=" + kept);
		}
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		List<(Collider, Collider)> all = new List<(Collider, Collider)>();
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			all.AddRange(rules.Pairs((CollisionKind)i));
		}
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		bool cleared = true;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			cleared &= rules.PairCount((CollisionKind)i) == 0;
		}
		int still = all.Count(((Collider, Collider) p) => CollisionRules.Usable(p.Item1) && CollisionRules.Usable(p.Item2) && Physics.GetIgnoreCollision(p.Item1, p.Item2) && !WalkOwns(p));
		Check("all_on_restores_vanilla", cleared && still == 0, still + " pair(s) still ignored");
		yield return new WaitForSecondsRealtime(0.3f);
		Check("all_on_doors_released", rules.Doors.Entries.Count == 0 && rules.Doors.OpenCount == 0 && rules.Doors.GhostCount == 0);
	}

	private static bool WalkOwns((Collider, Collider) p)
	{
		LocalPointer lp = LocalPointer.Instance;
		return lp != null && (lp.WalkThroughOwns(p.Item1, p.Item2) || lp.WalkThroughOwns(p.Item2, p.Item1));
	}

	private static void ExpectPairs(CollisionKind kind, bool present)
	{
		int n = CollisionRules.Instance.PairCount(kind);
		if (CollisionRules.OriginalActive(kind))
		{
			Check("pairs_" + kind + "_left_to_original_mod", n == 0, n + " pairs");
		}
		else if (present)
		{
			Check("pairs_" + kind + "_ignored_when_off", n > 0, n + " pairs");
		}
		else
		{
			SelfTest.Line("INFO no real " + kind + " to pair with now (stand-in test covers it)");
		}
	}

	// ---------------- physical: stand-in teammate / customer ----------------

	private IEnumerator FakeBlockChecks(CollisionKind kind)
	{
		string name = kind.ToString().ToLowerInvariant();
		if (CollisionRules.OriginalActive(kind))
		{
			SelfTest.Line("INFO " + kind + " owned by the original mod; physical test skipped");
			yield break;
		}
		if (!FindLine(requireApplianceOnB: false, out Vector2Int a, out Vector2Int b, out _))
		{
			Check(name + ".scenario_found", ok: false, "no three free tiles in a row in one room");
			yield break;
		}
		PlayerView chef = LocalPlayers.Local()[0];
		Rigidbody body = FacingPatch.Body(LocalPlayers.Movement(chef));
		if (body == null)
		{
			Check(name + ".rigidbody", ok: false, "no rigidbody on the local chef");
			yield break;
		}
		GameObject go = new GameObject("FreeBuild CollisionTest " + kind);
		Fakes.Add(go);
		go.transform.position = new Vector3(b.x, 0f, b.y);
		BoxCollider box = go.AddComponent<BoxCollider>();
		box.size = new Vector3(0.9f, 2f, 0.9f);
		box.center = new Vector3(0f, 1f, 0f);
		CollisionRules.TestFakes[(int)kind].Add(box);
		yield return BlockAndPass(kind, name, chef, body, a, b, box);
	}

	/// <summary>Collision on: the chef stops in front of <paramref name="b"/>. Off: the chef walks into / through it.</summary>
	private IEnumerator BlockAndPass(CollisionKind kind, string name, PlayerView chef, Rigidbody body, Vector2Int a, Vector2Int b, Collider obstacle)
	{
		CollisionRules rules = CollisionRules.Instance;
		Vector3 dir = new Vector3(b.x - a.x, 0f, b.y - a.y).normalized;
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		yield return PointerSelfTest.Teleport(chef, a);
		yield return PointerSelfTest.Push(body, dir, PushSeconds);
		Vector2Int blocked = PointerSelfTest.Tile(LocalPlayers.Position(chef));
		Check(name + ".on_blocks", blocked == a, "from " + a + " towards " + b + " ended on " + blocked);
		CollisionFlags off = CollisionFlags.Vanilla.With(kind, false);
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		List<Collider> mine = new List<Collider>();
		CollisionRules.AddSolid(mine, chef);
		Check(name + ".off_pairs_ignored", mine.Count > 0 && mine.All((Collider c) => !CollisionRules.Usable(c) || Physics.GetIgnoreCollision(c, obstacle)), mine.Count + " chef collider(s)");
		bool othersOn = true;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			othersOn &= i == (int)kind || rules.PairCount((CollisionKind)i) == 0;
		}
		Check(name + ".other_groups_untouched", othersOn);
		yield return PointerSelfTest.Teleport(chef, a);
		yield return PointerSelfTest.Push(body, dir, PushSeconds);
		Vector2Int passed = PointerSelfTest.Tile(LocalPlayers.Position(chef));
		Check(name + ".off_passes", (passed - a).x * (b - a).x + (passed - a).y * (b - a).y >= 1, "ended on " + passed);
		yield return SelfTest.Shot("coll-" + name + "-off");
		yield return PointerSelfTest.Teleport(chef, a);
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		Check(name + ".on_again_restores", mine.All((Collider c) => !CollisionRules.Usable(c) || !Physics.GetIgnoreCollision(c, obstacle)));
	}

	// ---------------- physical: real appliance ----------------

	private IEnumerator ApplianceChecks()
	{
		if (!FindLine(requireApplianceOnB: true, out Vector2Int a, out Vector2Int b, out Collider solid))
		{
			SelfTest.Line("INFO no appliance with a free tile in front of it in the same room; using a stand-in appliance");
			yield return FakeBlockChecks(CollisionKind.Building);
			yield break;
		}
		PlayerView chef = LocalPlayers.Local()[0];
		Rigidbody body = FacingPatch.Body(LocalPlayers.Movement(chef));
		if (body == null)
		{
			Check("building.appliance.rigidbody", ok: false, "no rigidbody on the local chef");
			yield break;
		}
		SelfTest.Line("INFO appliance scenario " + a + " -> " + b + " (" + solid.name + ")");
		yield return BlockAndPass(CollisionKind.Building, "building.appliance", chef, body, a, b, solid);
	}

	// ---------------- building: walls ----------------

	/// <summary>"Building" includes the walls: blocked when on, passable when off, chef kept on the map.</summary>
	private IEnumerator WallChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		if (!FindWall(out Vector2Int from, out Vector2Int to, out Collider wall))
		{
			Check("building.wall_scenario_found", ok: false, "no interior wall with free tiles on both sides");
			yield break;
		}
		PlayerView chef = LocalPlayers.Local()[0];
		Rigidbody body = FacingPatch.Body(LocalPlayers.Movement(chef));
		if (body == null)
		{
			Check("building.wall_rigidbody", ok: false, "no rigidbody on the local chef");
			yield break;
		}
		SelfTest.Line("INFO wall scenario " + from + " -> " + to + " (" + wall.name + ")");
		PointerOptions.TestWalkThrough = false;
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
		CollisionFlags off = CollisionFlags.Vanilla.With(CollisionKind.Building, false);
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		List<Collider> building = new List<Collider>();
		CollisionRules.BuildingColliders(building);
		Check("building.walls_in_group", building.Contains(wall) && rules.Pairs(CollisionKind.Building).Any(((Collider, Collider) p) => p.Item2 == wall), building.Count + " building collider(s)");
		Check("building.off_keeps_chef_on_map_flag", CollisionRules.BuildingOff);
		yield return BlockAndPass(CollisionKind.Building, "building.wall", chef, body, from, to, wall);
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		Bounds bounds = GameInfo.GetCurrentPlayableBounds(expand_slightly: false, contract_slightly: true);
		body.position = new Vector3(bounds.max.x + 25f, 0f, bounds.max.z + 25f);
		yield return new WaitForFixedUpdate();
		yield return new WaitForFixedUpdate();
		yield return new WaitForFixedUpdate();
		Vector3 clamped = body.position;
		Check("building.off_kept_in_playable_bounds", bounds.Contains(new Vector3(clamped.x, bounds.center.y, clamped.z)), "position=" + clamped + " bounds=" + bounds);
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		Check("building.on_clears_map_flag", !CollisionRules.BuildingOff);
		yield return PointerSelfTest.Teleport(chef, from);
		PointerOptions.TestWalkThrough = null;
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
	}

	/// <summary>Door panels belong to the door group only: building off leaves doors solid.</summary>
	private IEnumerator DoorPartsChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		HashSet<Collider> doorParts = new HashSet<Collider>();
		foreach (DoorController door in UnityEngine.Object.FindObjectsOfType<DoorController>())
		{
			if (door.Collider != null)
			{
				doorParts.Add(door.Collider);
			}
			foreach (Collider c in door.GetComponentsInChildren<Collider>(includeInactive: true))
			{
				doorParts.Add(c);
			}
		}
		if (doorParts.Count == 0)
		{
			SelfTest.Line("INFO no doors in this scene; door/building separation skipped");
			yield break;
		}
		PointerOptions.TestWalkThrough = false;
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
		CollisionFlags off = CollisionFlags.Vanilla.With(CollisionKind.Building, false);
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		int inBuilding = rules.Pairs(CollisionKind.Building).Count(((Collider, Collider) p) => doorParts.Contains(p.Item1) || doorParts.Contains(p.Item2));
		List<Collider> mine = new List<Collider>();
		CollisionRules.AddSolid(mine, LocalPlayers.Local()[0]);
		int ignored = 0;
		foreach (Collider d in doorParts)
		{
			foreach (Collider c in mine)
			{
				if (CollisionRules.Usable(c) && CollisionRules.Usable(d) && Physics.GetIgnoreCollision(c, d))
				{
					ignored++;
				}
			}
		}
		Check("building.door_parts_not_in_group", inBuilding == 0, inBuilding + " door pair(s) in the building group");
		Check("building.off_doors_still_solid", ignored == 0, ignored + " chef-door pair(s) ignored");
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		PointerOptions.TestWalkThrough = null;
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
	}

	// ---------------- restore of inactive colliders ----------------

	/// <summary>A pair whose collider is inactive when its group is switched on is restored once the collider is active again.</summary>
	private IEnumerator PendingRestoreChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		List<Collider> mine = new List<Collider>();
		CollisionRules.AddSolid(mine, LocalPlayers.Local()[0]);
		mine.RemoveAll((Collider c) => !CollisionRules.Usable(c));
		GameObject go = new GameObject("FreeBuild CollisionTest pending");
		Fakes.Add(go);
		go.transform.position = new Vector3(0f, -60f, 0f);
		BoxCollider box = go.AddComponent<BoxCollider>();
		CollisionRules.TestFakes[(int)CollisionKind.Building].Add(box);
		CollisionFlags off = CollisionFlags.Vanilla.With(CollisionKind.Building, false);
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		Check("pending.ignored_while_off", mine.Count > 0 && mine.All((Collider c) => Physics.GetIgnoreCollision(c, box)), mine.Count + " chef collider(s)");
		box.enabled = false;
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		Check("pending.inactive_pair_kept", rules.PendingWith(box) == mine.Count && rules.PairCount(CollisionKind.Building) == 0, "pending=" + rules.PendingWith(box));
		yield return null;
		box.enabled = true;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		Check("pending.restored_when_active_again", rules.PendingWith(box) == 0 && mine.All((Collider c) => !Physics.GetIgnoreCollision(c, box)), "pending=" + rules.PendingWith(box));
		// Off again while pending: the group claims the pair back instead of restoring it.
		rules.Maintain(off, force: true);
		box.enabled = false;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		rules.Maintain(off, force: true);
		box.enabled = true;
		rules.Maintain(off, force: true);
		Check("pending.claimed_when_off_again", rules.PendingWith(box) == 0 && mine.All((Collider c) => Physics.GetIgnoreCollision(c, box)), "pending=" + rules.PendingWith(box));
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		Check("pending.final_restore", rules.PendingWith(box) == 0 && mine.All((Collider c) => !Physics.GetIgnoreCollision(c, box)));
	}

	/// <summary>
	/// Review scenario: vanilla disables the front door's closed-blocker by day; door collision is
	/// switched back on meanwhile; at night the blocker must stop the chef again.
	/// </summary>
	private IEnumerator ExteriorBlockerChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		if (CollisionRules.OriginalActive(CollisionKind.Doors))
		{
			SelfTest.Line("INFO doors owned by the original mod; blocker test skipped");
			yield break;
		}
		DoorController door = UnityEngine.Object.FindObjectsOfType<DoorController>().FirstOrDefault((DoorController d) => d != null && d.IsExternal && d.Collider != null && d.Collider.gameObject.activeInHierarchy);
		if (door == null)
		{
			SelfTest.Line("INFO no front door blocker in this scene; blocker test skipped");
			yield break;
		}
		Collider blocker = door.Collider;
		bool wasEnabled = blocker.enabled;
		List<Collider> mine = new List<Collider>();
		CollisionRules.AddSolid(mine, LocalPlayers.Local()[0]);
		mine.RemoveAll((Collider c) => !CollisionRules.Usable(c));
		PointerOptions.TestWalkThrough = false;
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
		try
		{
			blocker.enabled = true;
			CollisionFlags off = CollisionFlags.Vanilla.With(CollisionKind.Doors, false);
			CollisionSync.TestOverride = off;
			rules.Maintain(off, force: true);
			bool ignoredOff = mine.Count > 0 && mine.All((Collider c) => Physics.GetIgnoreCollision(c, blocker));
			blocker.enabled = false; // day: vanilla opens the front door
			CollisionSync.TestOverride = CollisionFlags.Vanilla;
			rules.Maintain(CollisionFlags.Vanilla, force: true);
			blocker.enabled = true; // night: closed again
			rules.Maintain(CollisionFlags.Vanilla, force: true);
			bool solidAgain = mine.All((Collider c) => !Physics.GetIgnoreCollision(c, blocker));
			Check("doors.blocker_ignored_when_off", ignoredOff, mine.Count + " chef collider(s)");
			Check("doors.blocker_solid_after_on_while_disabled", solidAgain && rules.PendingWith(blocker) == 0, "pending=" + rules.PendingWith(blocker));
		}
		finally
		{
			blocker.enabled = wasEnabled;
			PointerOptions.TestWalkThrough = null;
		}
		LocalPointer.Instance?.MaintainWalkThrough(force: true);
		yield break;
	}

	/// <summary>Switching walk-through off must not make doors / walls solid while their shared group is off.</summary>
	private IEnumerator WalkThroughHandoverChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		LocalPointer lp = LocalPointer.Instance;
		if (lp == null)
		{
			SelfTest.Line("INFO no local pointer; walk-through handover skipped");
			yield break;
		}
		CollisionFlags off = CollisionFlags.Vanilla.With(CollisionKind.Doors, false).With(CollisionKind.Building, false);
		CollisionSync.TestOverride = off;
		rules.Maintain(off, force: true);
		PointerOptions.TestWalkThrough = true;
		lp.MaintainWalkThrough(force: true);
		int walkPairs = lp.WallPairsIgnored;
		PointerOptions.TestWalkThrough = false;
		lp.MaintainWalkThrough(force: true);
		List<(Collider, Collider)> held = rules.Pairs(CollisionKind.Doors).Concat(rules.Pairs(CollisionKind.Building)).Where(((Collider, Collider) p) => CollisionRules.Usable(p.Item1) && CollisionRules.Usable(p.Item2)).ToList();
		int lost = held.Count(((Collider, Collider) p) => !Physics.GetIgnoreCollision(p.Item1, p.Item2));
		Check("walk_off_keeps_shared_pairs", lost == 0, lost + " of " + held.Count + " shared pair(s) made solid (walk pairs " + walkPairs + ")");
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		int still = held.Count(((Collider, Collider) p) => Physics.GetIgnoreCollision(p.Item1, p.Item2));
		Check("walk_off_then_on_restores", still == 0, still + " pair(s) still ignored");
		PointerOptions.TestWalkThrough = null;
		lp.MaintainWalkThrough(force: true);
	}

	private static bool FindWall(out Vector2Int from, out Vector2Int to, out Collider collider)
	{
		from = default(Vector2Int);
		to = default(Vector2Int);
		collider = null;
		TileManager tiles = PointerNet.GameWorld?.GetExistingSystem<TileManager>();
		LayoutView layout = UnityEngine.Object.FindObjectsOfType<LayoutView>().FirstOrDefault((LayoutView v) => v != null && v.IsInitialised && v.Builder?.Walls != null);
		if (tiles == null || layout == null)
		{
			return false;
		}
		HashSet<Vector2Int> interior = PointerSelfTest.InteriorTiles();
		foreach (Wall wall in layout.Builder.Walls)
		{
			if (wall.IsExternal || wall.Collider == null || !CollisionRules.Usable(wall.Collider))
			{
				continue;
			}
			Vector2Int a = new Vector2Int(Mathf.RoundToInt(wall.Tile1.x), Mathf.RoundToInt(wall.Tile1.y));
			Vector2Int b = new Vector2Int(Mathf.RoundToInt(wall.Tile2.x), Mathf.RoundToInt(wall.Tile2.y));
			if (interior.Contains(a) && interior.Contains(b) && PointerSelfTest.Free(tiles, a) && PointerSelfTest.Free(tiles, b) && Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) == 1)
			{
				from = a;
				to = b;
				collider = wall.Collider;
				return true;
			}
		}
		return false;
	}

	// ---------------- doors ----------------

	private IEnumerator DoorChecks()
	{
		CollisionRules rules = CollisionRules.Instance;
		if (CollisionRules.OriginalActive(CollisionKind.Doors))
		{
			SelfTest.Line("INFO doors owned by the original mod (" + CollisionRules.OriginalNames[(int)CollisionKind.Doors] + "); swing test skipped");
			yield break;
		}
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		yield return new WaitForSecondsRealtime(0.5f);
		if (!FindDoor(out DoorController door, out Vector2Int t1, out Vector2Int t2, out bool tilesFree))
		{
			SelfTest.Line("INFO no interior door with a hinge in this layout; door checks skipped");
			yield break;
		}
		HingeJoint hinge = door.Hinge;
		JointSpring rest = hinge.spring;
		bool restUse = hinge.useSpring;
		PlayerView chef = LocalPlayers.Local()[0];
		Rigidbody body = FacingPatch.Body(LocalPlayers.Movement(chef));
		List<Collider> mine = new List<Collider>();
		CollisionRules.AddSolid(mine, chef);
		SelfTest.Line("INFO door " + t1 + " | " + t2 + " external=" + door.IsExternal + " rest target=" + rest.targetPosition + " use=" + restUse + " tiles free=" + tilesFree);
		Check("doors.vanilla_collides_when_on", door.Collider == null || !CollisionRules.Usable(door.Collider) || mine.All((Collider c) => !CollisionRules.Usable(c) || !Physics.GetIgnoreCollision(c, door.Collider)));
		CollisionFlags off = CollisionFlags.Vanilla.With(CollisionKind.Doors, false);
		CollisionSync.TestOverride = off;
		yield return new WaitForSecondsRealtime(0.5f);
		rules.Maintain(off, force: true);
		DoorSwing.Entry entry = rules.Doors.Entries.FirstOrDefault((DoorSwing.Entry e) => e.Door == door);
		Check("doors.taken_over", entry != null && entry.CanSwing && entry.HasPose, entry == null ? "no entry" : ("swing=" + entry.CanSwing + " pose=" + entry.HasPose));
		if (entry == null)
		{
			yield break;
		}
		bool ignored = entry.Colliders.Count > 0 && entry.Colliders.All((Collider d) => !CollisionRules.Usable(d) || mine.All((Collider c) => !CollisionRules.Usable(c) || Physics.GetIgnoreCollision(c, d)));
		Check("doors.panel_ignored_when_off", ignored, entry.Colliders.Count + " door collider(s)");
		Vector3 w1 = new Vector3(t1.x, 0f, t1.y);
		if (tilesFree && body != null)
		{
			yield return PointerSelfTest.Teleport(chef, t1);
		}
		else
		{
			DoorSwing.TestPusher = w1;
		}
		yield return new WaitForSecondsRealtime(1.2f);
		Check("doors.opens_when_chef_near", entry.Latch.Open, "distance chef-door=" + Vector3.Distance(LocalPlayers.Position(chef), entry.Centre).ToString("F2"));
		Check("doors.spring_open_target", Mathf.Abs(Mathf.Abs(hinge.spring.targetPosition) - entry.OpenAngle) < 0.5f && hinge.useSpring, "target=" + hinge.spring.targetPosition + " open=" + entry.OpenAngle);
		Check("doors.swung_open", Mathf.Abs(hinge.angle) > 15f, "hinge angle=" + hinge.angle.ToString("F1"));
		Check("doors.swings_away_from_chef", SwungAway(entry, w1), "angle=" + hinge.angle.ToString("F1"));
		bool ghostAvailable = entry.Ghost != null || UnityEngine.Object.FindObjectsOfType<PhaseWhenStuck>().Any((PhaseWhenStuck p) => p.PhaseMaterial != null);
		if (ghostAvailable)
		{
			Check("doors.see_through_while_open", entry.Ghosted);
		}
		else
		{
			SelfTest.Line("INFO no phase material in this scene; see-through check skipped");
		}
		yield return SelfTest.Shot("coll-door-open");
		if (tilesFree && body != null)
		{
			Vector3 dir = new Vector3(t2.x - t1.x, 0f, t2.y - t1.y).normalized;
			yield return PointerSelfTest.Push(body, dir, PushSeconds);
			Vector2Int end = PointerSelfTest.Tile(LocalPlayers.Position(chef));
			Check("doors.chef_walks_through", (end - t1).x * (t2 - t1).x + (end - t1).y * (t2 - t1).y >= 1, "ended on " + end);
			Vector2Int far = FarTile(t1, t2);
			yield return PointerSelfTest.Teleport(chef, far);
		}
		DoorSwing.TestPusher = null;
		yield return new WaitForSecondsRealtime(2f);
		Check("doors.closes_when_chef_left", !entry.Latch.Open && !entry.Driving, "open=" + entry.Latch.Open);
		Check("doors.vanilla_spring_back", Mathf.Abs(hinge.spring.targetPosition - rest.targetPosition) < 0.5f && Mathf.Abs(hinge.spring.spring - rest.spring) < 0.01f && hinge.useSpring == restUse, "target=" + hinge.spring.targetPosition + " vs " + rest.targetPosition);
		Check("doors.material_back", !entry.Ghosted);
		CollisionSync.TestOverride = CollisionFlags.Vanilla;
		rules.Maintain(CollisionFlags.Vanilla, force: true);
		yield return new WaitForSecondsRealtime(0.5f);
		Check("doors.on_releases_all", rules.Doors.Entries.Count == 0 && rules.PairCount(CollisionKind.Doors) == 0);
		Check("doors.on_collides_again", entry.Colliders.All((Collider d) => !CollisionRules.Usable(d) || mine.All((Collider c) => !CollisionRules.Usable(c) || !Physics.GetIgnoreCollision(c, d) || WalkOwns((c, d)))));
	}

	private static bool SwungAway(DoorSwing.Entry e, Vector3 pusher)
	{
		// Panel centre now vs the chef's side of the door plane.
		Vector3 centre = Vector3.zero;
		int n = 0;
		foreach (Renderer r in e.Renderers)
		{
			if (r != null)
			{
				centre += r.bounds.center;
				n++;
			}
		}
		if (n == 0)
		{
			return true;
		}
		centre /= n;
		float chefSide = Vector3.Dot(pusher - e.Centre, e.Normal);
		float panelSide = Vector3.Dot(new Vector3(centre.x, 0f, centre.z) - e.Centre, e.Normal);
		return chefSide * panelSide <= 0f;
	}

	private static bool FindDoor(out DoorController door, out Vector2Int t1, out Vector2Int t2, out bool tilesFree)
	{
		door = null;
		t1 = default(Vector2Int);
		t2 = default(Vector2Int);
		tilesFree = false;
		TileManager tiles = PointerNet.GameWorld?.GetExistingSystem<TileManager>();
		bool found = false;
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			if (view == null || !view.IsInitialised || view.Builder?.Doors == null)
			{
				continue;
			}
			foreach (Door d in view.Builder.Doors)
			{
				if (d.DoorController == null || d.DoorController.Hinge == null || d.IsCurrentlyDisabled || d.DoorController.Door == null || !d.DoorController.Door.activeInHierarchy)
				{
					continue;
				}
				Vector3 w1 = d.Tile1.ToWorld();
				Vector3 w2 = d.Tile2.ToWorld();
				Vector2Int a = new Vector2Int(Mathf.RoundToInt(w1.x), Mathf.RoundToInt(w1.z));
				Vector2Int b = new Vector2Int(Mathf.RoundToInt(w2.x), Mathf.RoundToInt(w2.z));
				bool free = tiles != null && PointerSelfTest.Free(tiles, a) && PointerSelfTest.Free(tiles, b) && !d.DoorController.IsExternal;
				if (!found || (free && !tilesFree))
				{
					door = d.DoorController;
					t1 = a;
					t2 = b;
					tilesFree = free;
					found = true;
				}
			}
		}
		return found;
	}

	private static Vector2Int FarTile(Vector2Int t1, Vector2Int t2)
	{
		TileManager tiles = PointerNet.GameWorld?.GetExistingSystem<TileManager>();
		foreach (Vector2Int t in PointerSelfTest.InteriorTiles().OrderBy((Vector2Int t) => t.x * 1000 + t.y))
		{
			if (Mathf.Max(Mathf.Abs(t.x - t1.x), Mathf.Abs(t.y - t1.y)) >= 3 && Mathf.Max(Mathf.Abs(t.x - t2.x), Mathf.Abs(t.y - t2.y)) >= 3 && (tiles == null || PointerSelfTest.Free(tiles, t)))
			{
				return t;
			}
		}
		return t1 + (t1 - t2) * 3;
	}

	/// <summary>Tiles A, B (= A + d) in one room, A free, B free (or holding a solid appliance), and C = B + d free in the same room.</summary>
	private static bool FindLine(bool requireApplianceOnB, out Vector2Int a, out Vector2Int b, out Collider solid)
	{
		a = default(Vector2Int);
		b = default(Vector2Int);
		solid = null;
		TileManager tiles = PointerNet.GameWorld?.GetExistingSystem<TileManager>();
		LayoutView layout = UnityEngine.Object.FindObjectsOfType<LayoutView>().FirstOrDefault((LayoutView v) => v != null && v.IsInitialised && v.Builder?.Blueprint?.Tiles != null);
		if (tiles == null || layout == null)
		{
			return false;
		}
		Dictionary<LayoutPosition, Room> rooms = layout.Builder.Blueprint.Tiles;
		Dictionary<Vector2Int, Collider> applianceAt = new Dictionary<Vector2Int, Collider>();
		if (requireApplianceOnB)
		{
			foreach (ApplianceView view in UnityEngine.Object.FindObjectsOfType<ApplianceView>())
			{
				Collider c = view.GetComponentsInChildren<Collider>().FirstOrDefault((Collider x) => !x.isTrigger && CollisionRules.Usable(x) && x.bounds.size.y > 0.3f);
				if (c != null)
				{
					Vector2Int t = PointerSelfTest.Tile(view.transform.position);
					if (!applianceAt.ContainsKey(t))
					{
						applianceAt[t] = c;
					}
				}
			}
		}
		Vector2Int[] dirs = new Vector2Int[4]
		{
			new Vector2Int(1, 0),
			new Vector2Int(-1, 0),
			new Vector2Int(0, 1),
			new Vector2Int(0, -1)
		};
		foreach (Vector2Int t in PointerSelfTest.InteriorTiles().OrderBy((Vector2Int t) => t.x * 1000 + t.y))
		{
			if (!PointerSelfTest.Free(tiles, t))
			{
				continue;
			}
			foreach (Vector2Int d in dirs)
			{
				Vector2Int nb = t + d;
				Vector2Int nc = nb + d;
				if (!SameRoom(rooms, t, nb))
				{
					continue;
				}
				if (requireApplianceOnB)
				{
					if (!applianceAt.TryGetValue(nb, out Collider c))
					{
						continue;
					}
					a = t;
					b = nb;
					solid = c;
					return true;
				}
				if (PointerSelfTest.Free(tiles, nb) && SameRoom(rooms, nb, nc) && PointerSelfTest.Free(tiles, nc))
				{
					a = t;
					b = nb;
					return true;
				}
			}
		}
		return false;
	}

	private static bool SameRoom(Dictionary<LayoutPosition, Room> rooms, Vector2Int a, Vector2Int b)
	{
		return rooms.TryGetValue(new LayoutPosition(a.x, a.y), out Room ra) && rooms.TryGetValue(new LayoutPosition(b.x, b.y), out Room rb) && ra.ID == rb.ID && LayoutHelpers.IsInside(ra);
	}

	// ---------------- helpers ----------------

	private void Cleanup()
	{
		foreach (GameObject go in Fakes)
		{
			if (go != null)
			{
				UnityEngine.Object.Destroy(go);
			}
		}
		Fakes.Clear();
		foreach (List<Collider> list in CollisionRules.TestFakes)
		{
			list.Clear();
		}
		DoorSwing.TestPusher = null;
	}

	private static IEnumerator WaitFor(Func<bool> done, float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (!done() && Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private IEnumerator Guarded(IEnumerator step)
	{
		while (true)
		{
			object current;
			try
			{
				if (!step.MoveNext())
				{
					yield break;
				}
				current = step.Current;
			}
			catch (Exception ex)
			{
				Check("exception", ok: false, ex.GetType().Name + ": " + ex.Message.Replace('\n', ' '));
				Debug.LogError("[FreeBuild] Collision self-test step failed: " + ex);
				yield break;
			}
			yield return current;
		}
	}

	private static void Check(string name, bool ok, string detail = "")
	{
		SelfTest.Check("collision." + name, ok, detail);
	}
}
