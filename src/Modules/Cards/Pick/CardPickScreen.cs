using System;
using System.Collections;
using System.Reflection;
using Controllers;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Cards.Net;
using PlateUpQoL.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlateUpQoL.Cards.Pick;

/// <summary>A vanilla choice the mouse asks for on the card choice screen (the keyboard player's menu button it presses).</summary>
internal enum PickPress
{
	None,
	Left,
	Right,
	Up,
	Down
}

/// <summary>
/// The game's "choose a new card" screen (UnlockSelectPopupView) as QoL sees it:
/// <list type="bullet">
/// <item>while it is shown, the keyboard player's WASD / arrow keys do nothing (no camera pan, no A / D card selection);
/// mouse clicks on the cards press the vanilla menu button instead (<see cref="CardPickInputPatch" />), so the choice
/// still goes through the game's consent / response path and every player stays in sync; gamepads are untouched;</item>
/// <item>the grey middle card pays for a reroll (<see cref="CardPickHost" />, host-authoritative).</item>
/// </list>
/// </summary>
internal static class CardPickScreen
{
	/// <summary>The overlay of the screen being shown (null when none).</summary>
	internal static CardPickOverlay Current;

	/// <summary>Menu button the next keyboard input frame presses (set by a click, consumed by <see cref="CardPickInputPatch" />).</summary>
	internal static PickPress Pending;

	internal static float PendingSince;

	// Self-test counters.
	/// <summary>Card pairs shown so far (a new popup, or a reused view with new cards).</summary>
	internal static int Shows;

	internal static int Injected;

	internal static int SuppressedFrames;

	/// <summary>The card choice screen is up and QoL handles it.</summary>
	internal static bool IsOpen => QolGate.Cards && Current != null && Current.Shown;

	/// <summary>Camera / pointer code: WASD and arrows belong to the card choice screen now (see Builder UiBlockers.CardChoiceKeys: the pan keys only).</summary>
	internal static bool BlocksCamera => IsOpen && !TestAllowCameraKeys;

	/// <summary>Self-tests of the camera (F1 build-mode speed) that run while a card choice happens to be up.</summary>
	internal static bool TestAllowCameraKeys;

	private static FieldInfo _playersField;

	internal static IDictionary Players()
	{
		BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
		if (source == null)
		{
			return null;
		}
		if (_playersField == null)
		{
			_playersField = typeof(BaseInputSource).GetField("Players", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
		}
		return _playersField?.GetValue(source) as IDictionary;
	}

	/// <summary>The local player that uses the keyboard (and the mouse paired with it).</summary>
	internal static bool TryKeyboardPlayer(out int id, out PlayerData data)
	{
		id = 0;
		data = null;
		try
		{
			IDictionary players = Players();
			if (players == null)
			{
				return false;
			}
			foreach (DictionaryEntry entry in players)
			{
				if (entry.Value is PlayerData p && p.InputData?.Device is Keyboard)
				{
					id = (int)entry.Key;
					data = p;
					return true;
				}
			}
		}
		catch (Exception)
		{
		}
		return false;
	}

	internal static bool IsKeyboardMap(InputActionMap map)
	{
		return map != null && TryKeyboardPlayer(out _, out PlayerData data) && data.InputData.Map == map;
	}

	/// <summary>Why the reroll card is disabled (QolText key) or null: the host's own status, or the host's shared state on a client.</summary>
	internal static string RerollReason
	{
		get
		{
			if (!QolGate.Cards)
			{
				return CardPickRules.ReasonOff;
			}
			if (!CardsNet.IsClient)
			{
				return CardPickHost.Reason;
			}
			if (!CardsNet.Available || !CardsNet.Mirror.Valid)
			{
				return CardPickRules.ReasonNoHost;
			}
			string r = CardsNet.Mirror.PickReason;
			return string.IsNullOrEmpty(r) ? null : r;
		}
	}

	internal static int RerollCost
	{
		get
		{
			if (CardsNet.IsClient && CardsNet.Mirror.Valid && CardsNet.Mirror.PickCost > 0)
			{
				return CardsNet.Mirror.PickCost;
			}
			return CardPickHost.Cost;
		}
	}

	/// <summary>Asks the host to reroll the pair on screen; <paramref name="done" /> gets (ok, reason key) later.</summary>
	internal static void RequestReroll(int a, int b, Action<bool, string> done)
	{
		if (!CardsNet.IsClient)
		{
			CardPickHost.RequestLocal(a, b);
			int frame = Time.frameCount;
			CardPickWaiter.Watch(frame, done);
			return;
		}
		CardsRequest request = new CardsRequest
		{
			Op = CardsRequest.OpPickReroll
		};
		request.Ids.Add(a);
		request.Ids.Add(b);
		// An older host does not know the op: it rejects it as invalid (no reason text) -> "the host does not have this feature".
		if (!CardsNet.Send(request, result => done?.Invoke(result != null && result.Ok, (result == null || (!result.Ok && result.ErrorKey == "net.invalid" && string.IsNullOrEmpty(result.Message))) ? CardPickRules.ReasonNoHost : (string.IsNullOrEmpty(result.Message) ? null : result.Message))))
		{
			done?.Invoke(false, CardPickRules.ReasonNoHost);
		}
	}
}

/// <summary>Host / single player: hands the result of a local reroll request back to the overlay that asked.</summary>
internal static class CardPickWaiter
{
	private static int _since;

