using System;
using System.Collections.Generic;

namespace RestaurantFreeBuild.CameraControl;

/// <summary>Which camera the local player is looking through: normal play, build mode (crane) or the F8 editor.</summary>
public enum CameraMode
{
	Normal = 0,
	Build = 1,
	Editor = 2
}

/// <summary>
/// Stored centring choice of one camera mode. Auto = player-centred when the building (indoor box) is
/// larger than 16 x 12, else map-centred. X turns Auto into an explicit Map / Player choice.
/// </summary>
public enum CentreSetting
{
	Auto = 0,
	Map = 1,
	Player = 2
}

/// <summary>
/// Pure rules of the per-mode camera centring (no Unity / game types, offline-tested in
/// tests/PointerMathTests). Each of the three camera modes keeps its own saved setting; X changes the
/// setting of the mode that is active; entering a mode applies that mode's setting, leaving it applies
/// the setting of the mode you return to.
/// </summary>
public static class CentreMath
{
	public static readonly CameraMode[] Modes = new CameraMode[3]
	{
		CameraMode.Normal,
		CameraMode.Build,
		CameraMode.Editor
	};

	/// <summary>Defaults keep the behaviour of earlier versions: normal play automatic, build mode and editor on the map / whole lot.</summary>
	public static CentreSetting Default(CameraMode mode)
	{
		return mode == CameraMode.Normal ? CentreSetting.Auto : CentreSetting.Map;
	}

	/// <summary>A stored int back to a setting (unknown values = the mode's default).</summary>
	public static CentreSetting FromStored(int value, CameraMode mode)
	{
		return value >= 0 && value <= 2 ? (CentreSetting)value : Default(mode);
	}

	/// <summary>
	/// True = player-centred. <paramref name="feature"/> = the "Player camera (X)" option (off = always
	/// map-centred), <paramref name="autoPlayer"/> = the building is larger than 16 x 12.
	/// </summary>
	public static bool Resolve(CentreSetting setting, bool feature, bool autoPlayer)
	{
		return feature && (setting == CentreSetting.Player || (setting == CentreSetting.Auto && autoPlayer));
	}

	/// <summary>X: the opposite of what is shown now, stored explicitly (Auto ends there).</summary>
	public static CentreSetting Toggle(CentreSetting setting, bool autoPlayer)
	{
		return Resolve(setting, feature: true, autoPlayer) ? CentreSetting.Map : CentreSetting.Player;
	}

	/// <summary>The F8 editor wins over build mode (it can be opened on top of it).</summary>
	public static CameraMode Active(bool editing, bool buildMode)
	{
		if (editing)
		{
			return CameraMode.Editor;
		}
		return buildMode ? CameraMode.Build : CameraMode.Normal;
	}

	/// <summary>
	/// Build mode, player-centred: how far into the scroll band at the screen edge a crane at screen
	/// coordinate <paramref name="n"/> (-1 = left / bottom edge, 0 = middle, 1 = right / top edge) is:
	/// 0 inside the middle (|n| &lt;= <paramref name="zone"/>), rising to 1 (sign kept) at the edge.
	/// </summary>
	public static float EdgeDepth(float n, float zone)
	{
		zone = Math.Max(0f, Math.Min(zone, 0.99f));
		float a = Math.Abs(n);
		if (a <= zone)
		{
			return 0f;
		}
		float d = Math.Min(1f, (a - zone) / (1f - zone));
		return n < 0f ? 0f - d : d;
	}

	/// <summary>
	/// Part of the screen (from the middle to each edge) the crane may use without scrolling: 0.85 =
	/// only the outer 7.5 % of the screen on each side scrolls. A keyboard crane sits under the mouse and
	/// stays there while the view moves, so its screen position does not change while the view follows:
	/// the band must be a real edge band, or any pointer outside a small middle box keeps the map running.
	/// </summary>
	public const float CraneZone = 0.85f;

	/// <summary>
	/// Build mode, player-centred: how far the view moves this frame (along screen-right / screen-up on
	/// the floor) for a crane at screen coordinates <paramref name="nx"/> / <paramref name="ny"/>
	/// (-1..1, 0 = middle). Inside the middle zone nothing; in the edge band the speed rises with the
	/// depth into the band up to <paramref name="maxStep"/> (the WASD pan step) at the very edge, never
	/// more than <paramref name="maxStep"/> in total.
	/// </summary>
	public static (float x, float z) FollowShift(float nx, float ny, float maxStep)
	{
		if (maxStep <= 0f)
		{
			return (0f, 0f);
		}
		float sx = EdgeDepth(nx, CraneZone) * maxStep;
		float sz = EdgeDepth(ny, CraneZone) * maxStep;
		float len = (float)Math.Sqrt(sx * sx + sz * sz);
		if (len > maxStep)
		{
			float k = maxStep / len;
			sx *= k;
			sz *= k;
		}
		return (sx, sz);
	}

	/// <summary>Text key ("ptr.&lt;key&gt;") of a mode's name (menu label and X toast).</summary>
	public static string LabelKey(CameraMode mode)
	{
		return mode switch
		{
			CameraMode.Build => "centreBuild",
			CameraMode.Editor => "centreEditor",
			_ => "centrePlay",
		};
	}

