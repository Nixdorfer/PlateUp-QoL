using System;
using System.Collections.Generic;

namespace PlateUpQoL.Core.Settings;

/// <summary>Value type of a setting (what the F1 sheet draws and how the store coerces it).</summary>
public enum SettingType
{
	/// <summary>On / off (toggle).</summary>
	Bool,
	/// <summary>Whole number with range and step (slider or stepper).</summary>
	Int,
	/// <summary>Decimal with range and step (slider).</summary>
	Float,
	/// <summary>One of a fixed list of stored strings (dropdown / stepper).</summary>
	Choice,
	/// <summary>Free text (lists such as favourites; never drawn as a row).</summary>
	Text,
	/// <summary>Key binding: a UnityEngine.KeyCode name ("F1").</summary>
	Key
}

/// <summary>Whose value applies in multiplayer (merge-plan §3.5).</summary>
public enum SettingScope
{
	/// <summary>This machine only, never synced (camera, UI, windows, favourites, hotkeys).</summary>
	Local,
	/// <summary>Each player's own value, sent with that player's requests and applied on the host for that player (arm length, refund, item swap).</summary>
	PerPlayer,
	/// <summary>The host's value applies to everyone; clients see it read-only unless the host allows client edits.</summary>
	Host,
	/// <summary>Anyone may change it; the host stores it and broadcasts it (collision, cards rules, desks).</summary>
	Shared
}

/// <summary>
/// Immutable description of one setting: key, type, default, range, scope, owning module, F1 page and
/// text keys. Pure (no Unity), so the offline tests and the F1 sheet read the same table.
/// Text keys: label <c>set.&lt;key&gt;</c>, optional two-line info <c>set.&lt;key&gt;.info</c>,
/// choice labels <c>set.&lt;key&gt;.&lt;choice&gt;</c>.
/// </summary>
public sealed class SettingDescriptor
{
	public string Key { get; internal set; }

	public SettingType Type { get; internal set; }

	/// <summary>bool / long / double / string, by <see cref="Type"/> (ints are stored as long).</summary>
	public object Default { get; internal set; }

	public double Min { get; internal set; }

	public double Max { get; internal set; }

	/// <summary>Slider / stepper step (0 = continuous for floats).</summary>
	public double Step { get; internal set; }

	/// <summary>Stored values of a <see cref="SettingType.Choice"/> setting, in display order.</summary>
	public string[] Choices { get; internal set; }

	public SettingScope Scope { get; internal set; }

	/// <summary>Owning module id: core / builder / picker / cards / desks.</summary>
	public string Module { get; internal set; }

	/// <summary>F1 page path, "module/section" (e.g. "builder/pointer").</summary>
	public string Page { get; internal set; }

	/// <summary>
	/// Parent condition for this row to matter (row greyed otherwise, feature <see cref="QolSetting.Applies"/> false), or null.
	/// Forms (<see cref="SettingRequirement"/>): <c>"key"</c> = bool parent on; <c>"key=value"</c> / <c>"key=a|b"</c> = parent's stored
	/// value is one of them (Choice parents: <c>"builder.gameMode=longRun"</c>); <c>"key!=value"</c> = parent's value is none of them.
	/// </summary>
	public string Requires { get; internal set; }

	/// <summary>Setting key of <see cref="Requires"/> (without the "=value" part), or null.</summary>
	public string RequiresKey => SettingRequirement.KeyOf(Requires);

	/// <summary>Old storage this came from ("PS:pointerFacing", "PP:FreeBuild.Costs", "const:FreeBuyRules.MaxPerItem", "new"). Documentation only: no import (decision 8).</summary>
	public string Legacy { get; internal set; }

	/// <summary>Not drawn in F1 (lists edited in their own window, e.g. favourites).</summary>
	public bool Hidden { get; internal set; }

	/// <summary>Number shown after the value ("s", "×", "tiles").</summary>
	public string UnitKey { get; internal set; }

	/// <summary>Registration order (rows keep it within a page).</summary>
	public int Order { get; internal set; }

	public string LabelKey => "set." + Key;

	public string InfoKey => "set." + Key + ".info";

	public string ChoiceKey(string choice) => "set." + Key + "." + choice;

	/// <summary>True when a client's F1 row is controlled by the host's value.</summary>
	public bool HostControlled => Scope == SettingScope.Host || Scope == SettingScope.Shared;

	public override string ToString() => Key + " (" + Type + ", " + Scope + ")";
}

/// <summary>A button row in F1 (reset page, clear favourites, open the cards window ...). Wired by the owning module.</summary>
public sealed class SettingAction
{
	public string Id;

	public string Page;

	public string Module;

