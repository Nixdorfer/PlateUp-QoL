using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PlateUpQoL.Core.Settings;

public enum SetResult
{
	/// <summary>Stored and applied (Changed raised).</summary>
	Changed,
	/// <summary>Same as the current value: nothing happened.</summary>
	Unchanged,
	/// <summary>Unknown key or a value that cannot be coerced.</summary>
	Invalid,
	/// <summary>Client: sent to the host as a cfg.set request (applied when the host's snapshot comes back).</summary>
	SentToHost,
	/// <summary>Client: a host setting while the host does not allow client edits.</summary>
	ReadOnly
}

/// <summary>
/// The typed key registry and the value table (merge-plan §3.4 / §3.5, WP-2). Pure: no Unity, no game
/// types, so tests/Core runs it offline. The runtime glue (<see cref="QolSettingsRuntime"/>) supplies the
/// file path, the client / host role and the network sender.
///
/// Values: <c>local</c> = what this machine stored (only keys the user changed; reset removes the key);
/// <c>host</c> = the last snapshot the host broadcast (clients only). Effective value of a host / shared
/// setting on a client = host value, everything else = local value or default. Every change raises
/// <see cref="Changed"/> at once; features read the value every time they need it (hot toggles,
/// decision 7), so nothing here needs a restart.
/// </summary>
public static class QolSettings
{
	/// <summary>Host setting: clients may change host-scope settings (shared ones are always editable).</summary>
	public const string ClientsEditKey = "general.net.clientsEdit";

	public const string ModuleKeyPrefix = "general.module.";

	private static readonly Dictionary<string, SettingDescriptor> ByKey = new Dictionary<string, SettingDescriptor>(StringComparer.Ordinal);

	private static readonly List<SettingDescriptor> Ordered = new List<SettingDescriptor>();

	private static readonly List<SettingAction> ActionList = new List<SettingAction>();

	private static readonly Dictionary<string, object> Local = new Dictionary<string, object>(StringComparer.Ordinal);

	private static readonly Dictionary<string, object> Host = new Dictionary<string, object>(StringComparer.Ordinal);

	/// <summary>Keys in the file that no descriptor knows (newer / removed versions): kept and written back.</summary>
	private static readonly Dictionary<string, object> Unknown = new Dictionary<string, object>(StringComparer.Ordinal);

	/// <summary>Raised with the key after every change of an effective value (local edit, reset, host snapshot, host leaving).</summary>
	public static event Action<string> Changed;

	/// <summary>Host / single player: a host-controlled value changed locally (the sync broadcasts a new snapshot).</summary>
	public static event Action<string> HostValueChanged;

	/// <summary>True on a client in someone else's game. Set by the runtime; false offline.</summary>
	public static Func<bool> IsClient = () => false;

	/// <summary>Client: sends one cfg.set request (key, coerced value) to the host; false = no channel.</summary>
	public static Func<string, object, bool> SendToHost = (k, v) => false;

	/// <summary>Bumped on every change (the F1 sheet redraws when it moved).</summary>
	public static int Revision { get; private set; }

	/// <summary>Local values changed since the last save.</summary>
	public static bool IsDirty { get; private set; }

	public static bool HasHostSnapshot { get; private set; }

	public static IReadOnlyList<SettingDescriptor> All => Ordered;

	public static IReadOnlyList<SettingAction> Actions => ActionList;

	// ------------------------------------------------------------------ registry

	public static void Register(SettingDescriptor d)
	{
		if (d == null || string.IsNullOrEmpty(d.Key))
		{
			throw new ArgumentException("setting without key");
		}
		if (ByKey.ContainsKey(d.Key))
		{
			throw new InvalidOperationException("setting registered twice: " + d.Key);
		}
		if (!TryCoerce(d, d.Default, out object def) || !Equal(def, d.Default))
		{
			throw new ArgumentException("default of " + d.Key + " is out of its own range");
		}
		d.Default = def;
		ByKey[d.Key] = d;
		Ordered.Add(d);
		// A value read from the file before this descriptor existed moves from unknown to local.
		if (Unknown.TryGetValue(d.Key, out object pending))
		{
			Unknown.Remove(d.Key);
			if (TryCoerce(d, pending, out object v))
			{
				Local[d.Key] = v;
			}
		}
	}

