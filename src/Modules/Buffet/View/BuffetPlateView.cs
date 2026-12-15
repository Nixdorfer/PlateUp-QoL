using System;
using System.Collections.Generic;
using Kitchen;
using PlateUpQoL.Buffet.Logic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.UI;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Buffet.View;

/// <summary>
/// R7 (every player): a customer listed in the host's <c>buffet.plates</c> carries a clean plate (a copy of the vanilla Plate item
/// prefab) in front of it while walking between the plate stack, the buffets and the seat. Customer views are found by their view id
/// in the local <see cref="EntityViewManager"/> (host and clients alike); an unknown id is skipped. Module off: no plates at once.
/// </summary>
public sealed class BuffetPlateView : MonoBehaviour
{
	public const string KeeperName = "buffet plates";

	public const string ChildName = "qol-buffet-plate";

	/// <summary>Plate offset in the customer view's space: in front of the chest.</summary>
	public static readonly Vector3 PlateOffset = new Vector3(0f, 0.55f, 0.3f);

	private static BuffetPlateView _instance;

	private static readonly HashSet<int> Wanted = new HashSet<int>();

	private static readonly Dictionary<int, GameObject> Shown = new Dictionary<int, GameObject>();

	private float _next;

	public static int LastUpdateFrame { get; private set; } = -1;

	/// <summary>Payloads received (self-test).</summary>
	public static int Received { get; private set; }

	public static string LastPayload { get; private set; }

	/// <summary>Plates drawn now (self-test).</summary>
	public static int ShownCount => Shown.Count;

	public static void Subscribe()
	{
		QolNet.Subscribe(ModuleIds.Buffet, QolNetTopics.BuffetPlates, OnPlates);
	}

	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject("PlateUpQoL.BuffetPlateView");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<BuffetPlateView>();
		});
	}

	private static void OnPlates(string payload)
	{
		if (!BuffetRules.TryDecodePlates(payload, out HashSet<int> ids))
		{
			return;
		}
		Received++;
		LastPayload = payload;
		Wanted.Clear();
		Wanted.UnionWith(ids);
		Tick();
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
		if (Time.unscaledTime < _next)
		{
			return;
		}
		_next = Time.unscaledTime + 0.2f;
		Tick();
	}

	/// <summary>One pass: attach missing plates, drop stale ones (also called by the self-test).</summary>
	public static void Tick()
	{
		try
		{
			Dictionary<ViewIdentifier, IObjectView> views = Views();
			List<int> drop = new List<int>();
			foreach (KeyValuePair<int, GameObject> kv in Shown)
			{
				if (!QolGate.Buffet || !Wanted.Contains(kv.Key) || kv.Value == null)
				{
					drop.Add(kv.Key);
				}
			}
			foreach (int id in drop)
			{
				if (Shown.TryGetValue(id, out GameObject go) && go != null)
				{
					Destroy(go);
				}
				Shown.Remove(id);
			}
			if (!QolGate.Buffet || views == null)
			{
				return;
			}
			foreach (int id in Wanted)
			{
				if (Shown.ContainsKey(id) || !views.TryGetValue(new ViewIdentifier { Identifier = id }, out IObjectView view) || view?.GameObject == null)
				{
					continue;
				}
				GameObject plate = QolPrefabKit.CloneVanilla(BuffetRules.Plate, ChildName);
				if (plate == null)
				{
					continue;
				}
				plate.transform.SetParent(view.GameObject.transform, false);
				plate.transform.localPosition = PlateOffset;
				plate.transform.localRotation = Quaternion.identity;
				plate.SetActive(true);
				Shown[id] = plate;
			}
		}
		catch (Exception e)
		{
			Debug.LogWarning("[QoL/Buffet] plate view: " + e.Message);
		}
	}

	/// <summary>The view table of the first world with an entity view manager (the local game world), or null.</summary>
	private static Dictionary<ViewIdentifier, IObjectView> Views()
	{
		foreach (World w in World.All)
		{
			EntityViewManager m = w.GetExistingSystem<EntityViewManager>();
			if (m?.EntityViews != null)
			{
				return m.EntityViews;
			}
		}
		return null;
	}

	/// <summary>The plate child of a customer view, or null (self-test).</summary>
	public static GameObject PlateOf(int viewId)
	{
		return Shown.TryGetValue(viewId, out GameObject go) ? go : null;
	}
}
