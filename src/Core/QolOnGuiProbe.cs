using UnityEngine;

namespace PlateUpQoL.Core;

/// <summary>
/// Self-test helper: counts the OnGUI repaint events the engine sends to scripts. An IMGUI view that drew nothing while this
/// probe got repaints has a bug of its own; when the probe got none either, the engine painted no IMGUI at all in that time
/// (the game window is not presented, e.g. an unattended session), and a draw check cannot be decided there.
/// </summary>
internal sealed class QolOnGuiProbe : MonoBehaviour
{
	private static QolOnGuiProbe _instance;

	/// <summary>Repaint events seen so far.</summary>
	public static int Repaints { get; private set; }

	/// <summary>Creates the probe once (call from a running self-test, not during mod activation).</summary>
	public static void Ensure()
	{
		if (_instance != null)
		{
			return;
		}
		GameObject go = new GameObject("PlateUpQoL.OnGuiProbe");
		DontDestroyOnLoad(go);
		_instance = go.AddComponent<QolOnGuiProbe>();
	}

	private void OnGUI()
	{
		if (Event.current != null && Event.current.type == EventType.Repaint)
		{
			Repaints++;
		}
	}

	private void OnDestroy()
	{
		if (_instance == this)
		{
			_instance = null;
		}
	}
}