	public static void RegisterAction(SettingAction a)
	{
		if (ActionList.Any(x => x.Id == a.Id))
		{
			throw new InvalidOperationException("action registered twice: " + a.Id);
		}
		ActionList.Add(a);
	}

	public static SettingDescriptor Find(string key) => key != null && ByKey.TryGetValue(key, out SettingDescriptor d) ? d : null;

	public static SettingAction FindAction(string id) => ActionList.FirstOrDefault(a => a.Id == id);

	// ------------------------------------------------------------------ reads

	/// <summary>Effective value (see class summary). Unknown key = null.</summary>
	public static object Get(string key)
	{
		SettingDescriptor d = Find(key);
		if (d == null)
		{
			return null;
		}
		if (d.HostControlled && IsClientSafe() && Host.TryGetValue(key, out object h))
		{
			return h;
		}
		return Local.TryGetValue(key, out object v) ? v : d.Default;
	}

	/// <summary>This machine's own stored value (or default), ignoring the host.</summary>
	public static object GetLocal(string key)
	{
		SettingDescriptor d = Find(key);
		return d == null ? null : Local.TryGetValue(key, out object v) ? v : d.Default;
	}

	public static bool IsDefault(string key)
	{
		SettingDescriptor d = Find(key);
		return d != null && Equal(Get(key), d.Default);
	}

	public static bool GetBool(string key) => Get(key) is bool b && b;

	public static int GetInt(string key) => Get(key) is long l ? (int)l : 0;

	public static double GetDouble(string key) => Get(key) switch
	{
		double d => d,
		long l => l,
		_ => 0.0
	};

	public static string GetString(string key) => Get(key) as string ?? "";

	/// <summary>Module master switch (general.module.&lt;id&gt;). Ids without a switch (core, general) are always on.</summary>
	public static bool ModuleOn(string module)
	{
		string key = ModuleKeyPrefix + module;
		return Find(key) == null || GetBool(key);
	}

	/// <summary>The <see cref="SettingDescriptor.Requires"/> condition (see <see cref="SettingRequirement"/>) holds for the effective values.</summary>
	public static bool RequirementMet(string requires) => SettingRequirement.Met(requires, Get);

	/// <summary>Module on and parent condition met: the row is live (F1 dims it otherwise; <see cref="QolSetting.Applies"/>).</summary>
	public static bool Applies(SettingDescriptor d) => d != null && ModuleOn(d.Module) && RequirementMet(d.Requires);

	/// <summary>Whether this machine may change the row right now (client + host setting + host forbids = no).</summary>
	public static bool CanEdit(string key)
	{
		SettingDescriptor d = Find(key);
		if (d == null)
		{
			return false;
		}
		if (d.Scope == SettingScope.Host && IsClientSafe())
		{
			return GetBool(ClientsEditKey);
		}
		return true;
	}

	// ------------------------------------------------------------------ writes

	public static SetResult Set(string key, object value)
	{
		SettingDescriptor d = Find(key);
		if (d == null || !TryCoerce(d, value, out object v))
		{
			return SetResult.Invalid;
		}
		if (d.HostControlled && IsClientSafe())
		{
			if (!CanEdit(key))
			{
				return SetResult.ReadOnly;
			}
			if (Equal(Get(key), v))
			{
				return SetResult.Unchanged;
			}
			if (!SendToHost(key, v))
			{
				return SetResult.ReadOnly;
			}
			// Optimistic: show the value now; the host's next snapshot confirms or corrects it.
			Host[key] = v;
			Raise(key);
			return SetResult.SentToHost;
		}
		return SetLocal(d, v);
	}

