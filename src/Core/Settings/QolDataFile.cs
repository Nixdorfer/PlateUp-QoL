using System;
using System.Collections.Generic;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// A JSON side file of lists / tables in the QoL folder (picker.json, cards.json, merge-plan §3.4): loaded
/// on first use, every change written at once (atomic, <see cref="SettingsStore.WriteObject"/>). Values
/// are MiniJson values (string, long, double, bool, List, Dictionary). Pure, offline-tested.
/// </summary>
public sealed class QolDataFile
{
	private readonly string _relative;

	private Dictionary<string, object> _doc;

	/// <summary>Writes are held back while &gt; 0 (batch edits, see <see cref="Batch"/>).</summary>
	private int _batch;

	private bool _pending;

	public QolDataFile(string relativePath)
	{
		_relative = relativePath;
	}

	public string Path => SettingsStore.SideFile(_relative);

	public string LastError { get; private set; }

	private Dictionary<string, object> Doc
	{
		get
		{
			if (_doc == null)
			{
				_doc = SettingsStore.ReadObject(Path, out string error) ?? new Dictionary<string, object>(StringComparer.Ordinal);
				LastError = error;
			}
			return _doc;
		}
	}

	public bool Has(string key) => Doc.ContainsKey(key);

	public object Get(string key) => Doc.TryGetValue(key, out object v) ? v : null;

	public string GetString(string key, string fallback = "") => Get(key) as string ?? fallback;

	public bool GetBool(string key, bool fallback) => Get(key) is bool b ? b : fallback;

	public Dictionary<string, object> Table(string key)
	{
		if (!(Get(key) is Dictionary<string, object> t))
		{
			t = new Dictionary<string, object>(StringComparer.Ordinal);
			Doc[key] = t;
		}
		return t;
	}

	public void Set(string key, object value)
	{
		if (value == null)
		{
			Doc.Remove(key);
		}
		else
		{
			Doc[key] = value;
		}
		Save();
	}

	/// <summary>Sets one entry of a table ("enabled" → {"123": true}).</summary>
	public void SetIn(string table, string key, object value)
	{
		Dictionary<string, object> t = Table(table);
		if (value == null)
		{
			t.Remove(key);
		}
		else
		{
			t[key] = value;
		}
		Save();
	}

	public object GetIn(string table, string key) => Get(table) is Dictionary<string, object> t && t.TryGetValue(key, out object v) ? v : null;

	/// <summary>Holds writes until the returned scope is disposed (one file write for many changes).</summary>
	public IDisposable Batch()
	{
		_batch++;
		return new BatchScope(this);
	}

	public void Save()
	{
		if (_batch > 0)
		{
			_pending = true;
			return;
		}
		_pending = false;
		LastError = SettingsStore.WriteObject(Path, Doc, out string error) ? null : error;
	}

	/// <summary>Forget the cached document (tests, folder change).</summary>
	public void Reload() => _doc = null;

	private sealed class BatchScope : IDisposable
	{
		private QolDataFile _file;

		public BatchScope(QolDataFile file)
		{
			_file = file;
		}

		public void Dispose()
		{
			if (_file == null)
			{
				return;
			}
			_file._batch--;
			if (_file._batch == 0 && _file._pending)
			{
				_file.Save();
			}
			_file = null;
		}
	}
}
