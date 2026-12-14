using System;
using System.Collections.Generic;
using Kitchen;
using UnityEngine;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// Keeps the hotkey MonoBehaviours alive (F1 UI host, F5 desk window). An object created during mod activation
/// is destroyed by the game's boot sequence before it ever ticks (HOWTO-ingame §1; seen in the F1 bug: the UI host
/// made in OnPostActivate never ran Update, so F1 was dead everywhere). From a per-frame render callback, once the
/// title screen exists, every kept object is created, and recreated whenever it is destroyed, disabled or stops
/// updating (60 frames).
/// </summary>
public static class QolKeeper
{
	private sealed class Entry
	{
		public string Name;

		public Func<MonoBehaviour> Get;

		public Func<int> LastUpdateFrame;

		public Action Create;

		public int CreatedFrame = -1;

		public int Creations;
	}

	private static readonly List<Entry> Entries = new List<Entry>();

	private static bool _hooked;

	private static float _next;

	private static bool _bootOver;

	/// <summary>Keeps one object: <paramref name="get"/> = the live instance (Unity null when gone), <paramref name="create"/> makes a new one.</summary>
	public static void Keep(string name, Func<MonoBehaviour> get, Func<int> lastUpdateFrame, Action create)
	{
		Entries.RemoveAll(e => e.Name == name);
		Entries.Add(new Entry
		{
			Name = name,
			Get = get,
			LastUpdateFrame = lastUpdateFrame,
			Create = create
		});
		if (!_hooked)
		{
			_hooked = true;
			Application.onBeforeRender += Tick;
		}
	}

	/// <summary>How often <paramref name="name"/> was (re)created by the keeper (self-test / diagnostics).</summary>
	public static int Creations(string name)
	{
		foreach (Entry e in Entries)
		{
			if (e.Name == name)
			{
				return e.Creations;
			}
		}
		return 0;
	}

	/// <summary>The onBeforeRender callback: checks every kept object, at most once per 0.5 s (earlier calls do nothing).</summary>
	private static void Tick()
	{
		if (Time.realtimeSinceStartup < _next)
		{
			return;
		}
		_next = Time.realtimeSinceStartup + 0.5f;
		try
		{
			if (!_bootOver)
			{
				// Objects created while the game is still booting are destroyed by it: wait for the title screen.
				if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
				{
					return;
				}
				_bootOver = true;
			}
			foreach (Entry e in Entries)
			{
				Check(e);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] keeper failed: " + ex.Message);
		}
	}

	private static void Check(Entry e)
	{
		MonoBehaviour mb = e.Get();
		bool alive = mb != null;
		bool enabled = alive && mb.isActiveAndEnabled;
		int last = e.LastUpdateFrame();
		if (enabled && Time.frameCount - Math.Max(last, e.CreatedFrame) < 60)
		{
			return;
		}
		Debug.Log("[QoL/Core] " + e.Name + " is " + (!alive ? (e.Creations == 0 ? "not created yet" : "gone (destroyed)") : !enabled ? "disabled" : "not updating") + ", last update frame " + last + ", frame " + Time.frameCount + ", scene " + GameInfo.CurrentScene + ": (re)creating it (#" + (e.Creations + 1) + ")");
		if (alive)
		{
			UnityEngine.Object.Destroy(mb.gameObject);
		}
		e.Create();
		e.CreatedFrame = Time.frameCount;
		e.Creations++;
	}
}
