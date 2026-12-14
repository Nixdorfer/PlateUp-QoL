using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// settings.json and the other JSON side files (cards.json, picker.json, desks/slot-N.json) under
/// <c>&lt;persistentDataPath&gt;/PlateUpQoL/</c> (merge-plan §3.4). Pure .NET file IO (offline-tested).
///
/// Format: <c>{ "schema": 1, "values": { "builder.pointer.facing": false, ... } }</c>; only values the user
/// set are written (reset = key removed), unknown keys are kept so a downgrade loses nothing.
/// Writes are atomic: the text goes to <c>&lt;file&gt;.tmp</c> first, then replaces the file (File.Replace,
/// fallback delete + move); a crash mid-write leaves the old file (or the .tmp, picked up on the next load).
/// No legacy import (decision 8: the old mods' PreferenceSystem / PlayerPrefs values are not read).
/// </summary>
public static class SettingsStore
{
	public const int Schema = 1;

	public const string FileName = "settings.json";

	/// <summary>Folder of every QoL file; set by the runtime (Application.persistentDataPath + "/PlateUpQoL").</summary>
	public static string Folder;

	public static string SettingsPath => Path.Combine(Folder ?? ".", FileName);

	/// <summary>Last load / save problem (shown on the F1 maintenance page), or null.</summary>
	public static string LastError { get; private set; }

	/// <summary>Reads settings.json into <see cref="QolSettings"/>. Missing file = all defaults. A broken file is kept as settings.json.broken-&lt;ticks&gt;.</summary>
	public static bool Load()
	{
		LastError = null;
		string path = SettingsPath;
		Dictionary<string, object> doc = ReadObject(path, out string error);
		if (doc == null && error != null)
		{
			LastError = error;
			try
			{
				File.Copy(path, path + ".broken-" + DateTime.UtcNow.Ticks, overwrite: false);
			}
			catch (Exception)
			{
			}
		}
		QolSettings.LoadValues(doc != null && doc.TryGetValue("values", out object v) ? v as Dictionary<string, object> : null);
		return LastError == null;
	}

	/// <summary>Writes settings.json when something changed (or always with <paramref name="force"/>).</summary>
	public static bool Save(bool force = false)
	{
		if (!force && !QolSettings.IsDirty)
		{
			return true;
		}
		SortedDictionary<string, object> values = QolSettings.ExportValues();
		Dictionary<string, object> doc = new Dictionary<string, object>
		{
			["schema"] = (long)Schema,
			["values"] = values
		};
		if (WriteObject(SettingsPath, doc, out string error))
		{
			QolSettings.MarkClean();
			LastError = null;
			return true;
		}
		LastError = error;
		return false;
	}

	/// <summary>JSON object from a file. Missing file = null and no error; an interrupted write (.tmp only) is recovered.</summary>
	public static Dictionary<string, object> ReadObject(string path, out string error)
	{
		error = null;
		try
		{
			string tmp = path + ".tmp";
			if (!File.Exists(path) && File.Exists(tmp))
			{
				File.Move(tmp, path);
			}
			if (!File.Exists(path))
			{
				return null;
			}
			string text = File.ReadAllText(path, Encoding.UTF8);
			if (MiniJson.TryParseObject(text, out Dictionary<string, object> obj))
			{
				return obj;
			}
			error = Path.GetFileName(path) + ": not a JSON object";
		}
		catch (Exception ex)
		{
			error = Path.GetFileName(path) + ": " + ex.Message;
		}
		return null;
	}

	/// <summary>Atomic write of a JSON value (pretty, CRLF, UTF-8 without BOM).</summary>
	public static bool WriteObject(string path, object doc, out string error)
	{
		error = null;
		string tmp = path + ".tmp";
		try
		{
			string dir = Path.GetDirectoryName(Path.GetFullPath(path));
			if (!string.IsNullOrEmpty(dir))
			{
				Directory.CreateDirectory(dir);
			}
			File.WriteAllText(tmp, MiniJson.Serialize(doc, pretty: true) + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			if (File.Exists(path))
			{
				try
				{
					File.Replace(tmp, path, null);
				}
				catch (Exception)
				{
					// File.Replace is unsupported on some file systems / Mono builds: same result, tiny window without the file.
					File.Delete(path);
					File.Move(tmp, path);
				}
			}
			else
			{
				File.Move(tmp, path);
			}
			return true;
		}
		catch (Exception ex)
		{
			error = Path.GetFileName(path) + ": " + ex.Message;
			try
			{
				if (File.Exists(tmp) && File.Exists(path))
				{
					File.Delete(tmp);
				}
			}
			catch (Exception)
			{
			}
			return false;
		}
	}

	/// <summary>Path of a side file in the QoL folder ("cards.json", "desks/slot-3.json").</summary>
	public static string SideFile(string relative) => Path.Combine(Folder ?? ".", relative);
}
