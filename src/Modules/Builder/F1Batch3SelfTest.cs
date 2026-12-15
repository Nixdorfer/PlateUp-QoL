using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlateUpQoL.Builder.Collision;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PlateUpQoL.Builder;

/// <summary>
/// Batch 3 WP01 (Core foundation) in-game checks, run inside <c>--qol-f1-selftest</c>:
/// <list type="bullet">
/// <item>title: the new "facility" tab (设施设置) with conveyors / tables / Edge Riders (边缘骑手) / conveyor sushi (回转寿司) sections,
/// clicked in the sidebar; each facility section heads with its module switch; clicking that switch closes the module's QolGate at once
/// and the System › Modules row follows (hot, decision 7); every batch 3 module gate follows F1; a "key=value" requirement greys a
/// row and a click on the parent's ▶ un-greys it (screenshots of both);</item>
/// <item>restaurant: the Core net channel (moved from Builder): entity + view exist, a Builder op still answers over it, a module-gated
/// handler refuses while its module is off and answers when on, a push reaches a subscriber, the MessagePack carrier round trip.</item>
/// </list>
/// </summary>
internal static class F1Batch3SelfTest
{
	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("b3core." + name, ok, detail);

	private static SettingsSheet Sheet => QolUiHost.Settings;

	private const string TestMode = "sushi.selftest.mode";

	private const string TestChild = "sushi.selftest.fastOnly";

	private static bool _registered;

