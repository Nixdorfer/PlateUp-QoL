using System;
using System.Collections.Generic;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// The one MonoBehaviour of Core: ticks the settings (save), reads the window hotkeys, routes Esc and
/// Ctrl+Z / Ctrl+Y to the top QoL window, rebuilds windows after a language / scale change.
///
/// Hotkey rule (F1 vs F5 never conflict): every action has its own key (QolKeys refuses doubles). F1
/// works everywhere (title, HQ, restaurant) and opens on top of any window; other window keys open
/// only when no QoL window is open or toggle their own window when it is the top one. While a text
/// field has focus no hotkey fires.
/// </summary>
public sealed class QolUiHost : MonoBehaviour
{
	private static QolUiHost _instance;

	private static readonly List<(QolAction action, Func<QolWindow> window, Func<bool> allowed)> WindowKeys = new List<(QolAction, Func<QolWindow>, Func<bool>)>();

	public static SettingsSheet Settings { get; private set; }

	public static void Ensure()
	{
		if (_instance != null)
		{
			return;
		}
		GameObject go = new GameObject("PlateUpQoL.UiHost");
		DontDestroyOnLoad(go);
		_instance = go.AddComponent<QolUiHost>();
		Settings = new SettingsSheet();
		SettingsSync.Rejected += (key, error) => Settings.ShowRejected(key, error);
		QolLocale.Install();
		QolInputBlocker.Ensure();
	}

	/// <summary>Binds a window to a hotkey (desks: QolAction.Desks; picker / cards once ported). <paramref name="allowed"/> = scene check (null = always).</summary>
	public static void RegisterWindowHotkey(QolAction action, Func<QolWindow> window, Func<bool> allowed = null)
	{
		WindowKeys.RemoveAll(k => k.action == action);
		WindowKeys.Add((action, window, allowed));
	}

	private void Update()
	{
		try
		{
			QolSettingsRuntime.Tick();
			Keys();
			if (QolLocale.Changed())
			{
				foreach (QolWindow w in QolWindowStack.Windows)
				{
					w.Rebuild();
				}
			}
			foreach (QolWindow w in QolWindowStack.Windows)
			{
				w.CheckScale();
			}
			for (int i = QolWindowStack.Count - 1; i >= 0 && i < QolWindowStack.Count; i--)
			{
				QolWindowStack.Windows[i].Tick();
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] UI tick failed: " + ex.Message);
		}
	}

	/// <summary>External (non-QolWindow) windows may take their keys this frame (see QolWindowStack.ExternalKeysFree).</summary>
	public static bool ExternalKeysFree => QolWindowStack.ExternalKeysFree(Time.frameCount);

	/// <summary>Esc for the top QolWindow (cancel a capture or close it). False when no QolWindow is open. Self-test entry too.</summary>
	public static bool HandleEscape()
	{
		QolWindow top = QolWindowStack.Top;
		if (top == null)
		{
			return false;
		}
		QolWindowStack.EscapeFrame = Time.frameCount;
		if (!top.OnEscape())
		{
			top.Close();
		}
		return true;
	}

	private void Keys()
	{
		QolWindow top = QolWindowStack.Top;
		if (top != null && QolKeys.KeyDown(KeyCode.Escape))
		{
			HandleEscape();
			return;
		}
		if (top != null && QolKeys.Ctrl && !QolKeys.TextFieldFocused())
		{
			if (QolKeys.KeyDown(KeyCode.Z))
			{
				top.OnUndo();
			}
			else if (QolKeys.KeyDown(KeyCode.Y))
			{
				top.OnRedo();
			}
		}
		if (Settings.CapturingKey)
		{
			// The settings sheet is waiting for a new binding: no hotkey fires this frame.
			return;
		}
		if (QolKeys.Down(QolAction.Settings))
		{
			Settings.Toggle();
			return;
		}
		foreach ((QolAction action, Func<QolWindow> window, Func<bool> allowed) in WindowKeys)
		{
			if (!QolKeys.Down(action))
			{
				continue;
			}
			QolWindow w = window();
			if (w == null || (allowed != null && !allowed()))
			{
				continue;
			}
			if (QolWindowStack.Top == w)
			{
				w.Close();
			}
			else if (QolWindowStack.Count == 0 && !QolWindowStack.AnyExternalOpen)
			{
				w.Open();
			}
			return;
		}
	}
}
