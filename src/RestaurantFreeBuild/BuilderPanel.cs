using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RestaurantFreeBuild;

public static class BuilderPanel
{
	private static GameObject Root;

	private static GameObject Panel;

	private static GameObject Content;

	private static GameObject Shade;

	private static GameObject Map;

	private static float Zoom = 1f;

	private static Vector2 Pan = new Vector2(0.5f, 0.5f);

	private static int Width;

	private static int Height;

	private static readonly Stack<LayoutBlueprint> History = new Stack<LayoutBlueprint>();

	private static readonly Stack<LayoutBlueprint> Future = new Stack<LayoutBlueprint>();

	private static Text Status;

	private static Text Counter;

	private static Button Launch;

	private static Button ApplyButton;

	private static Button ResetButton;

	private static Button UndoButton;

	private static Button CostsButton;

	private static Button LauncherButton;

	private static LayoutBlueprint Draft;

	private static LayoutBlueprint Baseline;

	private static UnityEngine.Font Font;

	private static int Frame = -1;

	private static int Mode;

	private static int Revision = -1;

	private static float LastStatus;

	private static float UITestStarted = -1f;

	private static bool Open;

	private static bool Logged;

	private static bool Testing;

	private static bool UITestPassed;

	private static string Notice = "";

	private static readonly Color Navy = new Color(0.1f, 0.08f, 0.2f, 0.98f);

	private static readonly Color Selected = new Color(0.025f, 0.02f, 0.07f, 0.98f);

	private static readonly Color Lime = new Color(0.53f, 0.87f, 0.05f);

	private static readonly Color[] Ink = new Color[6]
	{
		new Color(0.95f, 0.94f, 0.88f),
		new Color(0.3f, 0.82f, 0.95f),
		new Color(1f, 0.77f, 0.27f),
		Lime,
		new Color(0.58f, 0.43f, 0.3f),
		new Color(0.35f, 0.48f, 0.62f)
	};

	private static readonly string[] Modes = new string[6] { "Стена", "Дверь", "Окно выдачи", "Проход", "Пол зала", "Пол кухни" };

	private static readonly string[] Hints = new string[6] { "Закрывает границу между клетками.", "Соединяет комнаты дверью.", "Для передачи блюд. Пройти нельзя.", "Убирает стену между клетками.", "Нажимай на клетки: пол как в зале.", "Нажимай на клетки: кухонная плитка." };

	private static readonly FeatureType[] Types = new FeatureType[4]
	{
		(FeatureType)19001,
		FeatureType.Door,
		FeatureType.Hatch,
		(FeatureType)19002
	};

	private static bool HideLauncher => PlayerPrefs.GetInt("FreeBuild.HideLauncher", 0) == 1;

	public static void Initialize()
	{
		Debug.Log("[FreeBuild] Native UI tick hooks registered");
	}

	public static void Tick()
	{
		if (Frame == Time.frameCount)
		{
			return;
		}
		Frame = Time.frameCount;
		try
		{
			if (!Logged)
			{
				Debug.Log("[FreeBuild] Native UI tick alive");
				Logged = true;
			}
			if (Environment.GetCommandLineArgs().Contains("--freebuild-smoketest"))
			{
				return;
			}
			if (Root == null)
			{
				Build();
			}
			else if (BuiltLanguage != L10n.Language)
			{
				RebuildForLanguage();
			}
			InputBlocker.Ensure();
			if (Environment.GetCommandLineArgs().Contains("--freebuild-ui-test"))
			{
				Testing = true;
				if (UITestStarted < 0f)
				{
					UITestStarted = Time.realtimeSinceStartup;
					SmokeTests.Run();
					RunUITest();
					UITestPassed = true;
				}
				if (Time.realtimeSinceStartup - UITestStarted > 3f)
				{
					if (UITestPassed)
					{
						Debug.Log("[FreeBuild] UI TEST PASSED: native canvas, draft edits, reset and apply states");
					}
					Application.Quit();
				}
				return;
			}
			if (Width != Screen.width || Height != Screen.height)
			{
				Resize();
			}
			if (NetworkRole.Known && !NetworkRole.IsHost && Open)
			{
				Toggle();
			}
			if (Input.GetKeyDown(KeyCode.F8))
			{
				Toggle();
			}
			ConstructionSystem current = ConstructionSystem.Current;
			Launch.gameObject.SetActive(!Open && !HideLauncher && current != null && current.Ready);
			if (Open && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
			{
				if (Input.GetKeyDown(KeyCode.Z))
				{
					UndoDraft(redo: false);
				}
				if (Input.GetKeyDown(KeyCode.Y))
				{
					UndoDraft(redo: true);
				}
			}
			if (Open && !(Time.unscaledTime - LastStatus < 0.2f))
			{
				ConstructionSystem current2 = ConstructionSystem.Current;
				bool flag = current2?.Ready ?? false;
				if (!flag && Draft != null)
				{
					Draft = null;
					Baseline = null;
					Notice = "";
					Draw();
				}
				if (flag && current2.Snapshot != null && (Draft == null || Revision != current2.Revision || !LayoutViews.SameTiles(Baseline, current2.Snapshot)))
				{
					LoadDraft(current2);
				}
				Status.text = ((!NetworkRole.IsHost) ? "Планировку меняет хост. У всех игроков должны быть этот мод одной версии и HarmonyX." : ((!flag) ? "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки." : ((current2.Pending != null) ? "Применяем планировку…" : ((Notice.Length > 0) ? Notice : current2.Status))));
				Status.color = ((flag && current2.Status.StartsWith("Изменения не применены") && Notice.Length == 0) ? Ink[2] : Color.white);
				Status.text = L10n.Translate(Status.text);
				RefreshButtons();
				LastStatus = Time.unscaledTime;
			}
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] UI error: " + ex);
		}
	}

