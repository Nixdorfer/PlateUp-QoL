using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;

namespace SettingsTests;

/// <summary>
/// A feature WP's settings table as batch 3 WP01 expects it (discovered by [QolSettingsTable], pages "sushi/…" → facility/sushi):
/// a Choice parent and children with "key=value" / "key!=value" requirements. Only exists in this test assembly.
/// </summary>
[QolSettingsTable(990)]
internal static class TestSushiTable
{
	public static ChoiceSetting Mode;

	public static FloatSetting FastOnly;

	public static BoolSetting NotFast;

	public static IntSetting SlowOrMedium;

	internal static void Register()
	{
		Mode = Def.Choice("sushi.test.mode", "slow", new[] { "slow", "medium", "fast" }, "sushi/test", SettingScope.Host);
		FastOnly = Def.Float("sushi.test.fastOnly", 1.5f, 1f, 3f, 0.25f, "sushi/test", SettingScope.Host, requires: "sushi.test.mode=fast");
		NotFast = Def.Bool("sushi.test.notFast", true, "sushi/test", SettingScope.Host, requires: "sushi.test.mode!=fast");
		SlowOrMedium = Def.Int("sushi.test.slowOrMedium", 10, 0, 40, "sushi/test", SettingScope.Host, requires: "sushi.test.mode = slow | medium");
		foreach (string k in new[] { "sushi.test.mode", "sushi.test.fastOnly", "sushi.test.notFast", "sushi.test.slowOrMedium" })
		{
			QolText.Def("set." + k, "Test " + k, "测试 " + k, "Test " + k);
		}
		foreach (string c in new[] { "slow", "medium", "fast" })
		{
			QolText.Def("set.sushi.test.mode." + c, "Mode " + c, "模式 " + c, "Modus " + c);
		}
	}
}

public static partial class Program
{
	/// <summary>True when every <paramref name="required"/> item occurs in <paramref name="actual"/> in this order (others may sit between / after).</summary>
	private static bool InOrder(IEnumerable<string> actual, IEnumerable<string> required)
	{
		using IEnumerator<string> r = required.GetEnumerator();
		bool more = r.MoveNext();
		foreach (string a in actual)
		{
			if (more && a == r.Current)
			{
				more = r.MoveNext();
			}
		}
		return !more;
	}

	/// <summary>Module order of design §1 (lower bound: later WPs may add modules).</summary>
	private static readonly string[] ContractModules = { "builder", "picker", "cards", "desks", "extras", "tables", "conveyors", "takeout", "sushi", "buffet", "dishes" };

	/// <summary>Facility sections of design §J / §K.4 (lower bound).</summary>
	private static readonly string[] ContractFacility = { "facility/conveyors", "facility/tables", "facility/takeout", "facility/sushi", "facility/buffet", "facility/dishes" };

