using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Core.Settings;

/// <summary>One F1 page ("builder/camera"): its rows (settings + action buttons) in registration order.</summary>
public sealed class SettingsPage
{
	public string Id;

	public string Module;

	public readonly List<SettingDescriptor> Settings = new List<SettingDescriptor>();

	public readonly List<SettingAction> Actions = new List<SettingAction>();

	public string TitleKey => "page." + Id;

	public int RowCount => Settings.Count + Actions.Count;
}

/// <summary>Top level of the F1 tree: a module and its pages.</summary>
public sealed class SettingsModuleNode
{
	public string Id;

	public readonly List<SettingsPage> Pages = new List<SettingsPage>();

	public string TitleKey => "page." + Id;
}

/// <summary>
/// The F1 tree (merge-plan §3.3) built from the registry, and the search. Pure (offline-tested): the
/// sheet draws exactly this. Modules in <paramref name="moduleOrder"/> order, pages in order of their
/// first registered row, rows in registration order; hidden settings (lists) are left out.
/// </summary>
public static class SettingsTree
{
	public static List<SettingsModuleNode> Build(IEnumerable<SettingDescriptor> settings, IEnumerable<SettingAction> actions, IList<string> moduleOrder)
	{
		List<SettingsModuleNode> modules = new List<SettingsModuleNode>();
		Dictionary<string, SettingsPage> pages = new Dictionary<string, SettingsPage>(StringComparer.Ordinal);
		List<(int order, string page, string module, object row)> rows = new List<(int, string, string, object)>();
		foreach (SettingDescriptor d in settings.Where(s => !s.Hidden))
		{
			rows.Add((d.Order, d.Page, d.Module, d));
		}
		foreach (SettingAction a in actions)
		{
			rows.Add((a.Order, a.Page, a.Module, a));
		}
		foreach ((int _, string pageId, string moduleId, object row) in rows.OrderBy(r => r.order))
		{
			SettingsModuleNode module = modules.FirstOrDefault(m => m.Id == moduleId);
			if (module == null)
			{
				module = new SettingsModuleNode
				{
					Id = moduleId
				};
				modules.Add(module);
			}
			if (!pages.TryGetValue(pageId, out SettingsPage page))
			{
				page = new SettingsPage
				{
					Id = pageId,
					Module = moduleId
				};
				pages[pageId] = page;
				module.Pages.Add(page);
			}
			if (row is SettingDescriptor d)
			{
				page.Settings.Add(d);
			}
			else
			{
				page.Actions.Add((SettingAction)row);
			}
		}
		if (moduleOrder != null)
		{
			modules = modules.OrderBy(m =>
			{
				int i = moduleOrder.IndexOf(m.Id);
				return i < 0 ? int.MaxValue : i;
			}).ToList();
		}
		return modules;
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