	/// <summary>Back to the default (on a client a host setting asks the host to reset it).</summary>
	public static SetResult Reset(string key)
	{
		SettingDescriptor d = Find(key);
		if (d == null)
		{
			return SetResult.Invalid;
		}
		if (d.HostControlled && IsClientSafe())
		{
			return Set(key, d.Default);
		}
		bool was = Local.ContainsKey(key);
		object before = Get(key);
		Local.Remove(key);
		if (!was)
		{
			return SetResult.Unchanged;
		}
		IsDirty = true;
		if (!Equal(before, d.Default))
		{
			Raise(key);
			if (d.HostControlled)
			{
				HostValueChanged?.Invoke(key);
			}
		}
		return SetResult.Changed;
	}

	/// <summary>Resets every setting of one F1 page ("builder/camera") or, with a module id ("builder"), of a whole module.</summary>
	public static int ResetPage(string pageOrModule)
	{
		int n = 0;
		foreach (SettingDescriptor d in Ordered.Where(d => d.Page == pageOrModule || d.Module == pageOrModule).ToList())
		{
			if (CanEdit(d.Key) && Reset(d.Key) != SetResult.Unchanged)
			{
				n++;
			}
		}
		return n;
	}

	public static int ResetAll()
	{
		int n = 0;
		foreach (SettingDescriptor d in Ordered.ToList())
		{
			if (CanEdit(d.Key) && Reset(d.Key) != SetResult.Unchanged)
			{
				n++;
			}
		}
		return n;
	}

	private static SetResult SetLocal(SettingDescriptor d, object v)
	{
		object before = Get(d.Key);
		bool had = Local.TryGetValue(d.Key, out object old);
		if (had && Equal(old, v))
		{
			return SetResult.Unchanged;
		}
		Local[d.Key] = v;
		IsDirty = true;
		if (Equal(before, v))
		{
			return SetResult.Unchanged;
		}
		Raise(d.Key);
		if (d.HostControlled)
		{
			HostValueChanged?.Invoke(d.Key);
		}
		return SetResult.Changed;
	}

	private static void Raise(string key)
	{
		Revision++;
		try
		{
			Changed?.Invoke(key);
		}
		catch (Exception ex)
		{
			Log?.Invoke("Changed handler for " + key + " failed: " + ex.Message);
		}
	}

	/// <summary>Warning sink (runtime: Debug.LogWarning with the [QoL/Core] prefix).</summary>
	public static Action<string> Log;

	private static bool IsClientSafe()
	{
		try
		{
			return IsClient();
		}
		catch
		{
			return false;
		}
	}

	// ------------------------------------------------------------------ multiplayer (pure part of SettingsSync)

