using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Net;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// In-game checks of the F1 settings registry / sheet and the window stack, shared by the module self-tests
/// (they replaced the checks of the removed PreferenceSystem menus). Each module passes its own Check
/// function, so results land in that module's report. Only runs under a self-test flag.
/// </summary>
public static class QolCoreSelfTest
{
	/// <summary>Descriptors of <paramref name="module"/> exist, every <paramref name="keys"/> is registered and every row has a label.</summary>
	public static void Registry(string module, Action<string, bool, string> check, params string[] keys)
	{
		List<SettingDescriptor> mine = QolSettings.All.Where(d => d.Module == module).ToList();
		List<string> missing = keys.Where(k => QolSettings.Find(k) == null).ToList();
		check("f1.registry." + module + ".descriptors", mine.Count > 0 && missing.Count == 0, mine.Count + " settings" + (missing.Count > 0 ? ", missing " + string.Join(", ", missing) : ""));
		List<string> unlabelled = mine.Where(d => !QolText.Has("set." + d.Key)).Select(d => d.Key).ToList();
		check("f1.registry." + module + ".labels", unlabelled.Count == 0, unlabelled.Count == 0 ? "all labelled" : string.Join(", ", unlabelled));
	}

	/// <summary>Switching the module off in F1 closes its runtime gate at once (hot), switching it on opens it again.</summary>
	public static void Gate(string module, Action<string, bool, string> check)
	{
		if (CoreChannel.IsClient)
		{
			check("f1.gate." + module, true, "skipped on a client (host setting)");
			return;
		}
		string key = QolSettings.ModuleKeyPrefix + module;
		bool before = QolSettings.GetBool(key);
		try
		{
			QolSettings.Set(key, false);
			bool off = !QolGate.IsOpen(module);
			QolSettings.Set(key, true);
			bool on = QolGate.IsOpen(module);
			check("f1.gate." + module, off && on, "off closes gate=" + off + " on opens gate=" + on);
		}
		finally
		{
			QolSettings.Set(key, before);
		}
	}

	/// <summary>
	/// F1 opens on top (input blocked), lists rows on every page of <paramref name="module"/>, closes; Esc closes only the top window: with F1 over a module window
	/// (<paramref name="externalOpen"/> true), Esc closes F1, the module window stays and must ignore that Esc.
	/// </summary>
	public static IEnumerator Window(string module, Action<string, bool, string> check, Func<bool> externalOpen = null)
	{
		SettingsSheet sheet = QolUiHost.Settings;
		if (sheet == null)
		{
			check("f1.window.opens", false, "no settings sheet");
			yield break;
		}
		bool wasOpen = sheet.IsOpen;
		// One F-key window at a time (QolExclusiveWindows): F1 closes the module's window; it is opened again at the end.
		bool moduleWasOpen = externalOpen != null && Safe(externalOpen);
		sheet.Open();
		yield return null;
		if (moduleWasOpen)
		{
			check("f1.window.closes-module-window", !Safe(externalOpen), "module window open=" + Safe(externalOpen));
		}
		check("f1.window.opens", sheet.IsOpen && QolWindowStack.Top == sheet && QolInputBlocker.IsBlocking, "open=" + sheet.IsOpen + " top=" + (QolWindowStack.Top?.Id ?? "none") + " blocking=" + QolInputBlocker.IsBlocking);
		string selected = sheet.SelectedPage;
		List<string> empty = new List<string>();
		List<string> pages = QolSettings.All.Where(d => d.Module == module && !d.Hidden).Select(SettingsLayout.SectionOf).Distinct().ToList();
		foreach (string page in pages)
		{
			sheet.Select(page);
			if (!sheet.VisibleKeys.Any())
			{
				empty.Add(page);
			}
		}
		sheet.Select(selected);
		check("f1.sheet." + module + ".pages", pages.Count > 0 && empty.Count == 0, pages.Count + " pages" + (empty.Count > 0 ? ", empty: " + string.Join(", ", empty) : ""));
		sheet.Close();
		yield return null;
		check("f1.window.closes", !sheet.IsOpen && QolWindowStack.Top != sheet, "open=" + sheet.IsOpen);
		bool under = externalOpen != null && Safe(externalOpen);
		sheet.Open();
		yield return null;
		bool handled = QolUiHost.HandleEscape();
		bool externalIgnores = !QolUiHost.ExternalKeysFree;
		bool stays = !under || Safe(externalOpen);
		check("esc.closes-top-window-only", handled && !sheet.IsOpen && externalIgnores && stays, "handled=" + handled + " f1 open=" + sheet.IsOpen + " module window under F1=" + under + " stays=" + stays + " external ignores this Esc=" + externalIgnores);
		yield return null;
		check("esc.next-frame-free", QolUiHost.ExternalKeysFree || QolWindowStack.Count > 0, "stack=" + QolWindowStack.Count);
		if (wasOpen)
		{
			sheet.Open();
		}
		if (moduleWasOpen && !Safe(externalOpen))
		{
			string window = module == "builder" ? "editor" : module;
			QolExclusiveWindows.Show(window);
			yield return null;
			check("f1.window.module-window-reopens", Safe(externalOpen), "window " + window + " open=" + Safe(externalOpen));
		}
	}

	private static bool Safe(Func<bool> f)
	{
		try
		{
			return f();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] self-test probe failed: " + ex.Message);
			return false;
		}
	}
}
