using System;
using System.Collections.Generic;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// Where every setting is drawn in F1 (user decision 2026-12-14; batch 3 WP01 adds the facility tab): six top-level tabs, each with sections.
/// Pure (offline-tested). A setting's owner <see cref="SettingDescriptor.Module"/> (module gate) and its
/// registry <see cref="SettingDescriptor.Page"/> ("module/group") do not change; this table only maps them to
/// an F1 section. Lookup order: <see cref="KeySections"/> (one setting / action id), then
/// <see cref="PageSections"/> (a whole registry group), then <see cref="ModuleSections"/> (every page of a batch 3 facility /
/// extras module), then <see cref="ModuleFallback"/>. <see cref="KeyMirrors"/> draws a row a second time in another section
/// (the facility module switches: in System › Modules and in their own facility section).
///
/// Section ids (title text key "page." + id):
/// <list type="table">
/// <item>system: system/modules, system/hotkeys, system/ui, system/net, system/maintenance</item>
/// <item>gameplay: gameplay/general (game mode / softcore, day end; cards reroll cost goes here), gameplay/nightShop (+ blueprint desk
/// half price), gameplay/renovation (renovation shop), gameplay/loadout (+ map size), gameplay/desks, gameplay/extras (yard sale)</item>
/// <item>facility: facility/conveyors, facility/tables, facility/takeout (Edge Riders), facility/sushi (conveyor sushi), facility/buffet,
/// facility/dishes (design §K.4)</item>
/// <item>character: character/pointer (pointer &amp; interaction, left-click swap, ping at pointer, put it back), character/collision
/// (walk through walls + players / customers / doors), character/camera</item>
/// <item>build: build/buildMode, build/editor (+ unify floors), build/picker, build/deleter</item>
/// <item>system/ui also holds the order bar (orderHud.*) and the counters (extras/countUp).</item>
/// <item>cards: cards/rules, cards/window, cards/hold, cards/maintenance</item>
/// </list>
/// INTEGRATOR: a new setting lands where its registry page is mapped; to put one elsewhere add its key to
/// <see cref="KeySections"/> (e.g. <c>["cards.pick.rerollCost"] = "gameplay/general"</c>). An unmapped registry page
/// fails SettingsTests "layout.every page mapped" so nothing silently ends up in a fallback section.
/// <para>
/// Batch 3 registry pages already mapped (feature WPs use these, nothing to add here): <c>builder/gameMode</c> (WP07),
/// <c>builder/map</c> (WP09), <c>picker/renovation</c> (WP08), <c>extras/yardSale</c> <c>extras/putBack</c> <c>extras/countUp</c> (WP05);
/// any page of <c>conveyors/…</c> <c>tables/…</c> <c>takeout/…</c> <c>sushi/…</c> <c>buffet/…</c> <c>dishes/…</c>
/// (WP12 / WP06 / WP15 / WP14 / WP18 / WP19) lands in its facility
/// section through <see cref="ModuleSections"/>. Existing pages take the new rows of WP08 (picker/nightShop), WP09 (builder/editor) and
/// WP10 (builder/pointer).
/// </para>
/// </summary>
public static class SettingsLayout
{
	/// <summary>Top-level tabs in sidebar order.</summary>
	public static readonly string[] Tabs = { "system", "gameplay", "facility", "character", "build", "cards" };

	/// <summary>Sections in sidebar order (each "tab/section").</summary>
	public static readonly string[] Sections =
	{
		"system/modules", "system/hotkeys", "system/ui", "system/net", "system/maintenance",
		"gameplay/general", "gameplay/nightShop", "gameplay/renovation", "gameplay/loadout", "gameplay/desks", "gameplay/extras",
		"facility/conveyors", "facility/tables", "facility/takeout", "facility/sushi", "facility/buffet", "facility/dishes",
		"character/pointer", "character/collision", "character/camera",
		"build/buildMode", "build/editor", "build/picker", "build/deleter",
		"cards/rules", "cards/window", "cards/hold", "cards/maintenance"
	};