	internal static IEnumerator Title()
	{
		SelfTest.Line("PHASE batch 3 core (facility tab, module switches, key=value requirement)");
		SettingsSheet sheet = Sheet;
		if (sheet == null)
		{
			Check("sheet", false, "no settings sheet");
			yield break;
		}
		if (!sheet.IsOpen)
		{
			sheet.Open();
			yield return null;
		}
		Canvas canvas = sheet.WindowCanvas;
		// ---------------------------------------------------------------- facility tab in the sidebar
		List<string> tabs = sheet.TabIds.ToList();
		Check("tabs.facility-third", tabs.SequenceEqual(new[] { "system", "gameplay", "facility", "character", "build", "cards" }), string.Join(",", tabs));
		sheet.Select("system/modules");
		yield return null;
		yield return Click(sheet.SideButtons.TryGetValue("facility", out Button head) ? head : null, "tab-facility");
		Check("tab-facility.opens-conveyors", sheet.SelectedPage == "facility/conveyors", sheet.SelectedPage);
		// Lower bound: the facility sections of design §J / §K.4 (a later WP may add more).
		string[] facility = { "facility/conveyors", "facility/tables", "facility/takeout", "facility/sushi", "facility/buffet", "facility/dishes" };
		List<string> shown = facility.Where(p => sheet.SideButtons.TryGetValue(p, out Button b) && b.gameObject.activeInHierarchy).ToList();
		Check("tab-facility.contract-sections-listed", shown.Count == facility.Length, string.Join(",", shown));
		Dictionary<string, string> labels = facility.ToDictionary(p => p, p => sheet.SideButtons.TryGetValue(p, out Button b) ? b.GetComponentInChildren<Text>()?.text : null);
		Check("tab-facility.labels-in-game-language", facility.All(p => labels[p] == QolText.T("page." + p)) && labels["facility/takeout"] == QolText.T("page.facility/takeout") && labels["facility/sushi"] == QolText.T("page.facility/sushi"),
			string.Join(" | ", labels.Select(kv => kv.Key + "=" + kv.Value)) + " (lang " + QolText.Current + ")");
		Check("tab-facility.zh-names", QolText.T("page.facility/takeout", QolLang.ZhHans) == "边缘骑手" && QolText.T("page.facility/sushi", QolLang.ZhHans) == "回转寿司" && QolText.T("page.facility", QolLang.ZhHans) == "设施设置");
		yield return Click(sheet.SideButtons.TryGetValue("facility/takeout", out Button takeoutButton) ? takeoutButton : null, "section-takeout");
		Check("section-takeout.selected-with-switch", sheet.SelectedPage == "facility/takeout" && sheet.VisibleKeys.FirstOrDefault() == "general.module.takeout", sheet.SelectedPage + ": " + string.Join(",", sheet.VisibleKeys));
		if (canvas != null)
		{
			HotkeySelfTest.Render(canvas, Path.Combine(SelfTest.Folder, "b3-f1-facility-takeout.png"));
		}

		// ---------------------------------------------------------------- same page in Simplified Chinese (QoL texts only; the game language is untouched)
		Func<QolLang> provider = QolText.LangProvider;
		try
		{
			QolText.LangProvider = () => QolLang.ZhHans;
			sheet.Rebuild();
			yield return null;
			sheet.Select("facility/takeout");
			yield return null;
			Dictionary<string, string> zh = facility.ToDictionary(p => p, p => sheet.SideButtons.TryGetValue(p, out Button b) ? b.GetComponentInChildren<Text>()?.text : null);
			string tabText = sheet.SideButtons.TryGetValue("facility", out Button zhHead) ? zhHead.GetComponentInChildren<Text>()?.text : null;
			Check("zh.sidebar-shows-edge-riders-and-sushi", tabText == "设施设置" && zh["facility/takeout"] == "边缘骑手" && zh["facility/sushi"] == "回转寿司" && zh["facility/conveyors"] == "传送带" && zh["facility/tables"] == "餐桌" && zh["facility/buffet"] == "自助餐" && zh["facility/dishes"] == "洗碗",
				"tab=" + tabText + " | " + string.Join(" | ", zh.Select(kv => kv.Key + "=" + kv.Value)));
			Check("zh.rebuilt-sheet-keeps-order", sheet.IsOpen && sheet.WindowCanvas != null && sheet.WindowCanvas.sortingOrder > 0, "order=" + (sheet.WindowCanvas != null ? sheet.WindowCanvas.sortingOrder : -1));
			if (sheet.WindowCanvas != null)
			{
				HotkeySelfTest.Render(sheet.WindowCanvas, Path.Combine(SelfTest.Folder, "b3-f1-facility-takeout-zh.png"));
			}
			yield return Click(sheet.SideButtons.TryGetValue("facility/sushi", out Button zhSushi) ? zhSushi : null, "zh.section-sushi-after-rebuild");
			Check("zh.section-sushi-selected", sheet.SelectedPage == "facility/sushi", sheet.SelectedPage);
		}
		finally
		{
			QolText.LangProvider = provider;
		}
		sheet.Rebuild();
		yield return null;
		canvas = sheet.WindowCanvas;

		// ---------------------------------------------------------------- module switch in the facility section = hot gate
		foreach (string module in new[] { ModuleIds.Extras, ModuleIds.Tables, ModuleIds.Conveyors, ModuleIds.Takeout, ModuleIds.Sushi, ModuleIds.Buffet, ModuleIds.Dishes })
		{
			QolCoreSelfTest.Gate(module, (n, ok, d) => Check(n, ok, d));
		}
		sheet.Select("facility/sushi");
		yield return null;
		Button toggle = RowControl("general.module.sushi", "Toggle");
		bool before = QolGate.Sushi && GeneralSettings.Sushi.Value;
		yield return Click(toggle, "sushi-switch-off");
		yield return null;
		bool off = !QolGate.Sushi && !GeneralSettings.Sushi.Value && !QolGate.IsOpen(ModuleIds.Sushi);
		string offText = toggle != null ? toggle.GetComponentInChildren<Text>()?.text : null;
		if (canvas != null)
		{
			HotkeySelfTest.Render(canvas, Path.Combine(SelfTest.Folder, "b3-f1-sushi-switch-off.png"));
		}
		sheet.Select("system/modules");
		yield return null;
		// Eleven module rows: the sushi switch is below the visible part of the list. Scroll it in like a player would.
		yield return Reveal("general.module.sushi");
		Button systemToggle = RowControl("general.module.sushi", "Toggle");
		string systemText = systemToggle != null ? systemToggle.GetComponentInChildren<Text>()?.text : null;
		Check("sushi-switch.click-closes-gate-at-once", before && off && offText == QolText.T("ui.off") && systemText == QolText.T("ui.off"), "before=" + before + " off=" + off + " facility row=" + offText + " modules row=" + systemText);
		yield return Click(systemToggle, "sushi-switch-on");
		yield return null;
		Check("sushi-switch.system-row-reopens", QolGate.Sushi && GeneralSettings.Sushi.Value, "gate=" + QolGate.Sushi);

		// ---------------------------------------------------------------- key=value requirement greys / un-greys a real row
		RegisterTestSettings();
		sheet.Rebuild();
		yield return null;
		if (!sheet.IsOpen)
		{
			sheet.Open();
			yield return null;
		}
		canvas = sheet.WindowCanvas;
		sheet.Select("facility/sushi");
		yield return null;
		List<string> facilityKeys = sheet.VisibleKeys.ToList();
		// The module switch first, the two test rows somewhere on the page; every other row is a real sushi.* setting (WP14 added sushi/belt + sushi/price).
		Check("requires.rows-on-facility-page", facilityKeys.Count >= 3 && facilityKeys[0] == "general.module.sushi" && facilityKeys.Contains(TestMode) && facilityKeys.Contains(TestChild) && facilityKeys.Skip(1).All(k => k.StartsWith("sushi.", StringComparison.Ordinal)), string.Join(",", facilityKeys));
		Check("requires.rebuilt-sheet-on-top", sheet.WindowCanvas != null && sheet.WindowCanvas.sortingOrder > 0, "order=" + (sheet.WindowCanvas != null ? sheet.WindowCanvas.sortingOrder : -1));
		float greyed = RowAlpha(TestChild);
		Check("requires.child-greyed-while-parent-slow", QolSettings.GetString(TestMode) == "slow" && greyed < 0.5f && !QolSettings.Applies(QolSettings.Find(TestChild)), "alpha=" + greyed);
		if (canvas != null)
		{
			HotkeySelfTest.Render(canvas, Path.Combine(SelfTest.Folder, "b3-f1-requires-greyed.png"));
		}
		yield return Click(RowControl(TestMode, "Next"), "requires-parent-next");
		yield return null;
		yield return null;
		float live = RowAlpha(TestChild);
		Check("requires.child-live-after-parent-fast", QolSettings.GetString(TestMode) == "fast" && live > 0.9f && QolSettings.Applies(QolSettings.Find(TestChild)), "mode=" + QolSettings.GetString(TestMode) + " alpha=" + live);
		if (canvas != null)
		{
			HotkeySelfTest.Render(canvas, Path.Combine(SelfTest.Folder, "b3-f1-requires-live.png"));
		}
		QolSettings.Set(QolSettings.ModuleKeyPrefix + ModuleIds.Sushi, false);
		yield return null;
		yield return null;
		Check("requires.module-off-greys-again", RowAlpha(TestChild) < 0.5f && RowAlpha(TestMode) < 0.5f, "child=" + RowAlpha(TestChild) + " parent=" + RowAlpha(TestMode));
		QolSettings.Set(QolSettings.ModuleKeyPrefix + ModuleIds.Sushi, true);
		QolSettings.Reset(TestMode);
		sheet.Select("system/modules");
		yield return null;
		sheet.Close();
		yield return null;
	}

