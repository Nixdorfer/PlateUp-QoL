using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Desks.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace PlateUpQoL.Builder;

/// <summary>
/// <c>--qol-hotkeys-selftest --qol-windows-selftest</c> (inside the hotkeys run, kitchen at night): the F-key windows (F1 settings, F5 desks, F6 picker, F7 cards, F8 editor)
/// driven by REAL key presses (InputSystem QueueStateEvent) in the restaurant at night: each key opens its window and closes it
/// again (also with the window's search field focused); one window at a time (A open, B pressed -> only B); other open paths
/// (menu entry / settings button) close the open window too; a blocker (the night shop) lets no F-key window open; F6: a
/// search is typed, a category is clicked through the UI's own raycast + click handler -> search cleared, category shown.
/// Core APIs are reached by reflection so the same file also runs against an older build (repro: missing = FAIL / SKIP).
/// </summary>
internal static class WindowsSelfTest
{
	public const string Argument = "--qol-windows-selftest";

	private sealed class Win
	{
		public string Name;

		public Key Key;

		public Func<bool> IsOpen;

		public Func<InputField> Field;
	}

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("windows." + name, ok, detail);

	private static SettingsSheet Sheet => QolUiHost.Settings;

	private static readonly List<Win> Wins = new List<Win>
	{
		new Win { Name = "f1", Key = Key.F1, IsOpen = () => Sheet != null && Sheet.IsOpen, Field = () => FieldOf(Sheet, "_search") },
		new Win { Name = "f5", Key = Key.F5, IsOpen = () => DeskWindow.IsOpen },
		new Win { Name = "f6", Key = Key.F6, IsOpen = () => Picker.ApplianceGUI.IsOpen, Field = () => FieldOf(Picker.ApplianceGUI.Instance, "_search") },
		new Win { Name = "f7", Key = Key.F7, IsOpen = () => Cards.CardsModal.IsOpen, Field = () => FieldOf(typeof(Cards.CardsModal).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null), "_search") },
		new Win { Name = "f8", Key = Key.F8, IsOpen = () => EditMode.IsActive }
	};

	/// <summary>Run by HotkeySelfTest in the restaurant at night when <see cref="Argument"/> is given too.</summary>
	internal static IEnumerator Run()
	{
		SelfTest.Line("PHASE windows (real InputSystem key presses; one F-key window at a time)");
		SelfTest.Line("INFO kitchen-night: scene=" + GameInfo.CurrentScene + " night shop open=" + Picker.FreeBuy.FreeBuyWindow.IsOpen + " exclusive registry=" + (Exclusive != null));
		yield return NightShopIfOpen();
		yield return CloseAll();
		// 1. Each key opens its window, the same key closes it.
		foreach (Win w in Wins)
		{
			yield return Press(w.Key);
			Check(w.Name + ".key-opens", Safe(w.IsOpen) && OpenNames().Count == 1, Describe());
			yield return Press(w.Key);
			Check(w.Name + ".key-closes", !Safe(w.IsOpen) && OpenNames().Count == 0, Describe());
			yield return CloseAll();
		}
		// 2. The same with the window's own search field focused (and text typed into it).
		foreach (Win w in Wins.Where(x => x.Field != null))
		{
			yield return Press(w.Key);
			bool opened = Safe(w.IsOpen);
			InputField field = SafeField(w);
			if (field != null)
			{
				field.text = "ab";
				field.ActivateInputField();
				EventSystem.current?.SetSelectedGameObject(field.gameObject);
				yield return null;
				yield return null;
			}
			SelfTest.Line("INFO " + w.Name + " field=" + (field != null) + " selected=" + (EventSystem.current?.currentSelectedGameObject == field?.gameObject) + " focused=" + (field != null && field.isFocused) + " QolKeys.TextFieldFocused=" + QolKeys.TextFieldFocused());
			Check(w.Name + ".field-focused-setup", opened && field != null && EventSystem.current?.currentSelectedGameObject == field.gameObject && field.isFocused && QolKeys.TextFieldFocused(), Describe());
			yield return Press(w.Key);
			Check(w.Name + ".key-closes-with-field-focused", !Safe(w.IsOpen) && OpenNames().Count == 0, Describe());
			if (field != null)
			{
				field.text = "";
			}
			yield return CloseAll();
		}
		// 3. A open, B pressed: A closes, B opens, never two.
		foreach (Win a in Wins)
		{
			foreach (Win b in Wins.Where(x => x != a))
			{
				yield return Press(a.Key);
				bool aOpen = Safe(a.IsOpen);
				yield return Press(b.Key);
				List<string> open = OpenNames();
				Check("switch." + a.Name + "-to-" + b.Name, aOpen && !Safe(a.IsOpen) && Safe(b.IsOpen) && open.Count == 1, "a opened=" + aOpen + " " + Describe());
				yield return Press(b.Key);
				Check("switch." + a.Name + "-to-" + b.Name + ".b-closes", OpenNames().Count == 0, Describe());
				yield return CloseAll();
			}
		}
		// 4. Switching while A's search field has focus.
		foreach ((string an, string bn) in new[] { ("f6", "f7"), ("f1", "f5"), ("f7", "f8"), ("f6", "f1") })
		{
			Win a = Wins.First(x => x.Name == an);
			Win b = Wins.First(x => x.Name == bn);
			yield return Press(a.Key);
			InputField field = SafeField(a);
			if (field != null)
			{
				field.ActivateInputField();
				EventSystem.current?.SetSelectedGameObject(field.gameObject);
				yield return null;
				yield return null;
			}
			yield return Press(b.Key);
			Check("switch-focused." + an + "-to-" + bn, !Safe(a.IsOpen) && Safe(b.IsOpen) && OpenNames().Count == 1, "field=" + (field != null) + " " + Describe());
			yield return CloseAll();
		}
		// 5. Opened another way (the Cards launcher menu / F1 "open window" button call CardsModal.Open; Settings.Open).
		yield return Press(Key.F6);
		bool f6 = Picker.ApplianceGUI.IsOpen;
		Cards.CardsModal.Open(null);
		yield return Wait(0.3f);
		Check("other-path.cards-open-closes-picker", f6 && Cards.CardsModal.IsOpen && !Picker.ApplianceGUI.IsOpen && OpenNames().Count == 1, Describe());
		yield return CloseAll();
		yield return Press(Key.F5);
		bool f5 = DeskWindow.IsOpen;
		Sheet?.Open();
		yield return Wait(0.3f);
		Check("other-path.settings-open-closes-desks", f5 && Sheet != null && Sheet.IsOpen && !DeskWindow.IsOpen && OpenNames().Count == 1, Describe());
		Check("other-path.cursor-visible", Cursor.visible && Cursor.lockState == CursorLockMode.None, "visible=" + Cursor.visible + " lock=" + Cursor.lockState);
		yield return CloseAll();
		// 6. Blocker (the night shop's mechanism, with a test blocker): it closes the open window, no F-key opens one over it.
		yield return Blocker();
		// 7. F6: search typed, a dimmed category clicked -> search cleared, category open.
		yield return SidebarClick();
		yield return CloseAll();
	}

	private static Type Exclusive => Type.GetType("PlateUpQoL.Core.UI.QolExclusiveWindows, PlateUpQoL") ?? typeof(QolUiHost).Assembly.GetType("PlateUpQoL.Core.UI.QolExclusiveWindows");

	private static IEnumerator Blocker()
	{
		Type ex = Exclusive;
		if (ex == null)
		{
			Check("blocker.registry", false, "no QolExclusiveWindows in this build");
			yield break;
		}
		MethodInfo isBlocker = ex.GetMethod("IsBlocker");
		Check("blocker.night-shop-registered", isBlocker != null && (bool)isBlocker.Invoke(null, new object[] { "nightShop" }));
		bool flag = false;
		Func<bool> probe = () => flag;
		ex.GetMethod("RegisterBlocker").Invoke(null, new object[] { "selftest", probe });
		try
		{
			yield return Press(Key.F5);
			bool f5 = DeskWindow.IsOpen;
			flag = true;
			yield return Wait(0.3f);
			Check("blocker.closes-open-window", f5 && OpenNames().Count == 0, Describe());
			foreach (Win w in Wins)
			{
				yield return Press(w.Key);
				Check("blocker.no-open-" + w.Name, OpenNames().Count == 0, Describe() + " last=" + ex.GetProperty("LastAction")?.GetValue(null));
			}
		}
		finally
		{
			flag = false;
			ex.GetMethod("UnregisterBlocker").Invoke(null, new object[] { "selftest" });
		}
		yield return Press(Key.F6);
		Check("blocker.gone-f6-opens", Picker.ApplianceGUI.IsOpen, Describe());
		yield return CloseAll();
	}

	/// <summary>The real night shop is open (a loaded night): F-keys open nothing over it. Then it is closed for the rest of the test.</summary>
	private static IEnumerator NightShopIfOpen()
	{
		if (!Picker.FreeBuy.FreeBuyWindow.IsOpen)
		{
			SelfTest.Line("INFO night shop not open on this night (first night): its blocking is checked with a test blocker");
			yield break;
		}
		foreach (Win w in Wins)
		{
			yield return Press(w.Key);
			Check("night-shop.no-open-" + w.Name, OpenNames().Count == 0 && Picker.FreeBuy.FreeBuyWindow.IsOpen, Describe());
		}
		try
		{
			typeof(Picker.FreeBuy.FreeBuyWindow).GetMethod("Close", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(Picker.FreeBuy.FreeBuyWindow.Instance, null);
		}
		catch (Exception e)
		{
			SelfTest.Line("WARN closing the night shop: " + e.Message);
		}
		yield return Wait(0.5f);
	}

	private static IEnumerator SidebarClick()
	{
		yield return Press(Key.F6);
		Picker.ApplianceGUI gui = Picker.ApplianceGUI.Instance;
		InputField search = FieldOf(gui, "_search");
		Check("sidebar.setup", gui != null && Picker.ApplianceGUI.IsOpen && search != null, Describe());
		if (gui == null || search == null || !Picker.ApplianceGUI.IsOpen)
		{
			yield break;
		}
		search.text = "a";
		yield return null;
		yield return null;
		Picker.ApplianceGUI.SideItem all = gui.Sidebar.FirstOrDefault(s => s.Key == Picker.PickerCategories.All);
		List<Picker.ApplianceGUI.SideItem> candidates = gui.Sidebar.Where(s => s.Key != Picker.PickerCategories.All && s.Key != Picker.PickerCategories.Favourites && s.Key != Picker.PickerCategories.StartLoadout && s.Count > 0 && s.Button.gameObject.activeInHierarchy).ToList();
		SelfTest.Line("INFO sidebar while searching: " + string.Join(", ", gui.Sidebar.Select(s => s.Key + "(" + s.Count + ") interactable=" + s.Button.interactable + " active=" + s.Button.gameObject.activeInHierarchy)));
		Picker.ApplianceGUI.SideItem item = candidates.Skip(1).FirstOrDefault() ?? candidates.FirstOrDefault();
		Check("sidebar.searching-selects-all", (string)Field(gui, "_selected") == Picker.PickerCategories.All, "selected=" + Field(gui, "_selected"));
		if (item == null)
		{
			Check("sidebar.candidate", false, "no category with entries");
			yield break;
		}
		Check("sidebar.dimmed-while-searching", item.Text.color != Color.white && all != null && all.Text.color == Color.white, "item color=" + item.Text.color);
		Check("sidebar.clickable-while-searching", item.Button.IsInteractable(), "interactable=" + item.Button.interactable);
		GameObject target = Click(item.Button);
		yield return null;
		yield return null;
		Check("sidebar.click-hits-button", target == item.Button.gameObject, "raycast target=" + (target == null ? "none" : target.name));
		int visible = (int)(Field(gui, "_visibleCount") ?? -1);
		Check("sidebar.click-clears-search", search.text == "", "search='" + search.text + "'");
		Check("sidebar.click-opens-category", (string)Field(gui, "_selected") == item.Key && visible == item.Count, "selected=" + Field(gui, "_selected") + " want " + item.Key + ", visible " + visible + " want " + item.Count);
		// "All" keeps the search (searches run in All).
		search.text = "a";
		yield return null;
		int searched = (int)(Field(gui, "_visibleCount") ?? -1);
		if (all != null)
		{
			Click(all.Button);
			yield return null;
			Check("sidebar.all-keeps-search", search.text == "a" && (string)Field(gui, "_selected") == Picker.PickerCategories.All && (int)(Field(gui, "_visibleCount") ?? -1) == searched, "search='" + search.text + "' selected=" + Field(gui, "_selected"));
		}
		search.text = "";
	}

	/// <summary>A left click the way the StandaloneInputModule delivers it: raycast at the button's centre, click handler of the hit.</summary>
	private static GameObject Click(Button button)
	{
		EventSystem es = EventSystem.current;
		RectTransform rt = (RectTransform)button.transform;
		Vector3[] corners = new Vector3[4];
		rt.GetWorldCorners(corners);
		Vector2 centre = (corners[0] + corners[2]) / 2f;
		PointerEventData data = new PointerEventData(es) { position = centre, button = PointerEventData.InputButton.Left };
		List<RaycastResult> hits = new List<RaycastResult>();
		es?.RaycastAll(data, hits);
		GameObject hit = hits.Count > 0 ? hits[0].gameObject : null;
		GameObject handler = hit == null ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
		SelfTest.Line("INFO click at " + centre + " hit=" + (hit == null ? "none" : hit.name) + " handler=" + (handler == null ? "none" : handler.name));
		if (handler == null)
		{
			return null;
		}
		data.pointerCurrentRaycast = hits[0];
		data.pointerPressRaycast = hits[0];
		data.pointerPress = handler;
		data.rawPointerPress = hit;
		data.eligibleForClick = true;
		data.clickCount = 1;
		ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerDownHandler);
		ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerUpHandler);
		ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerClickHandler);
		return handler;
	}

	private static List<string> OpenNames() => Wins.Where(w => Safe(w.IsOpen)).Select(w => w.Name).ToList();

	private static string Describe() => "open=[" + string.Join(",", OpenNames()) + "] stack=" + QolWindowStack.Count + " last=" + Exclusive?.GetProperty("LastAction")?.GetValue(null);

	private static IEnumerator CloseAll()
	{
		for (int i = 0; i < 2 && OpenNames().Count > 0; i++)
		{
			SelfTest.Line("INFO cleanup closes " + string.Join(",", OpenNames()));
			if (Sheet != null && Sheet.IsOpen)
			{
				Sheet.Close();
			}
			if (DeskWindow.IsOpen)
			{
				DeskWindow.Instance?.GetType().GetMethod("Close", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(DeskWindow.Instance, null);
			}
			if (Picker.ApplianceGUI.IsOpen)
			{
				Picker.ApplianceGUI.Instance?.SetOpen(open: false);
			}
			if (Cards.CardsModal.IsOpen)
			{
				Cards.CardsModal.Close();
			}
			if (EditMode.IsActive)
			{
				EditMode.Exit(null);
			}
			yield return Wait(0.3f);
		}
		yield return Wait(0.2f);
	}

	private static InputField SafeField(Win w)
	{
		try
		{
			return w.Field?.Invoke();
		}
		catch
		{
			return null;
		}
	}

	private static InputField FieldOf(object owner, string name) => Field(owner, name) as InputField;

	private static object Field(object owner, string name)
	{
		if (owner == null)
		{
			return null;
		}
		for (Type t = owner.GetType(); t != null; t = t.BaseType)
		{
			FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			if (f != null)
			{
				return f.GetValue(owner);
			}
		}
		return null;
	}

	/// <summary>Real press: key down for a few frames, all keys up, then 0.6 s (the editor opens a few frames after the old window closed).</summary>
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
		yield return Wait(0.6f);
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
