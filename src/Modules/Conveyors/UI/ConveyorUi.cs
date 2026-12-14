using System;
using System.Collections.Generic;
using System.Diagnostics;
using Kitchen;
using KitchenData;
using PlateUpQoL.Conveyors.Logic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Interact;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PlateUpQoL.Conveyors.UI;

/// <summary>Left / right click on a UI square (the corner bubble needs both buttons, design §2 B2).</summary>
internal sealed class ConveyorClick : MonoBehaviour, IPointerClickHandler
{
	public Action<PointerEventData.InputButton> Clicked;

	public void OnPointerClick(PointerEventData eventData)
	{
		Clicked?.Invoke(eventData.button);
	}
}

/// <summary>
/// Client side of the conveyor windows: listens to <c>ping.open</c> of kind "conv" (keyboard + mouse players only, WP10) and opens
/// the corner bubble (corner / smart corner) or the filter grid (smart grabber); sends <c>conv.set</c> and waits for the host's answer.
/// Item pictures are rendered a few per frame (6 ms budget, as the desk window) and cached.
/// </summary>
public static class ConveyorUi
{
	public static readonly FilterGridWindow Grid = new FilterGridWindow();

	public static readonly CornerBubbleWindow Bubble = new CornerBubbleWindow();

	/// <summary>Last ping state opened here (self-test).</summary>
	public static ConveyorState LastState;

	public static int Opened { get; private set; }

	public static void Listen()
	{
		QolPingRouter.Listen(ModuleIds.Conveyors, ConveyorsHostPing.Kind, OnPing);
	}

	private static void OnPing(QolPingOpen open)
	{
		if (!ConveyorWire.TryParseState(open.State, out ConveyorState state))
		{
			ConveyorsModule.Warn("bad conveyor state: " + open.State);
			return;
		}
		OpenFor(open.X, open.Z, state);
	}

	/// <summary>Opens the window that fits the conveyor (also used by the self-test).</summary>
	public static void OpenFor(int x, int z, ConveyorState state)
	{
		LastState = state;
		Opened++;
		Grid.Close();
		Bubble.Close();
		if (state.Rotatable)
		{
			Bubble.Show(x, z, state);
		}
		else if (state.Smart)
		{
			Grid.ShowDirect(x, z, state);
		}
	}

	/// <summary>Sends a change; <paramref name="done"/> gets null (ok) or an error text.</summary>
	public static void Send(ConveyorSet set, Action<string> done)
	{
		string id = QolNet.Send(QolNetTopics.ConvSet, ConveyorWire.FormatSet(set), reply =>
		{
			done?.Invoke(reply.Ok ? null : ErrorText(reply.Error));
		});
		if (id == null)
		{
			done?.Invoke(ErrorText("no connection"));
		}
	}

	/// <summary>Host refusal code → text in the game's language; an unknown code keeps the generic line with the code.</summary>
	internal static string ErrorText(string error)
	{
		string key = ConveyorWire.ErrorKey(error);
		return key != null ? QolText.T(key) : QolText.F("conv.err.failed", error ?? "?");
	}

	// ------------------------------------------------------------------ item pictures

	private static readonly Dictionary<string, Texture2D> Icons = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

	private static readonly Queue<(RawImage image, FilterEntry entry)> IconQueue = new Queue<(RawImage, FilterEntry)>();

	public static int IconsRendered { get; private set; }

	public static int IconFailures { get; private set; }

	public static void QueueIcon(RawImage image, FilterEntry entry)
	{
		if (image == null)
		{
			return;
		}
		if (Icons.TryGetValue(entry.Key, out Texture2D t))
		{
			SetIcon(image, t);
			return;
		}
		IconQueue.Enqueue((image, entry));
	}

	public static int PendingIcons => IconQueue.Count;

	/// <summary>Renders queued pictures for up to <paramref name="budgetMs"/> ms (call once per frame while a window is open).</summary>
	public static void RenderIcons(int budgetMs = 6)
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (IconQueue.Count > 0 && watch.ElapsedMilliseconds < budgetMs)
		{
			(RawImage image, FilterEntry entry) = IconQueue.Dequeue();
			if (image == null)
			{
				continue;
			}
			if (!Icons.TryGetValue(entry.Key, out Texture2D texture))
			{
				texture = Render(entry);
				Icons[entry.Key] = texture;
			}
			SetIcon(image, texture);
		}
	}

	/// <summary>True while the picture waits in the queue.</summary>
	internal static bool IsQueued(RawImage image)
	{
		foreach ((RawImage queued, FilterEntry _) in IconQueue)
		{
			if (queued == image)
			{
				return true;
			}
		}
		return false;
	}

	public static void ClearIconQueue()
	{
		IconQueue.Clear();
	}

	private static void SetIcon(RawImage image, Texture2D texture)
	{
		if (texture != null)
		{
			image.texture = texture;
			image.color = Color.white;
		}
	}

	private static Texture2D Render(FilterEntry entry)
	{
		try
		{
			GameData data = GameData.Main;
			if (data == null || !data.TryGet<Item>(entry.Id, out Item item, warn_if_fail: false) || item.Prefab == null)
			{
				IconFailures++;
				return null;
			}
			Texture2D t;
			if (item.Prefab.GetComponent<ItemView>() != null)
			{
				t = PrefabSnapshot.GetFoodSnapshot(item.Prefab, new ItemView.ViewData
				{
					ItemID = entry.Id,
					Components = new ItemList(new List<int>(entry.Comps))
				});
			}
			else
			{
				t = PrefabSnapshot.GetItemSnapshot(item.Prefab);
			}
			IconsRendered++;
			return t;
		}
		catch (Exception ex)
		{
			IconFailures++;
			ConveyorsModule.Warn("no picture for item " + entry.Key + ": " + ex.Message);
			return null;
		}
	}

	// ------------------------------------------------------------------ shared widgets

	internal static readonly Color Gray = new Color(0.32f, 0.31f, 0.42f, 1f);

	internal static readonly Color Red = new Color(0.86f, 0.26f, 0.26f, 1f);

	internal static readonly Color Blue = new Color(0.24f, 0.47f, 0.92f, 1f);

	/// <summary>A picture cell: square background, item picture, optional caption.</summary>
	internal static RawImage Picture(Transform parent, float x, float y, float size)
	{
		GameObject go = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
		go.transform.SetParent(parent, worldPositionStays: false);
		QolUi.Place(go, x, y, size, size);
		RawImage img = go.GetComponent<RawImage>();
		img.color = new Color(1f, 1f, 1f, 0f);
		img.raycastTarget = false;
		return img;
	}
}

/// <summary>Shared ping kind (host + client).</summary>
public static class ConveyorsHostPing
{
	public const string Kind = Ecs.ConveyorsHost.PingKind;
}
