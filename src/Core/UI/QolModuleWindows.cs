using System;
using System.Collections.Generic;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.Settings;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// The main window of each module (builder F8 editor, picker F6, cards F7, desks F5), for the "Open" button of the
/// module rows on F1 → System → Modules (user 2026-12-14). Each entry calls the same open routine as its hotkey;
/// the button closes F1 first. Registered by QolSettingsBindings.
/// </summary>
public static class QolModuleWindows
{
	private sealed class Entry
	{
		public QolAction Action;

		public Action Open;

		public Func<bool> IsOpen;

		public Func<bool> CanOpen;

		/// <summary>Id in <see cref="QolExclusiveWindows"/>: opened through it (one window at a time).</summary>
		public string Window;
	}

	private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

	/// <summary>Module id of the last window opened from F1 (self-test).</summary>
	public static string LastOpened { get; private set; }

	public static void Register(string module, QolAction action, Action open, Func<bool> isOpen, Func<bool> canOpen = null, string window = null)
	{
		Entries[module] = new Entry
		{
			Action = action,
			Open = open,
			IsOpen = isOpen,
			CanOpen = canOpen,
			Window = window
		};
	}

	public static bool Has(string module) => module != null && Entries.ContainsKey(module);

	/// <summary>Hotkey of the module's window (shown on the button).</summary>
	public static QolAction? ActionOf(string module) => Entries.TryGetValue(module ?? "", out Entry e) ? e.Action : (QolAction?)null;

	/// <summary>Module switched on and its window may open here (scene, window setting).</summary>
	public static bool CanOpen(string module)
	{
		if (!Entries.TryGetValue(module ?? "", out Entry e) || !QolSettings.ModuleOn(module))
		{
			return false;
		}
		try
		{
			return e.CanOpen == null || e.CanOpen();
		}
		catch
		{
			return false;
		}
	}

	public static bool IsOpen(string module)
	{
		try
		{
			return Entries.TryGetValue(module ?? "", out Entry e) && e.IsOpen();
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Closes F1 and opens the module's window. False when it may not open here.</summary>
	public static bool Open(string module)
	{
		if (!CanOpen(module))
		{
			return false;
		}
		try
		{
			string window = Entries[module].Window;
			if (window != null && QolExclusiveWindows.IsRegistered(window))
			{
				// The exclusive set closes F1 (and any other F-key window) and opens this one, as its hotkey would.
				if (!QolExclusiveWindows.Show(window))
				{
					return false;
				}
				LastOpened = module;
				return true;
			}
			QolUiHost.Settings?.Close();
			if (!IsOpen(module))
			{
				Entries[module].Open();
			}
			LastOpened = module;
			return true;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] opening the " + module + " window failed: " + ex.Message);
			return false;
		}
	}
}
