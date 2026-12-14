using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Core.Settings.Registry;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// F1: the layered settings sheet (merge-plan §3.3 / §3.6). Left: the five tabs (system / gameplay / character /
/// build / cards, <see cref="SettingsLayout"/>) and their sections; top: search
/// (all languages, key included); right: one row per setting = name + two-line info | control (toggle,
/// slider, ◀ choice ▶, key button, action button) | badge (host / shared / per player / set by the host)
/// | reset. Every change applies at once (decision 7). Rows of a switched-off module or parent are dimmed
/// but stay editable. On a client, host settings are read-only unless the host allows client edits.
/// </summary>
public sealed class SettingsSheet : QolWindow
{
	private const float RowHeight = 66f;

	private const float SideWidth = 250f;

	private sealed class RowView
	{
		public SettingDescriptor Setting;

		public SettingAction Action;

		public CanvasGroup Group;

		public Action Refresh;
	}

	private List<SettingsModuleNode> _tree;

	private readonly List<RowView> _rows = new List<RowView>();

	private readonly List<(string page, Image background)> _sideButtons = new List<(string, Image)>();

	private readonly List<(string tab, Text text)> _tabHeads = new List<(string, Text)>();

	private RectTransform _content;

	private ScrollRect _contentScroll;

	private InputField _search;

	private Text _status;

	private string _statusMessage;

	private float _statusUntil;

	private int _seenRevision = -1;

	private int _refreshCountdown;

	private string _armedAction;

	private float _armedUntil;

	private string _lastQuery = "";

	public override string Id => "settings";

	/// <summary>Page shown when the search box is empty.</summary>
	public string SelectedPage { get; private set; } = "system/modules";

	/// <summary>Section ids in sidebar order (self-test).</summary>
	public IEnumerable<string> PageIds => (_tree ?? SettingsTree.Build(QolSettings.All, QolSettings.Actions)).SelectMany(m => m.Pages).Select(p => p.Id);

	/// <summary>Tab ids in sidebar order (self-test).</summary>
	public IEnumerable<string> TabIds => (_tree ?? SettingsTree.Build(QolSettings.All, QolSettings.Actions)).Select(m => m.Id);

	/// <summary>Module "Open" buttons on screen, by module id (self-test).</summary>
	public readonly Dictionary<string, UnityEngine.UI.Button> OpenButtons = new Dictionary<string, UnityEngine.UI.Button>();

	/// <summary>Sidebar section buttons, by section id (self-test).</summary>
	public readonly Dictionary<string, UnityEngine.UI.Button> SideButtons = new Dictionary<string, UnityEngine.UI.Button>();

	/// <summary>The row waiting for a key press, or null.</summary>
	public QolAction? CapturingAction { get; private set; }

	public bool CapturingKey => CapturingAction.HasValue && IsOpen;

	/// <summary>Setting keys of the rows on screen (self-test).</summary>
	public IEnumerable<string> VisibleKeys => _rows.Where(r => r.Setting != null).Select(r => r.Setting.Key);

	public void Select(string pageId)
	{
		SelectedPage = pageId;
		if (_search != null)
		{
			_search.text = "";
		}
		Fill();
	}

	public void SetSearch(string query)
	{
		if (_search != null)
		{
			_search.text = query ?? "";
		}
	}