	private static void Build()
	{
		BuiltLanguage = L10n.Language;
		UnityEngine.Font[] source = Resources.FindObjectsOfTypeAll<UnityEngine.Font>();
		Font = source.FirstOrDefault((UnityEngine.Font f) => f.name.IndexOf("Alphakind", StringComparison.OrdinalIgnoreCase) >= 0 && f.HasCharacter('С'));
		if (Font == null)
		{
			Font = source.FirstOrDefault((UnityEngine.Font f) => f.HasCharacter('С'));
		}
		if (L10n.IsChinese)
		{
			Font = ChineseFont(source) ?? Font;
		}
		if (Font == null)
		{
			Font = Resources.GetBuiltinResource<UnityEngine.Font>("Arial.ttf");
		}
		Root = new GameObject("FreeBuild Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		UnityEngine.Object.DontDestroyOnLoad(Root);
		Canvas component = Root.GetComponent<Canvas>();
		component.renderMode = RenderMode.ScreenSpaceOverlay;
		component.sortingOrder = 30000;
		CanvasScaler component2 = Root.GetComponent<CanvasScaler>();
		component2.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		component2.referenceResolution = new Vector2(1280f, 720f);
		component2.matchWidthOrHeight = 0.5f;
		if (EventSystem.current == null)
		{
			GameObject gameObject = new GameObject("FreeBuild Events", typeof(EventSystem), typeof(StandaloneInputModule));
			gameObject.GetComponent<EventSystem>().sendNavigationEvents = false;
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
		}
		Launch = Button(Root.transform, "Стройка [F8]", new Rect(12f, 12f, 200f, 36f), Toggle, Navy);
		RectTransform component3 = Launch.GetComponent<RectTransform>();
		Vector2 anchorMin = (component3.anchorMax = new Vector2(1f, 0f));
		component3.anchorMin = anchorMin;
		component3.pivot = new Vector2(1f, 0f);
		component3.anchoredPosition = new Vector2(-12f, 12f);
		Launch.gameObject.SetActive(value: false);
		Shade = Box(Root.transform, new Rect(0f, 0f, 1280f, 720f), new Color(0f, 0f, 0f, 0.5f), "Backdrop");
		RectTransform component4 = Shade.GetComponent<RectTransform>();
		component4.anchorMin = Vector2.zero;
		component4.anchorMax = Vector2.one;
		Vector2 offsetMin = (component4.offsetMax = Vector2.zero);
		component4.offsetMin = offsetMin;
		Panel = Box(Shade.transform, new Rect(0f, 0f, 1040f, 660f), Navy, "Construction panel");
		RectTransform component5 = Panel.GetComponent<RectTransform>();
		Vector2 anchorMin2 = (component5.anchorMax = new Vector2(0.5f, 0.5f));
		component5.anchorMin = anchorMin2;
		component5.pivot = new Vector2(0.5f, 0.5f);
		component5.anchoredPosition = Vector2.zero;
		Label(Panel.transform, "Перестройка ресторана", new Rect(24f, 12f, 760f, 42f), 30, TextAnchor.MiddleLeft);
		Label(Panel.transform, L10n.T("Хост · между рабочими днями", "Host · between working days"), new Rect(24f, 54f, 460f, 30f), 17, TextAnchor.MiddleLeft);
		CostsButton = Button(Panel.transform, "Costs", new Rect(490f, 54f, 255f, 32f), delegate
		{
			ConstructionSystem current = ConstructionSystem.Current;
			if (NetworkRole.IsHost && (current == null || current.Pending == null))
			{
				ConstructionCosts.Toggle();
				Notice = (ConstructionCosts.Enabled ? L10n.T("Монеты списываются при применении. Возврат планировки тоже платный; демонтаж без возврата монет.", "Coins are charged on Apply. Undo also costs coins; removing walls gives no refund.") : L10n.T("Бесплатная стройка включена.", "Free building enabled."));
				Draw();
				LastStatus = -100f;
			}
		}, Selected);
		LauncherButton = Button(Panel.transform, "F8", new Rect(757f, 54f, 259f, 32f), delegate
		{
			PlayerPrefs.SetInt("FreeBuild.HideLauncher", (!HideLauncher) ? 1 : 0);
			PlayerPrefs.Save();
			RefreshButtons();
		}, Selected);
		Button(Panel.transform, "×", new Rect(974f, 16f, 42f, 40f), Toggle, Selected);
		Box(Panel.transform, new Rect(24f, 93f, 992f, 2f), new Color(0.42f, 0.39f, 0.52f), "Divider");
		Content = Box(Panel.transform, new Rect(0f, 106f, 1040f, 418f), Color.clear, "Editor");
		Content.GetComponent<Image>().raycastTarget = false;
		Counter = Label(Panel.transform, "", new Rect(24f, 524f, 992f, 27f), 17, TextAnchor.MiddleLeft);
		ApplyButton = Button(Panel.transform, "Применить", new Rect(24f, 559f, 300f, 45f), Submit, Lime);
		ResetButton = Button(Panel.transform, "Сбросить набросок", new Rect(340f, 559f, 330f, 45f), Reset, Navy);
		UndoButton = Button(Panel.transform, "Вернуть планировку", new Rect(686f, 559f, 330f, 45f), delegate
		{
			ConstructionSystem current = ConstructionSystem.Current;
			if (current != null && current.Ready && current.CanUndo && current.Pending == null)
			{
				current.UndoLast();
				Notice = "";
				RefreshButtons();
			}
		}, Selected);
		Status = Label(Panel.transform, "", new Rect(24f, 611f, 992f, 39f), 16, TextAnchor.MiddleLeft);
		Box(Panel.transform, new Rect(0f, 657f, 1040f, 3f), Lime, "Vanilla highlight");
		Shade.SetActive(value: false);
		Resize();
		Debug.Log("[FreeBuild] Native canvas created; font=" + Font.name);
	}

	private static void KeepColour(Button b)
	{
		ColorBlock colors = b.colors;
		colors.disabledColor = Color.white;
		b.colors = colors;
	}

	private static void Remember()
	{
		History.Push(new LayoutBlueprint(Draft));
		Future.Clear();
	}

	private static void UndoDraft(bool redo)
	{
		if (Draft == null)
		{
			return;
		}
		ConstructionSystem current = ConstructionSystem.Current;
		if (Testing || (current != null && current.Ready && current.Pending == null))
		{
			Stack<LayoutBlueprint> stack = (redo ? Future : History);
			Stack<LayoutBlueprint> stack2 = (redo ? History : Future);
			if (stack.Count != 0)
			{
				stack2.Push(new LayoutBlueprint(Draft));
				Draft = stack.Pop();
				Notice = "Набросок изменён. Нажми «Применить».";
				Draw();
				LastStatus = -100f;
			}
		}
	}

	private static void Resize()
	{
		Width = Screen.width;
		Height = Screen.height;
		CanvasScaler component = Root.GetComponent<CanvasScaler>();
		float num = (float)Width / (float)Math.Max(1, Height);
		component.referenceResolution = ((num < 1.58f) ? new Vector2(1120f, 1120f / num) : new Vector2(1280f, Math.Max(720f, 1280f / num)));
	}

	private static UnityEngine.Font OSChineseFont;

	private static UnityEngine.Font ChineseFont(UnityEngine.Font[] source)
	{
		UnityEngine.Font font = source.FirstOrDefault((UnityEngine.Font f) => f != null && !f.dynamic && f.HasCharacter('厨') && f.HasCharacter('С'));
		if (font != null)
		{
			return font;
		}
		if (OSChineseFont == null)
		{
			try
			{
				OSChineseFont = UnityEngine.Font.CreateDynamicFontFromOSFont(new string[6] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC", "Arial Unicode MS" }, 16);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FreeBuild] Chinese font unavailable: " + ex.Message);
			}
		}
		return OSChineseFont;
	}

	private static int BuiltLanguage = -1;

	/// <summary>Rebuilds the panel in the game's current language, keeping the draft and open state.</summary>
	private static void RebuildForLanguage()
	{
		ReleaseSelection();
		bool open = Open;
		foreach (Transform item in Root.transform)
		{
			item.gameObject.SetActive(value: false);
			UnityEngine.Object.Destroy(item.gameObject);
		}
		UnityEngine.Object.Destroy(Root);
		Root = null;
		Build();
		Open = open;
		Shade.SetActive(open);
		if (open)
		{
			Draw();
		}
		LastStatus = -100f;
	}

	public static bool OwnsSelection(GameObject selected)
	{
		if (Root != null && selected != null)
		{
			return selected.transform.IsChildOf(Root.transform);
		}
		return false;
	}

	private static void ReleaseSelection()
	{
		if (EventSystem.current != null && OwnsSelection(EventSystem.current.currentSelectedGameObject))
		{
			EventSystem.current.SetSelectedGameObject(null);
		}
	}

	public static bool BlocksMouse
	{
		get
		{
			if (Open)
			{
				return true;
			}
			if (Launch != null && Launch.gameObject.activeInHierarchy)
			{
				return RectTransformUtility.RectangleContainsScreenPoint(Launch.GetComponent<RectTransform>(), Input.mousePosition, null);
			}
			return false;
		}
	}

	private static void Toggle()
	{
		if (!Testing && !Open && NetworkRole.Known && !NetworkRole.IsHost)
		{
			return;
		}
		Open = !Open;
		Shade.SetActive(Open);
		if (!Open)
		{
			ReleaseSelection();
		}
		ConstructionSystem current = ConstructionSystem.Current;
		Launch.gameObject.SetActive(!Open && !HideLauncher && current != null && current.Ready);
		if (Open)
		{
			ConstructionSystem current2 = ConstructionSystem.Current;
			Draft = null;
			Baseline = null;
			Notice = "";
			if (current2 != null && current2.Ready && current2.Snapshot != null)
			{
				LoadDraft(current2);
			}
			else
			{
				Draw();
			}
			LastStatus = -100f;
		}
		Debug.Log("[FreeBuild] Panel " + (Open ? "opened" : "closed"));
	}

	private static void LoadDraft(ConstructionSystem s)
	{
		History.Clear();
		Future.Clear();
		Baseline = new LayoutBlueprint(s.Snapshot);
		Draft = new LayoutBlueprint(s.Snapshot);
		Revision = s.Revision;
		Notice = "";
		Draw();
	}

	private static void Reset()
	{
		if (Baseline != null)
		{
			Remember();
			Draft = new LayoutBlueprint(Baseline);
			Notice = "Набросок сброшен. Текущий ресторан без изменений.";
			Draw();
			LastStatus = -100f;
		}
	}

	private static void Submit()
	{
		ConstructionSystem current = ConstructionSystem.Current;
		if (current != null && current.Ready && current.Pending == null && Draft != null)
		{
			try
			{
				Editing.Validate(Draft);
				current.Pending = new LayoutBlueprint(Draft);
				current.PendingPaid = ConstructionCosts.Enabled;
				Notice = "";
			}
			catch (Exception ex)
			{
				Notice = ex.Message;
			}
			RefreshButtons();
			LastStatus = -100f;
		}
	}

	private static int Changes()
	{
		if (Draft == null || Baseline == null)
		{
			return 0;
		}
		int num = 0;
		foreach (KeyValuePair<LayoutPosition, Room> item in Draft.Tiles.Where((KeyValuePair<LayoutPosition, Room> t) => Editing.Interior(t.Value)))
		{
			LayoutPosition[] array = new LayoutPosition[2]
			{
				new LayoutPosition(1, 0),
				new LayoutPosition(0, 1)
			};
			foreach (LayoutPosition layoutPosition in array)
			{
				LayoutPosition layoutPosition2 = item.Key + layoutPosition;
				if (Draft.Tiles.ContainsKey(layoutPosition2) && Editing.Interior(Draft[layoutPosition2]) && EdgeType(Draft, item.Key, layoutPosition2) != EdgeType(Baseline, item.Key, layoutPosition2))
				{
					num++;
				}
			}
		}
		foreach (KeyValuePair<LayoutPosition, Room> item2 in Draft.Tiles.Where((KeyValuePair<LayoutPosition, Room> t) => Editing.Interior(t.Value)))
		{
			if (Floors.Get(Draft, item2.Key) != Floors.Get(Baseline, item2.Key))
			{
				num++;
			}
		}
		return num;
	}

	private static FeatureType EdgeType(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		Feature feature = Editing.Find(bp, a, b);
		if (feature != null)
		{
			return feature.Type;
		}
		if (bp[a].ID != bp[b].ID)
		{
			return (FeatureType)19001;
		}
		return (FeatureType)19002;
	}

	private static void RefreshButtons()
	{
		ConstructionSystem current = ConstructionSystem.Current;
		int num = Changes();
		bool flag = Testing || (current != null && current.Ready && current.Pending == null);
		int num2 = (ConstructionCosts.Enabled ? ConstructionCosts.Quote(Baseline, Draft) : 0);
		int? num3 = current?.Balance;
		bool flag2 = num2 == 0 || (num3.HasValue && num3.Value >= num2);
		int num4 = current?.UndoCost ?? 0;
		ApplyButton.interactable = flag && num > 0 && (Testing || flag2);
		ResetButton.interactable = flag && num > 0;
		UndoButton.interactable = flag && current != null && current.CanUndo && (num4 == 0 || (num3.HasValue && num3.Value >= num4));
		UndoButton.GetComponentInChildren<Text>().text = L10n.Translate("Вернуть планировку") + ((ConstructionCosts.Enabled && current != null && current.CanUndo) ? (" (" + num4 + ")") : "");
		CostsButton.interactable = Testing || (NetworkRole.IsHost && (current == null || current.Pending == null));
		CostsButton.GetComponentInChildren<Text>().text = (ConstructionCosts.Enabled ? L10n.T("Стоимость: ВКЛ", "Costs: ON") : L10n.T("Стоимость: ВЫКЛ", "Costs: OFF"));
		LauncherButton.GetComponentInChildren<Text>().text = (HideLauncher ? L10n.T("Кнопка F8: скрыта", "F8 button: hidden") : L10n.T("Кнопка F8: видна", "F8 button: visible"));
		Counter.text = ((Draft == null) ? "Ожидаем ресторан…" : ((num == 0) ? "Текущая планировка · пока нет изменений" : ("Изменений: " + num + " · набросок ещё не применён")));
		Counter.text = L10n.Translate(Counter.text);
		if (Draft != null)
		{
			Text counter = Counter;
			counter.text = counter.text + L10n.T(" · Комнат: ", " · Rooms: ") + (from r in RoomPartition.Preview(Draft).Tiles.Values.Where(Editing.Interior)
				select r.ID).Distinct().Count();
		}
		if (Draft != null && ConstructionCosts.Enabled)
		{
			Text counter2 = Counter;
			object text = counter2.text;
			counter2.text = string.Concat(text, L10n.T(" · Цена: ", " · Cost: "), num2, L10n.T(" · Баланс: ", " · Balance: "), num3.HasValue ? num3.Value.ToString() : "—");
			if (!flag2)
			{
				Counter.text += L10n.T(" · Недостаточно монет", " · Not enough coins");
			}
		}
	}

	private static void Draw()
	{
		ScrollRect componentInChildren = Content.GetComponentInChildren<ScrollRect>();
		if (componentInChildren != null && componentInChildren.content != null && Zoom > 1f)
		{
			Pan = componentInChildren.normalizedPosition;
		}
		foreach (Transform item in Content.transform)
		{
			item.gameObject.SetActive(value: false);
			UnityEngine.Object.Destroy(item.gameObject);
		}
		Label(Content.transform, "Инструменты", new Rect(24f, 0f, 212f, 30f), 21, TextAnchor.MiddleLeft);
		Button(Content.transform, "−", new Rect(768f, 0f, 42f, 32f), delegate
		{
			Zoom = Mathf.Max(0.65f, Zoom - 0.25f);
			Draw();
		}, Navy);
		Button(Content.transform, L10n.T("Вписать", "Fit"), new Rect(816f, 0f, 144f, 32f), delegate
		{
			Zoom = 1f;
			Pan = new Vector2(0.5f, 0.5f);
			Draw();
		}, Navy);
		Button(Content.transform, "+", new Rect(966f, 0f, 42f, 32f), delegate
		{
			Zoom = Mathf.Min(3f, Zoom + 0.25f);
			Draw();
		}, Navy);
		for (int num = 0; num < Modes.Length; num++)
		{
			int index = num;
			string text = L10n.Translate(Modes[num]);
			if (ConstructionCosts.Enabled)
			{
				object obj = text;
				text = string.Concat(obj, " (", (num >= 4) ? 2 : ConstructionCosts.Price(Types[num]), ")");
			}
			Button button = Button(Content.transform, text, new Rect(24f, 38 + num * 43, 212f, 38f), delegate
			{
				Mode = index;
				Draw();
			}, (Mode == num) ? Selected : Navy);
			button.gameObject.name = "Tool " + num;
			button.interactable = Draft != null;
			Box(button.transform, new Rect(0f, 0f, 5f, 38f), Ink[num], "Tool colour").GetComponent<Image>().raycastTarget = false;
			if (Mode == num)
			{
				Box(button.transform, new Rect(5f, 35f, 207f, 3f), Lime, "Selection").GetComponent<Image>().raycastTarget = false;
			}
		}
		Label(Content.transform, Hints[Mode], new Rect(24f, 305f, 212f, 35f), 16, TextAnchor.UpperLeft);
		Button button2 = Button(Content.transform, L10n.T("Отмена", "Undo"), new Rect(24f, 343f, 100f, 30f), delegate
		{
			UndoDraft(redo: false);
		}, Navy);
		button2.interactable = History.Count > 0;
		Button button3 = Button(Content.transform, L10n.T("Повтор", "Redo"), new Rect(132f, 343f, 104f, 30f), delegate
		{
			UndoDraft(redo: true);
		}, Navy);
		button3.interactable = Future.Count > 0;
		Label(Content.transform, L10n.T("К — кухня · З — зал · П — прочие\nНомер — комната · ВХОД — вход", "K — kitchen · D — dining · R — other\nNumber — room · ENTRY — entrance"), new Rect(24f, 382f, 220f, 34f), 14, TextAnchor.UpperLeft);
		GameObject gameObject = Box(Content.transform, new Rect(260f, 38f, 756f, 378f), Selected, "Floorplan");
		gameObject.AddComponent<RectMask2D>();
		ScrollRect scrollRect = gameObject.AddComponent<ScrollRect>();
		scrollRect.viewport = gameObject.GetComponent<RectTransform>();
		scrollRect.movementType = ScrollRect.MovementType.Clamped;
		scrollRect.scrollSensitivity = 32f;
		scrollRect.inertia = false;
		if (Draft == null)
		{
			Label(Content.transform, "Здесь появится схема\nтвоего ресторана", new Rect(280f, 125f, 716f, 120f), 26);
			RefreshButtons();
			return;
		}
		List<LayoutPosition> list = (from t in Draft.Tiles
			where Editing.Interior(t.Value)
			select t.Key).ToList();
		if (list.Count == 0)
		{
			RefreshButtons();
			return;
		}
		LayoutBlueprint rooms = RoomPartition.Preview(Draft);
		Dictionary<int, int> dictionary = (from p in list
			orderby p.x, p.y
			select rooms[p].ID).Distinct().Select((int id, int num15) => new
		{
			ID = id,
			Number = num15 + 1
		}).ToDictionary(r => r.ID, r => r.Number);
		int num2 = list.Min((LayoutPosition t) => t.x);
		int num3 = list.Max((LayoutPosition t) => t.x);
		int num4 = list.Min((LayoutPosition t) => t.y);
		int num5 = list.Max((LayoutPosition t) => t.y);
		float num6 = Math.Min(56f, Math.Min(676f / (float)(num3 - num2 + 1), 298f / (float)(num5 - num4 + 1))) * Zoom;
		float num7 = Math.Max(756f, num6 * (float)(num3 - num2 + 1) + 80f);
		float num8 = Math.Max(378f, num6 * (float)(num5 - num4 + 1) + 80f);
		Map = Box(gameObject.transform, new Rect(0f, 0f, num7, num8), Color.clear, "Map");
		Map.GetComponent<Image>().raycastTarget = false;
		scrollRect.content = Map.GetComponent<RectTransform>();
		scrollRect.normalizedPosition = Pan;
		float num9 = (num7 - num6 * (float)(num3 - num2 + 1)) / 2f;
		float num10 = (num8 - num6 * (float)(num5 - num4 + 1)) / 2f;
		foreach (LayoutPosition item2 in list)
		{
			float num11 = num9 + (float)(item2.x - num2) * num6;
			float num12 = num10 + (float)(num5 - item2.y) * num6;
			Color colour = ((Floors.Get(Draft, item2) == RoomType.Kitchen) ? new Color(0.35f, 0.48f, 0.62f) : new Color(0.58f, 0.43f, 0.3f));
			LayoutPosition position = item2;
			Button button4 = Button(Map.transform, "", new Rect(num11 + 3f, num12 + 3f, num6 - 6f, num6 - 6f), delegate
			{
				ConstructionSystem current3 = ConstructionSystem.Current;
				if (Mode >= 4 && (Testing || (current3 != null && current3.Ready && current3.Pending == null)) && Floors.Get(Draft, position) != (RoomType)((Mode == 4) ? 2 : 3))
				{
					Remember();
					Floors.Set(Draft, position, (Mode == 4) ? RoomType.Dining : RoomType.Kitchen);
					Notice = "Пол в наброске изменён. Нажми «Применить».";
					Draw();
					LastStatus = -100f;
				}
			}, colour);
			button4.name = "Tile " + item2.x + "," + item2.y;
			button4.interactable = Mode >= 4;
			KeepColour(button4);
			if (num6 >= 24f)
			{
				Label(Map.transform, ((rooms[item2].Type == RoomType.Kitchen) ? L10n.T("К", "K") : ((rooms[item2].Type == RoomType.Dining) ? L10n.T("З", "D") : L10n.T("П", "R"))) + dictionary[rooms[item2].ID], new Rect(num11 + 4f, num12 + 3f, num6 - 8f, num6 - 6f), 14);
			}
		}
		foreach (LayoutPosition item3 in list)
		{
			float num13 = num9 + (float)(item3.x - num2) * num6;
			float num14 = num10 + (float)(num5 - item3.y) * num6;
			Edge(item3, item3 + new LayoutPosition(1, 0), new Rect(num13 + num6 - 6f, num14 + 5f, 12f, num6 - 10f));
			Edge(item3, item3 + new LayoutPosition(0, 1), new Rect(num13 + 5f, num14 - 6f, num6 - 10f, 12f));
			Border(item3, item3 + new LayoutPosition(-1, 0), new Rect(num13 - 2f, num14, 4f, num6));
			Border(item3, item3 + new LayoutPosition(1, 0), new Rect(num13 + num6 - 2f, num14, 4f, num6));
			Border(item3, item3 + new LayoutPosition(0, 1), new Rect(num13, num14 - 2f, num6, 4f));
			Border(item3, item3 + new LayoutPosition(0, -1), new Rect(num13, num14 + num6 - 2f, num6, 4f));
		}
		RefreshButtons();
	}

	private static void Border(LayoutPosition a, LayoutPosition b, Rect rect)
	{
		if (!Draft.Tiles.ContainsKey(b) || !Editing.Interior(Draft[b]))
		{
			Feature feature = Editing.Find(Draft, a, b);
			bool flag = feature != null && feature.Type == FeatureType.FrontDoor;
			Box(Map.transform, rect, flag ? Ink[1] : Ink[0], "Exterior wall").GetComponent<Image>().raycastTarget = false;
			if (flag)
			{
				Label(Map.transform, L10n.Translate("ВХОД"), new Rect(rect.x - 24f, rect.y - 18f, 58f, 18f), 12);
			}
		}
	}

	private static void Edge(LayoutPosition a, LayoutPosition b, Rect rect)
	{
		if (!Draft.Tiles.ContainsKey(b) || !Editing.Interior(Draft[b]))
		{
			return;
		}
		FeatureType featureType = EdgeType(Draft, a, b);
		Color color = featureType switch
		{
			(FeatureType)19002 => new Color(0.18f, 0.24f, 0.19f), 
			FeatureType.Hatch => Ink[2], 
			(FeatureType)19001 => Ink[0], 
			_ => Ink[1], 
		};
		Button button = Button(Map.transform, "", rect, delegate
		{
			ConstructionSystem current = ConstructionSystem.Current;
			if (Mode < 4 && (Testing || (current != null && current.Ready && current.Pending == null)) && EdgeType(Draft, a, b) != Types[Mode])
			{
				Remember();
				Editing.Set(Draft, a, b, Types[Mode]);
				Notice = "Набросок изменён. Нажми «Применить».";
				Draw();
				LastStatus = -100f;
			}
		}, color);
		button.gameObject.name = "Edge " + a.x + "," + a.y + " " + b.x + "," + b.y;
		button.interactable = Mode < 4;
		KeepColour(button);
		if (Baseline != null && featureType != EdgeType(Baseline, a, b))
		{
			Box(button.transform, new Rect(0f, 0f, rect.width, rect.height), (featureType == (FeatureType)19002) ? Lime : color, "Edited edge").GetComponent<Image>().raycastTarget = false;
		}
	}

	private static void RunUITest()
	{
		RectTransform component = Launch.GetComponent<RectTransform>();
		if (component.anchorMin != new Vector2(1f, 0f) || component.anchoredPosition != new Vector2(-12f, 12f))
		{
			throw new Exception("Launcher overlaps the top HUD");
		}
		bool hideLauncher = HideLauncher;
		LauncherButton.onClick.Invoke();
		if (HideLauncher == hideLauncher)
		{
			throw new Exception("Launcher visibility setting failed");
		}
		LauncherButton.onClick.Invoke();
		Open = true;
		Shade.SetActive(value: true);
		Launch.gameObject.SetActive(value: false);
		Draft = new LayoutBlueprint();
		for (int i = 0; i < 8; i++)
		{
			for (int j = 0; j < 5; j++)
			{
				Draft[new LayoutPosition(i, j)] = new Room((i < 3) ? 1 : 2, (i < 3) ? RoomType.Kitchen : RoomType.Dining);
			}
		}
		Draft[new LayoutPosition(8, 0)] = new Room(3, RoomType.FrontEntrance);
		Draft.Features.Add(new Feature(new LayoutPosition(7, 0), new LayoutPosition(8, 0), FeatureType.FrontDoor));
		Draft.Features.Add(new Feature(new LayoutPosition(2, 2), new LayoutPosition(3, 2), FeatureType.Door));
		Baseline = new LayoutBlueprint(Draft);
		Draw();
		if (ApplyButton.interactable)
		{
			throw new Exception("Apply should be disabled before edits");
		}
		Content.GetComponentsInChildren<Button>().First((Button button) => button.name == "Tool 1").onClick.Invoke();
		Content.GetComponentsInChildren<Button>().First((Button button) => button.name == "Edge 0,0 1,0").onClick.Invoke();
		if (Changes() != 1 || !ApplyButton.interactable)
		{
			throw new Exception("Edge click did not enable Apply");
		}
		Editing.Validate(Draft);
		ResetButton.onClick.Invoke();
		Content.GetComponentsInChildren<Button>().First((Button button) => button.name == "Tool 4").onClick.Invoke();
		Content.GetComponentsInChildren<Button>().First((Button button) => button.name == "Tile 0,0").onClick.Invoke();
		if (Changes() != 1 || Floors.Get(Draft, new LayoutPosition(0, 0)) != RoomType.Dining || Draft[new LayoutPosition(0, 0)].Type != RoomType.Kitchen)
		{
			throw new Exception("Floor paint changed room logic or did not enable Apply");
		}
		TestGeometry(Draft);
		ResetButton.onClick.Invoke();
		if (Changes() != 0 || ApplyButton.interactable)
		{
			throw new Exception("Reset did not restore baseline");
		}
		LayoutBlueprint b = new LayoutBlueprint(Draft);
		RebuildForLanguage();
		if (!LayoutNetwork.SamePlan(Draft, b))
		{
			throw new Exception("Language rebuild lost draft");
		}
		if (ApplyButton.GetComponentInChildren<Text>().text != L10n.Translate("Применить"))
		{
			throw new Exception("Apply label not localized");
		}
		Mode = 0;
		Zoom = 3f;
		Draw();
		ScrollRect componentInChildren = Content.GetComponentInChildren<ScrollRect>();
		if (componentInChildren == null || componentInChildren.content.rect.width < componentInChildren.viewport.rect.width)
		{
			throw new Exception("Zoom viewport invalid");
		}
		bool enabled = ConstructionCosts.Enabled;
		try
		{
			if (!enabled)
			{
				ConstructionCosts.Toggle();
			}
			Mode = 1;
			Draw();
			Content.GetComponentsInChildren<Button>().First((Button button) => button.name == "Edge 0,0 1,0").onClick.Invoke();
			if (ConstructionCosts.Quote(Baseline, Draft) != 20 || !Counter.text.Contains("20"))
			{
				throw new Exception("Paid draft preview failed");
			}
			ResetButton.onClick.Invoke();
			if (ConstructionCosts.Quote(Baseline, Draft) != 0)
			{
				throw new Exception("Reset retains construction cost");
			}
		}
		finally
		{
			if (ConstructionCosts.Enabled != enabled)
			{
				ConstructionCosts.Toggle();
			}
		}
		Zoom = 1f;
		Draw();
		Status.text = L10n.T("Проверка интерфейса пройдена.", "UI checks passed.");
		Debug.Log("[FreeBuild] LAUNCHER AND COST UI TEST PASSED: bottom-right anchor, hide setting, paid preview, draft reset");
		EventSystem current = EventSystem.current;
		GameObject currentSelectedGameObject = current.currentSelectedGameObject;
		current.SetSelectedGameObject(Launch.gameObject);
		StandaloneInputModule component2 = current.GetComponent<StandaloneInputModule>();
		bool __result = true;
		if (component2 != null && DoNotSubmitBuilderFromGamepad.Prefix(component2, ref __result))
		{
			throw new Exception("Gamepad submit was allowed to activate builder UI");
		}
		current.SetSelectedGameObject(null);
		__result = true;
		if (component2 != null && !DoNotSubmitBuilderFromGamepad.Prefix(component2, ref __result))
		{
			throw new Exception("Unrelated game input was blocked");
		}
		bool isHost = NetworkRole.IsHost;
		bool known = NetworkRole.Known;
		NetworkRole.Known = true;
		NetworkRole.IsHost = false;
		Testing = false;
		Open = false;
		Shade.SetActive(value: false);
		Toggle();
		if (Open || Shade.activeSelf)
		{
			throw new Exception("Guest opened a blocking builder overlay");
		}
		Testing = true;
		NetworkRole.IsHost = isHost;
		NetworkRole.Known = known;
		current.SetSelectedGameObject(currentSelectedGameObject);
		Debug.Log("[FreeBuild] INPUT TEST PASSED: builder submit blocked, unrelated submit preserved, guest overlay prevented");
		Debug.Log("[FreeBuild] LOCALIZATION TEST PASSED: language switch preserves draft, translated labels, zoom viewport");
		RunMultiRoomUITest();
	}

	private static void RunMultiRoomUITest()
	{
		Draft = RoomTests.Fixture();
		Baseline = new LayoutBlueprint(Draft);
		History.Clear();
		Future.Clear();
		Mode = 0;
		Zoom = 1f;
		Draw();
		int num = Draft.Tiles.Count((KeyValuePair<LayoutPosition, Room> t) => Editing.Interior(t.Value));
		if (Map.GetComponentsInChildren<Button>().Count((Button b) => b.name.StartsWith("Tile ")) != num || num != 24 || !Counter.text.Contains("6"))
		{
			throw new Exception("Additional rooms missing from editor");
		}
		if ((from t in Map.GetComponentsInChildren<Text>()
			select t.text into t
			where Regex.IsMatch(t, "^[KDRКЗП厨厅其]\\d+$")
			select t).Distinct().Count() != 6)
		{
			throw new Exception("Room labels do not distinguish all six rooms");
		}
		Mode = 1;
		Draw();
		Content.GetComponentsInChildren<Button>().First((Button b) => b.name == "Edge 2,2 3,2").onClick.Invoke();
		if (Changes() != 1 || ConstructionCosts.Quote(Baseline, Draft) != 20)
		{
			throw new Exception("Side-room wall edit not counted or priced");
		}
		Mode = 5;
		Draw();
		Content.GetComponentsInChildren<Button>().First((Button b) => b.name == "Tile 0,2").onClick.Invoke();
		if (Changes() != 2 || ConstructionCosts.Quote(Baseline, Draft) != 22)
		{
			throw new Exception("Side-room floor edit not counted or priced");
		}
		UndoDraft(redo: false);
		if (Changes() != 1)
		{
			throw new Exception("Side-room draft undo failed");
		}
		UndoDraft(redo: true);
		if (Changes() != 2)
		{
			throw new Exception("Side-room draft redo failed");
		}
		Editing.Validate(Draft);
		TestGeometry(Draft);
		ResetButton.onClick.Invoke();
		if (Changes() != 0 || !LayoutNetwork.SamePlan(Draft, Baseline))
		{
			throw new Exception("Side-room reset failed");
		}
		Debug.Log("[FreeBuild] MULTIROOM UI TEST PASSED: six rooms, all 24 tiles, unique labels, side-room edges/floors, costs, undo/redo/reset, geometry and network");
	}

	private static void TestGeometry(LayoutBlueprint bp)
	{
		LayoutPrefabSet layoutPrefabSet = (from v in Resources.FindObjectsOfTypeAll<LayoutView>()
			select AccessTools.Field(typeof(LayoutView), "Prefabs").GetValue(v) as LayoutPrefabSet).FirstOrDefault((LayoutPrefabSet p) => (UnityEngine.Object)(object)p != null);
		if ((UnityEngine.Object)(object)layoutPrefabSet == null)
		{
			throw new Exception("Test requires loaded vanilla layout prefabs");
		}
		GameObject gameObject = new GameObject("FreeBuild isolated geometry test");
		gameObject.transform.position = new Vector3(500f, 0f, 500f);
		LayoutView layoutView = gameObject.AddComponent<LayoutView>();
		GameObject geometry = null;
		try
		{
			layoutView.Builder = new LayoutBuilder(new LayoutBlueprint(bp), layoutPrefabSet, gameObject.transform);
			layoutView.Builder.Build();
			layoutView.IsInitialised = true;
			LayoutBlueprint layoutBlueprint = new LayoutBlueprint(bp);
			Editing.Set(layoutBlueprint, new LayoutPosition(0, 1), new LayoutPosition(1, 1), (FeatureType)19001);
			GameObject furniture = new GameObject("Counter entity");
			furniture.AddComponent<GenericObjectView>();
			furniture.transform.SetParent(layoutView.transform, worldPositionStays: false);
			furniture.transform.localPosition = new Vector3(2f, 0f, 2f);
			GameObject gameObject2 = new GameObject("Held item entity");
			gameObject2.AddComponent<GenericObjectView>();
			gameObject2.transform.SetParent(furniture.transform, worldPositionStays: false);
			Transform parent = layoutView.transform.Cast<Transform>().First((Transform t) => t != furniture.transform);
			GameObject gameObject3 = new GameObject("Table under geometry");
			gameObject3.AddComponent<GenericObjectView>();
			gameObject3.transform.SetParent(parent, worldPositionStays: false);
			gameObject3.transform.position = new Vector3(503f, 0f, 502f);
			Vector3 position = gameObject3.transform.position;
			GameObject gameObject4 = new GameObject("Unrelated runtime child");
			gameObject4.transform.SetParent(layoutView.transform, worldPositionStays: false);
			LayoutMaterialSet materials = layoutView.Builder.Materials;
			MultiplayerTests.Run(bp, layoutPrefabSet);
			LayoutGeometry.Rebuild(layoutBlueprint, layoutView, ref geometry);
			if (layoutView.Builder.Materials != materials || geometry == null || geometry.transform.childCount == 0 || LayoutViews.Find(layoutBlueprint, new LayoutView[1] { layoutView }) != layoutView)
			{
				throw new Exception("Geometry replacement failed");
			}
			if (!furniture.activeInHierarchy || !gameObject2.activeInHierarchy || gameObject2.transform.parent != furniture.transform || !gameObject3.activeInHierarchy || gameObject3.transform.parent != layoutView.transform || gameObject3.transform.position != position || !gameObject4.activeInHierarchy)
			{
				throw new Exception("Geometry replacement disabled or detached runtime furniture/items");
			}
			gameObject3.transform.SetParent(geometry.transform, worldPositionStays: true);
			LayoutBlueprint bp2 = new LayoutBlueprint(bp);
			GameObject gameObject5 = geometry;
			LayoutGeometry.Rebuild(bp2, layoutView, ref geometry);
			if (gameObject5.activeSelf || geometry == gameObject5 || layoutView.Builder.Materials != materials)
			{
				throw new Exception("Second geometry replacement failed");
			}
			if (!gameObject3.activeInHierarchy || gameObject3.transform.parent != layoutView.transform || !furniture.activeInHierarchy || gameObject2.transform.parent != furniture.transform)
			{
				throw new Exception("Repeated replacement lost runtime furniture");
			}
			Debug.Log("[FreeBuild] FURNITURE TEST PASSED: direct and nested entity views survive replacement; held-item hierarchy preserved");
			Debug.Log("[FreeBuild] GEOMETRY TEST PASSED: vanilla prefabs, wall rebuild, repeated replacement, materials retained");
		}
		finally
		{
			gameObject.SetActive(value: false);
			UnityEngine.Object.Destroy(gameObject);
		}
	}

	private static GameObject Box(Transform parent, Rect rect, Color colour, string name)
	{
		GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Image));
		gameObject.transform.SetParent(parent, worldPositionStays: false);
		RectTransform component = gameObject.GetComponent<RectTransform>();
		Vector2 anchorMin = (component.anchorMax = new Vector2(0f, 1f));
		component.anchorMin = anchorMin;
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(rect.x, 0f - rect.y);
		component.sizeDelta = new Vector2(rect.width, rect.height);
		gameObject.GetComponent<Image>().color = colour;
		return gameObject;
	}

	private static Text Label(Transform parent, string text, Rect rect, int size, TextAnchor alignment = TextAnchor.MiddleCenter)
	{
		GameObject gameObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
		gameObject.transform.SetParent(parent, worldPositionStays: false);
		RectTransform component = gameObject.GetComponent<RectTransform>();
		Vector2 anchorMin = (component.anchorMax = new Vector2(0f, 1f));
		component.anchorMin = anchorMin;
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(rect.x, 0f - rect.y);
		component.sizeDelta = new Vector2(rect.width, rect.height);
		Text component2 = gameObject.GetComponent<Text>();
		component2.font = Font;
		component2.text = L10n.Translate(text);
		component2.resizeTextForBestFit = true;
		component2.resizeTextMinSize = Math.Max(10, size - 6);
		component2.resizeTextMaxSize = size;
		component2.color = Color.white;
		component2.fontSize = size;
		component2.fontStyle = FontStyle.Bold;
		component2.raycastTarget = false;
		component2.alignment = alignment;
		component2.horizontalOverflow = HorizontalWrapMode.Wrap;
		component2.verticalOverflow = VerticalWrapMode.Truncate;
		Outline outline = gameObject.AddComponent<Outline>();
		outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
		outline.effectDistance = new Vector2(1.2f, -1.2f);
		return component2;
	}

	private static Button Button(Transform parent, string text, Rect rect, UnityAction action, Color colour)
	{
		GameObject gameObject = Box(parent, rect, colour, (text.Length > 0) ? text : "Edge");
		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = gameObject.GetComponent<Image>();
		ColorBlock colors = button.colors;
		colors.normalColor = Color.white;
		colors.highlightedColor = new Color(0.9f, 1f, 0.8f);
		colors.pressedColor = new Color(0.7f, 0.9f, 0.5f);
		colors.disabledColor = new Color(0.38f, 0.38f, 0.38f, 0.7f);
		colors.fadeDuration = 0.08f;
		button.colors = colors;
		button.onClick.AddListener(action);
		Navigation navigation = button.navigation;
		navigation.mode = Navigation.Mode.None;
		button.navigation = navigation;
		if (text.Length > 0)
		{
			Text text2 = Label(gameObject.transform, text, new Rect(12f, 0f, rect.width - 24f, rect.height), 19);
			if (colour == Lime)
			{
				text2.color = Selected;
				text2.GetComponent<Outline>().enabled = false;
			}
		}
		return button;
	}
}
