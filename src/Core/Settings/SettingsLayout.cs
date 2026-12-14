using System;
using System.Collections.Generic;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// Where every setting is drawn in F1 (user decision 2026-12-14): five top-level tabs, each with sections.
/// Pure (offline-tested). A setting's owner <see cref="SettingDescriptor.Module"/> (module gate) and its
/// registry <see cref="SettingDescriptor.Page"/> ("module/group") do not change; this table only maps them to
/// an F1 section. Lookup order: <see cref="KeySections"/> (one setting / action id), then
/// <see cref="PageSections"/> (a whole registry group), then <see cref="ModuleFallback"/>.
///
/// Section ids (title text key "page." + id):
/// <list type="table">
/// <item>system: system/modules, system/hotkeys, system/ui, system/net, system/maintenance</item>
/// <item>gameplay: gameplay/general (softcore, day end; cards reroll cost goes here), gameplay/nightShop,
/// gameplay/loadout, gameplay/desks</item>
/// <item>character: character/pointer (pointer &amp; interaction, left-click swap), character/collision
/// (walk through walls + players / customers / doors), character/camera</item>
/// <item>build: build/buildMode, build/editor, build/picker, build/deleter</item>
/// <item>cards: cards/rules, cards/window, cards/hold, cards/maintenance</item>
/// </list>
/// INTEGRATOR: a new setting lands where its registry page is mapped; to put one elsewhere add its key to
/// <see cref="KeySections"/> (e.g. <c>["cards.reroll.cost"] = "gameplay/general"</c>). An unmapped registry page
/// fails SettingsTests "layout.every page mapped" so nothing silently ends up in a fallback section.
/// </summary>
public static class SettingsLayout
{
	/// <summary>Top-level tabs in sidebar order.</summary>
	public static readonly string[] Tabs = { "system", "gameplay", "character", "build", "cards" };

	/// <summary>Sections in sidebar order (each "tab/section").</summary>
	public static readonly string[] Sections =
	{
		"system/modules", "system/hotkeys", "system/ui", "system/net", "system/maintenance",
		"gameplay/general", "gameplay/nightShop", "gameplay/loadout", "gameplay/desks",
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
		["picker/nightShop"] = "gameplay/nightShop",
		["picker/loadout"] = "gameplay/loadout",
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
		// User: "start: no original furniture, original-price blueprints" are the start configuration's defaults.
		["picker.spawn.originalPrice"] = "gameplay/loadout"
	};

	/// <summary>Row order inside a section: this key is drawn right after that one (default: registration order).</summary>
	public static readonly Dictionary<string, string> KeyAfter = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["picker.spawn.originalPrice"] = "picker.loadout.originalFurniture"
	};

	/// <summary>Section of a registry page nobody mapped yet (never empty; flagged by the offline test).</summary>
	public static readonly Dictionary<string, string> ModuleFallback = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["general"] = "system/maintenance",
		["builder"] = "build/buildMode",
		["picker"] = "build/picker",
		["cards"] = "cards/rules",
		["desks"] = "gameplay/desks"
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
		return module != null && ModuleFallback.TryGetValue(module, out s) ? s : "system/maintenance";
	}

	/// <summary>True when the registry page has its own entry (offline test: no setting falls back).</summary>
	public static bool Mapped(string key, string page) => (key != null && KeySections.ContainsKey(key)) || (page != null && PageSections.ContainsKey(page));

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