	protected override void Build()
	{
		_tree = SettingsTree.Build(QolSettings.All, QolSettings.Actions);
		Transform w = Panel;
		QolUi.Place(QolUi.Box(w, "Header", QolUi.Dark), 0f, 0f, Width, 56f);
		Text title = QolUi.Label(w, "Title", 16f, 8f, 270f, 40f, 22, TextAnchor.MiddleLeft);
		title.text = T("ui.title");
		_search = QolUi.MakeSearchField(w, 300f, 8f, 440f, 40f, T("ui.search"));
		_search.onValueChanged.AddListener(_ => Fill());
		QolUi.MakeButton(w, "ResetPage", Width - 260f, 8f, 190f, 40f, QolUi.Button, out Text resetText, 15, ResetPageClicked);
		resetText.text = T("ui.resetPage");
		QolUi.MakeButton(w, "Close", Width - 56f, 8f, 44f, 40f, QolUi.Danger, out Text closeText, 24, Close);
		closeText.text = "×";
		QolUi.Place(QolUi.Box(w, "HeaderLine", QolUi.Accent), 0f, 56f, Width, 3f);

		QolUi.MakeScroll(w, "Sidebar", 12f, 68f, SideWidth, Height - 112f, out RectTransform side).GetComponent<Image>().color = QolUi.Dark;
		QolUi.VerticalList(side, 3f, 4);
		_sideButtons.Clear();
		SideButtons.Clear();
		_tabHeads.Clear();
		foreach (SettingsModuleNode module in _tree)
		{
			// Tab head (系统设置 / 游戏玩法 / 人物设置 / 建造设置 / 卡片设置): opens its first section; only the selected
			// tab's sections are listed under it, so the sidebar never needs scrolling.
			string first = module.Pages.Count > 0 ? module.Pages[0].Id : null;
			GameObject head = QolUi.ListItem(side, "Tab." + module.Id, 36f, QolUi.Dark);
			UnityEngine.UI.Button hb = head.AddComponent<UnityEngine.UI.Button>();
			hb.onClick.AddListener(() =>
			{
				if (first != null && SettingsLayout.TabOf(SelectedPage) != SettingsLayout.TabOf(first))
				{
					Select(first);
				}
			});
			SideButtons[module.Id] = hb;
			Text ht = QolUi.Label(head.transform, "Text", 6f, 0f, SideWidth - 20f, 36f, 18, TextAnchor.MiddleLeft);
			ht.text = T(module.TitleKey);
			_tabHeads.Add((module.Id, ht));
			foreach (SettingsPage page in module.Pages)
			{
				string pageId = page.Id;
				GameObject item = QolUi.ListItem(side, "Page." + pageId, 32f, QolUi.Button);
				UnityEngine.UI.Button b = item.AddComponent<UnityEngine.UI.Button>();
				b.onClick.AddListener(() => Select(pageId));
				SideButtons[pageId] = b;
				Text pt = QolUi.Label(item.transform, "Text", 18f, 0f, SideWidth - 36f, 34f, 15, TextAnchor.MiddleLeft);
				pt.text = T(page.TitleKey);
				_sideButtons.Add((pageId, item.GetComponent<Image>()));
			}
		}

		_contentScroll = QolUi.MakeScroll(w, "Rows", SideWidth + 24f, 68f, Width - SideWidth - 36f, Height - 112f, out _content);
		QolUi.VerticalList(_content, 4f, 6);
		_status = QolUi.Label(w, "Status", 16f, Height - 38f, Width - 32f, 30f, 14, TextAnchor.MiddleLeft);
		_status.color = QolUi.Muted;
		Fill();
	}

	protected override void OnDestroyed()
	{
		_rows.Clear();
		_sideButtons.Clear();
		_tabHeads.Clear();
		SideButtons.Clear();
		OpenButtons.Clear();
		_content = null;
		_search = null;
		_status = null;
		CapturingAction = null;
	}

	protected override void OnShown()
	{
		RefreshRows();
		UpdateStatus();
	}

	protected override void OnHidden()
	{
		CapturingAction = null;
		_armedAction = null;
	}

	public override bool OnEscape()
	{
		if (CapturingAction.HasValue)
		{
			CapturingAction = null;
			RefreshRows();
			return true;
		}
		return false;
	}

	public override void Tick()
	{
		if (!IsOpen || _content == null)
		{
			return;
		}
		if (CapturingAction.HasValue)
		{
			KeyCode code = QolKeys.CaptureKeyDown();
			if (code != KeyCode.None && code != KeyCode.Escape)
			{
				QolAction action = CapturingAction.Value;
				CapturingAction = null;
				BindResult r = QolKeys.Bind(action, code, out QolAction conflict);
				if (r == BindResult.Taken)
				{
					Message(QolText.F("ui.keyTaken", code, T("set." + QolKeyBindings.SettingKey(conflict))));
				}
				else if (r == BindResult.Reserved || r == BindResult.Invalid)
				{
					Message(QolText.F("ui.keyReserved", code));
				}
				RefreshRows();
			}
		}
		if (_armedAction != null && Time.realtimeSinceStartup > _armedUntil)
		{
			_armedAction = null;
			RefreshRows();
		}
		if (QolSettings.Revision != _seenRevision || --_refreshCountdown <= 0)
		{
			RefreshRows();
		}
		UpdateStatus();
	}