	private static void Batch3()
	{
		Fresh();
		// ---------------------------------------------------------------- module table + switches
		Check("b3.module order = general + ModuleIds (contract modules in order)", QolSettingsRegistry.ModuleOrder.SequenceEqual(new[] { "general" }.Concat(ModuleIds.All.Select(e => e.Id))) && QolSettingsRegistry.ModuleOrder[0] == "general" && InOrder(QolSettingsRegistry.ModuleOrder, ContractModules), string.Join(",", QolSettingsRegistry.ModuleOrder));
		Check("b3.switch per module, host, on", ModuleIds.All.All(e => QolSettings.Find(QolSettings.ModuleKeyPrefix + e.Id) is SettingDescriptor d && d.Scope == SettingScope.Host && d.Default is true && d.Page == "general/modules"));
		Check("b3.typed handles", GeneralSettings.Sushi.Key == "general.module.sushi" && GeneralSettings.Takeout.Key == "general.module.takeout" && GeneralSettings.Extras.Value && GeneralSettings.Tables.Value && GeneralSettings.Conveyors.Value
			&& GeneralSettings.Buffet.Key == "general.module.buffet" && GeneralSettings.Dishes.Key == "general.module.dishes" && GeneralSettings.Buffet.Value && GeneralSettings.Dishes.Value);
		Check("b3.discovered table registered", TestSushiTable.Mode != null && QolSettings.Find("sushi.test.mode")?.Module == "sushi" && QolSettingsRegistry.DiscoveredTables().Count(m => m.DeclaringType == typeof(TestSushiTable)) == 1);
		// WP06: the dining tables table (feature WPs add their own discovered tables, so only this test one is counted above).
		Check("b3.wp06 tables settings", TablesSettings.SameAxis?.D.Scope == SettingScope.Host && TablesSettings.AxisOverlay?.D.Scope == SettingScope.PerPlayer && TablesSettings.AxisOverlay.D.RequiresKey == TablesSettings.SameAxisKey
			&& QolSettings.Find(TablesSettings.SameAxisKey)?.Module == "tables" && SettingsLayout.SectionOf(TablesSettings.SameAxis.D) == "facility/tables" && SettingsLayout.SectionOf(TablesSettings.AxisOverlay.D) == "facility/tables"
			&& TablesSettings.SameAxis.Value && TablesSettings.AxisOverlay.Value && QolText.Has("set.tables.merge.sameAxis.info") && QolText.T("set.tables.axisOverlay", QolLang.ZhHans) == "夜间显示餐桌朝向");

		// ---------------------------------------------------------------- Requires key=value
		Check("b3.req.parse bool", SettingRequirement.TryParse("a.b", out string k1, out string[] v1, out bool n1) && k1 == "a.b" && v1 == null && !n1);
		Check("b3.req.parse value", SettingRequirement.TryParse("builder.gameMode=longRun", out string k2, out string[] v2, out bool n2) && k2 == "builder.gameMode" && v2.SequenceEqual(new[] { "longRun" }) && !n2);
		Check("b3.req.parse list + spaces", SettingRequirement.TryParse(" x = a | b ", out string k3, out string[] v3, out _) && k3 == "x" && v3.SequenceEqual(new[] { "a", "b" }));
		Check("b3.req.parse negate", SettingRequirement.TryParse("x!=a", out string k4, out string[] v4, out bool n4) && k4 == "x" && v4.SequenceEqual(new[] { "a" }) && n4);
		Check("b3.req.malformed", !SettingRequirement.TryParse("x=", out _, out _, out _) && !SettingRequirement.TryParse("=a", out _, out _, out _) && !SettingRequirement.TryParse("x=a||b", out _, out _, out _) && !SettingRequirement.TryParse("  ", out _, out _, out _));
		Check("b3.req.keyOf", SettingRequirement.KeyOf("x!=a") == "x" && SettingRequirement.KeyOf(null) == null && TestSushiTable.FastOnly.D.RequiresKey == "sushi.test.mode");
		Dictionary<string, object> vals = new Dictionary<string, object> { ["b"] = true, ["c"] = "fast", ["n"] = 2L, ["f"] = 1.5 };
		Func<string, object> get = key => vals.TryGetValue(key, out object v) ? v : null;
		Check("b3.req.met forms", SettingRequirement.Met(null, get) && SettingRequirement.Met("b", get) && SettingRequirement.Met("b=true", get) && !SettingRequirement.Met("b=false", get)
			&& SettingRequirement.Met("c=fast", get) && SettingRequirement.Met("c=slow|fast", get) && !SettingRequirement.Met("c=slow", get) && SettingRequirement.Met("c!=slow", get) && !SettingRequirement.Met("c!=fast", get)
			&& SettingRequirement.Met("n=2", get) && SettingRequirement.Met("f=1.5", get) && !SettingRequirement.Met("missing", get) && !SettingRequirement.Met("c", get) && !SettingRequirement.Met("x=", get));
		Check("b3.req.default slow: fast-only greyed, others live", !TestSushiTable.FastOnly.Applies && TestSushiTable.NotFast.Applies && TestSushiTable.SlowOrMedium.Applies && TestSushiTable.NotFast.On);
		List<string> changed = new List<string>();
		QolSettings.Changed += changed.Add;
		TestSushiTable.Mode.Set("fast");
		bool fast = TestSushiTable.FastOnly.Applies && !TestSushiTable.NotFast.Applies && !TestSushiTable.NotFast.On && !TestSushiTable.SlowOrMedium.Applies;
		TestSushiTable.Mode.Set("medium");
		bool medium = !TestSushiTable.FastOnly.Applies && TestSushiTable.NotFast.Applies && TestSushiTable.SlowOrMedium.Applies;
		Check("b3.req.hot: choice change regreys at once", fast && medium && changed.Contains("sushi.test.mode"));
		QolSettings.Changed -= changed.Add;
		GeneralSettings.Sushi.Set(false);
		Check("b3.module off greys the whole module", !QolSettings.ModuleOn("sushi") && !TestSushiTable.NotFast.Applies && !TestSushiTable.SlowOrMedium.Applies && QolSettings.ModuleOn("takeout"));
		GeneralSettings.Sushi.Set(true);
		Check("b3.applies helper = descriptor Applies", QolSettings.All.All(d => QolSettings.Applies(d) == (QolSettings.ModuleOn(d.Module) && QolSettings.RequirementMet(d.Requires))));

		// ---------------------------------------------------------------- layout
		Check("b3.tabs", SettingsLayout.Tabs.SequenceEqual(new[] { "system", "gameplay", "facility", "character", "build", "cards" }));
		string[] newSections = new[] { "gameplay/renovation", "gameplay/extras" }.Concat(ContractFacility).ToArray();
		Check("b3.sections preset", newSections.All(SettingsLayout.Sections.Contains) && SettingsLayout.SectionIndex("gameplay/renovation") == SettingsLayout.SectionIndex("gameplay/nightShop") + 1);
		Dictionary<string, string> reserved = new Dictionary<string, string>
		{
			["builder/gameMode"] = "gameplay/general", ["builder/map"] = "gameplay/loadout", ["picker/renovation"] = "gameplay/renovation",
			["extras/yardSale"] = "gameplay/extras", ["extras/putBack"] = "character/pointer", ["extras/countUp"] = "system/ui",
			["conveyors/filter"] = "facility/conveyors", ["tables/merge"] = "facility/tables", ["takeout/orders"] = "facility/takeout", ["sushi/anything"] = "facility/sushi",
			["buffet/plates"] = "facility/buffet", ["dishes/cabinet"] = "facility/dishes",
			["builder/pointer"] = "character/pointer", ["builder/editor"] = "build/editor", ["picker/nightShop"] = "gameplay/nightShop"
		};
		List<string> wrong = reserved.Where(kv => !SettingsLayout.Mapped("x", kv.Key) || SettingsLayout.SectionOf("x", kv.Key, SettingsLayout.ModuleOfPage(kv.Key)) != kv.Value).Select(kv => kv.Key + "→" + SettingsLayout.SectionOf("x", kv.Key, SettingsLayout.ModuleOfPage(kv.Key))).ToList();
		Check("b3.feature pages land where design §3 says", wrong.Count == 0, string.Join(", ", wrong));
		Check("b3.unknown extras page still unmapped (test catches it)", !SettingsLayout.Mapped("x", "extras/other") && SettingsLayout.SectionOf("x", "extras/other", "extras") == "gameplay/extras");
		List<SettingsModuleNode> tree = SettingsTree.Build(QolSettings.All, QolSettings.Actions);
		List<string> facility = tree.First(m => m.Id == "facility").Pages.Select(p => p.Id).ToList();
		Check("b3.facility tab: conveyors, tables, Edge Riders, sushi, buffet, dishes (in order)", InOrder(facility, ContractFacility) && facility.All(p => SettingsLayout.TabOf(p) == "facility"), string.Join(",", facility));
		SettingsPage sushiPage = tree.SelectMany(m => m.Pages).First(p => p.Id == "facility/sushi");
		List<string> sushiRows = sushiPage.Rows.OfType<SettingDescriptor>().Select(d => d.Key).ToList();
		// WP14 adds the real belt rows (sushi/belt, sushi/price) next to this test table: switch first, each table in its own order
		Check("b3.facility section: module switch first, then the module's rows", sushiRows.FirstOrDefault() == "general.module.sushi" && InOrder(sushiRows, new[] { "general.module.sushi", "sushi.test.mode", "sushi.test.fastOnly", "sushi.test.notFast", "sushi.test.slowOrMedium" }) && InOrder(sushiRows, new[] { "general.module.sushi", "sushi.belt.slowSpeed", "sushi.belt.fastMul", "sushi.price.slow", "sushi.price.fast" }) && sushiRows.Count == 9 && sushiRows.All(k => k == "general.module.sushi" || k.StartsWith("sushi.", StringComparison.Ordinal)), string.Join(",", sushiRows));
		SettingsPage modules = tree.SelectMany(m => m.Pages).First(p => p.Id == "system/modules");
		Check("b3.system modules: every module switch", ModuleIds.All.All(e => modules.Settings.Any(d => d.Key == QolSettings.ModuleKeyPrefix + e.Id)) && modules.RowCount <= 17);
		Check("b3.extras switch mirrored in gameplay/extras", SettingsTree.SectionShowing(tree, "general.module.extras") == "system/modules" && tree.SelectMany(m => m.Pages).First(p => p.Id == "gameplay/extras").Settings.Any(d => d.Key == "general.module.extras"));
		Check("b3.sectionsOf = own + mirror", SettingsLayout.SectionsOf(GeneralSettings.Takeout.D).SequenceEqual(new[] { "system/modules", "facility/takeout" }) && SettingsLayout.SectionsOf(GeneralSettings.Builder.D).SequenceEqual(new[] { "system/modules" })
			&& SettingsLayout.SectionsOf(GeneralSettings.Buffet.D).SequenceEqual(new[] { "system/modules", "facility/buffet" }) && SettingsLayout.SectionsOf(GeneralSettings.Dishes.D).SequenceEqual(new[] { "system/modules", "facility/dishes" }));
		Check("b3.order bar preset in system/ui", GeneralSettings.OrderHud.D.Scope == SettingScope.PerPlayer && GeneralSettings.OrderHud.Value && GeneralSettings.OrderHudMaxCells.Value == 12 && GeneralSettings.OrderHudMaxCells.D.Min == 4 && GeneralSettings.OrderHudMaxCells.D.Max == 24
			&& SettingsTree.SectionShowing(tree, "orderHud.enabled") == "system/ui" && GeneralSettings.OrderHudMaxCells.D.Requires == "orderHud.enabled");
		// Sidebar (SettingsSheet): 6 tab heads (36 px) + the open tab's sections (32 px), 3 px gaps, 4 px padding, in 522 px.
		int worst = SettingsLayout.Tabs.Max(t => SettingsLayout.Sections.Count(s => SettingsLayout.TabOf(s) == t));
		int height = SettingsLayout.Tabs.Length * 36 + worst * 32 + (SettingsLayout.Tabs.Length + worst - 1) * 3 + 8;
		Check("b3.sidebar fits without scrolling (every preset section filled)", height <= 522, height + " px for " + worst + " sections");

		// ---------------------------------------------------------------- texts
		string[] titles = new[] { "page.facility", "page.gameplay/renovation", "page.gameplay/extras" }.Concat(ContractFacility.Select(s => "page." + s)).ToArray();
		Check("b3.titles zh (J1: sidebar shows 边缘骑手 / 回转寿司)", QolText.T("page.facility", QolLang.ZhHans) == "设施设置" && QolText.T("page.facility/takeout", QolLang.ZhHans) == "边缘骑手" && QolText.T("page.facility/sushi", QolLang.ZhHans) == "回转寿司"
			&& QolText.T("page.facility/conveyors", QolLang.ZhHans) == "传送带" && QolText.T("page.facility/tables", QolLang.ZhHans) == "餐桌" && QolText.T("page.gameplay/renovation", QolLang.ZhHans) == "装修商店" && QolText.T("page.gameplay/extras", QolLang.ZhHans) == "便利功能"
			&& QolText.T("page.facility/buffet", QolLang.ZhHans) == "自助餐" && QolText.T("page.facility/dishes", QolLang.ZhHans) == "洗碗");
		Check("b3.titles en / de / Hant", titles.All(t => QolText.Has(t) && QolText.T(t, QolLang.De) != QolText.T(t, QolLang.En) && QolText.T(t, QolLang.ZhHant) == QolText.Hant(QolText.T(t, QolLang.ZhHans))));
		string[] labels = ModuleIds.All.Skip(4).Select(e => "set.general.module." + e.Id).Concat(new[] { "set.orderHud.enabled", "set.orderHud.maxCells" }).ToList().ToArray();
		Check("b3.labels en / zh / de", labels.All(l => QolText.Has(l) && QolText.Has(l + ".info") && QolText.T(l, QolLang.ZhHans) != QolText.T(l, QolLang.En) && QolText.T(l, QolLang.De) != QolText.T(l, QolLang.En)));
		Check("b3.search finds facility rows by section title", SettingsTree.Search(QolSettings.All, "边缘骑手").Any(d => d.Key == "general.module.takeout") && SettingsTree.Search(QolSettings.All, "回转寿司").Any(d => d.Key == "general.module.sushi"));
	}
}
