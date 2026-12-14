using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Core.Settings;

/// <summary>One F1 section ("gameplay/loadout", see <see cref="SettingsLayout"/>): its rows (settings + action buttons) in registration order.</summary>
public sealed class SettingsPage
{
	public string Id;

	/// <summary>Top-level tab of this section ("gameplay").</summary>
	public string Module;

	public readonly List<SettingDescriptor> Settings = new List<SettingDescriptor>();

	public readonly List<SettingAction> Actions = new List<SettingAction>();

	/// <summary>Settings and actions in drawing order (registration order, <see cref="SettingsLayout.KeyAfter"/> applied).</summary>
	public readonly List<object> Rows = new List<object>();

	public string TitleKey => "page." + Id;

	public int RowCount => Settings.Count + Actions.Count;
}

/// <summary>Top level of the F1 tree: a tab (system / gameplay / character / build / cards) and its sections.</summary>
public sealed class SettingsModuleNode
{
	public string Id;

	public readonly List<SettingsPage> Pages = new List<SettingsPage>();

	public string TitleKey => "page." + Id;
}

/// <summary>
/// The F1 tree built from the registry through <see cref="SettingsLayout"/>, and the search. Pure
/// (offline-tested): the sheet draws exactly this. Tabs in <see cref="SettingsLayout.Tabs"/> order, sections in
/// <see cref="SettingsLayout.Sections"/> order (unknown ones last), rows in registration order; hidden settings
/// (lists) are left out; empty sections are not shown.
/// </summary>
public static class SettingsTree
{
	public static List<SettingsModuleNode> Build(IEnumerable<SettingDescriptor> settings, IEnumerable<SettingAction> actions, IList<string> tabOrder = null)
	{
		tabOrder = tabOrder ?? SettingsLayout.Tabs;
		Dictionary<string, SettingsPage> pages = new Dictionary<string, SettingsPage>(StringComparer.Ordinal);
		List<(double order, string section, object row)> rows = new List<(double, string, object)>();
		List<SettingDescriptor> shown = settings.Where(s => !s.Hidden).ToList();
		foreach (SettingDescriptor d in shown)
		{
			double order = d.Order;
			if (SettingsLayout.KeyAfter.TryGetValue(d.Key, out string after) && shown.FirstOrDefault(x => x.Key == after) is SettingDescriptor target)
			{
				order = target.Order + 0.5;
			}
			rows.Add((order, SettingsLayout.SectionOf(d), d));
			if (SettingsLayout.KeyMirrors.TryGetValue(d.Key, out string mirror) && mirror != SettingsLayout.SectionOf(d))
			{
				// Mirror rows go first in their section (the module switch heads its facility page).
				rows.Add((-1_000_000 + order, mirror, d));
			}
		}
		foreach (SettingAction a in actions)
		{
			rows.Add((a.Order, SettingsLayout.SectionOf(a), a));
		}
		foreach ((double _, string sectionId, object row) in rows.OrderBy(r => r.order))
		{
			if (!pages.TryGetValue(sectionId, out SettingsPage page))
			{
				page = new SettingsPage
				{
					Id = sectionId,
					Module = SettingsLayout.TabOf(sectionId)
				};
				pages[sectionId] = page;
			}
			page.Rows.Add(row);
			if (row is SettingDescriptor d)
			{
				page.Settings.Add(d);
			}
			else
			{
				page.Actions.Add((SettingAction)row);
			}
		}
		List<SettingsModuleNode> modules = new List<SettingsModuleNode>();
		foreach (SettingsPage page in pages.Values.OrderBy(p => SettingsLayout.SectionIndex(p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal))
		{
			SettingsModuleNode module = modules.FirstOrDefault(m => m.Id == page.Module);
			if (module == null)
			{
				module = new SettingsModuleNode
				{
					Id = page.Module
				};
				modules.Add(module);
			}
			module.Pages.Add(page);
		}
		return modules.OrderBy(m =>
		{
			int i = tabOrder.IndexOf(m.Id);
			return i < 0 ? int.MaxValue : i;
		}).ToList();
	}

	/// <summary>The section of the tree that shows <paramref name="key"/> (setting key or action id), or null.</summary>
	public static string SectionShowing(List<SettingsModuleNode> tree, string key)
	{
		foreach (SettingsPage p in tree.SelectMany(m => m.Pages))
		{
			if (p.Settings.Any(d => d.Key == key) || p.Actions.Any(a => a.Id == key))
			{
				return p.Id;
			}
		}
		return null;
	}

	/// <summary>
	/// Settings whose key, label, info or choice names (any language) contain every word of
	/// <paramref name="query"/> (case-insensitive). Empty query = nothing.
	/// </summary>
	public static List<SettingDescriptor> Search(IEnumerable<SettingDescriptor> settings, string query)
	{
		string[] words = (query ?? "").Trim().ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0)
		{
			return new List<SettingDescriptor>();
		}
		return settings.Where(d => !d.Hidden && words.All(w => Haystack(d).Any(h => h.IndexOf(w, StringComparison.Ordinal) >= 0))).ToList();
	}

	private static IEnumerable<string> Haystack(SettingDescriptor d)
	{
		yield return d.Key.ToLowerInvariant();
		foreach (string s in QolText.AllLanguages(d.LabelKey))
		{
			yield return s.ToLowerInvariant();
		}
		foreach (string s in QolText.AllLanguages(d.InfoKey))
		{
			yield return s.ToLowerInvariant();
		}
		foreach (string s in QolText.AllLanguages("page." + d.Page))
		{
			yield return s.ToLowerInvariant();
		}
		foreach (string s in QolText.AllLanguages("page." + SettingsLayout.SectionOf(d)))
		{
			yield return s.ToLowerInvariant();
		}
		if (d.Choices != null)
		{
			foreach (string c in d.Choices)
			{
				foreach (string s in QolText.AllLanguages(d.ChoiceKey(c)))
				{
					yield return s.ToLowerInvariant();
				}
			}
		}
	}

	/// <summary>Display text of a value ("On", "3 tiles", "Automatic", "F1"), current language.</summary>
	public static string FormatValue(SettingDescriptor d, object value, QolLang lang)
	{
		switch (d.Type)
		{
		case SettingType.Bool:
			return QolText.T(value is bool b && b ? "ui.on" : "ui.off", lang);
		case SettingType.Choice:
			return QolText.T(d.ChoiceKey(value as string), lang);
		case SettingType.Int:
		case SettingType.Float:
		{
			string n = value is double db ? db.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
			return d.UnitKey != null ? string.Format(QolText.T(d.UnitKey, lang), n) : n;
		}
		default:
			return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
		}
	}
}