	// ---------------------------------------------------------------- content

	private void Fill()
	{
		if (_content == null)
		{
			return;
		}
		foreach (Transform child in _content)
		{
			UnityEngine.Object.Destroy(child.gameObject);
		}
		_rows.Clear();
		OpenButtons.Clear();
		CapturingAction = null;
		string query = _search != null ? _search.text : "";
		_lastQuery = query;
		if (!string.IsNullOrWhiteSpace(query))
		{
			List<SettingDescriptor> hits = SettingsTree.Search(QolSettings.All, query);
			if (hits.Count == 0)
			{
				GameObject empty = QolUi.ListItem(_content, "Empty", 60f, Color.clear);
				QolUi.Label(empty.transform, "Text", 12f, 0f, 600f, 60f, 17, TextAnchor.MiddleLeft).text = T("ui.noResults");
			}
			foreach (SettingDescriptor d in hits)
			{
				AddSettingRow(d, T("page." + SettingsLayout.TabOf(SettingsLayout.SectionOf(d))) + " › " + T("page." + SettingsLayout.SectionOf(d)) + " › ");
			}
		}
		else
		{
			SettingsPage page = _tree.SelectMany(m => m.Pages).FirstOrDefault(p => p.Id == SelectedPage) ?? _tree.SelectMany(m => m.Pages).FirstOrDefault();
			if (page != null)
			{
				SelectedPage = page.Id;
				foreach (object row in Rows(page))
				{
					if (row is SettingDescriptor d)
					{
						AddSettingRow(d, "");
					}
					else
					{
						AddActionRow((SettingAction)row);
					}
				}
			}
		}
		string tab = SettingsLayout.TabOf(SelectedPage);
		foreach ((string pageId, Image bg) in _sideButtons)
		{
			bg.color = pageId == SelectedPage && string.IsNullOrWhiteSpace(query) ? QolUi.Accent * new Color(0.7f, 0.7f, 0.7f, 1f) : QolUi.Button;
			bg.gameObject.SetActive(SettingsLayout.TabOf(pageId) == tab);
		}
		foreach ((string tabId, Text text) in _tabHeads)
		{
			text.color = tabId == tab ? QolUi.Accent : Color.white;
		}
		if (_contentScroll != null)
		{
			_contentScroll.verticalNormalizedPosition = 1f;
		}
		RefreshRows();
	}

	private static IEnumerable<object> Rows(SettingsPage page)
	{
		return page.Rows;
	}

	private void RefreshRows()
	{
		_seenRevision = QolSettings.Revision;
		_refreshCountdown = 15;
		foreach (RowView row in _rows)
		{
			try
			{
				row.Refresh();
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[QoL/Core] F1 row refresh failed: " + ex.Message);
			}
		}
	}

	private (GameObject row, CanvasGroup group, Text info) RowShell(string name, string label, string info)
	{
		GameObject row = QolUi.ListItem(_content, name, RowHeight, QolUi.Row);
		CanvasGroup group = row.AddComponent<CanvasGroup>();
		Text l = QolUi.Label(row.transform, "Label", 12f, 4f, 340f, 30f, 18, TextAnchor.MiddleLeft);
		l.text = label;
		Text i = QolUi.Label(row.transform, "Info", 12f, 32f, 340f, 32f, 12, TextAnchor.UpperLeft);
		i.text = info ?? "";
		i.color = QolUi.Muted;
		return (row, group, i);
	}