	/// <summary>Registry page ("module/group") → section.</summary>
	public static readonly Dictionary<string, string> PageSections = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["general/modules"] = "system/modules",
		["general/hotkeys"] = "system/hotkeys",
		["general/ui"] = "system/ui",
		["general/net"] = "system/net",
		["general/diagnostics"] = "system/maintenance",
		["general/maintenance"] = "system/maintenance",
		["builder/softcore"] = "gameplay/general",
		["builder/dayEnd"] = "gameplay/general",
		["builder/gameMode"] = "gameplay/general",
		["picker/nightShop"] = "gameplay/nightShop",
		["picker/renovation"] = "gameplay/renovation",
		["picker/loadout"] = "gameplay/loadout",
		["builder/map"] = "gameplay/loadout",
		["extras/yardSale"] = "gameplay/extras",
		["extras/putBack"] = "character/pointer",
		["extras/countUp"] = "system/ui",
		["desks/targeting"] = "gameplay/desks",
		["desks/upgrade"] = "gameplay/desks",
		["desks/types"] = "gameplay/desks",
		["desks/net"] = "gameplay/desks",
		["builder/pointer"] = "character/pointer",
		["builder/itemSwap"] = "character/pointer",
		["builder/collision"] = "character/collision",
		["builder/camera"] = "character/camera",
		["builder/buildMode"] = "build/buildMode",
		["builder/editor"] = "build/editor",
		["picker/window"] = "build/picker",
		["picker/spawn"] = "build/picker",
		["picker/deleter"] = "build/deleter",
		["cards/rules"] = "cards/rules",
		["cards/window"] = "cards/window",
		["cards/hold"] = "cards/hold",
		["cards/maintenance"] = "cards/maintenance"
	};

	/// <summary>Single settings / actions drawn outside their registry group's section.</summary>
	public static readonly Dictionary<string, string> KeySections = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		// User: walk through walls belongs to the collision section (the building collision toggle was removed).
		["builder.pointer.walkThroughWalls"] = "character/collision",
		// User: the card choice reroll cost is set in Gameplay → General (it stays a Cards setting: module gate / reset).
		["cards.pick.rerollCost"] = "gameplay/general"
	};

	/// <summary>Every registry page of these modules lands in one section (batch 3 modules whose settings all live together).</summary>
	public static readonly Dictionary<string, string> ModuleSections = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[ModuleIds.Conveyors] = "facility/conveyors",
		[ModuleIds.Tables] = "facility/tables",
		[ModuleIds.Takeout] = "facility/takeout",
		[ModuleIds.Sushi] = "facility/sushi",
		[ModuleIds.Buffet] = "facility/buffet",
		[ModuleIds.Dishes] = "facility/dishes"
	};

	/// <summary>
	/// Rows drawn a second time in another section (key → extra section). The module switch of a facility / extras module is in
	/// System › Modules and again at the top of its own section (design §2 B/G/H: "设施设置›…：模块开关").
	/// </summary>
	public static readonly Dictionary<string, string> KeyMirrors = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[QolSettings.ModuleKeyPrefix + ModuleIds.Conveyors] = "facility/conveyors",
		[QolSettings.ModuleKeyPrefix + ModuleIds.Tables] = "facility/tables",
		[QolSettings.ModuleKeyPrefix + ModuleIds.Takeout] = "facility/takeout",
		[QolSettings.ModuleKeyPrefix + ModuleIds.Sushi] = "facility/sushi",
		[QolSettings.ModuleKeyPrefix + ModuleIds.Buffet] = "facility/buffet",
		[QolSettings.ModuleKeyPrefix + ModuleIds.Dishes] = "facility/dishes",
		[QolSettings.ModuleKeyPrefix + ModuleIds.Extras] = "gameplay/extras"
	};

	/// <summary>Row order inside a section: this key is drawn right after that one (default: registration order).</summary>
	public static readonly Dictionary<string, string> KeyAfter = new Dictionary<string, string>(StringComparer.Ordinal)
	{
	};

	/// <summary>Section of a registry page nobody mapped yet (never empty; flagged by the offline test).</summary>
	public static readonly Dictionary<string, string> ModuleFallback = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["general"] = "system/maintenance",
		["builder"] = "build/buildMode",
		["picker"] = "build/picker",
		["cards"] = "cards/rules",
		["desks"] = "gameplay/desks",
		[ModuleIds.Extras] = "gameplay/extras"
	};

	public static string SectionOf(SettingDescriptor d) => SectionOf(d.Key, d.Page, d.Module);

	public static string SectionOf(SettingAction a) => SectionOf(a.Id, a.Page, a.Module);

	public static string SectionOf(string key, string page, string module)
	{
		if (key != null && KeySections.TryGetValue(key, out string s))
		{
			return s;
		}
		if (page != null && PageSections.TryGetValue(page, out s))
		{
			return s;
		}
		if (module != null && ModuleSections.TryGetValue(module, out s))
		{
			return s;
		}
		return module != null && ModuleFallback.TryGetValue(module, out s) ? s : "system/maintenance";
	}

	/// <summary>True when the registry page has its own entry (offline test: no setting falls back).</summary>
	public static bool Mapped(string key, string page) => (key != null && KeySections.ContainsKey(key)) || (page != null && PageSections.ContainsKey(page)) || (page != null && ModuleSections.ContainsKey(ModuleOfPage(page)));

	/// <summary>Registry module of a page ("sushi/track" → "sushi").</summary>
	public static string ModuleOfPage(string page)
	{
		int slash = page.IndexOf('/');
		return slash > 0 ? page.Substring(0, slash) : page;
	}

	/// <summary>Every section that draws <paramref name="key"/>'s row: its own section, then its mirror (if any).</summary>
	public static IEnumerable<string> SectionsOf(SettingDescriptor d)
	{
		string own = SectionOf(d);
		yield return own;
		if (KeyMirrors.TryGetValue(d.Key, out string mirror) && mirror != own)
		{
			yield return mirror;
		}
	}

	/// <summary>Tab of a section id ("gameplay/loadout" → "gameplay").</summary>
	public static string TabOf(string section)
	{
		int slash = section.IndexOf('/');
		return slash > 0 ? section.Substring(0, slash) : section;
	}

	public static int SectionIndex(string section)
	{
		int i = Array.IndexOf(Sections, section);
		return i < 0 ? int.MaxValue : i;
	}
}