	/// <summary>Text key of the value an X press leaves (always explicit: map / player).</summary>
	public static string ValueKey(bool playerCentred)
	{
		return playerCentred ? "centrePlayer" : "centreMap";
	}

	/// <summary>
	/// X in each mode: normal play and build mode use the gameplay guards (no menu, text field or other
	/// window); the editor only needs the keyboard (no text field / other mod window over it).
	/// </summary>
	public static bool XAccepted(CameraMode mode, bool feature, bool uiBlocked, bool foreignUi)
	{
		if (!feature)
		{
			return false;
		}
		return mode == CameraMode.Editor ? !foreignUi : !uiBlocked;
	}

	/// <summary>Option key of each mode's saved setting (PreferenceSystem int; 0 Auto, 1 Map, 2 Player).</summary>
	public static string Key(CameraMode mode)
	{
		return mode switch
		{
			CameraMode.Build => "cameraCentreBuild",
			CameraMode.Editor => "cameraCentreEditor",
			_ => "cameraCentrePlay",
		};
	}

	public static List<string> SelfCheck()
	{
		List<string> fails = new List<string>();
		void Check(string name, bool ok)
		{
			if (!ok)
			{
				fails.Add(name);
			}
		}
		Check("defaults", Default(CameraMode.Normal) == CentreSetting.Auto && Default(CameraMode.Build) == CentreSetting.Map && Default(CameraMode.Editor) == CentreSetting.Map);
		Check("stored values", FromStored(2, CameraMode.Build) == CentreSetting.Player && FromStored(7, CameraMode.Build) == CentreSetting.Map && FromStored(-1, CameraMode.Normal) == CentreSetting.Auto);
		Check("auto follows size", Resolve(CentreSetting.Auto, true, true) && !Resolve(CentreSetting.Auto, true, false));
		Check("explicit ignores size", Resolve(CentreSetting.Player, true, false) && !Resolve(CentreSetting.Map, true, true));
		Check("feature off = map", !Resolve(CentreSetting.Player, false, true) && !Resolve(CentreSetting.Auto, false, true));
		Check("toggle from auto", Toggle(CentreSetting.Auto, true) == CentreSetting.Map && Toggle(CentreSetting.Auto, false) == CentreSetting.Player);
		Check("toggle explicit", Toggle(CentreSetting.Map, true) == CentreSetting.Player && Toggle(CentreSetting.Player, false) == CentreSetting.Map);
		Check("active mode", Active(true, true) == CameraMode.Editor && Active(false, true) == CameraMode.Build && Active(false, false) == CameraMode.Normal);
		Check("edge depth", EdgeDepth(0.5f, 0.85f) == 0f && EdgeDepth(-0.85f, 0.85f) == 0f && Math.Abs(EdgeDepth(0.925f, 0.85f) - 0.5f) < 1e-4f && Math.Abs(EdgeDepth(-1f, 0.85f) + 1f) < 1e-5f && EdgeDepth(1.5f, 0.85f) == 1f && EdgeDepth(1f, -1f) == 1f);
		Check("x guards", XAccepted(CameraMode.Normal, true, false, false) && !XAccepted(CameraMode.Normal, true, true, false) && XAccepted(CameraMode.Editor, true, true, false) && !XAccepted(CameraMode.Editor, true, true, true) && !XAccepted(CameraMode.Build, false, false, false) && !XAccepted(CameraMode.Build, true, true, false));
		var inside = FollowShift(0.5f, -0.7f, 1f);
		Check("follow: pointer in a normal working position (up to 85 % towards an edge) keeps the view", inside.x == 0f && inside.z == 0f && FollowShift(0.85f, 0.85f, 1f).x == 0f);
		var edge = FollowShift(1f, 0f, 0.2f);
		Check("follow: crane at the screen edge scrolls at the pan speed", Math.Abs(edge.x - 0.2f) < 1e-5f && edge.z == 0f);
		var half = FollowShift(0f, -0.925f, 0.2f);
		Check("follow: half way into the band = half speed", half.x == 0f && Math.Abs(half.z + 0.1f) < 1e-5f);
		var capped = FollowShift(1f, -1f, 1f);
		Check("follow: corner capped, direction kept", Math.Abs(Math.Sqrt(capped.x * capped.x + capped.z * capped.z) - 1.0) < 1e-4 && capped.x > 0f && capped.z < 0f);
		Check("follow: no step without time", FollowShift(1f, 1f, 0f) == (0f, 0f));
		Check("labels distinct", LabelKey(CameraMode.Normal) != LabelKey(CameraMode.Build) && LabelKey(CameraMode.Build) != LabelKey(CameraMode.Editor) && ValueKey(true) != ValueKey(false));
		Check("keys distinct",Key(CameraMode.Normal) != Key(CameraMode.Build) && Key(CameraMode.Build) != Key(CameraMode.Editor) && Key(CameraMode.Normal) != Key(CameraMode.Editor));
		// Independence: a toggle in one mode leaves the others alone (simulated store).
		CentreSetting[] store = new CentreSetting[3] { Default(CameraMode.Normal), Default(CameraMode.Build), Default(CameraMode.Editor) };
		store[(int)CameraMode.Build] = Toggle(store[(int)CameraMode.Build], autoPlayer: false);
		Check("modes independent", store[0] == CentreSetting.Auto && store[1] == CentreSetting.Player && store[2] == CentreSetting.Map);
		return fails;
	}
}