	private void AddSettingRow(SettingDescriptor d, string prefix)
	{
		string info = QolText.Has(d.InfoKey) ? T(d.InfoKey) : "";
		(GameObject row, CanvasGroup group, Text _) = RowShell("Row." + d.Key, prefix + T(d.LabelKey), info);
		Transform t = row.transform;
		List<Selectable> controls = new List<Selectable>();
		Action refreshControl;
		string windowModule = d.Key.StartsWith(QolSettings.ModuleKeyPrefix, StringComparison.Ordinal) ? d.Key.Substring(QolSettings.ModuleKeyPrefix.Length) : null;
		bool openButton = d.Type == SettingType.Bool && QolModuleWindows.Has(windowModule);
		switch (d.Type)
		{
		case SettingType.Bool:
		{
			UnityEngine.UI.Button b = QolUi.MakeButton(t, "Toggle", 360f, 13f, openButton ? 136f : 280f, 40f, QolUi.OffColour, out Text bt, 17, () => Apply(d, !QolSettings.GetBool(d.Key)));
			controls.Add(b);
			if (openButton)
			{
				// Module row: switch + "Open window (F6)" (user 2026-12-14). Not tied to edit rights: anyone may open their own window.
				UnityEngine.UI.Button open = QolUi.MakeButton(t, "Open", 504f, 13f, 136f, 40f, QolUi.Button, out Text ot, 14, () => QolModuleWindows.Open(windowModule));
				OpenButtons[windowModule] = open;
				Action baseRefresh = () =>
				{
					QolAction? a = QolModuleWindows.ActionOf(windowModule);
					ot.text = T("ui.openWindow") + (a.HasValue ? " (" + QolKeys.NameOf(a.Value) + ")" : "");
					open.interactable = QolModuleWindows.CanOpen(windowModule);
				};
				_rows.Add(new RowView
				{
					Refresh = baseRefresh
				});
			}
			Image bg = b.GetComponent<Image>();
			refreshControl = () =>
			{
				bool on = QolSettings.GetBool(d.Key);
				bt.text = T(on ? "ui.on" : "ui.off");
				bg.color = on ? QolUi.OnColour : QolUi.OffColour;
			};
			break;
		}
		case SettingType.Choice:
		{
			controls.Add(QolUi.MakeButton(t, "Prev", 360f, 13f, 40f, 40f, QolUi.Button, out Text pt, 18, () => Step(d, -1)));
			pt.text = "◀";
			Text value = QolUi.Label(t, "Value", 404f, 13f, 192f, 40f, 16, TextAnchor.MiddleCenter);
			controls.Add(QolUi.MakeButton(t, "Next", 600f, 13f, 40f, 40f, QolUi.Button, out Text nt, 18, () => Step(d, 1)));
			nt.text = "▶";
			refreshControl = () => value.text = SettingsTree.FormatValue(d, QolSettings.Get(d.Key), QolText.Current);
			break;
		}
		case SettingType.Int:
		case SettingType.Float:
		{
			double step = d.Step > 0 ? d.Step : (d.Type == SettingType.Int ? 1.0 : (d.Max - d.Min) / 100.0);
			int steps = (int)Math.Round((d.Max - d.Min) / step);
			Slider slider = QolUi.MakeSlider(t, 360f, 13f, 176f, 40f, steps);
			Text value = QolUi.Label(t, "Value", 540f, 13f, 100f, 40f, 16, TextAnchor.MiddleCenter);
			bool syncing = false;
			slider.onValueChanged.AddListener(v =>
			{
				if (!syncing)
				{
					Apply(d, d.Min + v * step);
				}
			});
			controls.Add(slider);
			refreshControl = () =>
			{
				syncing = true;
				slider.value = (float)Math.Round((QolSettings.GetDouble(d.Key) - d.Min) / step);
				syncing = false;
				value.text = SettingsTree.FormatValue(d, QolSettings.Get(d.Key), QolText.Current);
			};
			break;
		}
		case SettingType.Key:
		{
			QolKeyBindings.TryParseAction(d.Key, out QolAction action);
			UnityEngine.UI.Button b = QolUi.MakeButton(t, "Key", 360f, 13f, 280f, 40f, QolUi.Button, out Text kt, 17, () =>
			{
				CapturingAction = action;
				RefreshRows();
			});
			controls.Add(b);
			refreshControl = () => kt.text = CapturingAction == action ? T("ui.pressKey") : QolKeys.NameOf(action);
			break;
		}
		default:
			refreshControl = () => { };
			break;
		}
		Text badge = QolUi.Label(t, "Badge", 648f, 13f, 100f, 40f, 13, TextAnchor.MiddleCenter);
		UnityEngine.UI.Button reset = QolUi.MakeButton(t, "Reset", 756f, 13f, 90f, 40f, QolUi.Button, out Text rt, 13, () => QolSettings.Reset(d.Key));
		rt.text = T("ui.reset");
		_rows.Add(new RowView
		{
			Setting = d,
			Group = group,
			Refresh = () =>
			{
				refreshControl();
				bool editable = QolSettings.CanEdit(d.Key);
				foreach (Selectable c in controls)
				{
					c.interactable = editable;
				}
				reset.interactable = editable && !QolSettings.IsDefault(d.Key);
				badge.text = BadgeText(d, editable);
				group.alpha = Applies(d) ? 1f : 0.45f;
			}
		});
	}

