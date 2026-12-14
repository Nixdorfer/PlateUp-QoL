using System;
using Kitchen;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using UnityEngine;

namespace PlateUpQoL.Extras.View;

/// <summary>
/// The client-side driver of the conveniences labels (kept alive by <see cref="QolKeeper"/>): yard sale price tags 4 times a second,
/// and a full redraw of the counters whenever the module gate or a counter setting changes (hot switch: off restores the vanilla
/// texts at once).
/// </summary>
public sealed class ExtrasOverlay : MonoBehaviour
{
	public const string KeeperName = "conveniences labels";

	private static ExtrasOverlay _instance;

	private float _nextScan;

	private string _signature;

	public static int LastUpdateFrame { get; private set; } = -1;

	/// <summary>Full counter redraws since start (self-test).</summary>
	public static int Redraws;

	public static ExtrasOverlay Instance => _instance;

	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject("PlateUpQoL.ExtrasOverlay");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<ExtrasOverlay>();
		});
	}

	private void Awake()
	{
		if (_instance == null)
		{
			_instance = this;
		}
	}

	private void OnDestroy()
	{
		if (_instance == this)
		{
			_instance = null;
		}
	}

	/// <summary>Everything a counter depends on besides its view data.</summary>
	public static string Signature()
	{
		return (QolGate.Extras ? "1" : "0") + (ExtrasSettings.CountSplitsOn ? "1" : "0") + (ExtrasSettings.CountProvidersOn ? "1" : "0") + (ExtrasSettings.CountBinsOn ? "1" : "0")
			+ (ExtrasSettings.HideInfiniteOn ? "1" : "0") + (ExtrasSettings.ColorblindProvidersOn ? "1" : "0") + (GameInfo.IsPreparationTime ? "n" : "d");
	}

	private void Update()
	{
		LastUpdateFrame = Time.frameCount;
		if (Time.unscaledTime < _nextScan)
		{
			return;
		}
		_nextScan = Time.unscaledTime + 0.25f;
		Tick();
	}

	/// <summary>One pass (also called by the self-test to apply a switch at once).</summary>
	public static void Tick()
	{
		try
		{
			string sig = Signature();
			if (sig != _instance?._signature || _instance == null)
			{
				if (_instance != null)
				{
					_instance._signature = sig;
				}
				Redraws++;
				CountUpViews.RedrawAll();
			}
			YardSaleTags.Scan(YardSaleTags.Active());
		}
		catch (Exception ex)
		{
			ExtrasModule.Warn("labels failed: " + ex.Message);
		}
	}
}
