using System;
using Kitchen;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using PlateUpQoL.OrderHud;
using PlateUpQoL.Takeout.Logic;
using UnityEngine;

namespace PlateUpQoL.Takeout.View;

/// <summary>What this player knows about the takeout orders: the last <c>takeout.state</c> push (host included, delivered locally).</summary>
public static class TakeoutClient
{
	public static readonly TakeoutClientState State = new TakeoutClientState();

	public static int BadPushes { get; private set; }

	/// <summary>QolNet listener of <c>takeout.state</c>.</summary>
	internal static void OnPush(string payload)
	{
		TakeoutSnapshot snap = TakeoutStateCodec.Decode(payload);
		if (snap == null)
		{
			BadPushes++;
			TakeoutModule.Warn("a takeout.state push did not decode (other mod version?)");
			return;
		}
		State.Apply(snap, Time.realtimeSinceStartup);
	}
}

/// <summary>
/// Order bubbles above the shelves (each player, <c>takeout.bubbles</c>): per open order the dish icon (the order bar's icons) with a
/// patience bar under it (green / yellow / red like the order bar). Daytime in a restaurant only, never over a QoL window.
/// </summary>
public class TakeoutBubbles : MonoBehaviour
{
	private const string KeeperName = "PlateUpQoL.TakeoutBubbles";

	private static TakeoutBubbles _instance;

	private static Texture2D _white;

	private SceneType _lastScene;

	public static int LastUpdateFrame { get; private set; } = -1;

	/// <summary>Cells drawn in the last repaint (self-test).</summary>
	public static int LastCells { get; private set; }

	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject(KeeperName);
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<TakeoutBubbles>();
		});
	}

	public static bool Allowed()
	{
		return TakeoutSettings.BubblesOn && GameInfo.CurrentScene == SceneType.Kitchen && !GameInfo.IsPreparationTime && !QolWindowStack.AnyOpen;
	}

	private void Awake()
	{
		if (_instance == null)
		{
			_instance = this;
		}
	}

	private void OnDestroy()
	{
		if (_instance == this)
		{
			_instance = null;
		}
	}

	private void Update()
	{
		LastUpdateFrame = Time.frameCount;
		SceneType scene = GameInfo.CurrentScene;
		if (scene != _lastScene)
		{
			_lastScene = scene;
			TakeoutClient.State.Clear();
		}
		// Module off = vanilla: QolNet drops takeout.state pushes for a closed module (the host's empty snapshot too), so the last
		// orders are forgotten here; riders drive off and the bubbles go.
		if (!PlateUpQoL.Core.QolGate.Takeout && TakeoutClient.State.Total > 0)
		{
			TakeoutClient.State.Clear();
		}
	}

	private void OnGUI()
	{
		if (Event.current == null || Event.current.type != UnityEngine.EventType.Repaint)
		{
			return;
		}
		try
		{
			Draw();
		}
		catch (Exception ex)
		{
			TakeoutModule.Warn("bubbles: " + ex.Message);
		}
	}

	private static void Draw()
	{
		LastCells = 0;
		if (TakeoutClient.State.Total == 0 || !PlateUpQoL.Core.QolGate.Takeout || !Allowed())
		{
			return;
		}
		Camera cam = Camera.main;
		if (cam == null)
		{
			return;
		}
		if (_white == null)
		{
			_white = Texture2D.whiteTexture;
		}
		float now = Time.realtimeSinceStartup;
		float scale = Mathf.Clamp(GeneralSettings.UiScale?.Value ?? 1f, 0.5f, 3f) * Screen.height / 1080f;
		float cell = 40f * scale;
		float gap = 4f * scale;
		float bar = 5f * scale;
		Color old = GUI.color;
		GUI.depth = -900;
		foreach (TakeoutShelfView view in TakeoutShelfView.All)
		{
			if (view == null || !view.Standing)
			{
				continue;
			}
			var orders = TakeoutClient.State.For(view.TileX, view.TileZ, now);
			if (orders.Count == 0)
			{
				continue;
			}
			orders.Sort((a, b) => a.Slot.CompareTo(b.Slot));
			Vector3 sp = cam.WorldToScreenPoint(view.BubblePoint);
			if (sp.z <= 0f)
			{
				continue;
			}
			float width = orders.Count * cell + (orders.Count - 1) * gap;
			float x = sp.x - width / 2f;
			float y = Screen.height - sp.y - cell - bar - gap;
			foreach (TakeoutOrderState o in orders)
			{
				Rect r = new Rect(x, y, cell, cell);
				GUI.color = new Color(0f, 0f, 0f, 0.55f);
				GUI.DrawTexture(r, _white);
				Texture2D icon = OrderHudView.IconFor(OrderHudRules.IconKey(o.ItemId, o.Components), o.ItemId, o.Components, out bool _);
				if (icon != null)
				{
					GUI.color = Color.white;
					GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), icon, ScaleMode.ScaleToFit);
				}
				float ratio = o.Ratio;
				Rect back = new Rect(x, y + cell + 1f, cell, bar);
				GUI.color = new Color(0f, 0f, 0f, 0.6f);
				GUI.DrawTexture(back, _white);
				int band = TakeoutRules.Band(ratio);
				GUI.color = band == 0 ? new Color(0.35f, 0.85f, 0.35f) : band == 1 ? new Color(0.95f, 0.8f, 0.2f) : new Color(0.9f, 0.25f, 0.2f);
				GUI.DrawTexture(new Rect(back.x, back.y, back.width * ratio, back.height), _white);
				x += cell + gap;
				LastCells++;
			}
		}
		GUI.color = old;
	}
}
