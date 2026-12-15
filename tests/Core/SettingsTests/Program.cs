using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;

namespace SettingsTests;

/// <summary>
/// Offline checks of the Core settings library. Usage: dotnet run --project tests/Core/SettingsTests
/// Prints PASS / FAIL per check and "TOTAL pass=N fail=M"; exit code = failures.
/// </summary>
public static partial class Program
{
	private static int _pass;

	private static int _fail;

	private static void MigrationChecks()
	{
		Fresh();
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.collision.building"] = false });
		Check("migrate.building off -> walk through walls", BuilderSettings.WalkThroughWalls.Value && QolSettings.IsDirty && !QolSettings.ExportValues().ContainsKey("builder.collision.building"));
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.collision.building"] = true });
		Check("migrate.building on -> default, key dropped", !BuilderSettings.WalkThroughWalls.Value && !QolSettings.ExportValues().ContainsKey("builder.collision.building"));
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.collision.building"] = false, ["builder.pointer.walkThroughWalls"] = false });
		Check("migrate.explicit new key wins", !BuilderSettings.WalkThroughWalls.Value);
		// Batch 3 WP07: the softcore Bool became the game mode choice.
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.softcore.enabled"] = true });
		Check("migrate.softcore on -> game mode softcore", BuilderSettings.GameMode.Value == "softcore" && QolSettings.IsDirty && !QolSettings.ExportValues().ContainsKey("builder.softcore.enabled") && (string)QolSettings.ExportValues()["builder.gameMode"] == "softcore");
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.softcore.enabled"] = false });
		Check("migrate.softcore off -> vanilla (default, not stored)", BuilderSettings.GameMode.Value == "vanilla" && QolSettings.IsDirty && !QolSettings.ExportValues().ContainsKey("builder.softcore.enabled") && !QolSettings.ExportValues().ContainsKey("builder.gameMode"));
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.softcore.enabled"] = true, ["builder.gameMode"] = "longrun" });
		Check("migrate.softcore: stored game mode wins", BuilderSettings.GameMode.Value == "longrun" && !QolSettings.ExportValues().ContainsKey("builder.softcore.enabled"));
		Check("game mode: penalty row live only in long run", BuilderSettings.LongRunPenalty.D.Requires == "builder.gameMode=longrun" && BuilderSettings.LongRunPenalty.Applies && BuilderSettings.GameMode.Set("softcore") != SetResult.ReadOnly && !BuilderSettings.LongRunPenalty.Applies);
		Check("game mode: penalty 0-10 step 0.25, host", BuilderSettings.LongRunPenalty.D.Min == 0 && BuilderSettings.LongRunPenalty.D.Max == 10 && Math.Abs(BuilderSettings.LongRunPenalty.D.Step - 0.25) < 1e-9 && BuilderSettings.LongRunPenalty.D.Scope == SettingScope.Host && BuilderSettings.GameMode.D.Scope == SettingScope.Host);
		Check("game mode: old switch gone", QolSettings.Find("builder.softcore.enabled") == null && QolSettings.Find("builder.gameMode")?.Choices.SequenceEqual(new[] { "vanilla", "softcore", "longrun" }) == true);
		QolSettings.LoadValues(new Dictionary<string, object> { ["builder.pointer.armLength"] = 3L });
		Check("migrate.nothing to do = clean", !QolSettings.IsDirty && BuilderSettings.ArmLength.Value == 3);
	}