	private void AddActionRow(SettingAction a)
	{
		(GameObject row, CanvasGroup group, Text _) = RowShell("Action." + a.Id, T(a.LabelKey), QolText.Has(a.InfoKey) ? T(a.InfoKey) : "");
		UnityEngine.UI.Button b = QolUi.MakeButton(row.transform, "Run", 360f, 13f, 280f, 40f, a.Confirm ? QolUi.Danger : QolUi.Button, out Text bt, 16, () => RunAction(a));
		_rows.Add(new RowView
		{
			Action = a,
			Group = group,
			Refresh = () =>
			{
				b.interactable = a.Run != null;
				bt.text = a.Run == null ? T("ui.notWired") : _armedAction == a.Id ? T("ui.confirm") : T(a.LabelKey);
				group.alpha = QolSettings.ModuleOn(a.Module) ? 1f : 0.45f;
			}
		});
	}

	private static bool Applies(SettingDescriptor d)
	{
		return QolSettings.ModuleOn(d.Module) && (d.Requires == null || QolSettings.GetBool(d.Requires));
	}

	private static string BadgeText(SettingDescriptor d, bool editable)
	{
		if (d.HostControlled && !editable)
		{
			return T("ui.hostDecides");
		}
		return d.Scope switch
		{
			SettingScope.Host => T("ui.badge.host"),
			SettingScope.Shared => T("ui.badge.shared"),
			SettingScope.PerPlayer => T("ui.badge.perPlayer"),
			_ => ""
		};
	}

	// ---------------------------------------------------------------- edits

	private void Apply(SettingDescriptor d, object value)
	{
		SetResult r = QolSettings.Set(d.Key, value);
		if (r == SetResult.ReadOnly)
		{
			Message(T("ui.hostDecides"));
		}
		RefreshRows();
	}

	private void Step(SettingDescriptor d, int delta)
	{
		int i = Array.IndexOf(d.Choices, QolSettings.GetString(d.Key));
		int n = d.Choices.Length;
		Apply(d, d.Choices[((i + delta) % n + n) % n]);
	}

	private void RunAction(SettingAction a)
	{
		if (a.Run == null)
		{
			return;
		}
		if (a.Confirm && _armedAction != a.Id)
		{
			_armedAction = a.Id;
			_armedUntil = Time.realtimeSinceStartup + 3f;
			RefreshRows();
			return;
		}
		_armedAction = null;
		try
		{
			a.Run();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] Action " + a.Id + " failed: " + ex.Message);
			Message(ex.Message);
		}
		RefreshRows();
	}

	private void ResetPageClicked()
	{
		// The rows on screen: the selected section, or the search hits.
		foreach (RowView row in _rows.Where(r => r.Setting != null && QolSettings.CanEdit(r.Setting.Key)).ToList())
		{
			QolSettings.Reset(row.Setting.Key);
		}
		RefreshRows();
	}

	private void Message(string text)
	{
		_statusMessage = text;
		_statusUntil = Time.realtimeSinceStartup + 4f;
		UpdateStatus();
	}

	private void UpdateStatus()
	{
		if (_status == null)
		{
			return;
		}
		_status.text = _statusMessage != null && Time.realtimeSinceStartup < _statusUntil ? _statusMessage : QolText.F("ui.status", QolKeys.NameOf(QolAction.Settings));
	}

	/// <summary>Host refused a client's change (SettingsSync.Rejected).</summary>
	public void ShowRejected(string key, string error)
	{
		if (IsOpen)
		{
			Message(QolText.F("ui.rejected", error));
		}
	}
}
