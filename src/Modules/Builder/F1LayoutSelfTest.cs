using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kitchen;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Crane;
using PlateUpQoL.Builder.Pointer;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace PlateUpQoL.Builder;

/// <summary>
/// <c>--qol-f1-selftest</c> (user 2026-12-14 F1 restructure): F1 opened with a REAL key press; the five tabs and their
/// sections; every registered setting on exactly one page (VisibleKeys of each section) with a screenshot per page;
/// sidebar and module "Open" buttons clicked at their screen position (EventSystem raycast → pointer click: the
/// button must be the topmost thing there); in the restaurant at night: the Open buttons open F5 / F6 / F7 / F8 and
/// close F1, the per-player auto build mode value reaches the host, build-mode WASD pan speed measured (half of the
/// old 0.7 × distance) and the real mouse wheel clamps the zoom at 0.5 / 2.
/// </summary>
internal static class F1LayoutSelfTest
{
	public const string Argument = "--qol-f1-selftest";

	private static readonly string[] Tabs = { "system", "gameplay", "facility", "character", "build", "cards" };

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("f1layout." + name, ok, detail);

	private static SettingsSheet Sheet => QolUiHost.Settings;

	internal static IEnumerator Run(SelfTestRunner runner)
	{
		SelfTest.Line("PHASE F1 layout (real F1, tabs / sections, every setting once, open buttons, build mode speed, zoom)");
		float until = Time.realtimeSinceStartup + 90f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && GameInfo.CurrentScene == SceneType.Null && Time.realtimeSinceStartup < until)
		{
			yield return Wait(0.5f);
		}
		yield return Wait(3f);
		yield return Pages("title");
		yield return F1Batch3SelfTest.Title();
		yield return runner.StartRun(hqOnly: true);
		yield return OpenButton("hq", "cards", () => Cards.CardsModal.IsOpen, "f7-cards");
		yield return HotkeySelfTest.StartRestaurant(runner);
		yield return WaitNight();
		yield return F1Batch3SelfTest.Net();
		yield return AutoEnterPerPlayer();
		yield return OpenButton("night", "desks", () => Desks.UI.DeskWindow.IsOpen, "f5-desks");
		yield return OpenButton("night", "picker", () => Picker.ApplianceGUI.IsOpen, "f6-picker");
		yield return OpenButton("night", "cards", () => Cards.CardsModal.IsOpen, "f7-cards");
		yield return OpenButton("night", "builder", () => EditMode.IsActive, "f8-editor");
		yield return BuildModeSpeedAndZoom();
	}

	// ---------------------------------------------------------------- pages

	private static IEnumerator Pages(string scene)
	{
		SettingsSheet sheet = Sheet;
		if (sheet == null)
		{
			Check(scene + ".sheet", false, "no settings sheet");
			yield break;
		}
		if (sheet.IsOpen)
		{
			sheet.Close();
			yield return null;
		}
		yield return HotkeySelfTest.Press(Key.F1);
		Check(scene + ".f1-key-opens", sheet.IsOpen && QolWindowStack.Top == sheet, "open=" + sheet.IsOpen + " top=" + (QolWindowStack.Top?.Id ?? "none"));
		if (!sheet.IsOpen)
		{
			yield break;
		}
		List<string> tabs = sheet.TabIds.ToList();
		Check(scene + ".tabs", tabs.SequenceEqual(Tabs), string.Join(",", tabs));
		List<string> pages = sheet.PageIds.ToList();
		List<string> expected = SettingsLayout.Sections.Where(s => pages.Contains(s)).ToList();
		Check(scene + ".sections-in-layout-order", pages.SequenceEqual(expected) && pages.Count >= 18 && pages.All(p => SettingsLayout.Sections.Contains(p)), string.Join(",", pages));
		Check(scene + ".gameplay-sections", pages.Where(p => p.StartsWith("gameplay/", StringComparison.Ordinal)).SequenceEqual(new[] { "gameplay/general", "gameplay/nightShop", "gameplay/renovation", "gameplay/loadout", "gameplay/desks", "gameplay/extras" }), string.Join(",", pages.Where(p => p.StartsWith("gameplay/", StringComparison.Ordinal))));
		Check(scene + ".opens-on-system-modules", sheet.SelectedPage == "system/modules", sheet.SelectedPage);
		Dictionary<string, List<string>> where = new Dictionary<string, List<string>>();
		Canvas canvas = sheet.WindowCanvas;
		foreach (string page in pages)
		{
			sheet.Select(page);
			yield return null;
			List<string> keys = sheet.VisibleKeys.ToList();
			SelfTest.Line("INFO page " + page + " (" + Core.L10n.QolText.T("page." + SettingsLayout.TabOf(page)) + " › " + Core.L10n.QolText.T("page." + page) + "): " + string.Join(", ", keys));
			foreach (string k in keys)
			{
				if (!where.TryGetValue(k, out List<string> list))
				{
					where[k] = list = new List<string>();
				}
				list.Add(page);
			}
			bool sideShown = sheet.SideButtons.TryGetValue(page, out Button sb) && sb.gameObject.activeInHierarchy;
			Check(scene + ".page." + page + ".sidebar-shows-own-tab", sideShown && pages.Where(p => SettingsLayout.TabOf(p) != SettingsLayout.TabOf(page)).All(p => !sheet.SideButtons[p].gameObject.activeInHierarchy));
			if (scene == "title" && canvas != null)
			{
				HotkeySelfTest.Render(canvas, Path.Combine(SelfTest.Folder, "f1-" + page.Replace('/', '-') + ".png"));
			}
		}
		List<SettingDescriptor> visible = QolSettings.All.Where(d => !d.Hidden).ToList();
		List<string> missing = visible.Where(d => !where.ContainsKey(d.Key)).Select(d => d.Key).ToList();
		// Batch 3: a facility / extras module switch is drawn in System › Modules and again in its own section (SettingsLayout.KeyMirrors).
		List<string> twice = where.Where(kv => kv.Value.Count != (SettingsLayout.KeyMirrors.ContainsKey(kv.Key) ? 2 : 1)).Select(kv => kv.Key + "@" + string.Join("+", kv.Value)).ToList();
		Check(scene + ".every-setting-exactly-once", missing.Count == 0 && twice.Count == 0 && where.Count == visible.Count, visible.Count + " settings, shown " + where.Count + (missing.Count > 0 ? ", missing " + string.Join(",", missing) : "") + (twice.Count > 0 ? ", more than once " + string.Join(",", twice) : ""));
		Check(scene + ".placement", Page(where, "builder.pointer.walkThroughWalls") == "character/collision" && Page(where, "builder.itemSwap.enabled") == "character/pointer"
			&& Page(where, "builder.gameMode") == "gameplay/general" && Page(where, "builder.gameMode.longRunPenalty") == "gameplay/general" && Page(where, "builder.dayEnd.manual") == "gameplay/general"
			&& Page(where, "picker.loadout.originalFurniture") == "gameplay/loadout" && Page(where, "picker.loadout.paidBlueprints") == "gameplay/loadout" && Page(where, "picker.spawn.originalPrice") == "build/picker"
			&& Page(where, "picker.nightShop.mode") == "gameplay/nightShop" && Page(where, "general.module.picker") == "system/modules" && Page(where, "builder.buildMode.autoEnter") == "build/buildMode"
			&& !where.ContainsKey("builder.collision.building"), "walk=" + Page(where, "builder.pointer.walkThroughWalls") + " swap=" + Page(where, "builder.itemSwap.enabled") + " originalFurniture=" + Page(where, "picker.loadout.originalFurniture"));
		Check(scene + ".start-defaults", !PickerSettings.OriginalFurniture.Value && PickerSettings.LoadoutPaid.Value && !PickerSettings.OriginalPrice.Value, "original furniture=" + PickerSettings.OriginalFurniture.Value + " original-price blueprints=" + PickerSettings.LoadoutPaid.Value + " F6 original price=" + PickerSettings.OriginalPrice.Value);
		// Sidebar by click: a tab head opens its first section, a section button opens it.
		yield return Click(sheet.SideButtons.TryGetValue("character", out Button tabHead) ? tabHead : null, scene + ".click-tab-character");
		Check(scene + ".tab-click-opens-first-section", sheet.SelectedPage == "character/pointer", sheet.SelectedPage);
		yield return Click(sheet.SideButtons.TryGetValue("character/collision", out Button coll) ? coll : null, scene + ".click-section-collision");
		Check(scene + ".section-click-selects", sheet.SelectedPage == "character/collision" && sheet.VisibleKeys.Contains("builder.pointer.walkThroughWalls") && sheet.VisibleKeys.Contains("builder.collision.doors"), sheet.SelectedPage + ": " + string.Join(",", sheet.VisibleKeys));
		sheet.Select("system/modules");
		yield return null;
		Check(scene + ".module-open-buttons", new[] { "builder", "picker", "cards", "desks" }.All(m => sheet.OpenButtons.ContainsKey(m)), string.Join(",", sheet.OpenButtons.Keys));
		if (scene == "title")
		{
			// No restaurant on the title screen: F8 cannot open, its button is greyed.
			Check(scene + ".editor-button-greyed-outside-restaurant", sheet.OpenButtons.TryGetValue("builder", out Button eb) && !eb.interactable);
			yield return SelfTest.Shot("f1-title-system-modules");
		}
		yield return HotkeySelfTest.Press(Key.F1);
		Check(scene + ".f1-key-closes", !sheet.IsOpen, "open=" + sheet.IsOpen);
		if (sheet.IsOpen)
		{
			sheet.Close();
		}
	}

	private static string Page(Dictionary<string, List<string>> where, string key) => where.TryGetValue(key, out List<string> l) && l.Count > 0 ? l[0] : "none";

	// ---------------------------------------------------------------- open buttons

	private static IEnumerator OpenButton(string scene, string module, Func<bool> isOpen, string closeName)
	{
		SettingsSheet sheet = Sheet;
		string prefix = scene + ".open-" + module;
		if (Safe(isOpen))
		{
			HotkeySelfTest.ForceClose(closeName);
			yield return Wait(0.5f);
		}
		yield return HotkeySelfTest.Press(Key.F1);
		if (!sheet.IsOpen)
		{
			Check(prefix + ".f1", false, "F1 did not open");
			yield break;
		}
		sheet.Select("system/modules");
		yield return null;
		sheet.OpenButtons.TryGetValue(module, out Button button);
		string label = button != null ? button.GetComponentInChildren<Text>()?.text : null;
		Check(prefix + ".button", button != null && button.interactable, "label=" + label + " interactable=" + (button != null && button.interactable));
		yield return Click(button, prefix);
		float end = Time.realtimeSinceStartup + 3f;
		while (!Safe(isOpen) && Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
		yield return Wait(0.5f);
		bool open = Safe(isOpen);
		Check(prefix + ".opens-window-closes-f1", open && !sheet.IsOpen && QolModuleWindows.LastOpened == module, "window open=" + open + " f1 open=" + sheet.IsOpen + " last=" + QolModuleWindows.LastOpened);
		if (open)
		{
			yield return SelfTest.Shot("f1-open-" + scene + "-" + module);
		}
		if (sheet.IsOpen)
		{
			sheet.Close();
		}
		HotkeySelfTest.ForceClose(closeName);
		yield return Wait(0.8f);
	}

	/// <summary>
	/// Clicks a UI button at its screen position: the EventSystem raycast there must hit the button (nothing on top
	/// of it), then the pointer click goes to what was hit (the StandaloneInputModule's own path minus the OS mouse,
	/// which an InputSystem state event does not reach).
	/// </summary>
	private static IEnumerator Click(Button button, string name)
	{
		if (button == null)
		{
			Check(name + ".clickable", false, "no button");
			yield break;
		}
		yield return null;
		RectTransform rt = (RectTransform)button.transform;
		Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
		EventSystem es = EventSystem.current;
		if (es == null)
		{
			Check(name + ".clickable", false, "no event system");
			yield break;
		}
		PointerEventData data = new PointerEventData(es)
		{
			position = screen,
			button = PointerEventData.InputButton.Left
		};
		List<RaycastResult> hits = new List<RaycastResult>();
		es.RaycastAll(data, hits);
		GameObject top = hits.Count > 0 ? hits[0].gameObject : null;
		GameObject handler = top != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(top) : null;
		bool onTop = handler == button.gameObject;
		Check(name + ".clickable", onTop && button.interactable, "screen=" + screen.ToString("F0") + " top hit=" + (top != null ? top.name : "none") + " handler=" + (handler != null ? handler.name : "none"));
		if (!onTop)
		{
			yield break;
		}
		data.pointerPressRaycast = hits[0];
		data.pointerCurrentRaycast = hits[0];
		data.pressPosition = screen;
		data.pointerPress = handler;
		data.rawPointerPress = top;
		data.eligibleForClick = true;
		ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerDownHandler);
		yield return null;
		ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerUpHandler);
		ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerClickHandler);
		yield return null;
	}

	// ---------------------------------------------------------------- restaurant

	private static IEnumerator WaitNight()
	{
		float end = Time.realtimeSinceStartup + 60f;
		while (Time.realtimeSinceStartup < end && !(CraneHost.Preparation && CraneModeSystem.Current != null && PointerCamera.Instance != null && LocalPlayers.Local().Count > 0))
		{
			yield return Wait(0.5f);
		}
		yield return Wait(4f);
		SelfTest.Line("INFO night: scene=" + GameInfo.CurrentScene + " prep=" + CraneHost.Preparation + " players=" + LocalPlayers.Local().Count + " auto entered=" + CraneHost.AutoEntered + " skipped=" + CraneHost.AutoSkipped);
	}

	private static IEnumerator AutoEnterPerPlayer()
	{
		PlayerView view = LocalPlayers.Local().FirstOrDefault();
		int id = view != null ? LocalPlayers.PlayerId(view) : 0;
		Check("night.auto-enter.scope-per-player", BuilderSettings.BuildModeAutoEnter.D.Scope == SettingScope.PerPlayer);
		Check("night.auto-enter.host-knows-own-value", view != null && CraneAutoPref.Known(id) == true && CraneModeSystem.Current?.IsCrane(id) == true && CraneHost.AutoEntered > 0, "id=" + id + " known=" + CraneAutoPref.Known(id) + " crane=" + CraneModeSystem.Current?.IsCrane(id) + " entered=" + CraneHost.AutoEntered);
		BuilderSettings.BuildModeAutoEnter.Set(false);
		yield return Wait(0.5f);
		bool off = CraneAutoPref.Known(id) == false;
		BuilderSettings.BuildModeAutoEnter.Set(true);
		yield return Wait(0.5f);
		Check("night.auto-enter.own-value-follows-setting", off && CraneAutoPref.Known(id) == true, "after off=" + off + " now=" + CraneAutoPref.Known(id));
		// A remote player's own value, delivered as the client's notification would arrive on the host (the channel's
		// dispatch: the op must be registered and the sender must own the player id): stored per player id, not the host's.
		global::PlateUpQoL.Core.Net.QolNet.Dispatch(new NetMessage { Kind = NetMessage.Request, Op = Crane.AutoEnterPref.Op, Payload = Crane.AutoEnterPref.Format(id + 1000, false), Sender = "f1-selftest-remote" });
		Check("night.auto-enter.remote-value-separate", CraneAutoPref.Known(id + 1000) == false && CraneAutoPref.Known(id) == true, "remote=" + CraneAutoPref.Known(id + 1000) + " own=" + CraneAutoPref.Known(id));
		// Another machine may not overwrite a player id it does not own.
		global::PlateUpQoL.Core.Net.QolNet.Dispatch(new NetMessage { Kind = NetMessage.Request, Op = Crane.AutoEnterPref.Op, Payload = Crane.AutoEnterPref.Format(id + 1000, true), Sender = "f1-selftest-other" });
		Check("night.auto-enter.remote-value-owner-only", CraneAutoPref.Known(id + 1000) == false, "remote=" + CraneAutoPref.Known(id + 1000));
	}

	private static IEnumerator BuildModeSpeedAndZoom()
	{
		PointerCamera cam = PointerCamera.Instance;
		PlayerView view = LocalPlayers.Local().FirstOrDefault();
		int id = view != null ? LocalPlayers.PlayerId(view) : 0;
		if (cam == null || view == null || CraneModeSystem.Current == null)
		{
			Check("build.speed", false, "no camera / player");
			yield break;
		}
		if (CraneModeSystem.Current.IsCrane(id) != true)
		{
			CraneHost.RequestToggle(id);
			float e = Time.realtimeSinceStartup + 3f;
			while (Time.realtimeSinceStartup < e && !(CraneModeSystem.Current.IsCrane(id) == true && CraneClient.IsLocalCrane(id)))
			{
				yield return null;
			}
		}
		// A random setting can put a card choice up at night 0: it holds WASD (user 2026-12-14); this measures the pan speed.
		bool cardChoice = global::PlateUpQoL.Cards.Pick.CardPickScreen.IsOpen;
		SelfTest.Line("INFO card choice on screen during the speed test: " + cardChoice + " (its WASD hold is lifted for the measurement)");
		global::PlateUpQoL.Cards.Pick.CardPickScreen.TestAllowCameraKeys = true;
		yield return Mouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 0f);
		cam.SetZoomTarget(1f);
		yield return Wait(1.5f);
		cam.CranePan = Vector3.zero;
		yield return Wait(0.5f);
		// Hold D, sample the pan per frame.
		List<float> speeds = new List<float>();
		InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.D));
		Vector3 last = cam.CranePan;
		float lastT = Time.unscaledTime;
		float end = Time.realtimeSinceStartup + 0.5f;
		float distance = 0f;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
			float t = Time.unscaledTime;
			Vector3 p = cam.CranePan;
			if (t - lastT > 1e-4f && (p - last).sqrMagnitude > 1e-8f)
			{
				speeds.Add((p - last).magnitude / (t - lastT));
				distance = cam.LastBaseDistance * cam.Zoom;
			}
			last = p;
			lastT = t;
		}
		InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
		yield return Wait(0.3f);
		speeds.Sort();
		float median = speeds.Count > 0 ? speeds[speeds.Count / 2] : 0f;
		// Reference: the shipped speed before the change, written out (not derived from CraneMath): max(4, 0.7 d).
		float old = Math.Max(4f, distance * 0.7f);
		float expected = old * 0.5f;
		global::PlateUpQoL.Cards.Pick.CardPickScreen.TestAllowCameraKeys = false;
		Check("build.wasd-speed-half", speeds.Count >= 5 && distance > 6f && Math.Abs(median - expected) < expected * 0.12f && median < old * 0.75f, "median=" + median.ToString("0.00") + " m/s over " + speeds.Count + " frames, camera distance=" + distance.ToString("0.0") + ", expected 0.35×d=" + expected.ToString("0.00") + ", old 0.7×d=" + old.ToString("0.00"));
		cam.CranePan = Vector3.zero;
		// Real mouse wheel: 40 notches out, then 40 in.
		Check("build.zoom-range-setting", Math.Abs(PointerMath.WheelMinZoom - 0.5f) < 1e-4f && Math.Abs(PointerMath.WheelMaxZoom - 2f) < 1e-4f, "wheel range " + PointerMath.WheelMinZoom + "-" + PointerMath.WheelMaxZoom);
		for (int i = 0; i < 40; i++)
		{
			yield return Mouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), -120f);
		}
		yield return Mouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 0f);
		yield return Wait(1f);
		float far = cam.ZoomTarget;
		yield return SelfTest.Shot("f1-build-zoom-far");
		for (int i = 0; i < 40; i++)
		{
			yield return Mouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 120f);
		}
		yield return Mouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 0f);
		yield return Wait(1f);
		float near = cam.ZoomTarget;
		yield return SelfTest.Shot("f1-build-zoom-near");
		Check("build.wheel-zoom-clamps-0.5-2", Math.Abs(far - 2f) < 1e-3f && Math.Abs(near - 0.5f) < 1e-3f, "farthest=" + far.ToString("0.000") + " closest=" + near.ToString("0.000") + " (shown zoom " + cam.Zoom.ToString("0.000") + ")");
		cam.SetZoomTarget(1f);
		yield return Wait(0.5f);
	}

	private static IEnumerator Mouse(Vector2 position, float scroll)
	{
		InputSystem.QueueStateEvent(UnityEngine.InputSystem.Mouse.current, new MouseState
		{
			position = position,
			scroll = new Vector2(0f, scroll)
		});
		yield return null;
		yield return null;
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