	private static void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_pass++;
		}
		else
		{
			_fail++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : " — " + detail));
	}

	private static void Fresh()
	{
		QolSettings.ResetForTests();
		QolSettingsRegistry.ResetForTests();
		QolSettingsRegistry.RegisterAll();
	}

	public static int Main()
	{
		Registry();
		Coercion();
		SetResetEvents();
		MigrationChecks();
		ModuleGates();
		Store();
		Sync();
		Tree();
		Keys();
		Json();
		Envelope();
		Texts();
		Batch3();
		Console.WriteLine("TOTAL pass=" + _pass + " fail=" + _fail);
		return _fail;
	}

	// ------------------------------------------------------------------ registry

	private static readonly string[] LegacyKeys =
	{
		// Builder (PreferenceSystem local.restaurant.freebuild + PlayerPrefs)
		"PS:pointerFacing", "PS:pointerArmLength", "PS:pointerObstacles", "PS:pointerWalkThroughWalls", "PS:pointerCentredCamera", "PS:pointerZoom",
		"PS:cameraCentrePlay", "PS:cameraCentreEditor", "PS:collisionPlayers", "PS:collisionCustomers", "PS:collisionDoors",
		"PS:softcoreMode", "PS:manualDayEnd", "PS:itemSwap", "PP:FreeBuild.Costs", "PP:FreeBuild.Layer.Furniture", "PP:FreeBuild.Layer.Rooms", "PP:FreeBuild.Layer.Draft",
		// Picker (dory.plateup.appliancepicker)
		"PS:spawnAtOriginalPrice", "PS:deleterEnabled", "PS:deleterRefund", "PS:nightShopMode",
		// Cards (IcedMilo.PlateUp.CardsManager)
		"PS:Mode", "PS:ResetMode", "PS:CardGroupsEnabled", "PS:CardDayInterval", "PS:AddRemoveValidityCheck",
		"PS:EnableDisableHoldDuration", "PS:AddRemoveHoldDuration", "PS:AutoAddHoldDuration", "PS:dishCardsGrouping"
	};

	private static void Registry()
	{
		Fresh();
		IReadOnlyList<SettingDescriptor> all = QolSettings.All;
		Check("registry.count>=75", all.Count >= 75, all.Count.ToString());
		Check("registry.keys unique", all.Select(d => d.Key).Distinct().Count() == all.Count);
		Check("registry.modules known", all.All(d => QolSettingsRegistry.ModuleOrder.Contains(d.Module)), string.Join(",", all.Select(d => d.Module).Distinct()));
		Check("registry.page under module", all.All(d => d.Page.StartsWith(d.Module + "/", StringComparison.Ordinal)));
		List<string> badRequires = all.Where(d => d.Requires != null && !RequiresValid(d)).Select(d => d.Key + "←" + d.Requires).ToList();
		Check("registry.requires → bool parent, or key=value with values of the parent", badRequires.Count == 0, string.Join(",", badRequires));
		Check("registry.requires same module", all.Where(d => d.Requires != null).All(d => QolSettings.Find(d.RequiresKey).Module == d.Module));
		Check("registry.defaults coerce", all.All(d => QolSettings.TryCoerce(d, d.Default, out object v) && QolSettings.Equal(v, d.Default)));
		foreach (string legacy in LegacyKeys)
		{
			Check("registry.legacy " + legacy, all.Any(d => d.Legacy.IndexOf(legacy, StringComparison.Ordinal) >= 0));
		}
		Check("registry.module switches", new[] { "builder", "picker", "cards", "desks", "extras", "tables", "conveyors", "takeout", "sushi", "buffet", "dishes" }.All(m => QolSettings.Find(QolSettings.ModuleKeyPrefix + m)?.Scope == SettingScope.Host && QolSettings.Find(QolSettings.ModuleKeyPrefix + m).Default is true));
		Check("registry.newer builder options", QolSettings.Find("builder.dayEnd.manual") != null && QolSettings.Find("builder.itemSwap.enabled")?.Scope == SettingScope.PerPlayer
			&& QolSettings.Find("builder.camera.centre.play") != null && QolSettings.Find("builder.camera.centre.editor") != null && QolSettings.Find("builder.camera.centre.build") == null);
		Check("registry.newer picker options", QolSettings.Find("picker.nightShop.mode")?.Choices.SequenceEqual(new[] { "random", "freePurchase" }) == true
			&& QolSettings.Find("picker.spawn.doorStack") != null && QolSettings.Find("picker.loadout.enabled") != null);
		Check("registry.defaults (old mods)", BuilderSettings.Facing.Value && BuilderSettings.ArmLength.Value == 1 && !BuilderSettings.WalkThroughWalls.Value
			&& BuilderSettings.CentrePlay.Value == "auto" && BuilderSettings.CentreEditor.Value == "map" && BuilderSettings.ManualDayEnd.Value && BuilderSettings.GameMode.Value == "vanilla" && BuilderSettings.LongRunPenalty.Value == 0f
			&& BuilderSettings.LayerFurniture.Value == "ghost" && BuilderSettings.LayerDraft.Value == "compare"
			&& !PickerSettings.Deleter.Value && PickerSettings.DeleterRefund.Value && PickerSettings.NightShopMode.Value == "random"
			&& CardsSettings.Mode.Value == "blacklist" && CardsSettings.DayInterval.Value == -1 && Math.Abs(CardsSettings.HoldEnableDisable.Value - 1.5f) < 1e-4 && Math.Abs(CardsSettings.HoldAddRemove.Value - 3f) < 1e-4);
		bool threw = false;
		try
		{
			Def.Bool("builder.pointer.facing", true, "builder/pointer");
		}
		catch (InvalidOperationException)
		{
			threw = true;
		}
		Check("registry.duplicate refused", threw);
		threw = false;
		try
		{
			Def.Int("test.badDefault", 50, 0, 10, "general/ui");
		}
		catch (ArgumentException)
		{
			threw = true;
		}
		Check("registry.default out of range refused", threw);
	}

	// ------------------------------------------------------------------ coercion

	private static void Coercion()
	{
		Fresh();
		SettingDescriptor arm = QolSettings.Find("builder.pointer.armLength");
		Check("coerce.int clamp high", QolSettings.TryCoerce(arm, 99L, out object v) && (long)v == 10);
		Check("coerce.int clamp low", QolSettings.TryCoerce(arm, -5, out v) && (long)v == 1);
		Check("coerce.int from string", QolSettings.TryCoerce(arm, "4", out v) && (long)v == 4);
		Check("coerce.int rejects text", !QolSettings.TryCoerce(arm, "four", out _));
		SettingDescriptor size = QolSettings.Find("picker.deleter.size");
		Check("coerce.int step (odd sizes)", QolSettings.TryCoerce(size, 4L, out v) && ((long)v == 3 || (long)v == 5) && QolSettings.TryCoerce(size, 2L, out object v2) && (long)v2 % 2 == 1);
		SettingDescriptor hold = QolSettings.Find("cards.hold.enableDisable");
		Check("coerce.float step", QolSettings.TryCoerce(hold, 1.53, out v) && Math.Abs((double)v - 1.5) < 1e-9);
		Check("coerce.float clamp", QolSettings.TryCoerce(hold, 99.0, out v) && Math.Abs((double)v - 5.0) < 1e-9);
		Check("coerce.float rejects NaN", !QolSettings.TryCoerce(hold, double.NaN, out _));
		SettingDescriptor facing = QolSettings.Find("builder.pointer.facing");
		Check("coerce.bool from string", QolSettings.TryCoerce(facing, "false", out v) && (bool)v == false);
		Check("coerce.bool from 1", QolSettings.TryCoerce(facing, 1L, out v) && (bool)v);
		Check("coerce.bool rejects 2", !QolSettings.TryCoerce(facing, 2L, out _));
		SettingDescriptor mode = QolSettings.Find("cards.mode");
		Check("coerce.choice by name", QolSettings.TryCoerce(mode, "whitelist", out v) && (string)v == "whitelist");
		Check("coerce.choice by old index", QolSettings.TryCoerce(mode, 0L, out v) && (string)v == "vanilla");
		Check("coerce.choice rejects unknown", !QolSettings.TryCoerce(mode, "greylist", out _));
		SettingDescriptor key = QolSettings.Find("general.hotkeys.settings");
		Check("coerce.key ok", QolSettings.TryCoerce(key, "F2", out v) && (string)v == "F2");
		Check("coerce.key rejects junk", !QolSettings.TryCoerce(key, "F1;rm", out _) && !QolSettings.TryCoerce(key, "", out _));
	}

	// ------------------------------------------------------------------ set / reset / events

	private static void SetResetEvents()
	{
		Fresh();
		List<string> changed = new List<string>();
		QolSettings.Changed += k => changed.Add(k);
		Check("set.changed", BuilderSettings.ArmLength.Set(5) == SetResult.Changed && BuilderSettings.ArmLength.Value == 5);
		Check("set.event once", changed.Count == 1 && changed[0] == "builder.pointer.armLength");
		Check("set.same = unchanged", BuilderSettings.ArmLength.Set(5) == SetResult.Unchanged && changed.Count == 1);
		Check("set.dirty", QolSettings.IsDirty);
		Check("set.invalid key", QolSettings.Set("nope.nothing", true) == SetResult.Invalid);
		Check("set.invalid value", QolSettings.Set("cards.mode", "greylist") == SetResult.Invalid);
		Check("reset.back to default", BuilderSettings.ArmLength.D != null && QolSettings.Reset("builder.pointer.armLength") == SetResult.Changed && BuilderSettings.ArmLength.Value == 1 && changed.Count == 2);
		Check("reset.again unchanged", QolSettings.Reset("builder.pointer.armLength") == SetResult.Unchanged);
		BuilderSettings.ZoomMax.Set(3f);
		BuilderSettings.TransitionMs.Set(200);
		Check("resetPage.camera", QolSettings.ResetPage("builder/camera") == 2 && Math.Abs(BuilderSettings.ZoomMax.Value - 2f) < 1e-4);
		Check("zoom range default 0.5-2 (user 2026-12-14)", Math.Abs(BuilderSettings.ZoomMin.Value - 0.5f) < 1e-4 && Math.Abs(BuilderSettings.ZoomMax.Value - 2f) < 1e-4);
		Check("build mode auto-enter is per player", BuilderSettings.BuildModeAutoEnter.D.Scope == SettingScope.PerPlayer && BuilderSettings.BuildModeAutoEnter.Value);
		Check("building collision switch removed", QolSettings.Find("builder.collision.building") == null && BuilderSettings.RemovedCollideBuildingKey == "builder.collision.building");
		Check("start config defaults: no original furniture, original-price blueprints", !PickerSettings.OriginalFurniture.Value && PickerSettings.OriginalFurniture.D.Scope == SettingScope.Host && PickerSettings.LoadoutPaid.Value && PickerSettings.LoadoutPaid.D.Scope == SettingScope.Host && !PickerSettings.OriginalPrice.Value && PickerSettings.OriginalFurniture.D.Requires == "picker.loadout.enabled");
		PickerSettings.Deleter.Set(true);
		CardsSettings.Mode.Set("whitelist");
		Check("resetAll", QolSettings.ResetAll() == 2 && !PickerSettings.Deleter.Value && CardsSettings.Mode.Value == "blacklist");
		Check("choice.setIndex wraps", CardsSettings.Mode.SetIndex(-1) == SetResult.Changed && CardsSettings.Mode.Value == "whitelist");
		Check("export only user values", QolSettings.ExportValues().Count == 1 && QolSettings.ExportValues().ContainsKey("cards.mode"));
		Check("action registered", QolSettings.FindAction("general.resetAll")?.Run != null && QolSettings.FindAction("cards.resetAll")?.Confirm == true);
	}

	private static void ModuleGates()
	{
		Fresh();
		Check("gate.feature on by default", BuilderSettings.Facing.On && PickerSettings.Window.On);
		GeneralSettings.Builder.Set(false);
		Check("gate.module off → feature off (hot)", !BuilderSettings.Facing.On && BuilderSettings.Facing.Value && !QolSettings.ModuleOn("builder"));
		Check("gate.other modules untouched", PickerSettings.Window.On && QolSettings.ModuleOn("general") && QolSettings.ModuleOn("core"));
		GeneralSettings.Builder.Set(true);
		BuilderSettings.Pointer.Set(false);
		Check("gate.parent off → child off", !BuilderSettings.Facing.On && BuilderSettings.WalkThroughWalls.Applies);
		BuilderSettings.Pointer.Set(true);
		Check("gate.back on", BuilderSettings.Facing.On);
		Check("gate.implicit bool", (bool)BuilderSettings.Facing);
	}

	// ------------------------------------------------------------------ store

	private static void Store()
	{
		Fresh();
		string dir = Path.Combine(Path.GetTempPath(), "qol-settings-test-" + Guid.NewGuid().ToString("N"));
		SettingsStore.Folder = dir;
		Check("store.load missing = defaults", SettingsStore.Load() && BuilderSettings.ArmLength.Value == 1);
		BuilderSettings.ArmLength.Set(7);
		CardsSettings.HoldAutoAdd.Set(4.5f);
		PickerSettings.NightShopMode.Set("freePurchase");
		GeneralSettings.KeyDesks.Set("F9");
		Check("store.save", SettingsStore.Save() && File.Exists(SettingsStore.SettingsPath) && !QolSettings.IsDirty);
		Check("store.no tmp left", !File.Exists(SettingsStore.SettingsPath + ".tmp"));
		string text = File.ReadAllText(SettingsStore.SettingsPath);
		Check("store.crlf", text.Contains("\r\n") && !text.Replace("\r\n", "").Contains("\n"));
		Check("store.schema", text.Contains("\"schema\": 1"));
		// An unknown key (newer version) and a bad value written by hand.
		File.WriteAllText(SettingsStore.SettingsPath, text.Replace("\"values\": {", "\"values\": {\r\n    \"future.feature\": [1, 2],\r\n    \"cards.mode\": \"greylist\","));
		Fresh();
		SettingsStore.Folder = dir;
		Check("store.reload", SettingsStore.Load() && BuilderSettings.ArmLength.Value == 7 && Math.Abs(CardsSettings.HoldAutoAdd.Value - 4.5f) < 1e-4
			&& PickerSettings.NightShopMode.Value == "freePurchase" && GeneralSettings.KeyDesks.Value == "F9");
		Check("store.bad value dropped", CardsSettings.Mode.Value == "blacklist");
		Check("store.unknown kept", QolSettings.ExportValues().ContainsKey("future.feature"));
		Check("store.save keeps unknown", SettingsStore.Save(force: true) && File.ReadAllText(SettingsStore.SettingsPath).Contains("future.feature"));
		Check("store.float stays float", File.ReadAllText(SettingsStore.SettingsPath).Contains("\"cards.hold.autoAdd\": 4.5"));
		// Crash after writing the .tmp but before the replace: the .tmp is picked up.
		string tmp = SettingsStore.SettingsPath + ".tmp";
		File.Move(SettingsStore.SettingsPath, tmp);
		Fresh();
		SettingsStore.Folder = dir;
		Check("store.recover tmp", SettingsStore.Load() && BuilderSettings.ArmLength.Value == 7 && File.Exists(SettingsStore.SettingsPath) && !File.Exists(tmp));
		// Broken file: defaults, a copy is kept, the next save repairs it.
		File.WriteAllText(SettingsStore.SettingsPath, "{ \"values\": { broken");
		Fresh();
		SettingsStore.Folder = dir;
		Check("store.broken = defaults", !SettingsStore.Load() && BuilderSettings.ArmLength.Value == 1 && SettingsStore.LastError != null);
		Check("store.broken copy kept", Directory.GetFiles(dir, "settings.json.broken-*").Length == 1);
		BuilderSettings.ArmLength.Set(2);
		Check("store.repaired", SettingsStore.Save() && MiniJson.TryParseObject(File.ReadAllText(SettingsStore.SettingsPath), out _));
		Check("store.side file", SettingsStore.WriteObject(SettingsStore.SideFile("desks/slot-1.json"), new Dictionary<string, object> { ["a"] = 1L }, out _)
			&& SettingsStore.ReadObject(SettingsStore.SideFile("desks/slot-1.json"), out _)?["a"] is long one && one == 1);
		try
		{
			Directory.Delete(dir, recursive: true);
		}
		catch (Exception)
		{
		}
	}

	// ------------------------------------------------------------------ host sync

	private static void Sync()
	{
		Fresh();
		bool client = false;
		List<string> sent = new List<string>();
		QolSettings.IsClient = () => client;
		SettingsSync.Install(s =>
		{
			sent.Add(s);
			return true;
		});
		// Host machine: values change, a snapshot goes out.
		BuilderSettings.GameMode.Set("softcore");
		BuilderSettings.CollideDoors.Set(true);
		Check("sync.host change schedules snapshot", SettingsSync.SnapshotPending);
		string snapshot = SettingsSync.EncodeSnapshot();
		Check("sync.snapshot has host+shared only", snapshot.Contains("builder.gameMode") && snapshot.Contains("builder.collision.doors") && !snapshot.Contains("builder.pointer.facing") && !snapshot.Contains("general.hotkeys"));
		Check("sync.local per-player not in snapshot", !snapshot.Contains("builder.pointer.armLength"));

		// Same process becomes the client: its own values differ from the host's.
		QolSettings.ResetForTests();
		QolSettingsRegistry.ResetForTests();
		QolSettingsRegistry.RegisterAll();
		QolSettings.IsClient = () => client;
		SettingsSync.Install(s =>
		{
			sent.Add(s);
			return true;
		});
		SettingsSync.ResetClient();
		client = true;
		List<string> changed = new List<string>();
		QolSettings.Changed += k => changed.Add(k);
		SettingsSync.ClientReceive(snapshot);
		Check("sync.client applies host values", BuilderSettings.GameMode.Value == "softcore" && BuilderSettings.CollideDoors.Value && QolSettings.HasHostSnapshot);
		Check("sync.client own value untouched", (string)QolSettings.GetLocal("builder.gameMode") == "vanilla");
		Check("sync.changed raised", changed.Contains("builder.gameMode") && changed.Contains("builder.collision.doors"));
		Check("sync.old rev ignored", Rev(snapshot) > 0);
		Check("sync.shared editable", QolSettings.CanEdit("builder.collision.players"));
		Check("sync.host editable (clientsEdit default on)", QolSettings.CanEdit("builder.gameMode"));
		Check("sync.local stays local", BuilderSettings.ArmLength.Set(4) == SetResult.Changed && sent.Count == 0);
		Check("sync.client set → request", BuilderSettings.CollidePlayers.Set(true) == SetResult.SentToHost && sent.Count == 1 && sent[0].Contains("cfg.set") && BuilderSettings.CollidePlayers.Value);
		string request = sent[0];

		// Host forbids client edits of host settings.
		Dictionary<string, object> forbid = MiniJson.Parse(snapshot) as Dictionary<string, object>;
		((Dictionary<string, object>)forbid["values"])[QolSettings.ClientsEditKey] = false;
		forbid["rev"] = 99L;
		SettingsSync.ClientReceive(MiniJson.Serialize(forbid));
		Check("sync.read-only host setting", !QolSettings.CanEdit("builder.gameMode") && BuilderSettings.GameMode.Set("vanilla") == SetResult.ReadOnly);
		Check("sync.shared still editable", QolSettings.CanEdit("cards.mode"));
		Check("sync.replay ignored", RevApplied(snapshot));

		// Leaving: own values again.
		SettingsSync.ResetClient();
		client = false;
		Check("sync.leave restores own", BuilderSettings.GameMode.Value == "vanilla" && !BuilderSettings.CollideDoors.Value && !BuilderSettings.CollidePlayers.Value);

		// Host side of the request.
		List<string> replies = SettingsSync.HostHandle(request);
		Check("sync.host applies shared request", replies.Count == 0 && BuilderSettings.CollidePlayers.Value && SettingsSync.SnapshotPending);
		GeneralSettings.ClientsEdit.Set(false);
		string hostReq = SettingsSync.EncodeSet("builder.gameMode", "softcore");
		replies = SettingsSync.HostHandle(hostReq);
		Check("sync.host refuses host setting", replies.Count == 2 && replies[0].Contains("cfg.reject") && replies[1].Contains("cfg.snapshot") && BuilderSettings.GameMode.Value == "vanilla");
		replies = SettingsSync.HostHandle(SettingsSync.EncodeSet("builder.pointer.armLength", 3L));
		Check("sync.host refuses local setting", replies.Count == 2 && BuilderSettings.ArmLength.Value != 3);
		replies = SettingsSync.HostHandle(SettingsSync.EncodeSet("cards.mode", "greylist"));
		Check("sync.host refuses bad value", replies.Count == 2 && CardsSettings.Mode.Value == "blacklist");
		Check("sync.garbage ignored", SettingsSync.HostHandle("not json").Count == 0 && SettingsSync.HostHandle("{\"op\":\"desk.x\"}").Count == 0);
		string rejectedKey = null;
		SettingsSync.Rejected += (k, e) => rejectedKey = k;
		client = true;
		SettingsSync.ClientReceive(replies[0]);
		Check("sync.reject reaches sender", rejectedKey == "cards.mode");
		client = false;
	}

	private static int Rev(string snapshot) => (int)(long)((Dictionary<string, object>)MiniJson.Parse(snapshot))["rev"];

	private static bool RevApplied(string oldSnapshot)
	{
		// The rev-99 snapshot is newer: replaying the old one must not turn client edits back on.
		SettingsSync.ClientReceive(oldSnapshot);
		return !QolSettings.CanEdit("builder.gameMode");
	}

	/// <summary>"key" → bool parent; "key=v|w" / "key!=v" → every value is a choice of a Choice parent, true/false of a Bool parent, or a number in range.</summary>
	private static bool RequiresValid(SettingDescriptor d)
	{
		if (!SettingRequirement.TryParse(d.Requires, out string key, out string[] values, out _))
		{
			return false;
		}
		SettingDescriptor parent = QolSettings.Find(key);
		if (parent == null || parent.Order >= d.Order)
		{
			return false;
		}
		if (values == null)
		{
			return parent.Type == SettingType.Bool;
		}
		return values.All(v => parent.Type switch
		{
			SettingType.Choice => parent.Choices.Contains(v),
			SettingType.Bool => v == "true" || v == "false",
			SettingType.Int or SettingType.Float => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n) && n >= parent.Min && n <= parent.Max,
			_ => true
		});
	}

	// ------------------------------------------------------------------ F1 tree

	private static void Tree()
	{
		Fresh();
		List<SettingsModuleNode> tree = SettingsTree.Build(QolSettings.All, QolSettings.Actions);
		int pagesOf(List<SettingsModuleNode> t, string key) => t.SelectMany(m => m.Pages).Count(p => p.Settings.Any(d => d.Key == key) || p.Actions.Any(a => a.Id == key));
		Check("tree.tab order (user 2026-12-14 + batch 3 facility tab)", tree.Select(m => m.Id).SequenceEqual(new[] { "system", "gameplay", "facility", "character", "build", "cards" }), string.Join(",", tree.Select(m => m.Id)));
		Check("tree.system first page = modules", tree[0].Pages[0].Id == "system/modules");
		Check("layout.every page mapped (no fallback section)", QolSettings.All.Where(d => !d.Hidden).All(d => SettingsLayout.Mapped(d.Key, d.Page)) && QolSettings.Actions.All(a => SettingsLayout.Mapped(a.Id, a.Page)),
			string.Join(",", QolSettings.All.Where(d => !d.Hidden && !SettingsLayout.Mapped(d.Key, d.Page)).Select(d => d.Key).Concat(QolSettings.Actions.Where(a => !SettingsLayout.Mapped(a.Id, a.Page)).Select(a => a.Id))));
		Check("layout.every section known", SettingsLayout.PageSections.Values.Concat(SettingsLayout.KeySections.Values).Concat(SettingsLayout.ModuleSections.Values).Concat(SettingsLayout.KeyMirrors.Values).Concat(SettingsLayout.ModuleFallback.Values).All(s => SettingsLayout.Sections.Contains(s) && SettingsLayout.Tabs.Contains(SettingsLayout.TabOf(s))));
		Check("layout.every setting on exactly one page (+ its mirror)", QolSettings.All.Where(d => !d.Hidden).All(d => pagesOf(tree, d.Key) == (SettingsLayout.KeyMirrors.ContainsKey(d.Key) ? 2 : 1)) && QolSettings.Actions.All(a => pagesOf(tree, a.Id) == 1));
		Check("layout.gameplay sections", tree.First(m => m.Id == "gameplay").Pages.Select(p => p.Id).SequenceEqual(new[] { "gameplay/general", "gameplay/nightShop", "gameplay/renovation", "gameplay/loadout", "gameplay/desks", "gameplay/extras" }), string.Join(",", tree.First(m => m.Id == "gameplay").Pages.Select(p => p.Id)));
		Check("layout.b3 night shop desk half price + renovation shop (WP08)", SettingsTree.SectionShowing(tree, "picker.nightShop.deskHalfPrice") == "gameplay/nightShop" && SettingsTree.SectionShowing(tree, "picker.renovation.mode") == "gameplay/renovation" && SettingsTree.SectionShowing(tree, "picker.renovation.decorFree") == "gameplay/renovation" && QolSettings.Find("picker.renovation.decorFree")?.Requires == "picker.renovation.mode=shop");
		Check("layout.gameplay general = game mode + long-run penalty + day end", SettingsTree.SectionShowing(tree, "builder.gameMode") == "gameplay/general" && SettingsTree.SectionShowing(tree, "builder.gameMode.longRunPenalty") == "gameplay/general" && SettingsTree.SectionShowing(tree, "builder.dayEnd.manual") == "gameplay/general");
		Check("layout.gameplay general has the card reroll cost (still a Cards setting)", SettingsTree.SectionShowing(tree, "cards.pick.rerollCost") == "gameplay/general" && QolSettings.Find("cards.pick.rerollCost")?.Module == "cards");
		Check("layout.start config row order", tree.SelectMany(m => m.Pages).First(p => p.Id == "gameplay/loadout").Rows.OfType<SettingDescriptor>().Select(d => d.Key).Take(3).SequenceEqual(new[] { "picker.loadout.enabled", "picker.loadout.originalFurniture", "picker.loadout.paidBlueprints" }));
		Check("layout.start config has original furniture + original-price blueprints", SettingsTree.SectionShowing(tree, "picker.loadout.originalFurniture") == "gameplay/loadout" && SettingsTree.SectionShowing(tree, "picker.loadout.paidBlueprints") == "gameplay/loadout" && SettingsTree.SectionShowing(tree, "picker.spawn.originalPrice") == "build/picker");
		Check("layout.walk through walls in collision", SettingsTree.SectionShowing(tree, "builder.pointer.walkThroughWalls") == "character/collision" && SettingsTree.SectionShowing(tree, "builder.collision.players") == "character/collision");
		Check("layout.left-click swap in pointer & interaction", SettingsTree.SectionShowing(tree, "builder.itemSwap.enabled") == "character/pointer" && SettingsTree.SectionShowing(tree, "builder.pointer.facing") == "character/pointer");
		Check("layout.modules + hotkeys in system", SettingsTree.SectionShowing(tree, "general.module.picker") == "system/modules" && SettingsTree.SectionShowing(tree, "general.hotkeys.picker") == "system/hotkeys");
		Check("layout.build + cards", SettingsTree.SectionShowing(tree, "builder.buildMode.autoEnter") == "build/buildMode" && SettingsTree.SectionShowing(tree, "picker.deleter.enabled") == "build/deleter" && SettingsTree.SectionShowing(tree, "cards.mode") == "cards/rules");
		Check("layout.tab titles zh", QolText.T("page.system", QolLang.ZhHans) == "系统设置" && QolText.T("page.gameplay", QolLang.ZhHans) == "游戏玩法" && QolText.T("page.character", QolLang.ZhHans) == "人物设置" && QolText.T("page.build", QolLang.ZhHans) == "建造设置" && QolText.T("page.cards", QolLang.ZhHans) == "卡片设置");
		// ---------------------------------------------------------------- WP17: F1 layout of batch 3 (design §J)
		Check("layout.facility sections (design §J)", tree.First(m => m.Id == "facility").Pages.Select(p => p.Id).SequenceEqual(new[] { "facility/conveyors", "facility/tables", "facility/takeout", "facility/sushi", "facility/buffet", "facility/dishes" }),
			string.Join(",", tree.First(m => m.Id == "facility").Pages.Select(p => p.Id)));
		string[] facility = { ModuleIds.Conveyors, ModuleIds.Tables, ModuleIds.Takeout, ModuleIds.Sushi, ModuleIds.Buffet, ModuleIds.Dishes };
		List<string> badSwitch = facility.Where(m => !(tree.SelectMany(x => x.Pages).First(p => p.Id == "facility/" + m).Rows.OfType<SettingDescriptor>().FirstOrDefault()?.Key == QolSettings.ModuleKeyPrefix + m
			&& SettingsTree.SectionShowing(tree, QolSettings.ModuleKeyPrefix + m) == "system/modules")).ToList();
		Check("layout.facility section starts with its module switch (also in System › Modules)", badSwitch.Count == 0, string.Join(",", badSwitch));
		List<string> facilityStray = QolSettings.All.Where(d => !d.Hidden && facility.Contains(d.Module) && !d.Key.StartsWith(QolSettings.ModuleKeyPrefix, StringComparison.Ordinal) && SettingsLayout.SectionOf(d) != "facility/" + d.Module).Select(d => d.Key).ToList();
		Check("layout.facility settings stay in their module's section", facilityStray.Count == 0 && QolSettings.All.Count(d => !d.Hidden && facility.Contains(d.Module)) >= 17, string.Join(",", facilityStray));
		Check("layout.extras: yard sale in gameplay, put back in pointer, counters in interface", SettingsTree.SectionShowing(tree, "extras.yardSale.percent") == "gameplay/extras" && SettingsTree.SectionShowing(tree, "extras.putBack.enabled") == "character/pointer"
			&& SettingsTree.SectionShowing(tree, "extras.countUp.splits") == "system/ui" && tree.SelectMany(x => x.Pages).First(p => p.Id == "gameplay/extras").Rows.OfType<SettingDescriptor>().First().Key == QolSettings.ModuleKeyPrefix + ModuleIds.Extras);
		Check("layout.order bar in interface, ping at pointer in pointer & interaction", SettingsTree.SectionShowing(tree, "orderHud.enabled") == "system/ui" && SettingsTree.SectionShowing(tree, "orderHud.maxCells") == "system/ui"
			&& SettingsTree.SectionShowing(tree, "builder.pointer.pingAtPointer") == "character/pointer");
		Check("layout.map size in start configuration, unify floors in the editor", SettingsTree.SectionShowing(tree, "builder.map.maxSize") == "gameplay/loadout" && SettingsTree.SectionShowing(tree, "builder.map.startPadding") == "gameplay/loadout"
			&& SettingsTree.SectionShowing(tree, "builder.editor.unifyFloor") == "build/editor");
		List<string> modulesRow = ModuleIds.All.Select(m => QolSettings.ModuleKeyPrefix + m.Id).Where(k => QolSettings.Find(k) == null || SettingsTree.SectionShowing(tree, k) != "system/modules").ToList();
		Check("layout.every module switch in System › Modules", modulesRow.Count == 0, string.Join(",", modulesRow));
		List<string> declared = SettingsLayout.Sections.Where(s => !tree.SelectMany(x => x.Pages).Any(p => p.Id == s && p.RowCount > 0)).ToList();
		Check("layout.every declared section is drawn and has rows", declared.Count == 0, string.Join(",", declared));
		// Sidebar (SettingsSheet): 36 px tab heads for every tab + 32 px items for the open tab's sections, 3 px spacing, 4 px padding,
		// in 634 - 112 = 522 px: the open tab may hold at most 8 sections without scrolling.
		List<string> crowded = tree.Where(m => 36 * tree.Count + 32 * m.Pages.Count + 3 * (tree.Count + m.Pages.Count - 1) + 8 > 522).Select(m => m.Id + "=" + m.Pages.Count).ToList();
		Check("layout.sidebar fits without scrolling (every tab)", crowded.Count == 0, string.Join(",", crowded));
		List<string> deTitles = tree.Select(m => m.TitleKey).Concat(tree.SelectMany(m => m.Pages).Select(p => p.TitleKey)).Where(k => QolText.Cell(k, QolLang.De) == null || QolText.Cell(k, QolLang.ZhHans) == null).ToList();
		Check("layout.every tab / section title in en / zh-Hans / zh-Hant / de", deTitles.Count == 0, string.Join(",", deTitles));
		// Sidebar label widths: 214 px at 15 px (sections, best fit down to 9 px) / 230 px at 18 px (tabs, down to 12 px). A rough Latin
		// width of 0.55 em per character at the smallest size must fit on one line.
		List<string> wideSide = tree.SelectMany(m => m.Pages.Select(p => (p.TitleKey, 214f, 9f)).Prepend((m.TitleKey, 230f, 12f)))
			.SelectMany(x => new[] { QolLang.En, QolLang.De }.Select(l => (x.Item1, l, QolText.T(x.Item1, l), x.Item2, x.Item3)))
			.Where(x => x.Item3.Length * 0.55f * x.Item5 > x.Item4).Select(x => x.Item1 + "/" + x.Item2 + "=" + x.Item3).ToList();
		Check("layout.sidebar titles fit (en / de)", wideSide.Count == 0, string.Join(",", wideSide));
		List<SettingsPage> pages = tree.SelectMany(m => m.Pages).ToList();
		Check("tree.every page has a title", pages.All(p => QolText.Has(p.TitleKey)), string.Join(",", pages.Where(p => !QolText.Has(p.TitleKey)).Select(p => p.Id)));
		Check("tree.every module has a title", tree.All(m => QolText.Has(m.TitleKey)));
		Check("tree.rows == visible settings + mirrors + actions", pages.Sum(p => p.RowCount) == QolSettings.All.Count(d => !d.Hidden) + QolSettings.All.Count(d => !d.Hidden && SettingsLayout.KeyMirrors.ContainsKey(d.Key)) + QolSettings.Actions.Count);
		Check("tree.pages <= 17 rows (fit without endless scroll)", pages.All(p => p.RowCount <= 17), string.Join(",", pages.Where(p => p.RowCount > 17).Select(p => p.Id + "=" + p.RowCount)));
		Check("tree.character pages", tree.First(m => m.Id == "character").Pages.Select(p => p.Id).SequenceEqual(new[] { "character/pointer", "character/collision", "character/camera" }));
		Check("search.en", SettingsTree.Search(QolSettings.All, "arm").Any(d => d.Key == "builder.pointer.armLength"));
		Check("search.zh", SettingsTree.Search(QolSettings.All, "碰撞").Count(d => d.Module == "builder" && SettingsLayout.SectionOf(d) == "character/collision") >= 4);
		Check("search.key", SettingsTree.Search(QolSettings.All, "nightShop.maxTotal").Single().Key == "picker.nightShop.maxTotal");
		Check("search.choice name", SettingsTree.Search(QolSettings.All, "whitelist").Any(d => d.Key == "cards.mode"));
		Check("search.all words", SettingsTree.Search(QolSettings.All, "hold auto").Single().Key == "cards.hold.autoAdd");
		Check("search.empty = nothing", SettingsTree.Search(QolSettings.All, "  ").Count == 0);
		Check("format.bool", SettingsTree.FormatValue(QolSettings.Find("builder.pointer.facing"), true, QolLang.ZhHans) == "开");
		Check("format.unit", SettingsTree.FormatValue(QolSettings.Find("cards.hold.autoAdd"), 3.0, QolLang.En) == "3 s" && SettingsTree.FormatValue(QolSettings.Find("builder.pointer.armLength"), 4L, QolLang.ZhHans) == "4 格");
		Check("format.choice", SettingsTree.FormatValue(QolSettings.Find("picker.nightShop.mode"), "freePurchase", QolLang.ZhHans) == "自由购买");
	}

	// ------------------------------------------------------------------ hotkeys

	private static void Keys()
	{
		Fresh();
		Func<QolAction, string> stored = a => QolSettings.GetString(QolKeyBindings.SettingKey(a));
		Check("keys.setting per action", QolKeyBindings.Actions.All(a => QolSettings.Find(QolKeyBindings.SettingKey(a))?.Type == SettingType.Key));
		Check("keys.defaults match registry", QolKeyBindings.Actions.All(a => stored(a) == QolKeyBindings.Defaults[a]));
		Check("keys.defaults unique", QolKeyBindings.Conflicts(stored).Count == 0);
		Check("keys.F1 and F5 differ", stored(QolAction.Settings) == "F1" && stored(QolAction.Desks) == "F5");
		Check("keys.F1 → F5 refused", QolKeyBindings.Check(QolAction.Settings, "F5", stored, out QolAction c1) == BindResult.Taken && c1 == QolAction.Desks);
		Check("keys.F5 → F1 refused", QolKeyBindings.Check(QolAction.Desks, "F1", stored, out QolAction c2) == BindResult.Taken && c2 == QolAction.Settings);
		Check("keys.own key ok", QolKeyBindings.Check(QolAction.Settings, "F1", stored, out _) == BindResult.Ok);
		Check("keys.free key ok", QolKeyBindings.Check(QolAction.Desks, "F9", stored, out _) == BindResult.Ok);
		Check("keys.reserved", QolKeyBindings.Check(QolAction.Desks, "W", stored, out _) == BindResult.Reserved && QolKeyBindings.Check(QolAction.Desks, "Escape", stored, out _) == BindResult.Reserved && QolKeyBindings.Check(QolAction.Desks, "K", stored, out _) == BindResult.Reserved);
		Check("keys.invalid", QolKeyBindings.Check(QolAction.Desks, "", stored, out _) == BindResult.Invalid && QolKeyBindings.Check(QolAction.Desks, "JoystickButton0", stored, out _) == BindResult.Invalid);
		// Hand-edited settings.json puts F5 on F1: F1 keeps it, F5 falls back to its default... which is F5 itself: free.
		GeneralSettings.KeyDesks.Set("F1");
		Check("keys.conflict detected", QolKeyBindings.Conflicts(stored).Count == 1);
		Check("keys.effective resolves conflict", QolKeyBindings.Effective(QolAction.Settings, stored) == "F1" && QolKeyBindings.Effective(QolAction.Desks, stored) == "F5");
		// F1 moved to F5 and F5 to F1 by hand: Settings takes F5, Desks' F1 is free → Desks keeps F1; no key fires twice.
		GeneralSettings.KeySettings.Set("F5");
		List<string> effective = QolKeyBindings.Actions.Select(a => QolKeyBindings.Effective(a, stored)).Where(k => k != null).ToList();
		Check("keys.effective unique", effective.Distinct().Count() == effective.Count);
		GeneralSettings.KeySettings.Set("W");
		Check("keys.effective reserved → default", QolKeyBindings.Effective(QolAction.Settings, stored) == "F1");
	}

	// ------------------------------------------------------------------ json

	private static void Json()
	{
		Dictionary<string, object> obj = new Dictionary<string, object>
		{
			["s"] = "a \"quoted\" \\ \n 中文",
			["i"] = 42L,
			["neg"] = -7L,
			["d"] = 2.0,
			["f"] = 0.1,
			["b"] = true,
			["n"] = null,
			["l"] = new List<object> { 1L, "x", false }
		};
		string text = MiniJson.Serialize(obj, pretty: true);
		Dictionary<string, object> back = MiniJson.Parse(text) as Dictionary<string, object>;
		Check("json.round trip", back != null && (string)back["s"] == (string)obj["s"] && (long)back["i"] == 42 && (long)back["neg"] == -7 && back["d"] is double d2 && d2 == 2.0
			&& (double)back["f"] == 0.1 && (bool)back["b"] && back["n"] == null && ((List<object>)back["l"]).Count == 3);
		Check("json.unicode escape", (string)MiniJson.Parse("\"\\u4e2d\"") == "中");
		Check("json.rejects trailing", !MiniJson.TryParseObject("{} x", out _));
		Check("json.rejects array as object", !MiniJson.TryParseObject("[1]", out _));
		Check("json.exponent", MiniJson.Parse("1e3") is double e && e == 1000.0);
	}

	// ------------------------------------------------------------------ channel envelope (desk.* over the Core channel)

	private static void Envelope()
	{
		string payload = "desk.snap|3|1;2,0|x\"y\n中";
		string text = ChannelEnvelope.Wrap("desk.snap", payload);
		Check("envelope.round trip", ChannelEnvelope.TryUnwrap(text, out string op, out string back) && op == "desk.snap" && back == payload, text);
		Check("envelope.is a channel message", SettingsSync.TryDecode(text, out _, out string op2) && op2 == "desk.snap");
		Check("envelope.hello", ChannelEnvelope.TryUnwrap(ChannelEnvelope.Hello(), out string hop, out string hp) && hop == ChannelEnvelope.OpHello && hp == "");
		Check("envelope.rejects non-json", !ChannelEnvelope.TryUnwrap("desk.op|1", out _, out _));
		Check("envelope.desk ops not cfg", !"desk.op".StartsWith("cfg.") && !ChannelEnvelope.OpHello.StartsWith("cfg."));
		Check("texts.desks table in QolText", QolText.Has(QolText.DeskPrefix + "Desks & blueprint cabinets") && QolText.T(QolText.DeskPrefix + "Ignored", QolLang.ZhHans) == "忽略" && QolText.T(QolText.DeskPrefix + "Ignored", QolLang.ZhHant) == "忽略" && QolText.T(QolText.DeskPrefix + "Ignored", QolLang.De) == "Ignoriert");
	}

	// ------------------------------------------------------------------ texts

	private static void Texts()
	{
		Fresh();
		List<string> missing = new List<string>();
		foreach (SettingDescriptor d in QolSettings.All.Where(d => !d.Hidden))
		{
			if (!QolText.Has(d.LabelKey))
			{
				missing.Add(d.LabelKey);
			}
			if (d.Choices != null)
			{
				missing.AddRange(d.Choices.Select(d.ChoiceKey).Where(k => !QolText.Has(k)));
			}
			if (d.UnitKey != null && !QolText.Has(d.UnitKey))
			{
				missing.Add(d.UnitKey);
			}
		}
		missing.AddRange(QolSettings.Actions.Select(a => a.LabelKey).Where(k => !QolText.Has(k)));
		Check("text.every label / choice / unit", missing.Count == 0, string.Join(", ", missing));
		List<string> noZh = QolText.Keys.Where(k => QolText.T(k, QolLang.ZhHans) == QolText.T(k, QolLang.En) && QolText.T(k, QolLang.En).Any(ch => ch >= 'a' && ch <= 'z') && k != "ui.title").ToList();
		Check("text.zh-Hans filled", noZh.Count == 0, string.Join(", ", noZh));
		Check("text.zh-Hant generated from zh-Hans", QolText.T("ui.on", QolLang.ZhHant) == "開" && QolText.T("page.facility", QolLang.ZhHant) == "設施設定" && QolText.T("ui.title", QolLang.ZhHant) == "PlateUp QoL");
		Check("text.de filled / falls back to en", QolText.T("ui.on", QolLang.De) == "An" && QolText.T("ui.title", QolLang.De) == "PlateUp QoL");
		List<string> deInfo = QolText.Keys.Where(k => k.EndsWith(".info", StringComparison.Ordinal)).Where(k => QolText.T(k, QolLang.De).Split('\n').Length > 2 || QolText.T(k, QolLang.ZhHant).Split('\n').Length > 2).ToList();
		Check("text.de / zh-Hant info at most two lines", deInfo.Count == 0, string.Join(", ", deInfo));
		Check("text.missing key = key", QolText.T("no.such.key", QolLang.De) == "no.such.key");
		Check("text.follows provider", Provider(QolLang.ZhHans, "ui.off") == "关" && Provider(QolLang.En, "ui.off") == "Off");
		List<string> longLines = QolText.Keys.Where(k => k.EndsWith(".info", StringComparison.Ordinal)).Where(k => QolText.T(k, QolLang.En).Split('\n').Length > 2 || QolText.T(k, QolLang.ZhHans).Split('\n').Length > 2).ToList();
		Check("text.info at most two lines", longLines.Count == 0, string.Join(", ", longLines));
		// WP17: every F1 text (labels, infos, choices, units, actions, titles) has its own German.
		List<string> f1Keys = new List<string>();
		foreach (SettingDescriptor d in QolSettings.All.Where(d => !d.Hidden))
		{
			f1Keys.Add(d.LabelKey);
			if (QolText.Has(d.InfoKey))
			{
				f1Keys.Add(d.InfoKey);
			}
			if (d.Choices != null)
			{
				f1Keys.AddRange(d.Choices.Select(d.ChoiceKey));
			}
			if (d.UnitKey != null)
			{
				f1Keys.Add(d.UnitKey);
			}
		}
		f1Keys.AddRange(QolSettings.Actions.Select(a => a.LabelKey));
		f1Keys.AddRange(QolSettings.Actions.Select(a => a.InfoKey).Where(QolText.Has));
		f1Keys.AddRange(QolText.Keys.Where(k => k.StartsWith("ui.", StringComparison.Ordinal) || k.StartsWith("page.", StringComparison.Ordinal)));
		List<string> f1NoDe = f1Keys.Distinct().Where(k => QolText.Cell(k, QolLang.De) == null).ToList();
		Check("text.every F1 text has German (WP17)", f1NoDe.Count == 0, f1NoDe.Count + ": " + string.Join(", ", f1NoDe.Take(20)));
		// F1 row label: 340 x 30 px at 18 px, best fit down to 12 px (two lines fit at 12 px). Info: 340 x 32 px at 12 px, down to 9 px.
		List<string> wideLabels = QolSettings.All.Where(d => !d.Hidden).Select(d => d.LabelKey).Concat(QolSettings.Actions.Select(a => a.LabelKey)).Distinct()
			.SelectMany(k => new[] { QolLang.En, QolLang.De }.Select(l => (k, l, QolText.T(k, l)))).Where(x => x.Item3.Length * 0.55f * 12f > 340f * 2f).Select(x => x.Item1 + "/" + x.Item2).ToList();
		Check("text.F1 labels fit (en / de, two lines at the smallest size)", wideLabels.Count == 0, string.Join(", ", wideLabels));
		List<string> wideChoices = QolSettings.All.Where(d => !d.Hidden && d.Choices != null).SelectMany(d => d.Choices.Select(d.ChoiceKey))
			.SelectMany(k => new[] { QolLang.En, QolLang.De }.Select(l => (k, l, QolText.T(k, l)))).Where(x => x.Item3.Length * 0.55f * 10f > 192f * 3f).Select(x => x.Item1 + "/" + x.Item2).ToList();
		Check("text.F1 choice values fit (192 px, three lines at 10 px)", wideChoices.Count == 0, string.Join(", ", wideChoices));
		// Info box 340 x 32 px, best fit down to 9 px: about 3 lines. Latin about 0.5 em per char, CJK 1 em; each '\n' segment wraps on its own.
		List<string> tallInfos = f1Keys.Distinct().Where(k => k.EndsWith(".info", StringComparison.Ordinal))
			.SelectMany(k => new[] { QolLang.En, QolLang.De, QolLang.ZhHans, QolLang.ZhHant }.Select(l => (k, l, QolText.T(k, l)))).Where(x => InfoLines(x.Item3) > 3).Select(x => x.Item1 + "/" + x.Item2).ToList();
		Check("text.F1 infos fit (340 px, three lines at 9 px, en / de / zh)", tallInfos.Count == 0, string.Join(", ", tallInfos));
	}

	private static int InfoLines(string text)
	{
		return text.Split('\n').Sum(seg => Math.Max(1, (int)Math.Ceiling(seg.Sum(ch => ch >= 0x2E80 ? 1f : 0.5f) * 9f / 340f)));
	}

	private static string Provider(QolLang lang, string key)
	{
		Func<QolLang> old = QolText.LangProvider;
		QolText.LangProvider = () => lang;
		string s = QolText.T(key);
		QolText.LangProvider = old;
		return s;
	}
}