	private static Action<bool, string> _done;

	internal static void Watch(int frame, Action<bool, string> done)
	{
		_since = frame;
		_done = done;
	}

	internal static void Poll()
	{
		if (_done == null)
		{
			return;
		}
		(bool ok, string reason, int frame) last = CardPickHost.LastLocal;
		if (last.frame >= _since)
		{
			Action<bool, string> done = _done;
			_done = null;
			done(last.ok, last.reason);
		}
		else if (Time.frameCount - _since > 300)
		{
			Action<bool, string> done = _done;
			_done = null;
			done(false, CardPickRules.ReasonBusy);
		}
	}
}

/// <summary>Everyone: puts the QoL overlay (mouse, grey reroll card) on the game's card choice screen.</summary>
[HarmonyPatch(typeof(UnlockSelectPopupView), "Initialise")]
internal static class CardPickViewPatch
{
	[QolGateExempt("Only attaches the overlay component, which checks QolGate.Cards every frame and does nothing (no layout change, no reroll card, no input changes) while the module is off.")]
	private static void Postfix(UnlockSelectPopupView __instance)
	{
		try
		{
			if (__instance != null && __instance.GetComponent<CardPickOverlay>() == null)
			{
				__instance.gameObject.AddComponent<CardPickOverlay>();
			}
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Card choice overlay failed: " + ex.Message);
		}
	}
}

/// <summary>
/// Everyone: the keyboard player's input while the card choice screen is up. WASD / arrows (Movement, MenuUp/Down/Left/Right)
/// are dropped so neither the camera nor the vanilla A / D selection reacts to them; a mouse click on a card presses the
/// matching vanilla menu button for one frame instead. The state then travels to the host like any key press.
/// </summary>
[HarmonyPatch(typeof(InputSource), "GetData")]
internal static class CardPickInputPatch
{
	private static void Postfix(InputActionMap map, ref InputState __result)
	{
		if (!QolGate.Cards)
		{
			return;
		}
		if (!CardPickScreen.IsOpen)
		{
			if (CardPickScreen.Pending != PickPress.None && Time.realtimeSinceStartup - CardPickScreen.PendingSince > 1f)
			{
				CardPickScreen.Pending = PickPress.None;
			}
			return;
		}
		if (!CardPickScreen.IsKeyboardMap(map))
		{
			return;
		}
		__result.Movement = Vector2.zero;
		__result.MenuUp = ButtonState.Up;
		__result.MenuDown = ButtonState.Up;
		__result.MenuLeft = ButtonState.Up;
		__result.MenuRight = ButtonState.Up;
		CardPickScreen.SuppressedFrames++;
		switch (CardPickScreen.Pending)
		{
		case PickPress.Left:
			__result.MenuLeft = ButtonState.Pressed;
			break;
		case PickPress.Right:
			__result.MenuRight = ButtonState.Pressed;
			break;
		case PickPress.Up:
			__result.MenuUp = ButtonState.Pressed;
			break;
		case PickPress.Down:
			__result.MenuDown = ButtonState.Pressed;
			break;
		default:
			return;
		}
		CardPickScreen.Pending = PickPress.None;
		CardPickScreen.Injected++;
	}
}
