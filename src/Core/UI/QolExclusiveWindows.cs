using System;
using System.Collections.Generic;
using PlateUpQoL.Core.Input;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// The F-key windows (F1 settings, F5 desks, F6 picker, F7 cards, F8 editor, and every future window that registers
/// here): at most one is open at a time (user decision 2026-12-14). All their hotkeys are read in one place
/// (<see cref="HandleKeys"/>, called by <see cref="QolUiHost"/>), so a key press reaches exactly one window:
/// its own key closes it, another window's key closes it and opens that one. Any other way of opening a window
/// (menu entry, settings button, sidebar) calls <see cref="Activating"/> first, which closes the others before
/// the new one saves the cursor state; <see cref="Tick"/> is the safety net for paths that do not (newest wins).
/// Blockers (the night shop) are modal windows that are not part of the set: no F-key opens a window over them
/// and they are never closed by an F-key; an F-key window open when a blocker appears is closed.
/// </summary>
public static class QolExclusiveWindows
{
	internal sealed class Entry
	{
		public string Id;

		public QolAction Action;

		public Func<bool> IsOpen;

		public Action Open;

		public Action Close;

		/// <summary>The key may open the window now (module on, window enabled, scene has it). Null = always.</summary>
		public Func<bool> Allowed;

		/// <summary>Opening waits until this is true (at most <see cref="PendingFrames"/> frames), e.g. the editor waits for the closed window's input block to end. Null = open at once.</summary>
		public Func<bool> Ready;
	}

	private const int PendingFrames = 30;

	private static readonly List<Entry> Entries = new List<Entry>();

	private static readonly List<(string id, Func<bool> isOpen)> Blockers = new List<(string, Func<bool>)>();

	private static readonly HashSet<string> OpenLastFrame = new HashSet<string>(StringComparer.Ordinal);

	private static Entry _pending;

	private static int _pendingUntil;

	private static bool _blockerWasOpen;

	/// <summary>Self-test / diagnostics: what the last handled hotkey did ("open picker", "close cards", "blocked picker by nightShop" ...).</summary>
	public static string LastAction { get; private set; } = "";

	/// <summary>Registers (or replaces) a window of the set with its hotkey.</summary>
	public static void Register(string id, QolAction action, Func<bool> isOpen, Action open, Action close, Func<bool> allowed = null, Func<bool> ready = null)
	{
		Entries.RemoveAll(e => e.Id == id);
		Entries.Add(new Entry
		{
			Id = id,
			Action = action,
			IsOpen = isOpen,
			Open = open,
			Close = close,
			Allowed = allowed,
			Ready = ready
		});
	}

	/// <summary>A modal window outside the set (night shop): F-keys open nothing while it is open.</summary>
	public static void RegisterBlocker(string id, Func<bool> isOpen)
	{
		Blockers.RemoveAll(b => b.id == id);
		Blockers.Add((id, isOpen));
	}

	public static void UnregisterBlocker(string id)
	{
		Blockers.RemoveAll(b => b.id == id);
	}

	public static bool IsRegistered(string id) => Entries.Exists(e => e.Id == id);

	public static bool IsBlocker(string id) => Blockers.Exists(b => b.id == id);

	/// <summary>Id of the open blocker, or null.</summary>
	public static string OpenBlocker
	{
		get
		{
			foreach ((string id, Func<bool> isOpen) in Blockers)
			{
				if (Safe(isOpen))
				{
					return id;
				}
			}
			return null;
		}
	}

	/// <summary>Ids of the open windows of the set.</summary>
	public static List<string> OpenIds()
	{
		List<string> ids = new List<string>();
		foreach (Entry e in Entries)
		{
			if (Safe(e.IsOpen))
			{
				ids.Add(e.Id);
			}
		}
		return ids;
	}

	/// <summary>
	/// Window <paramref name="id"/> is about to open by any path: every other window of the set closes first. Call it at the start
	/// of the window's Open (before it saves the cursor state). Also drops a pending key open of another window.
	/// </summary>
	public static void Activating(string id)
	{
		if (_pending != null && _pending.Id != id)
		{
			_pending = null;
		}
		CloseOthers(id);
	}

