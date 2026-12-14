using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kitchen;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Desks.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Builder;

/// <summary>
/// <c>--qol-hotkeys-selftest</c>: the QoL window hotkeys pressed as REAL keys through the InputSystem
/// (QueueStateEvent, like the P / K / X presses of the other self-tests), never by calling Open():
/// F1 on the title screen, in the HQ, in the restaurant at night and during the day, over the F5 / F6 / F7
/// windows and the F8 editor. Each F1 check: the sheet is open, the top QoL window, its root active, its
/// canvas above every other overlay canvas and visible in an offscreen render (PNG per scene).
/// </summary>
internal static class HotkeySelfTest
{
	public const string Argument = "--qol-hotkeys-selftest";

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("hotkeys." + name, ok, detail);

	private static SettingsSheet Sheet => QolUiHost.Settings;

	internal static IEnumerator Run(SelfTestRunner runner)
	{
		SelfTest.Line("PHASE hotkeys (real InputSystem key presses)");
		float until = Time.realtimeSinceStartup + 90f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && GameInfo.CurrentScene == SceneType.Null && Time.realtimeSinceStartup < until)
		{
			yield return Wait(0.5f);
		}
		yield return Wait(3f);
		Diag("title");
		Check("host.alive-and-updating", QolUiHost.Instance != null && Time.frameCount - QolUiHost.LastUpdateFrame < 5, "alive=" + (QolUiHost.Instance != null) + " last update frame=" + QolUiHost.LastUpdateFrame + " frame=" + Time.frameCount + " keeper creations=" + QolKeeper.Creations(QolUiHost.KeeperName));
		Check("desks.alive-and-updating", DeskWindow.Instance != null && Time.frameCount - DeskWindow.LastUpdateFrame < 5, "alive=" + (DeskWindow.Instance != null) + " last update frame=" + DeskWindow.LastUpdateFrame + " keeper creations=" + QolKeeper.Creations(DeskWindow.KeeperName));
		yield return F1("title");
		yield return runner.StartRun(hqOnly: true);
		Diag("hq");
		yield return F1("hq");
		yield return Over("hq", "f7-cards", Key.F7, () => Cards.CardsModal.IsOpen);
		yield return StartRestaurant(runner);
		Diag("kitchen-night");
		yield return F1("kitchen-night");
		yield return Over("kitchen-night", "f5-desks", Key.F5, () => DeskWindow.IsOpen);
		yield return Over("kitchen-night", "f6-picker", Key.F6, () => Picker.ApplianceGUI.IsOpen);
		yield return Over("kitchen-night", "f7-cards", Key.F7, () => Cards.CardsModal.IsOpen);
		yield return Over("kitchen-night", "f8-editor", Key.F8, () => EditMode.IsActive);
		yield return DayEnd.DayEndSelfTest.StartDay("hotkeys");
		Diag("kitchen-day");
		yield return F1("kitchen-day");
		yield return Over("kitchen-day", "f7-cards", Key.F7, () => Cards.CardsModal.IsOpen);
		Time.timeScale = 0f;
		yield return F1("kitchen-day-timescale0");
		Time.timeScale = 1f;
		SelfTest.Line("INFO keeper creations: host=" + QolKeeper.Creations(QolUiHost.KeeperName) + " desks=" + QolKeeper.Creations(DeskWindow.KeeperName) + " (1 = created once after the boot, never lost later)");
	}

	private static void Diag(string scene)
	{
		string mode = "?";
		try
		{
			mode = InputSystem.settings.updateMode.ToString();
		}
		catch (Exception ex)
		{
			mode = "error " + ex.Message;
		}
		bool legacy;
		try
		{
			UnityEngine.Input.GetKey(KeyCode.F1);
			legacy = true;
		}
		catch (InvalidOperationException)
		{
			legacy = false;
		}
		SelfTest.Line("INFO " + scene + ": scene=" + GameInfo.CurrentScene + " input update mode=" + mode + " legacy input=" + legacy + " keyboard=" + (Keyboard.current?.path ?? "none") + " F1 bound to " + QolKeys.NameOf(QolAction.Settings) + " text focused=" + QolKeys.TextFieldFocused() + " host alive=" + (QolUiHost.Instance != null) + " host last update=" + QolUiHost.LastUpdateFrame + " frame=" + Time.frameCount + " keeper creations=" + QolKeeper.Creations(QolUiHost.KeeperName) + " stack=" + QolWindowStack.Count);
	}

	/// <summary>Real press: key down for a few frames, then all keys up.</summary>
	private static IEnumerator Press(Key key)
	{
		Keyboard kb = Keyboard.current;
		if (kb == null)
		{
			SelfTest.Line("WARN no keyboard device");
			yield break;
		}
		InputSystem.QueueStateEvent(kb, new KeyboardState(key));
		for (int i = 0; i < 4; i++)
		{
			yield return null;
		}
		InputSystem.QueueStateEvent(kb, new KeyboardState());
		yield return Wait(0.3f);
	}

	private static IEnumerator F1(string scene)
	{
		SettingsSheet sheet = Sheet;
		if (sheet == null)
		{
			Check(scene + ".f1-opens", false, "no settings sheet");
			yield break;
		}
		if (sheet.IsOpen)
		{
			sheet.Close();
			yield return null;
		}
		yield return Press(Key.F1);
		yield return OpenChecks(scene, null);
		yield return Press(Key.F1);
		Check(scene + ".f1-closes", !sheet.IsOpen && QolWindowStack.Top != sheet, "open=" + sheet.IsOpen + " stack=" + QolWindowStack.Count);
		if (sheet.IsOpen)
		{
			sheet.Close();
		}
	}

	/// <summary>The sheet after a real F1 press: open, top, root active, above every other overlay canvas, visible in a render.</summary>
	private static IEnumerator OpenChecks(string scene, string under)
	{
		SettingsSheet sheet = Sheet;
		string prefix = scene + (under == null ? "" : ".over-" + under);
		GameObject root = sheet.RootObject;
		Canvas canvas = sheet.WindowCanvas;
		bool rootActive = root != null && root.activeInHierarchy;
		Check(prefix + ".f1-opens", sheet.IsOpen && QolWindowStack.Top == sheet && rootActive && canvas != null && canvas.enabled, "open=" + sheet.IsOpen + " top=" + (QolWindowStack.Top?.Id ?? "none") + " root active=" + rootActive + " host last update=" + QolUiHost.LastUpdateFrame + "/" + Time.frameCount);
		if (canvas == null || !sheet.IsOpen)
		{
			yield break;
		}
		Canvas highest = UnityEngine.Object.FindObjectsOfType<Canvas>().Where(c => c != canvas && c.isRootCanvas && c.isActiveAndEnabled && c.renderMode == RenderMode.ScreenSpaceOverlay).OrderByDescending(c => c.sortingOrder).FirstOrDefault();
		Check(prefix + ".f1-on-top", canvas.renderMode == RenderMode.ScreenSpaceOverlay && (highest == null || highest.sortingOrder < canvas.sortingOrder), "f1 order=" + canvas.sortingOrder + " highest other=" + (highest == null ? "none" : highest.name + " " + highest.sortingOrder));
		yield return null;
		float changed = Render(canvas, Path.Combine(SelfTest.Folder, "hotkeys-" + prefix + ".png"));
		Check(prefix + ".f1-visible", changed > 0.5f, "pixels changed by the sheet=" + changed.ToString("0.00"));
	}

	/// <summary>Opens a module window with its real key, F1 over it (top, visible), F1 closes only F1, the key closes the window.</summary>
	private static IEnumerator Over(string scene, string name, Key key, Func<bool> isOpen)
	{
		string prefix = scene + "." + name;
		yield return Press(key);
		yield return Wait(0.5f);
		bool opened = Safe(isOpen);
		Check(prefix + ".key-opens", opened, "stack=" + QolWindowStack.Count + " any external=" + QolWindowStack.AnyExternalOpen);
		if (!opened)
		{
			yield break;
		}
		yield return Press(Key.F1);
		yield return OpenChecks(scene, name);
		Check(prefix + ".stays-open-under-f1", Safe(isOpen));
		yield return Press(Key.F1);
		Check(prefix + ".f1-closes-only-f1", !Sheet.IsOpen && Safe(isOpen), "f1 open=" + Sheet.IsOpen + " window open=" + Safe(isOpen));
		if (Sheet.IsOpen)
		{
			Sheet.Close();
		}
		yield return Wait(0.3f);
		yield return Press(key);
		yield return Wait(0.5f);
		Check(prefix + ".key-closes", !Safe(isOpen));
		if (Safe(isOpen))
		{
			ForceClose(name);
			yield return Wait(0.5f);
		}
	}

	private static void ForceClose(string name)
	{
		try
		{
			switch (name)
			{
			case "f5-desks":
				typeof(DeskWindow).GetMethod("Close", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(DeskWindow.Instance, null);
				break;
			case "f6-picker":
				Picker.PickerModule.ShowMenu = false;
				break;
			case "f7-cards":
				Cards.CardsModal.Toggle();
				break;
			case "f8-editor":
				EditMode.Exit(null);
				break;
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("WARN force close " + name + ": " + ex.Message);
		}
	}

	private static IEnumerator StartRestaurant(SelfTestRunner runner)
	{
		IEnumerator routine = null;
		try
		{
			Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
			object instance = type?.GetProperty("Instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.GetValue(null);
			routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
		}
		catch (Exception ex)
		{
			SelfTest.Line("WARN start run failed: " + ex.Message);
		}
		if (routine != null)
		{
			runner.StartCoroutine(routine);
		}
		float until = Time.realtimeSinceStartup + 120f;
		while (GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
		{
			yield return Wait(1f);
		}
		SelfTest.Line("INFO after start run: scene=" + GameInfo.CurrentScene);
		yield return Wait(8f);
	}

	/// <summary>Renders the main camera with the sheet's canvas on it and without; fraction of pixels the sheet changed. Saves the PNG.</summary>
	private static float Render(Canvas canvas, string path)
	{
		Camera cam = Camera.main ?? Camera.allCameras.OrderByDescending(c => c.depth).FirstOrDefault();
		if (cam == null)
		{
			SelfTest.Line("WARN no camera to render " + path);
			return 0f;
		}
		int w = Mathf.Max(640, Screen.width);
		int h = Mathf.Max(360, Screen.height);
		RenderMode mode = canvas.renderMode;
		Color32[] with = null;
		Color32[] without = null;
		try
		{
			canvas.renderMode = RenderMode.ScreenSpaceCamera;
			canvas.worldCamera = cam;
			canvas.planeDistance = cam.nearClipPlane + 0.5f;
			Canvas.ForceUpdateCanvases();
			with = Grab(cam, w, h, path);
			canvas.enabled = false;
			without = Grab(cam, w, h, null);
		}
		catch (Exception ex)
		{
			SelfTest.Line("WARN offscreen render failed: " + ex.Message);
		}
		finally
		{
			canvas.enabled = true;
			canvas.renderMode = mode;
			canvas.worldCamera = null;
		}
		if (with == null || without == null || with.Length != without.Length)
		{
			return 0f;
		}
		int diff = 0;
		for (int i = 0; i < with.Length; i++)
		{
			Color32 a = with[i];
			Color32 b = without[i];
			if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 24)
			{
				diff++;
			}
		}
		SelfTest.Line("SHOT " + Path.GetFileName(path) + " camera=" + cam.name);
		return (float)diff / with.Length;
	}

	private static Color32[] Grab(Camera cam, int w, int h, string path)
	{
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		RenderTexture previous = cam.targetTexture;
		Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
		try
		{
			cam.targetTexture = rt;
			cam.Render();
			RenderTexture.active = rt;
			tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			tex.Apply();
			if (path != null)
			{
				File.WriteAllBytes(path, tex.EncodeToPNG());
			}
			return tex.GetPixels32();
		}
		finally
		{
			cam.targetTexture = previous;
			RenderTexture.active = null;
			RenderTexture.ReleaseTemporary(rt);
			UnityEngine.Object.Destroy(tex);
		}
	}

	private static bool Safe(Func<bool> f)
	{
		try
		{
			return f();
		}
		catch
		{
			return false;
		}
	}

	private static IEnumerator Wait(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}
}
