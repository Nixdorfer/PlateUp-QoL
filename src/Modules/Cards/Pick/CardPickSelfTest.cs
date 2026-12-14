using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PlateUpQoL.Cards.Pick;

/// <summary>
/// In-game self-test of the card choice screen, inert unless the game is started with <c>--qol-cardpick-selftest</c>
/// (<c>--qol-cardpick-selftest-quit</c> quits afterwards, <c>--qol-cardpick-selftest-out=DIR</c> sets the result folder).
/// Title -> HQ -> random restaurant (night), build mode, then it forces the game's own card choice the way a vanilla reroll
/// does (FindBonusUnlocks: SIsShowing + CRequestReroll, card interval 1) and drives it with real InputSystem events:
/// WASD / arrows (camera, crane, consents unchanged), mouse clicks on the grey reroll card (cost = setting, two new cards,
/// not enough money = disabled) and on the left / right cards (the card is added to the run), module off = vanilla.
/// </summary>
internal sealed class CardPickSelfTest : MonoBehaviour
{
	internal const string Argument = "--qol-cardpick-selftest";

	internal const string QuitArgument = "--qol-cardpick-selftest-quit";

	private static readonly string OutDir = ArgValue("--qol-cardpick-selftest-out") ?? "D:/Proj/PlateUp/_test/QoL-cardpick/result";

	private static bool _armed;

	private static bool _finished;

	private static float _nextTick;

	private static CardPickSelfTest _runner;

	private string _resultPath;

	private int _passed;

	private int _failed;

	private World _world;

	private EntityManager _em;

	private int _savedInterval = int.MinValue;

	private int _savedDay = int.MinValue;

	private static readonly FieldInfo FConsent1 = AccessTools.Field(typeof(UnlockSelectPopupView), "Consent1");

	private static readonly FieldInfo FConsent2 = AccessTools.Field(typeof(UnlockSelectPopupView), "Consent2");

	private static readonly FieldInfo FReroll = AccessTools.Field(typeof(UnlockSelectPopupView), "Reroll");