	/// <summary>Closes every window of the set except <paramref name="keep"/> (null = all).</summary>
	public static void CloseOthers(string keep)
	{
		foreach (Entry e in Entries.ToArray())
		{
			if (e.Id != keep && Safe(e.IsOpen))
			{
				Run(e.Close, "close " + e.Id);
			}
		}
	}

	public static void CloseAll() => CloseOthers(null);

	/// <summary>
	/// The window hotkeys of this frame (QolUiHost.Update). Its own key closes the open window; another window's key closes the
	/// open one and opens that one; nothing opens while a blocker is open. True when a key was handled.
	/// </summary>
	public static bool HandleKeys()
	{
		foreach (Entry e in Entries)
		{
			if (!QolKeys.Down(e.Action))
			{
				continue;
			}
			HandleKey(e);
			return true;
		}
		return false;
	}

	/// <summary>
	/// Opens window <paramref name="id"/> by another path than its key (F1 module "Open" buttons): exactly what its key does
	/// when it is closed (other windows close first, a blocker refuses, a not-ready window waits); nothing when it is open.
	/// True when it is open or opening.
	/// </summary>
	public static bool Show(string id)
	{
		Entry e = Entries.Find(x => x.Id == id);
		if (e == null)
		{
			return false;
		}
		if (Safe(e.IsOpen) || _pending == e)
		{
			return true;
		}
		HandleKey(e);
		return LastAction == "open " + id || LastAction == "pending " + id;
	}

	/// <summary>One press of <paramref name="id"/>'s hotkey (self-test entry; the real path is <see cref="HandleKeys"/>).</summary>
	public static void Press(string id)
	{
		Entry e = Entries.Find(x => x.Id == id);
		if (e != null)
		{
			HandleKey(e);
		}
	}

	private static void HandleKey(Entry e)
	{
		if (Safe(e.IsOpen) || (_pending == e))
		{
			_pending = null;
			LastAction = "close " + e.Id;
			Run(e.Close, LastAction);
			return;
		}
		string blocker = OpenBlocker;
		if (blocker != null)
		{
			LastAction = "blocked " + e.Id + " by " + blocker;
			return;
		}
		if (e.Allowed != null && !Safe(e.Allowed))
		{
			LastAction = "not allowed " + e.Id;
			return;
		}
		Activating(e.Id);
		if (e.Ready != null && !Safe(e.Ready))
		{
			_pending = e;
			_pendingUntil = Time.frameCount + PendingFrames;
			LastAction = "pending " + e.Id;
			return;
		}
		LastAction = "open " + e.Id;
		Run(e.Open, LastAction);
	}

	/// <summary>Every frame after the keys (QolUiHost.Update): pending opens, blockers, and newest-wins for windows opened by other paths.</summary>
	public static void Tick()
	{
		if (_pending != null)
		{
			Entry p = _pending;
			if (OpenBlocker != null)
			{
				_pending = null;
			}
			else if (p.Ready == null || Safe(p.Ready) || Time.frameCount >= _pendingUntil)
			{
				_pending = null;
				LastAction = "open " + p.Id;
				Run(p.Open, LastAction);
			}
		}
		bool blockerOpen = OpenBlocker != null;
		if (blockerOpen && !_blockerWasOpen)
		{
			// The night shop came up (it opens by itself): it is the only window now.
			CloseAll();
		}
		_blockerWasOpen = blockerOpen;
		List<string> open = OpenIds();
		if (open.Count > 1)
		{
			// Opened by a path that did not call Activating: the newest stays, the ones open before close.
			string keep = open.Find(id => !OpenLastFrame.Contains(id)) ?? open[open.Count - 1];
			Debug.Log("[QoL/Core] windows " + string.Join(", ", open) + " open at once: keeping " + keep);
			CloseOthers(keep);
			// The windows that closed restored the cursor they saved; the one that stays needs it.
			Cursor.visible = true;
			Cursor.lockState = CursorLockMode.None;
			open = OpenIds();
		}
		OpenLastFrame.Clear();
		foreach (string id in open)
		{
			OpenLastFrame.Add(id);
		}
	}

	private static void Run(Action a, string what)
	{
		try
		{
			a?.Invoke();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] window " + what + " failed: " + ex);
		}
	}

	private static bool Safe(Func<bool> f)
	{
		try
		{
			return f != null && f();
		}
		catch (Exception)
		{
			return false;
		}
	}
}