	/// <summary>Ask "Are you sure?" before running.</summary>
	public bool Confirm;

	/// <summary>Runs the action; null until the module wires it (button drawn disabled).</summary>
	public Action Run;

	public int Order;

	public string LabelKey => "act." + Id;

	public string InfoKey => "act." + Id + ".info";
}

/// <summary>Typed handle on a registered setting. Read <c>Value</c> every time (hot toggles, decision 7): never cache it.</summary>
public abstract class QolSetting
{
	public readonly SettingDescriptor D;

	protected QolSetting(SettingDescriptor d)
	{
		D = d;
	}

	public string Key => D.Key;

	/// <summary>Effective value as object (host value on a client for host / shared settings).</summary>
	public object Raw => QolSettings.Get(D.Key);

	public SetResult SetRaw(object value) => QolSettings.Set(D.Key, value);

	public void Reset() => QolSettings.Reset(D.Key);

	/// <summary>Owning module switched on (general.module.&lt;id&gt;) and the <see cref="SettingDescriptor.Requires"/> condition met.</summary>
	public bool Applies => QolSettings.Applies(D);
}

public sealed class BoolSetting : QolSetting
{
	public BoolSetting(SettingDescriptor d) : base(d)
	{
	}

	public bool Value => QolSettings.GetBool(D.Key);

	/// <summary>The feature runs: module on, parent on and this toggle on. Use this as the runtime gate of a feature.</summary>
	public bool On => Applies && Value;

	public SetResult Set(bool v) => QolSettings.Set(D.Key, v);

	public static implicit operator bool(BoolSetting s) => s.On;
}

public sealed class IntSetting : QolSetting
{
	public IntSetting(SettingDescriptor d) : base(d)
	{
	}

	public int Value => QolSettings.GetInt(D.Key);

	public SetResult Set(int v) => QolSettings.Set(D.Key, (long)v);
}

public sealed class FloatSetting : QolSetting
{
	public FloatSetting(SettingDescriptor d) : base(d)
	{
	}

	public float Value => (float)QolSettings.GetDouble(D.Key);

	public SetResult Set(float v) => QolSettings.Set(D.Key, (double)v);
}

public sealed class ChoiceSetting : QolSetting
{
	public ChoiceSetting(SettingDescriptor d) : base(d)
	{
	}

	public string Value => QolSettings.GetString(D.Key);

	public int Index => Math.Max(0, Array.IndexOf(D.Choices, Value));

	public SetResult Set(string v) => QolSettings.Set(D.Key, v);

	public SetResult SetIndex(int i) => QolSettings.Set(D.Key, D.Choices[((i % D.Choices.Length) + D.Choices.Length) % D.Choices.Length]);
}

public sealed class TextSetting : QolSetting
{
	public TextSetting(SettingDescriptor d) : base(d)
	{
	}

	public string Value => QolSettings.GetString(D.Key);

	public SetResult Set(string v) => QolSettings.Set(D.Key, v ?? "");
}

/// <summary>Key binding stored as a UnityEngine.KeyCode name.</summary>
public sealed class KeySetting : QolSetting
{
	public KeySetting(SettingDescriptor d) : base(d)
	{
	}

	public string Value => QolSettings.GetString(D.Key);

	public SetResult Set(string keyCodeName) => QolSettings.Set(D.Key, keyCodeName);
}

/// <summary>
/// Factory used by the per-module descriptor tables (Registry/*.cs). Registers immediately; order of
/// calls = row order in F1.
/// </summary>
public static class Def
{
	private static int _order;

	private static SettingDescriptor Make(string key, SettingType type, object def, string page, SettingScope scope, string requires, string legacy, bool hidden)
	{
		int slash = page.IndexOf('/');
		return new SettingDescriptor
		{
			Key = key,
			Type = type,
			Default = def,
			Page = page,
			Module = slash > 0 ? page.Substring(0, slash) : page,
			Scope = scope,
			Requires = requires,
			Legacy = legacy ?? "new",
			Hidden = hidden,
			Order = ++_order
		};
	}

	public static BoolSetting Bool(string key, bool def, string page, SettingScope scope = SettingScope.Local, string requires = null, string legacy = null)
	{
		SettingDescriptor d = Make(key, SettingType.Bool, def, page, scope, requires, legacy, hidden: false);
		QolSettings.Register(d);
		return new BoolSetting(d);
	}

	public static IntSetting Int(string key, int def, int min, int max, string page, SettingScope scope = SettingScope.Local, string requires = null, string legacy = null, int step = 1, string unit = null)
	{
		SettingDescriptor d = Make(key, SettingType.Int, (long)def, page, scope, requires, legacy, hidden: false);
		d.Min = min;
		d.Max = max;
		d.Step = step;
		d.UnitKey = unit;
		QolSettings.Register(d);
		return new IntSetting(d);
	}