	/// <summary>Host: every host-controlled setting's own value (defaults included), for cfg.snapshot.</summary>
	public static Dictionary<string, object> HostSnapshot()
	{
		Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);
		foreach (SettingDescriptor d in Ordered)
		{
			if (d.HostControlled)
			{
				values[d.Key] = GetLocal(d.Key);
			}
		}
		return values;
	}

	/// <summary>Client: the host's snapshot arrived. Unknown keys and bad values are skipped (different versions).</summary>
	public static int ApplyHostSnapshot(IDictionary<string, object> values)
	{
		Dictionary<string, object> before = Ordered.Where(d => d.HostControlled).ToDictionary(d => d.Key, d => Get(d.Key));
		Host.Clear();
		int accepted = 0;
		foreach (KeyValuePair<string, object> kv in values)
		{
			SettingDescriptor d = Find(kv.Key);
			if (d != null && d.HostControlled && TryCoerce(d, kv.Value, out object v))
			{
				Host[kv.Key] = v;
				accepted++;
			}
		}
		HasHostSnapshot = true;
		RaiseDiff(before);
		return accepted;
	}

	/// <summary>Client left / became host / single player again: own values apply again.</summary>
	public static void ClearHostSnapshot()
	{
		if (!HasHostSnapshot && Host.Count == 0)
		{
			return;
		}
		Dictionary<string, object> before = Ordered.Where(d => d.HostControlled).ToDictionary(d => d.Key, d => Get(d.Key));
		Host.Clear();
		HasHostSnapshot = false;
		RaiseDiff(before);
	}

	private static void RaiseDiff(Dictionary<string, object> before)
	{
		foreach (KeyValuePair<string, object> kv in before)
		{
			if (!Equal(kv.Value, Get(kv.Key)))
			{
				Raise(kv.Key);
			}
		}
	}

	/// <summary>Host: a client's cfg.set. Applies it as if changed here (so it is saved and broadcast) when allowed.</summary>
	public static bool HostApplyRemote(string key, object value, out string error)
	{
		SettingDescriptor d = Find(key);
		error = null;
		if (d == null)
		{
			error = "unknown setting " + key;
			return false;
		}
		if (!d.HostControlled)
		{
			error = key + " is not a host setting";
			return false;
		}
		if (d.Scope == SettingScope.Host && !GetBool(ClientsEditKey))
		{
			error = "host does not allow client edits";
			return false;
		}
		if (!TryCoerce(d, value, out object v))
		{
			error = "bad value for " + key;
			return false;
		}
		SetLocal(d, v);
		return true;
	}

	// ------------------------------------------------------------------ persistence (pure part of SettingsStore)

	/// <summary>
	/// Keys of older settings.json files that were removed or renamed: old key → (new key, new value from the old
	/// value; null = nothing to carry over). Applied on load when the new key is not stored yet; the old key is
	/// dropped (and the file rewritten), so a later reset of the new key stays reset.
	/// </summary>
	public static readonly Dictionary<string, (string newKey, Func<object, object> convert)> Migrations = new Dictionary<string, (string, Func<object, object>)>(StringComparer.Ordinal)
	{
		// 2026-12-14: the shared "walls & appliances collide" toggle overlapped with walk through walls and was removed;
		// someone who had switched building collision off walks through walls now.
		["builder.collision.building"] = ("builder.pointer.walkThroughWalls", old => old is bool b && !b ? (object)true : null),
		// 2026-12-14 (batch 3 WP07): the softcore Bool became the game mode choice; on = softcore, off = default (vanilla).
		["builder.softcore.enabled"] = ("builder.gameMode", old => old is bool b && b ? "softcore" : null)
	};

	/// <summary>Replaces the local table with a file's "values" object. Known keys are coerced (bad ones dropped), unknown ones kept.</summary>
	public static void LoadValues(IDictionary<string, object> values)
	{
		Dictionary<string, object> before = Ordered.ToDictionary(d => d.Key, d => Get(d.Key));
		Local.Clear();
		Unknown.Clear();
		bool migrated = false;
		if (values != null && values.Keys.Any(Migrations.ContainsKey))
		{
			Dictionary<string, object> copy = new Dictionary<string, object>(values, StringComparer.Ordinal);
			foreach (KeyValuePair<string, (string newKey, Func<object, object> convert)> m in Migrations)
			{
				if (!copy.TryGetValue(m.Key, out object old) || Find(m.Key) != null)
				{
					continue;
				}
				copy.Remove(m.Key);
				migrated = true;
				object now = m.Value.convert(old);
				if (now != null && !copy.ContainsKey(m.Value.newKey))
				{
					copy[m.Value.newKey] = now;
				}
				Log?.Invoke("settings.json: migrated " + m.Key + " -> " + m.Value.newKey + (now != null ? " = " + now : " (default)"));
			}
			values = copy;
		}
		if (values != null)
		{
			foreach (KeyValuePair<string, object> kv in values)
			{
				SettingDescriptor d = Find(kv.Key);
				if (d == null)
				{
					Unknown[kv.Key] = kv.Value;
				}
				else if (TryCoerce(d, kv.Value, out object v))
				{
					Local[kv.Key] = v;
				}
				else
				{
					Log?.Invoke("settings.json: dropped bad value of " + kv.Key);
				}
			}
		}
		IsDirty = migrated;
		RaiseDiff(before);
	}

	/// <summary>What settings.json stores: values the user set (sorted) plus unknown keys.</summary>
	public static SortedDictionary<string, object> ExportValues()
	{
		SortedDictionary<string, object> values = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, object> kv in Unknown)
		{
			values[kv.Key] = kv.Value;
		}
		foreach (KeyValuePair<string, object> kv in Local)
		{
			values[kv.Key] = kv.Value;
		}
		return values;
	}

	public static void MarkClean() => IsDirty = false;

	/// <summary>Tests only: forget every descriptor, action and value.</summary>
	public static void ResetForTests()
	{
		ByKey.Clear();
		Ordered.Clear();
		ActionList.Clear();
		Local.Clear();
		Host.Clear();
		Unknown.Clear();
		HasHostSnapshot = false;
		IsDirty = false;
		Changed = null;
		HostValueChanged = null;
		IsClient = () => false;
		SendToHost = (k, v) => false;
	}

	// ------------------------------------------------------------------ coercion

	/// <summary>Normalises a raw value (from code, JSON or the network) to the descriptor's type and range.</summary>
	public static bool TryCoerce(SettingDescriptor d, object raw, out object value)
	{
		value = null;
		switch (d.Type)
		{
		case SettingType.Bool:
			switch (raw)
			{
			case bool b:
				value = b;
				return true;
			case string s when bool.TryParse(s, out bool sb):
				value = sb;
				return true;
			case long l when l == 0 || l == 1:
				value = l == 1;
				return true;
			case int i when i == 0 || i == 1:
				value = i == 1;
				return true;
			case double db when db == 0.0 || db == 1.0:
				value = db == 1.0;
				return true;
			}
			return false;
		case SettingType.Int:
		{
			if (!TryNumber(raw, out double n) || double.IsNaN(n) || double.IsInfinity(n))
			{
				return false;
			}
			long r = (long)Math.Round(n);
			r = (long)Math.Max(d.Min, Math.Min(d.Max, r));
			if (d.Step > 1)
			{
				r = (long)(d.Min + Math.Round((r - d.Min) / d.Step) * d.Step);
				r = (long)Math.Max(d.Min, Math.Min(d.Max, r));
			}
			value = r;
			return true;
		}
		case SettingType.Float:
		{
			if (!TryNumber(raw, out double n) || double.IsNaN(n) || double.IsInfinity(n))
			{
				return false;
			}
			n = Math.Max(d.Min, Math.Min(d.Max, n));
			if (d.Step > 0)
			{
				n = d.Min + Math.Round((n - d.Min) / d.Step) * d.Step;
				n = Math.Max(d.Min, Math.Min(d.Max, n));
			}
			value = Math.Round(n, 4);
			return true;
		}
		case SettingType.Choice:
			if (raw is string c && Array.IndexOf(d.Choices, c) >= 0)
			{
				value = c;
				return true;
			}
			// Index form (old int prefs such as Cards "Mode" = 1).
			if (TryNumber(raw, out double idx) && idx >= 0 && idx < d.Choices.Length && idx == Math.Floor(idx))
			{
				value = d.Choices[(int)idx];
				return true;
			}
			return false;
		case SettingType.Text:
			if (raw is string t)
			{
				value = t;
				return true;
			}
			return false;
		case SettingType.Key:
			if (raw is string k && k.Length > 0 && k.Length <= 32 && k.All(ch => char.IsLetterOrDigit(ch)))
			{
				value = k;
				return true;
			}
			return false;
		}
		return false;
	}

	private static bool TryNumber(object raw, out double n)
	{
		switch (raw)
		{
		case long l:
			n = l;
			return true;
		case int i:
			n = i;
			return true;
		case double d:
			n = d;
			return true;
		case float f:
			n = f;
			return true;
		case string s:
			return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out n);
		}
		n = 0;
		return false;
	}

	public static bool Equal(object a, object b)
	{
		if (a is double da && b is double db)
		{
			return Math.Abs(da - db) < 1e-6;
		}
		return Equals(a, b);
	}
}