	/// <summary>A runtime table under "sushi/…" (lands in facility/sushi): Choice parent + child requiring "=fast". Self-test only.</summary>
	private static void RegisterTestSettings()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		Def.Choice(TestMode, "slow", new[] { "slow", "fast" }, "sushi/selftest", SettingScope.Host);
		Def.Float(TestChild, 1.5f, 1f, 3f, 0.25f, "sushi/selftest", SettingScope.Host, requires: TestMode + "=fast");
		QolText.Def("set." + TestMode, "Self-test speed", "自测速度", "Selbsttest Tempo");
		QolText.Def("set." + TestMode + ".slow", "Slow", "低速", "Langsam");
		QolText.Def("set." + TestMode + ".fast", "Fast", "高速", "Schnell");
		QolText.Def("set." + TestChild, "Self-test: only when fast", "自测：仅高速时有效", "Selbsttest: nur schnell");
	}

	private static Transform Row(string key)
	{
		Canvas canvas = Sheet?.WindowCanvas;
		return canvas == null ? null : canvas.GetComponentsInChildren<Transform>(includeInactive: false).FirstOrDefault(t => t.name == "Row." + key);
	}

	private static Button RowControl(string key, string control)
	{
		Transform row = Row(key);
		Transform t = row != null ? row.Find(control) : null;
		return t != null ? t.GetComponent<Button>() : null;
	}

	/// <summary>Scrolls the F1 row list until the row of <paramref name="key"/> is fully inside its viewport.</summary>
	private static IEnumerator Reveal(string key)
	{
		Transform row = Row(key);
		ScrollRect scroll = row != null ? row.GetComponentInParent<ScrollRect>() : null;
		if (row == null || scroll == null)
		{
			yield break;
		}
		for (int i = 0; i <= 10; i++)
		{
			Canvas.ForceUpdateCanvases();
			RectTransform viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
			Vector3[] v = new Vector3[4];
			Vector3[] r = new Vector3[4];
			viewport.GetWorldCorners(v);
			((RectTransform)row).GetWorldCorners(r);
			if (r[0].y >= v[0].y - 0.5f && r[1].y <= v[1].y + 0.5f)
			{
				yield break;
			}
			scroll.verticalNormalizedPosition = 1f - i / 10f;
			yield return null;
		}
	}

	private static float RowAlpha(string key)
	{
		Transform row = Row(key);
		CanvasGroup g = row != null ? row.GetComponent<CanvasGroup>() : null;
		return g != null ? g.alpha : -1f;
	}

	// ---------------------------------------------------------------- restaurant: the Core net channel

	internal static IEnumerator Net()
	{
		SelfTest.Line("PHASE batch 3 core net channel (QolNet in Core)");
		Check("net.authority-and-view", QolNet.IsAuthority && QolNetHost.Current != null && QolNetView.Current != null && QolNet.Connected,
			"authority=" + QolNet.IsAuthority + " host=" + (QolNetHost.Current != null) + " view=" + (QolNetView.Current != null));
		Check("net.builder-wrapper-is-core", NetChannel.IsAuthority == QolNet.IsAuthority && NetChannel.LocalSender == QolNet.LocalSender && QolNet.HandlerModule(CollisionSync.GetOp) == ModuleIds.Builder, "module=" + QolNet.HandlerModule(CollisionSync.GetOp));
		NetMessage builderReply = null;
		NetChannel.Send(CollisionSync.GetOp, "", m => builderReply = m);
		yield return Until(() => builderReply != null, 3f);
		Check("net.builder-op-answers-over-core", builderReply != null && builderReply.Ok, builderReply == null ? "no reply" : builderReply.Error);
		int runs = 0;
		QolNet.RegisterHandler(ModuleIds.Sushi, "selftest.sushiPing", r =>
		{
			runs++;
			r.Reply(true, "pong:" + r.Payload);
		});
		List<string> heard = new List<string>();
		QolNet.Subscribe(ModuleIds.Sushi, "selftest.sushiPush", heard.Add);
		try
		{
			QolSettings.Set(QolSettings.ModuleKeyPrefix + ModuleIds.Sushi, false);
			QolNetMessage offReply = null;
			QolNet.Send("selftest.sushiPing", "a", m => offReply = m);
			yield return Until(() => offReply != null, 3f);
			QolNet.Push("selftest.sushiPush", "while-off");
			Check("net.module-off-refuses", offReply != null && !offReply.Ok && offReply.Error == QolNet.ModuleOffError && runs == 0 && heard.Count == 0, offReply == null ? "no reply" : offReply.Error + " runs=" + runs);
			QolSettings.Set(QolSettings.ModuleKeyPrefix + ModuleIds.Sushi, true);
			QolNetMessage onReply = null;
			QolNet.Send("selftest.sushiPing", "b", m => onReply = m);
			yield return Until(() => onReply != null, 3f);
			QolNet.Push("selftest.sushiPush", "while-on");
			Check("net.module-on-answers-and-hears", onReply != null && onReply.Ok && onReply.Payload == "pong:b" && runs == 1 && heard.SequenceEqual(new[] { "while-on" }), onReply == null ? "no reply" : onReply.Payload + " heard=" + string.Join(",", heard));
		}
		finally
		{
			QolSettings.Set(QolSettings.ModuleKeyPrefix + ModuleIds.Sushi, true);
			QolNet.UnregisterHandler("selftest.sushiPing");
			QolNet.Unsubscribe("selftest.sushiPush", heard.Add);
		}
		bool carrier = true;
		string carrierError = "";
		try
		{
			QolNetTransport.RunCarrierTests();
		}
		catch (Exception ex)
		{
			carrier = false;
			carrierError = ex.Message;
		}
		Check("net.carrier-messagepack-roundtrip", carrier, carrierError);
		string[] reservedTopics = { "ping.open", "conv.set", "orders.hud", "takeout.state", "sushi.track", "sushi.phase", "sushi.carriers", "sushi.apply", "ys.prices", "buffet.plates" };
		Check("net.reserved-topics", reservedTopics.All(t => QolNetTopics.Reserved.Any(r => r.Topic == t)) && QolNetTopics.Reserved.All(t => QolNetTopics.IsWellFormed(t.Topic)), string.Join(",", QolNetTopics.Reserved.Select(r => r.Topic)));
	}

	private static IEnumerator Until(Func<bool> done, float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			bool ok;
			try
			{
				ok = done();
			}
			catch
			{
				ok = false;
			}
			if (ok)
			{
				yield break;
			}
			yield return null;
		}
	}

	/// <summary>Same real-pointer click as F1LayoutSelfTest: EventSystem raycast at the button centre must hit it, then down/up/click.</summary>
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
}
