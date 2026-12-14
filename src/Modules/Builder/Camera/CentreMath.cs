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
/// Build mode only knows Map (see <see cref="CentreMath.Effective"/>).
/// </summary>
public enum CentreSetting
{
	Auto = 0,
	Map = 1,
	Player = 2
}

/// <summary>
/// Pure rules of the per-mode camera centring (no Unity / game types, offline-tested in
/// tests/PointerMathTests). Normal play and the F8 editor keep their own saved setting; X changes the
/// setting of the mode that is active; entering a mode applies that mode's setting, leaving it applies
/// the setting of the mode you return to. Build mode (crane) is never player-centred: always
/// building-centred, WASD pans the map, X does nothing there (round 13; build-8 had a build-mode
/// setting with player-centred edge scrolling, a stored Player / Auto value now reads as Map).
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

	/// <summary>A stored int back to a setting (unknown values = the mode's default; build mode always Map).</summary>
	public static CentreSetting FromStored(int value, CameraMode mode)
	{
		return Effective(mode, value >= 0 && value <= 2 ? (CentreSetting)value : Default(mode));
	}

	/// <summary>
	/// The setting a mode really uses: build mode is always building-centred (Map), whatever was
	/// stored or written (a build-8 Player / Auto value included); the other modes keep theirs.
	/// </summary>
	public static CentreSetting Effective(CameraMode mode, CentreSetting setting)
	{
		return mode == CameraMode.Build ? CentreSetting.Map : setting;
	}

	/// <summary>True when the mode has its own centring choice (menu option, X): normal play and the editor.</summary>
	public static bool HasChoice(CameraMode mode)
	{
		return mode != CameraMode.Build;
	}

	/// <summary>
	/// Build-8 migration: the stored build-mode value to write back, or null when it already is Map
	/// (or missing). Player and Auto (which meant player-centred on large buildings) become Map.
	/// </summary>
	public static int? MigrateBuild(int? stored)
	{
		return stored.HasValue && stored.Value != (int)CentreSetting.Map ? (int)CentreSetting.Map : (int?)null;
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
	/// X in each mode: normal play uses the gameplay guards (no menu, text field or other window); the
	/// editor only needs the keyboard (no text field / other mod window over it). In build mode X does
	/// nothing (no setting, no toast): build mode is always building-centred.
	/// </summary>
	public static bool XAccepted(CameraMode mode, bool feature, bool uiBlocked, bool foreignUi)
	{
		if (!feature || !HasChoice(mode))
		{
			return false;
		}
		return mode == CameraMode.Editor ? !foreignUi : !uiBlocked;
	}

	/// <summary>
	/// Option key of each mode's saved setting (PreferenceSystem int; 0 Auto, 1 Map, 2 Player). The build
	/// key is only kept to migrate build-8 values (hidden property, no menu option).
	/// </summary>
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
		Check("stored values", FromStored(2, CameraMode.Editor) == CentreSetting.Player && FromStored(0, CameraMode.Normal) == CentreSetting.Auto && FromStored(7, CameraMode.Editor) == CentreSetting.Map && FromStored(-1, CameraMode.Normal) == CentreSetting.Auto);
		Check("build mode: stored Player / Auto (build-8) read as Map", FromStored(2, CameraMode.Build) == CentreSetting.Map && FromStored(0, CameraMode.Build) == CentreSetting.Map && FromStored(1, CameraMode.Build) == CentreSetting.Map && FromStored(9, CameraMode.Build) == CentreSetting.Map);
		Check("build mode: never player-centred", !Resolve(Effective(CameraMode.Build, CentreSetting.Player), true, true) && !Resolve(Effective(CameraMode.Build, CentreSetting.Auto), true, true) && Effective(CameraMode.Normal, CentreSetting.Player) == CentreSetting.Player && Effective(CameraMode.Editor, CentreSetting.Auto) == CentreSetting.Auto);
		Check("build mode: migration", MigrateBuild(2) == 1 && MigrateBuild(0) == 1 && MigrateBuild(1) == null && MigrateBuild(null) == null);
		Check("choice per mode", HasChoice(CameraMode.Normal) && HasChoice(CameraMode.Editor) && !HasChoice(CameraMode.Build));
		Check("auto follows size", Resolve(CentreSetting.Auto, true, true) && !Resolve(CentreSetting.Auto, true, false));
		Check("explicit ignores size", Resolve(CentreSetting.Player, true, false) && !Resolve(CentreSetting.Map, true, true));
		Check("feature off = map", !Resolve(CentreSetting.Player, false, true) && !Resolve(CentreSetting.Auto, false, true));
		Check("toggle from auto", Toggle(CentreSetting.Auto, true) == CentreSetting.Map && Toggle(CentreSetting.Auto, false) == CentreSetting.Player);
		Check("toggle explicit", Toggle(CentreSetting.Map, true) == CentreSetting.Player && Toggle(CentreSetting.Player, false) == CentreSetting.Map);
		Check("active mode", Active(true, true) == CameraMode.Editor && Active(false, true) == CameraMode.Build && Active(false, false) == CameraMode.Normal);
		Check("x guards", XAccepted(CameraMode.Normal, true, false, false) && !XAccepted(CameraMode.Normal, true, true, false) && XAccepted(CameraMode.Editor, true, true, false) && !XAccepted(CameraMode.Editor, true, true, true) && !XAccepted(CameraMode.Normal, false, false, false));
		Check("x does nothing in build mode", !XAccepted(CameraMode.Build, true, false, false) && !XAccepted(CameraMode.Build, true, true, false) && !XAccepted(CameraMode.Build, false, false, false));
		Check("labels distinct", LabelKey(CameraMode.Normal) != LabelKey(CameraMode.Build) && LabelKey(CameraMode.Build) != LabelKey(CameraMode.Editor) && ValueKey(true) != ValueKey(false));
		Check("keys distinct",Key(CameraMode.Normal) != Key(CameraMode.Build) && Key(CameraMode.Build) != Key(CameraMode.Editor) && Key(CameraMode.Normal) != Key(CameraMode.Editor));
		// Independence: a toggle in one mode leaves the others alone (simulated store).
		CentreSetting[] store = new CentreSetting[3] { Default(CameraMode.Normal), Default(CameraMode.Build), Default(CameraMode.Editor) };
		store[(int)CameraMode.Editor] = Toggle(store[(int)CameraMode.Editor], autoPlayer: false);
		Check("modes independent", store[0] == CentreSetting.Auto && store[1] == CentreSetting.Map && store[2] == CentreSetting.Player);
		return fails;
	}
}
