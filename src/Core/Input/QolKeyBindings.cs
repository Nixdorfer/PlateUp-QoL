using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Core.Input;

/// <summary>Rebindable QoL actions (merge-plan §3.2). Esc, editor tools, Ctrl+Z/Y, WASD, wheel, K, L are fixed.</summary>
public enum QolAction
{
	Settings,
	Desks,
	Picker,
	Cards,
	Editor,
	CentreCamera,
	FacingPointer,
	BuildMode,
	DeleterZone,
	DeleterDelete
}

public enum BindResult
{
	Ok,
	/// <summary>Not a key name we accept.</summary>
	Invalid,
	/// <summary>A vanilla game key (movement, interact, ready, ping, menus).</summary>
	Reserved,
	/// <summary>Another QoL action already uses it (F1 can never end up on F5's key and vice versa).</summary>
	Taken
}

/// <summary>
/// Pure part of the hotkeys: action ↔ setting key, defaults, reserved keys and conflict checks. Keys
/// are UnityEngine.KeyCode names. Every QoL action needs a key of its own (the F1 / F5 rule of the
/// user generalised): a rebind to a key in use is refused, never silently doubled.
/// </summary>
public static class QolKeyBindings
{
	public const string KeyPrefix = "general.hotkeys.";

	private static readonly Dictionary<QolAction, string> Ids = new Dictionary<QolAction, string>
	{
		[QolAction.Settings] = "settings",
		[QolAction.Desks] = "desks",
		[QolAction.Picker] = "picker",
		[QolAction.Cards] = "cards",
		[QolAction.Editor] = "editor",
		[QolAction.CentreCamera] = "centreCamera",
		[QolAction.FacingPointer] = "facingPointer",
		[QolAction.BuildMode] = "buildMode",
		[QolAction.DeleterZone] = "deleterZone",
		[QolAction.DeleterDelete] = "deleterDelete"
	};

	public static readonly IReadOnlyDictionary<QolAction, string> Defaults = new Dictionary<QolAction, string>
	{
		[QolAction.Settings] = "F1",
		[QolAction.Desks] = "F5",
		[QolAction.Picker] = "F6",
		[QolAction.Cards] = "F7",
		[QolAction.Editor] = "F8",
		[QolAction.CentreCamera] = "X",
		[QolAction.FacingPointer] = "C",
		[QolAction.BuildMode] = "Tab",
		[QolAction.DeleterZone] = "Home",
		[QolAction.DeleterDelete] = "Delete"
	};

	/// <summary>
	/// Vanilla keyboard layout (Controllers: WASD / arrows / P / O / K / L / Space / Enter / Esc) plus
	/// mouse buttons and modifiers (Ctrl+Z / Ctrl+Y and Shift in the editor).
	/// </summary>
	public static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
	{
		"Escape", "W", "A", "S", "D", "UpArrow", "DownArrow", "LeftArrow", "RightArrow", "P", "O", "K", "L", "Space", "Return", "KeypadEnter",
		"Mouse0", "Mouse1", "Mouse2", "Mouse3", "Mouse4", "Mouse5", "Mouse6",
		"LeftControl", "RightControl", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "LeftCommand", "RightCommand", "LeftWindows", "RightWindows", "None"
	};

	/// <summary>Other mods' known keys (warning only, merge-plan §3.2): FriendOS F10 / C.</summary>
	public static readonly Dictionary<string, string> KnownForeign = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["F10"] = "FriendOS"
	};

	public static IEnumerable<QolAction> Actions => Ids.Keys;

	public static string SettingKey(QolAction action) => KeyPrefix + Ids[action];

	public static bool TryParseAction(string settingKey, out QolAction action)
	{
		foreach (KeyValuePair<QolAction, string> kv in Ids)
		{
			if (KeyPrefix + kv.Value == settingKey)
			{
				action = kv.Key;
				return true;
			}
		}
		action = default;
		return false;
	}

	/// <summary>Can <paramref name="action"/> take <paramref name="key"/>? <paramref name="current"/> = the binding of every action now.</summary>
	public static BindResult Check(QolAction action, string key, Func<QolAction, string> current, out QolAction conflict)
	{
		conflict = action;
		if (string.IsNullOrEmpty(key) || key.StartsWith("Joystick", StringComparison.Ordinal) || !key.All(char.IsLetterOrDigit))
		{
			return BindResult.Invalid;
		}
		if (Reserved.Contains(key))
		{
			return BindResult.Reserved;
		}
		foreach (QolAction other in Actions)
		{
			if (other != action && current(other) == key)
			{
				conflict = other;
				return BindResult.Taken;
			}
		}
		return BindResult.Ok;
	}

	/// <summary>Pairs of actions sharing a key (hand-edited settings.json); the first of a pair keeps the key, the later one falls back.</summary>
	public static List<(QolAction keeps, QolAction loses, string key)> Conflicts(Func<QolAction, string> current)
	{
		List<(QolAction, QolAction, string)> list = new List<(QolAction, QolAction, string)>();
		Dictionary<string, QolAction> owner = new Dictionary<string, QolAction>(StringComparer.Ordinal);
		foreach (QolAction a in Actions)
		{
			string key = current(a);
			if (owner.TryGetValue(key, out QolAction first))
			{
				list.Add((first, a, key));
			}
			else
			{
				owner[key] = a;
			}
		}
		return list;
	}

	/// <summary>
	/// Key that actually fires <paramref name="action"/>: its setting, unless invalid / reserved / used by an
	/// earlier action, then its default; and if that default is taken too, nothing (null).
	/// </summary>
	public static string Effective(QolAction action, Func<QolAction, string> stored)
	{
		Dictionary<QolAction, string> resolved = new Dictionary<QolAction, string>();
		HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
		foreach (QolAction a in Actions)
		{
			string key = stored(a);
			if (string.IsNullOrEmpty(key) || Reserved.Contains(key) || used.Contains(key))
			{
				key = Defaults[a];
			}
			if (used.Contains(key))
			{
				key = null;
			}
			resolved[a] = key;
			if (key != null)
			{
				used.Add(key);
			}
		}
		return resolved[action];
	}
}