	private static bool HasArgument(string argument)
	{
		try
		{
			return Environment.GetCommandLineArgs().Any((string a) => string.Equals(a, argument, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string ArgValue(string prefix)
	{
		try
		{
			string arg = Environment.GetCommandLineArgs().FirstOrDefault((string a) => a.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase));
			return arg?.Substring(prefix.Length + 1);
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static void StartIfRequested()
	{
		if (_armed || !HasArgument(Argument))
		{
			return;
		}
		_armed = true;
		Application.onBeforeRender += EnsureRunner;
		CardsModule.LogInfo("card pick self-test armed");
	}

	private static void EnsureRunner()
	{
		if (_finished || _runner != null || Time.realtimeSinceStartup < _nextTick)
		{
			return;
		}
		_nextTick = Time.realtimeSinceStartup + 1f;
		if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		GameObject go = new GameObject("QoL card pick self-test");
		UnityEngine.Object.DontDestroyOnLoad(go);
		_runner = go.AddComponent<CardPickSelfTest>();
	}

	// ---------------------------------------------------------------- result file

	private void Log(string line)
	{
		CardsModule.LogInfo("[pick-selftest] " + line);
		try
		{
			File.AppendAllText(_resultPath, line + "\r\n");
		}
		catch (Exception)
		{
		}
	}

	private void Info(string text)
	{
		Log("INFO " + text);
	}

	private void Check(string name, bool ok, string detail = "")
	{
		if (ok)
		{
			_passed++;
		}
		else
		{
			_failed++;
		}
		Log((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : (" - " + detail)));
	}

	private IEnumerator Start()
	{
		Directory.CreateDirectory(OutDir);
		_resultPath = Path.Combine(OutDir, "result.txt");
		File.WriteAllText(_resultPath, "");
		CardsModule.LogInfo("SELFTEST START");
		Log("QoL card pick self-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		OfflineRules();
		yield return StartRun();
		bool gate = QolGate.Cards;
		int cost = CardsSettings.RerollCost.Value;
		IEnumerator run = Run();
		while (true)
		{
			object current;
			try
			{
				if (!run.MoveNext())
				{
					break;
				}
				current = run.Current;
			}
			catch (Exception ex)
			{
				Check("run.exception", false, ex.ToString());
				break;
			}
			yield return current;
		}
		QolGate.Cards = gate;
		CardsSettings.RerollCost.Set(cost);
		Restore();
		Log("SELFTEST DONE pass=" + _passed + " fail=" + _failed);
		_finished = true;
		if (HasArgument(QuitArgument))
		{
			yield return new WaitForSecondsRealtime(2f);
			Application.Quit();
		}
	}

	private void OfflineRules()
	{
		Check("rules.cost-range", CardPickRules.NormaliseCost(3) == 10 && CardPickRules.NormaliseCost(12) == 10 && CardPickRules.NormaliseCost(13) == 15 && CardPickRules.NormaliseCost(99) == 50);
		Check("setting.registered", CardsSettings.RerollCost != null && CardsSettings.RerollCost.D.Default is long def && def == 10 && CardsSettings.RerollCost.D.Min == 10 && CardsSettings.RerollCost.D.Max == 50 && CardsSettings.RerollCost.D.Step == 5, "page " + CardsSettings.RerollCost?.D.Page);
		Check("l10n.title", QolText.T("pick.reroll.title", QolLang.ZhHans) == "重新随机" && QolText.T("pick.reroll.title", QolLang.Ru) != "pick.reroll.title" && QolText.T("pick.reroll.title", QolLang.De) != "pick.reroll.title");
	}

	// ---------------------------------------------------------------- the checks

	private IEnumerator Run()
	{
		float until = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < until && FindWorld() == null)
		{
			yield return null;
		}
		_world = FindWorld();
		Check("setup.restaurant", _world != null, "scene=" + GameInfo.CurrentScene);
		if (_world == null)
		{
			yield break;
		}
		_em = _world.EntityManager;
		QolGate.Cards = true;
		Info("night=" + Has<SIsNightTime>() + " day=" + Day() + " money=" + Money() + " keyboard player=" + KbId());
		yield return EnsureBuildMode();

		// ---- 1. forced card choice
		yield return Force("first");
		CardPickOverlay o = CardPickScreen.Current;
		if (o == null || !o.Shown)
		{
			yield break;
		}
		Dump(o);
		yield return Capture("pick_open");
		Check("layout.middle-card", o.LaidOut && o.MiddleCard != null && o.MiddleCard.Title != null && o.MiddleCard.Title.text == QolText.T("pick.reroll.title"), "title=" + (o.MiddleCard?.Title?.text ?? "-"));
		bool rects = o.TryScreenRect(CardPickOverlay.Left, out Rect l) & o.TryScreenRect(CardPickOverlay.Middle, out Rect m) & o.TryScreenRect(CardPickOverlay.Right, out Rect r);
		Check("layout.rects", rects && l.xMax < m.xMin && m.xMax < r.xMin && l.width > 20f && m.width > 20f, "left=" + l + " middle=" + m + " right=" + r + " screen=" + Screen.width + "x" + Screen.height);
		Check("layout.on-screen", rects && l.xMin >= 0f && r.xMax <= Screen.width && l.yMin >= 0f && l.yMax <= Screen.height, "left=" + l + " right=" + r);

		// ---- 2. WASD / arrows do nothing
		yield return KeysDoNothing(o);

		// ---- 3. control: module off, the camera does pan (proves the check sees movement)
		yield return CameraControl(o);
		o = CardPickScreen.Current;
		if (o == null)
		{
			yield break;
		}

		// ---- 4. paid reroll
		yield return Reroll();
		o = CardPickScreen.Current;
		if (o == null)
		{
			yield break;
		}

		// ---- 5. click the left card
		yield return ClickCard(CardPickOverlay.Left, "left");

		// ---- 6. second choice: click the right card
		yield return Force("second");
		if (CardPickScreen.Current != null)
		{
			yield return ClickCard(CardPickOverlay.Right, "right");
		}

		// ---- 7. module off = vanilla screen
		yield return Vanilla();
	}

	private IEnumerator EnsureBuildMode()
	{
		bool crane = Crane();
		if (!crane)
		{
			yield return Keys(0.15f, Key.Tab);
			float until = Time.realtimeSinceStartup + 5f;
			while (!Crane() && Time.realtimeSinceStartup < until)
			{
				yield return null;
			}
		}
		yield return Wait(1.5f);
		Info("build mode (own mouse crane)=" + Crane() + " (before: " + crane + ")");
	}

	private static bool Crane()
	{
		try
		{
			return global::PlateUpQoL.Builder.Crane.CraneClient.CameraPanActive;
		}
		catch
		{
			return false;
		}
	}

	private IEnumerator Force(string label)
	{
		if (_savedInterval == int.MinValue)
		{
			_savedInterval = CardsModule.PrefManager.Get<int>("CardDayInterval");
		}
		CardsModule.PrefManager.Set("CardDayInterval", 1);
		bool shown = false;
		for (int round = 0; round < 5 && !shown; round++)
		{
			int shows = CardPickScreen.Shows;
			CardPickOverlay up = CardPickScreen.Current;
			// A choice the game itself put up (e.g. a setting's single card at the start of the run) blocks new ones: use it.
			bool already = up != null && up.Shown && (up.LaidOut || up.SingleCard || !QolGate.Cards);
			if (already)
			{
				Info("a card choice is already on screen: " + Name(up.LeftId) + " / " + Name(up.RightId));
			}
			else
			{
				RequestChoice();
			}
			float until = Time.realtimeSinceStartup + 6f;
			while (!already && Time.realtimeSinceStartup < until && !NewScreen(shows))
			{
				yield return null;
			}
			if (!already && !NewScreen(shows))
			{
				if (_savedDay == int.MinValue)
				{
					_savedDay = Day();
					SetDay(3);
					Info("no card choice on day " + _savedDay + ": trying day 3");
				}
				continue;
			}
			yield return Wait(0.5f);
			CardPickOverlay o = CardPickScreen.Current;
			if (o.SingleCard)
			{
				// Some settings put a forced single card first (e.g. a theme / mode card): take it and ask again.
				int id = o.LeftId;
				if (QolGate.Cards)
				{
					yield return ClickAt(o, CardPickOverlay.Left);
				}
				else
				{
					yield return Keys(0.15f, Key.Enter);
				}
				yield return UntilGone(id, 0);
				Check("single." + label + ".selected", RunIds().Contains(id), "single card " + Name(id) + (QolGate.Cards ? " clicked" : " Enter"));
				continue;
			}
			shown = true;
		}
		CardPickOverlay now = CardPickScreen.Current;
		Check("force." + label, shown && now != null && now.Shown && now.LeftId != 0 && now.RightId != 0, "cards=" + Name(now?.LeftId ?? 0) + " / " + Name(now?.RightId ?? 0) + " day=" + Day() + " reason=" + (CardPickScreen.RerollReason ?? "ok"));
	}

	private static bool NewScreen(int shows)
	{
		CardPickOverlay o = CardPickScreen.Current;
		return CardPickScreen.Shows > shows && o != null && o.Shown && (o.LaidOut || o.SingleCard || !QolGate.Cards);
	}

	/// <summary>Waits until the pair (a, b) is no longer on screen (chosen / replaced), at most 8 s.</summary>
	private IEnumerator UntilGone(int a, int b)
	{
		float until = Time.realtimeSinceStartup + 8f;
		while (Time.realtimeSinceStartup < until && OnScreen(a, b))
		{
			yield return null;
		}
		yield return Wait(1f);
	}

	private static bool OnScreen(int a, int b)
	{
		CardPickOverlay o = CardPickScreen.Current;
		return o != null && o.Shown && o.LeftId == a && o.RightId == b;
	}

	/// <summary>What a vanilla reroll does: FindBonusUnlocks regenerates the active pack's options when SIsShowing + CRequestReroll exist.</summary>
	private void RequestChoice()
	{
		using EntityQuery packs = _em.CreateEntityQuery(typeof(CUnlockPack));
		using NativeArray<Entity> entities = packs.ToEntityArray(Allocator.Temp);
		if (entities.Length == 0)
		{
			Info("no CUnlockPack entity");
			return;
		}
		if (!_em.HasComponent<FindBonusUnlocks.SIsShowing>(entities[0]))
		{
			_em.AddComponent<FindBonusUnlocks.SIsShowing>(entities[0]);
		}
		_em.CreateEntity(typeof(FindBonusUnlocks.CRequestReroll));
	}

	private IEnumerator KeysDoNothing(CardPickOverlay o)
	{
		int a = o.LeftId;
		int b = o.RightId;
		Key[][] presses = new Key[8][]
		{
			new Key[1] { Key.D },
			new Key[1] { Key.A },
			new Key[1] { Key.W },
			new Key[1] { Key.S },
			new Key[1] { Key.RightArrow },
			new Key[1] { Key.LeftArrow },
			new Key[1] { Key.UpArrow },
			new Key[1] { Key.DownArrow }
		};
		int suppressedBefore = CardPickScreen.SuppressedFrames;
		foreach (Key[] keys in presses)
		{
			Vector3 cam = CameraPos();
			Vector3 pan = Pan();
			Vector3 chef = ChefPos();
			yield return Keys(0.5f, keys);
			yield return Wait(0.3f);
			Vector3 cam2 = CameraPos();
			Vector3 pan2 = Pan();
			Vector3 chef2 = ChefPos();
			bool consents = AnyConsent(o);
			bool same = OnScreen(a, b);
			Check("keys." + keys[0] + ".no-move", (cam2 - cam).magnitude < 0.02f && (pan2 - pan).magnitude < 0.02f && (chef2 - chef).magnitude < 0.05f, "camera moved " + (cam2 - cam).magnitude.ToString("0.000") + " pan " + (pan2 - pan).magnitude.ToString("0.000") + " chef " + (chef2 - chef).magnitude.ToString("0.000"));
			Check("keys." + keys[0] + ".no-selection", !consents && same, "consent=" + consents + " same screen=" + same);
		}
		Check("keys.suppressed-in-input", CardPickScreen.SuppressedFrames > suppressedBefore, "frames " + (CardPickScreen.SuppressedFrames - suppressedBefore));
	}

	private IEnumerator CameraControl(CardPickOverlay o)
	{
		Component reroll = FReroll?.GetValue(o.View) as Component;
		if (reroll != null && reroll.gameObject.activeInHierarchy)
		{
			Info("control skipped: the vanilla reroll button is shown (W would use it)");
			yield break;
		}
		if (!Crane())
		{
			Info("control skipped: not in build mode, the camera does not pan with WASD here");
			yield break;
		}
		QolGate.Cards = false;
		yield return Wait(0.2f);
		Vector3 cam = CameraPos();
		Vector3 pan = Pan();
		yield return Keys(0.5f, Key.W);
		yield return Wait(0.3f);
		float moved = Mathf.Max((CameraPos() - cam).magnitude, (Pan() - pan).magnitude);
		Check("control.module-off-camera-pans", moved > 0.05f, "moved " + moved.ToString("0.000") + " (the old behaviour the user reported)");
		QolGate.Cards = true;
		yield return Wait(0.5f);
		Check("control.back-on", CardPickScreen.Current != null && CardPickScreen.Current.LaidOut && CardPickScreen.Current.MiddleCard != null);
	}

	private IEnumerator Reroll()
	{
		CardPickOverlay o = CardPickScreen.Current;
		int a = o.LeftId;
		int b = o.RightId;
		CardsSettings.RerollCost.Set(15);
		int cost = CardsSettings.RerollCost.Value;
		SetMoney(cost + 7);
		yield return Wait(0.4f);
		Check("reroll.enabled", CardPickScreen.RerollReason == null && o.RerollEnabled, "reason=" + (CardPickScreen.RerollReason ?? "ok") + " cost=" + cost + " money=" + Money());
		Check("reroll.card-shows-cost", o.MiddleText != null && o.MiddleText.Contains(QolText.F("pick.reroll.cost", cost)), o.MiddleText ?? "-");
		int done = CardPickHost.Done;
		yield return ClickAt(o, CardPickOverlay.Middle);
		int shows = CardPickScreen.Shows;
		float until = Time.realtimeSinceStartup + 6f;
		while (Time.realtimeSinceStartup < until && !NewScreen(shows))
		{
			yield return null;
		}
		yield return Wait(0.5f);
		CardPickOverlay n = NewScreen(shows) ? CardPickScreen.Current : null;
		int na = n?.LeftId ?? 0;
		int nb = n?.RightId ?? 0;
		PairDiff diff = CardPickRules.Compare(a, b, na, nb);
		Check("reroll.done", CardPickHost.Done == done + 1 && n != null, "done " + done + " -> " + CardPickHost.Done);
		Check("reroll.cost-exact", Money() == 7, "money " + (cost + 7) + " -> " + Money() + " (cost setting " + cost + ")");
		Check("reroll.two-new-cards", diff == PairDiff.Disjoint, Name(a) + " / " + Name(b) + " -> " + Name(na) + " / " + Name(nb) + " (" + diff + ")");
		if (n == null)
		{
			yield break;
		}
		yield return Capture("pick_rerolled");

		// not enough money
		SetMoney(cost - 1);
		yield return Wait(0.4f);
		Check("nomoney.disabled", CardPickScreen.RerollReason == CardPickRules.ReasonMoney && !n.RerollEnabled, "reason=" + (CardPickScreen.RerollReason ?? "ok"));
		Check("nomoney.card-says-why", n.MiddleText != null && n.MiddleText.Contains(QolText.T(CardPickRules.ReasonMoney)), n.MiddleText ?? "-");
		yield return Capture("pick_nomoney");
		done = CardPickHost.Done;
		yield return ClickAt(n, CardPickOverlay.Middle);
		yield return Wait(1.5f);
		Check("nomoney.click-does-nothing", CardPickHost.Done == done && OnScreen(na, nb) && n.LeftId == na && n.RightId == nb && Money() == cost - 1, "money " + Money() + " done " + CardPickHost.Done);

		// the setting is live: a cheaper reroll is affordable again
		CardsSettings.RerollCost.Set(10);
		yield return Wait(0.4f);
		Check("setting.live", CardPickScreen.RerollCost == 10 && CardPickScreen.RerollReason == null, "cost=" + CardPickScreen.RerollCost + " reason=" + (CardPickScreen.RerollReason ?? "ok"));
		SetMoney(500);
	}

	private IEnumerator ClickCard(int target, string label)
	{
		CardPickOverlay o = CardPickScreen.Current;
		int chosen = target == CardPickOverlay.Left ? o.LeftId : o.RightId;
		int other = target == CardPickOverlay.Left ? o.RightId : o.LeftId;
		int injected = CardPickScreen.Injected;
		int money = Money();
		yield return ClickAt(o, target);
		yield return UntilGone(o.LeftId, o.RightId);
		HashSet<int> run = RunIds();
		Check("click." + label + ".pressed", CardPickScreen.Injected == injected + 1 && o.LastClicked == target, "injected " + (CardPickScreen.Injected - injected));
		Check("click." + label + ".selected", run.Contains(chosen) && !run.Contains(other), "chosen " + Name(chosen) + " in run=" + run.Contains(chosen) + ", other " + Name(other) + " in run=" + run.Contains(other));
		Check("click." + label + ".free", Money() == money, "money " + money + " -> " + Money());
	}

	private IEnumerator Vanilla()
	{
		QolGate.Cards = false;
		yield return Force("module-off");
		CardPickOverlay o = CardPickScreen.Current;
		if (o == null)
		{
			QolGate.Cards = true;
			yield break;
		}
		Check("off.no-reroll-card", !o.LaidOut && o.MiddleCard == null);
		yield return Capture("pick_module_off");
		int clicks = o.Clicks;
		Rect r;
		bool rect = o.TryScreenRect(CardPickOverlay.Right, out r);
		if (rect)
		{
			yield return MouseClick(r.center);
		}
		yield return Wait(1.5f);
		Check("off.mouse-ignored", o.Clicks == clicks && OnScreen(o.LeftId, o.RightId) && !AnyConsent(o), "clicks " + (o.Clicks - clicks));
		int right = o.RightId;
		yield return Keys(0.15f, Key.D);
		yield return UntilGone(o.LeftId, right);
		Check("off.vanilla-d-selects-right", RunIds().Contains(right), Name(right));
		QolGate.Cards = true;
	}

	// ---------------------------------------------------------------- helpers

	private IEnumerator ClickAt(CardPickOverlay o, int target)
	{
		if (!o.TryScreenRect(target, out Rect r))
		{
			Check("click.rect." + target, false, "no screen rect");
			yield break;
		}
		yield return MouseClick(r.center);
	}

	private static IEnumerator MouseClick(Vector2 p)
	{
		InputSystem.QueueStateEvent(Mouse.current, new MouseState
		{
			position = p
		});
		yield return null;
		yield return null;
		InputSystem.QueueStateEvent(Mouse.current, new MouseState
		{
			position = p,
			buttons = 1
		});
		yield return null;
		yield return null;
		InputSystem.QueueStateEvent(Mouse.current, new MouseState
		{
			position = p
		});
		yield return null;
		yield return null;
	}

	private static IEnumerator Keys(float hold, params Key[] keys)
	{
		InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
		yield return null;
		yield return null;
		float end = Time.realtimeSinceStartup + hold;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
		InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
		yield return null;
		yield return null;
	}

	private static IEnumerator Wait(float seconds)
	{
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end)
		{
			yield return null;
		}
	}

	private static bool AnyConsent(CardPickOverlay o)
	{
		if (!CardPickScreen.TryKeyboardPlayer(out int id, out _))
		{
			return false;
		}
		ConsentElement c1 = FConsent1?.GetValue(o.View) as ConsentElement;
		ConsentElement c2 = FConsent2?.GetValue(o.View) as ConsentElement;
		return (c1 != null && c1.GetConsent(id)) || (c2 != null && c2.GetConsent(id));
	}

	private static Vector3 CameraPos()
	{
		Camera c = Camera.main;
		return c != null ? c.transform.position : Vector3.zero;
	}

	private static Vector3 Pan()
	{
		try
		{
			global::PlateUpQoL.Builder.CameraControl.PointerCamera p = global::PlateUpQoL.Builder.CameraControl.PointerCamera.Instance;
			return p != null ? p.CranePan : Vector3.zero;
		}
		catch
		{
			return Vector3.zero;
		}
	}

	private Vector3 ChefPos()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(CPlayer), typeof(CPosition));
		using NativeArray<CPosition> positions = q.ToComponentDataArray<CPosition>(Allocator.Temp);
		return positions.Length > 0 ? (Vector3)positions[0].Position : Vector3.zero;
	}

	private int KbId()
	{
		return CardPickScreen.TryKeyboardPlayer(out int id, out _) ? id : 0;
	}

	private bool Has<T>() where T : struct, IComponentData
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(T));
		return q.CalculateEntityCount() > 0;
	}