	public static FloatSetting Float(string key, float def, float min, float max, float step, string page, SettingScope scope = SettingScope.Local, string requires = null, string legacy = null, string unit = null)
	{
		SettingDescriptor d = Make(key, SettingType.Float, (double)def, page, scope, requires, legacy, hidden: false);
		d.Min = min;
		d.Max = max;
		d.Step = step;
		d.UnitKey = unit;
		QolSettings.Register(d);
		return new FloatSetting(d);
	}

	public static ChoiceSetting Choice(string key, string def, string[] choices, string page, SettingScope scope = SettingScope.Local, string requires = null, string legacy = null)
	{
		if (Array.IndexOf(choices, def) < 0)
		{
			throw new ArgumentException("default " + def + " not among the choices of " + key);
		}
		SettingDescriptor d = Make(key, SettingType.Choice, def, page, scope, requires, legacy, hidden: false);
		d.Choices = choices;
		QolSettings.Register(d);
		return new ChoiceSetting(d);
	}

	public static TextSetting Text(string key, string def, string page, SettingScope scope = SettingScope.Local, string legacy = null)
	{
		SettingDescriptor d = Make(key, SettingType.Text, def ?? "", page, scope, null, legacy, hidden: true);
		QolSettings.Register(d);
		return new TextSetting(d);
	}

	public static KeySetting Key(string key, string def, string page, string legacy = null)
	{
		SettingDescriptor d = Make(key, SettingType.Key, def, page, SettingScope.Local, null, legacy, hidden: false);
		QolSettings.Register(d);
		return new KeySetting(d);
	}

	public static SettingAction Action(string id, string page, bool confirm = false, Action run = null)
	{
		int slash = page.IndexOf('/');
		SettingAction a = new SettingAction
		{
			Id = id,
			Page = page,
			Module = slash > 0 ? page.Substring(0, slash) : page,
			Confirm = confirm,
			Run = run,
			Order = ++_order
		};
		QolSettings.RegisterAction(a);
		return a;
	}
}

/// <summary>
/// The <see cref="SettingDescriptor.Requires"/> mini language (batch 3 contract, WP01). Pure. <c>"key"</c> = bool parent on;
/// <c>"key=v"</c> or <c>"key=v1|v2"</c> = the parent's value (bool "true"/"false", choice name, invariant number) is one of them;
/// <c>"key!=v"</c> = it is none of them. Whitespace around the parts is ignored.
/// </summary>
public static class SettingRequirement
{
	public static bool TryParse(string requires, out string key, out string[] values, out bool negate)
	{
		key = null;
		values = null;
		negate = false;
		if (string.IsNullOrWhiteSpace(requires))
		{
			return false;
		}
		int eq = requires.IndexOf('=');
		if (eq < 0)
		{
			key = requires.Trim();
			return key.Length > 0;
		}
		int keyEnd = eq;
		if (eq > 0 && requires[eq - 1] == '!')
		{
			negate = true;
			keyEnd = eq - 1;
		}
		key = requires.Substring(0, keyEnd).Trim();
		string[] parts = requires.Substring(eq + 1).Split('|');
		List<string> list = new List<string>();
		foreach (string part in parts)
		{
			string v = part.Trim();
			if (v.Length == 0)
			{
				return false;
			}
			list.Add(v);
		}
		values = list.ToArray();
		return key.Length > 0 && values.Length > 0;
	}

	/// <summary>Setting key named by <paramref name="requires"/> (null when null / malformed).</summary>
	public static string KeyOf(string requires) => TryParse(requires, out string key, out _, out _) ? key : null;

	/// <summary>Whether the condition holds for the effective values read through <paramref name="get"/>. Null condition = met; malformed = not met.</summary>
	public static bool Met(string requires, Func<string, object> get)
	{
		if (requires == null)
		{
			return true;
		}
		if (!TryParse(requires, out string key, out string[] values, out bool negate))
		{
			return false;
		}
		object v = get(key);
		if (values == null)
		{
			return v is bool b && b;
		}
		string text = Format(v);
		bool any = Array.IndexOf(values, text) >= 0;
		return negate ? !any : any;
	}

	/// <summary>Value as written in a condition: bool true/false, numbers invariant ("1.5"), strings as stored.</summary>
	public static string Format(object v)
	{
		switch (v)
		{
		case null:
			return "";
		case bool b:
			return b ? "true" : "false";
		case double d:
			return d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
		case long l:
			return l.ToString(System.Globalization.CultureInfo.InvariantCulture);
		default:
			return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
		}
	}
}