	private int Day()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SDay));
		return q.CalculateEntityCount() > 0 ? q.GetSingleton<SDay>().Day : -1;
	}

	private void SetDay(int day)
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SDay));
		if (q.CalculateEntityCount() > 0)
		{
			SDay d = q.GetSingleton<SDay>();
			d.Day = day;
			q.SetSingleton(d);
		}
	}

	private int Money()
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SMoney));
		return q.CalculateEntityCount() > 0 ? q.GetSingleton<SMoney>().Amount : -1;
	}

	private void SetMoney(int amount)
	{
		using EntityQuery q = _em.CreateEntityQuery(typeof(SMoney));
		if (q.CalculateEntityCount() > 0)
		{
			q.SetSingleton(new SMoney
			{
				Amount = amount
			});
		}
	}

	private HashSet<int> RunIds()
	{
		HashSet<int> set = new HashSet<int>();
		using EntityQuery q = _em.CreateEntityQuery(typeof(CProgressionUnlock));
		using NativeArray<CProgressionUnlock> all = q.ToComponentDataArray<CProgressionUnlock>(Allocator.Temp);
		foreach (CProgressionUnlock u in all)
		{
			set.Add(u.ID);
		}
		return set;
	}

	private void Restore()
	{
		try
		{
			if (_savedInterval != int.MinValue)
			{
				CardsModule.PrefManager.Set("CardDayInterval", _savedInterval);
			}
			if (_savedDay != int.MinValue && _world != null && _world.IsCreated)
			{
				SetDay(_savedDay);
			}
		}
		catch (Exception ex)
		{
			Info("restore failed: " + ex.Message);
		}
	}

	private static string Name(int id)
	{
		if (id == 0)
		{
			return "-";
		}
		return (GameData.Main.TryGet<Unlock>(id, out Unlock u, warn_if_fail: false) && u != null) ? (u.name + "#" + id) : id.ToString();
	}

	private void Dump(CardPickOverlay o)
	{
		try
		{
			foreach (Transform child in o.View.transform)
			{
				Element e = child.GetComponent<Element>();
				Info("view child " + child.name + " active=" + child.gameObject.activeSelf + " pos=" + child.localPosition.ToString("F2") + " scale=" + child.localScale.ToString("F2") + " layer=" + LayerMask.LayerToName(child.gameObject.layer) + (e != null ? (" box=" + e.BoundingBox.ToString("F2")) : ""));
			}
			foreach (Camera c in Camera.allCameras)
			{
				Info("camera " + c.name + " depth=" + c.depth + " ortho=" + c.orthographic + " size=" + c.orthographicSize.ToString("F2") + " mask=" + c.cullingMask + " rt=" + (c.targetTexture != null) + " pos=" + c.transform.position.ToString("F1"));
			}
			Renderer body = o.MiddleCard != null ? o.MiddleCard.Card : null;
			if (body != null)
			{
				Shader sh = body.sharedMaterial.shader;
				List<string> props = new List<string>();
				for (int i = 0; i < sh.GetPropertyCount(); i++)
				{
					props.Add(sh.GetPropertyName(i) + ":" + sh.GetPropertyType(i));
				}
				Info("card shader " + sh.name + " " + string.Join(",", props));
			}
			for (int t = 0; t < 5; t++)
			{
				Info("target " + t + " rect=" + (o.TryScreenRect(t, out Rect r) ? r.ToString() : "-"));
			}
		}
		catch (Exception ex)
		{
			Info("dump failed: " + ex.Message);
		}
	}

	/// <summary>Offscreen composite of every screen camera (HOWTO §4: ScreenCapture is black here).</summary>
	private IEnumerator Capture(string name)
	{
		yield return new WaitForEndOfFrame();
		RenderTexture rt = new RenderTexture(Screen.width, Screen.height, 24);
		try
		{
			foreach (Camera c in Camera.allCameras.Where((Camera c) => c.enabled && c.targetTexture == null).OrderBy((Camera c) => c.depth))
			{
				c.targetTexture = rt;
				c.Render();
				c.targetTexture = null;
			}
			RenderTexture.active = rt;
			Texture2D texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, mipChain: false);
			texture.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
			texture.Apply();
			File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), texture.EncodeToPNG());
			UnityEngine.Object.Destroy(texture);
			Info("screenshot " + name + ".png");
		}
		catch (Exception ex)
		{
			Info("capture " + name + " failed: " + ex.Message);
		}
		finally
		{
			RenderTexture.active = null;
			rt.Release();
			UnityEngine.Object.Destroy(rt);
		}
	}

	// ---------------------------------------------------------------- reaching a restaurant (HOWTO §2-3)

	private World FindWorld()
	{
		for (int i = 0; i < World.All.Count; i++)
		{
			World w = World.All[i];
			if (w != null && w.IsCreated && w.GetExistingSystem<CardPickHost>() != null && w.GetExistingSystem<PlayerManager>() != null)
			{
				using EntityQuery q = w.EntityManager.CreateEntityQuery(typeof(SKitchenMarker));
				if (q.CalculateEntityCount() > 0)
				{
					return w;
				}
			}
		}
		return null;
	}

	private IEnumerator StartGameFromMenu()
	{
		if (Session.NetworkedPlayState != Platforms.NetworkedPlayState.NotInGame)
		{
			yield break;
		}
		float until = Time.realtimeSinceStartup + 90f;
		while (UnityEngine.Object.FindObjectOfType<MainMenuView>() == null && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		Info("title screen reached, scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(3f);
		IDictionary players = null;
		try
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
			Controllers.InputSource source = Controllers.InputSourceIdentifier.Default;
			players = typeof(Controllers.BaseInputSource).GetField("Players", flags)?.GetValue(source) as IDictionary;
			if (players != null && players.Count == 0)
			{
				InputDevice keyboard = InputSystem.devices.FirstOrDefault((InputDevice d) => d.path == "/Keyboard");
				typeof(Controllers.InputSource).GetMethod("AssignController", flags)?.Invoke(source, new object[1] { keyboard });
			}
		}
		catch (Exception ex)
		{
			Info("pair keyboard failed: " + ex.Message);
		}
		until = Time.realtimeSinceStartup + 15f;
		while (players != null && players.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.5f);
		}
		try
		{
			if (players == null || players.Count == 0)
			{
				Info("create game: no local input player");
				yield break;
			}
			int playerId = (int)players.Keys.Cast<object>().First();
			ProfileIdentifier profile = default(ProfileIdentifier);
			bool found = false;
			foreach (ProfileIdentifier candidate in ProfileStore.Main.AvailableProfiles())
			{
				if (ProfileStore.Main.TryGetProfile(candidate, out var data) && !data.RequiresTutorial)
				{
					profile = candidate;
					found = true;
					break;
				}
			}
			if (!found)
			{
				profile = ProfileAccessor.EnsureProfile(Controllers.InputSourceIdentifier.Default.GetPlatformUser(playerId)).Identifier;
			}
			Session.RetainedPlayers.Clear();
			Session.RetainedPlayers.Add(new RetainedPlayer
			{
				PlayerProfile = profile,
				InputPlayerID = playerId
			});
			Session.CreateGame(allow_networking: false, retain_players: false);
			Info("create game: player=" + playerId + " existing profile=" + found);
		}
		catch (Exception ex2)
		{
			Info("create game failed: " + ex2);
		}
	}

	private IEnumerator StartRun()
	{
		yield return StartGameFromMenu();
		float until = Time.realtimeSinceStartup + 180f;
		while (GameInfo.CurrentScene != SceneType.Franchise && GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (GameInfo.CurrentScene != SceneType.Kitchen)
		{
			yield return new WaitForSecondsRealtime(5f);
			IEnumerator routine = null;
			try
			{
				Type type = Type.GetType("Kitchen.BeginRestaurant, Kitchen.FranchiseMode");
				object instance = type?.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
				routine = instance?.GetType().GetMethod("InitialiseRandomRestaurant")?.Invoke(instance, null) as IEnumerator;
				Info("start run: scene=" + GameInfo.CurrentScene + " routine=" + (routine != null));
			}
			catch (Exception ex)
			{
				Info("start run failed: " + ex.Message);
			}
			if (routine != null)
			{
				StartCoroutine(routine);
			}
			until = Time.realtimeSinceStartup + 120f;
			while (GameInfo.CurrentScene != SceneType.Kitchen && Time.realtimeSinceStartup < until)
			{
				yield return new WaitForSecondsRealtime(1f);
			}
		}
		Info("after start run: scene=" + GameInfo.CurrentScene);
		yield return new WaitForSecondsRealtime(8f);
	}
}
