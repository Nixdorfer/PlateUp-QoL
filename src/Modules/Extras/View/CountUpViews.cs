using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Extras.Logic;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Extras.View;

/// <summary>
/// The counters (design §2 A3), on every player's own machine from view data the game already sends:
/// <list type="bullet">
/// <item>portions: <c>SplittableItemView</c> (and its three subclasses) data is remembered per owning <c>ItemView</c>, and the
/// number is appended to the item's process-icon text (the vanilla text is recomputed the way vanilla does, never cleared);</item>
/// <item>supply left: <c>LimitedItemSourceView</c> amount above the box (not endless, maximum 2–50, colour-blind boxes only on request);</item>
/// <item>bin space: <c>BinView</c> capacity − current above the bin.</item>
/// </list>
/// Postfixes only record and redraw; <see cref="ExtrasOverlay"/> redraws everything when the gate or a setting changes, so switching
/// off restores the vanilla texts at once. Another mod that clears <c>ItemView.ProcessIcons</c> (CountUp!) is tolerated (null).
/// </summary>
public static class CountUpViews
{
	private struct SplitState
	{
		public int Remaining;

		public int Total;

		public int SubItem;
	}

	private static readonly Dictionary<ItemView, SplitState> Splits = new Dictionary<ItemView, SplitState>();

	private static readonly Dictionary<LimitedItemSourceView, int> Providers = new Dictionary<LimitedItemSourceView, int>();

	private static readonly Dictionary<BinView, BinView.ViewData> Bins = new Dictionary<BinView, BinView.ViewData>();

	private static readonly Dictionary<int, int> ProviderMaximum = new Dictionary<int, int>();

	private static AccessTools.FieldRef<ItemView, ItemView.ViewData> _itemData;

	private static AccessTools.FieldRef<ItemView, TextMeshPro> _itemIcons;

	private static AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> _applianceData;

	private static bool _refsFailed;

	private static bool _loggedError;

	/// <summary>Portion records written since the last sweep of destroyed item views.</summary>
	private static int _splitWrites;

	private const int SplitSweepEvery = 256;

	public static readonly Color CountColour = new Color(1f, 1f, 1f, 1f);

	/// <summary>Offset of a supply / bin number above the appliance (world).</summary>
	public static readonly Vector3 ApplianceOffset = new Vector3(0f, 1.25f, -0.2f);

	/// <summary>Counts drawn since start (self-test / diagnostics).</summary>
	public static int SplitDraws;

	public static int ProviderDraws;

	public static int BinDraws;

	public static void ResetCache()
	{
		ProviderMaximum.Clear();
	}

	private static bool Refs()
	{
		if (_itemData != null)
		{
			return true;
		}
		if (_refsFailed)
		{
			return false;
		}
		try
		{
			_itemData = AccessTools.FieldRefAccess<ItemView, ItemView.ViewData>("Data");
			_itemIcons = AccessTools.FieldRefAccess<ItemView, TextMeshPro>("ProcessIcons");
			_applianceData = AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");
			return true;
		}
		catch (Exception ex)
		{
			_refsFailed = true;
			_itemData = null;
			ExtrasModule.Warn("counter field access failed: " + ex.Message);
			return false;
		}
	}

	private static void Guard(Action a)
	{
		try
		{
			a();
		}
		catch (Exception ex)
		{
			if (!_loggedError)
			{
				_loggedError = true;
				ExtrasModule.Warn("counter failed: " + ex);
			}
		}
	}

	// ---------------------------------------------------------------- portions (item views)

	internal static void OnSplit(SplittableItemView view, SplittableItemView.ViewData data, bool gateOpen)
	{
		if (view == null || data.ItemType == 0)
		{
			return; // storage displays (ItemVariableStorageView) send no item type: not an item's own portions
		}
		Guard(delegate
		{
			ItemView item = view.GetComponentInParent<ItemView>();
			if (item == null)
			{
				return;
			}
			// Remembered while switched off too, so switching on shows the counts at once (nothing is drawn while off).
			Splits[item] = new SplitState { Remaining = data.Remaining, Total = data.Total, SubItem = data.ItemType };
			if (++_splitWrites >= SplitSweepEvery)
			{
				_splitWrites = 0;
				SweepSplits();
			}
			if (gateOpen)
			{
				DrawItem(item);
			}
		});
	}

	internal static void OnItem(ItemView view, bool gateOpen)
	{
		if (view == null)
		{
			return;
		}
		Guard(delegate
		{
			if (Refs())
			{
				ExtrasLabel.OfferFont(_itemIcons(view));
			}
			// Off: vanilla just wrote its own text, nothing to add.
			if (gateOpen && Splits.ContainsKey(view))
			{
				DrawItem(view);
			}
		});
	}

	/// <summary>Forgets destroyed item views (pots, pies... come and go all day; Unity fake-null keys).</summary>
	internal static void SweepSplits()
	{
		List<ItemView> dead = null;
		foreach (ItemView v in Splits.Keys)
		{
			if (v == null)
			{
				(dead ??= new List<ItemView>()).Add(v);
			}
		}
		if (dead != null)
		{
			foreach (ItemView v in dead)
			{
				Splits.Remove(v);
			}
		}
	}

	/// <summary>The count shown for an item view now ("" = none), from the remembered portions and the item data.</summary>
	public static string SplitLabelFor(ItemView view)
	{
		if (!QolGate.Extras || !ExtrasSettings.CountSplitsOn || view == null || !Refs() || !Splits.TryGetValue(view, out SplitState s))
		{
			return "";
		}
		ItemView.ViewData d = _itemData(view);
		if (!GameData.Main.TryGet<Item>(d.ItemID, out Item item, warn_if_fail: false) || item.SplitSubItem == null || item.SplitSubItem.ID != s.SubItem)
		{
			return ""; // the item changed into something else (depleted); its portions no longer apply
		}
		bool lastStays = item.SplitDepletedItems != null && item.SplitDepletedItems.Any(x => x != null && x.ID == s.SubItem);
		return CountUpRules.SplitLabel(s.Remaining, s.Total, lastStays, ExtrasSettings.HideInfiniteOn);
	}

	/// <summary>The vanilla process-icon text of an item view (ItemView.UpdateData's own rule).</summary>
	public static string VanillaIcons(ItemView view)
	{
		if (view == null || !Refs())
		{
			return "";
		}
		ItemView.ViewData d = _itemData(view);
		if (!GameData.Main.TryGet<Item>(d.ItemID, out Item item, warn_if_fail: false))
		{
			return null;
		}
		return !d.UndergoingProcess && !d.IsPartial ? Item.GetIconSet(item) : "";
	}

	private static void DrawItem(ItemView view)
	{
		if (!Refs())
		{
			return;
		}
		TextMeshPro icons = _itemIcons(view);
		if (icons == null)
		{
			return;
		}
		string vanilla = VanillaIcons(view);
		if (vanilla == null)
		{
			return;
		}
		string label = SplitLabelFor(view);
		string text = CountUpRules.ItemText(vanilla, label);
		if (icons.text != text)
		{
			icons.text = text;
		}
		if (label.Length > 0)
		{
			SplitDraws++;
		}
	}

	/// <summary>Item id an item view shows (0 = unknown).</summary>
	public static int ItemIdOf(ItemView view)
	{
		return view != null && Refs() ? _itemData(view).ItemID : 0;
	}

	/// <summary>The text the item's process icons show now (self-test).</summary>
	public static string IconText(ItemView view)
	{
		return view != null && Refs() ? _itemIcons(view)?.text : null;
	}

	// ---------------------------------------------------------------- supply boxes

	internal static void OnProvider(LimitedItemSourceView view, LimitedItemSourceView.ViewData data, bool gateOpen)
	{
		if (view == null)
		{
			return;
		}
		Guard(delegate
		{
			Providers[view] = data.Amount;
			if (gateOpen || ExtrasLabel.For(LabelParent(view), create: false) != null)
			{
				DrawProvider(view);
			}
		});
	}

	private static int ApplianceIdOf(Component view)
	{
		ApplianceView a = view != null ? view.GetComponentInParent<ApplianceView>() : null;
		return a != null && Refs() ? _applianceData(a).ApplianceID : 0;
	}

	/// <summary>The provider maximum of an appliance kind from its data (-1 = unknown).</summary>
	public static int MaximumOf(int applianceId)
	{
		if (applianceId == 0)
		{
			return -1;
		}
		if (ProviderMaximum.TryGetValue(applianceId, out int max))
		{
			return max;
		}
		max = -1;
		if (GameData.Main.TryGet<Appliance>(applianceId, out Appliance gdo, warn_if_fail: false) && gdo.Properties != null)
		{
			foreach (IApplianceProperty p in gdo.Properties)
			{
				if (p is CItemProvider provider)
				{
					max = provider.Maximum;
					break;
				}
			}
		}
		ProviderMaximum[applianceId] = max;
		return max;
	}

	/// <summary>The box shows the game's own colour-blind label (an active child named "Colour Blind").</summary>
	public static bool HasColourblindLabel(Component view)
	{
		ApplianceView a = view != null ? view.GetComponentInParent<ApplianceView>() : null;
		Transform root = a != null ? a.transform : view != null ? view.transform : null;
		if (root == null)
		{
			return false;
		}
		foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: false))
		{
			if (t.name == "Colour Blind" && t.gameObject.activeInHierarchy)
			{
				TMP_Text text = t.GetComponentInChildren<TMP_Text>();
				if (text == null || !string.IsNullOrEmpty(text.text))
				{
					return true;
				}
			}
		}
		return false;
	}

	/// <summary>The supply count shown now ("" = none).</summary>
	public static string ProviderLabelFor(LimitedItemSourceView view, out bool shifted)
	{
		shifted = false;
		if (!QolGate.Extras || !ExtrasSettings.CountProvidersOn || view == null || !Providers.TryGetValue(view, out int amount))
		{
			return "";
		}
		if (GameInfo.IsPreparationTime)
		{
			return ""; // vanilla sends Amount 0 at night (the box is drawn empty): no real count to show
		}
		bool colourblind = HasColourblindLabel(view);
		if (!CountUpRules.ShowProvider(amount, MaximumOf(ApplianceIdOf(view)), colourblind, ExtrasSettings.ColorblindProvidersOn))
		{
			return "";
		}
		shifted = colourblind;
		return amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}

	private static Transform LabelParent(Component view)
	{
		ApplianceView a = view.GetComponentInParent<ApplianceView>();
		return a != null ? a.transform : view.transform;
	}

	private static void DrawProvider(LimitedItemSourceView view)
	{
		string text = ProviderLabelFor(view, out bool shifted);
		ExtrasLabel label = ExtrasLabel.For(LabelParent(view), text.Length > 0);
		if (label == null)
		{
			return;
		}
		label.Show(text, ApplianceOffset + (shifted ? new Vector3(CountUpRules.ColourblindShift, 0f, 0f) : Vector3.zero), CountColour);
		if (text.Length > 0)
		{
			ProviderDraws++;
		}
	}

	// ---------------------------------------------------------------- bins

	internal static void OnBin(BinView view, BinView.ViewData data, bool gateOpen)
	{
		if (view == null)
		{
			return;
		}
		Guard(delegate
		{
			Bins[view] = data;
			if (gateOpen || ExtrasLabel.For(LabelParent(view), create: false) != null)
			{
				DrawBin(view);
			}
		});
	}

	/// <summary>The bin space shown now ("" = none).</summary>
	public static string BinLabelFor(BinView view)
	{
		if (!QolGate.Extras || !ExtrasSettings.CountBinsOn || view == null || !Bins.TryGetValue(view, out BinView.ViewData d))
		{
			return "";
		}
		int left = CountUpRules.BinSpace(d.Current, d.Capacity);
		return left < 0 ? "" : left.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}

	private static void DrawBin(BinView view)
	{
		string text = BinLabelFor(view);
		ExtrasLabel label = ExtrasLabel.For(LabelParent(view), text.Length > 0);
		if (label == null)
		{
			return;
		}
		label.Show(text, ApplianceOffset, CountColour);
		if (text.Length > 0)
		{
			BinDraws++;
		}
	}

	// ---------------------------------------------------------------- hot switch

	/// <summary>Redraws every remembered view (gate / setting changed) and forgets destroyed ones.</summary>
	public static void RedrawAll()
	{
		Guard(delegate
		{
			foreach (ItemView v in Splits.Keys.ToList())
			{
				if (v == null)
				{
					Splits.Remove(v);
					continue;
				}
				DrawItem(v);
			}
			foreach (LimitedItemSourceView v in Providers.Keys.ToList())
			{
				if (v == null)
				{
					Providers.Remove(v);
					continue;
				}
				DrawProvider(v);
			}
			foreach (BinView v in Bins.Keys.ToList())
			{
				if (v == null)
				{
					Bins.Remove(v);
					continue;
				}
				DrawBin(v);
			}
		});
	}

	/// <summary>Remembered views (self-test / diagnostics).</summary>
	public static int Tracked => Splits.Count + Providers.Count + Bins.Count;

	public static bool TracksSplit(ItemView v) => v != null && Splits.ContainsKey(v);

	public static bool TracksProvider(LimitedItemSourceView v) => v != null && Providers.ContainsKey(v);

	public static bool TracksBin(BinView v) => v != null && Bins.ContainsKey(v);
}

/// <summary>Postfix of every <c>SplittableItemView.UpdateData</c> override (the base one is empty; subclasses do not call it).</summary>
[HarmonyPatch]
internal static class CountUpSplitPatch
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		foreach (Type t in new[] { typeof(SplittableItemView), typeof(InterpolateSplittableView), typeof(ObjectsSplittableView), typeof(PositionSplittableView) })
		{
			MethodInfo m = AccessTools.DeclaredMethod(t, "UpdateData", new[] { typeof(SplittableItemView.ViewData) });
			if (m != null)
			{
				yield return m;
			}
		}
	}

	private static void Postfix(SplittableItemView __instance, SplittableItemView.ViewData __0)
	{
		CountUpViews.OnSplit(__instance, __0, QolGate.Extras);
	}
}

/// <summary>Postfix of <c>ItemView.UpdateData</c>: vanilla rewrote the process icons, append the count again.</summary>
[HarmonyPatch(typeof(ItemView), "UpdateData", new[] { typeof(ItemView.ViewData) })]
internal static class CountUpItemPatch
{
	private static void Postfix(ItemView __instance)
	{
		CountUpViews.OnItem(__instance, QolGate.Extras);
	}
}

[HarmonyPatch(typeof(LimitedItemSourceView), "UpdateData", new[] { typeof(LimitedItemSourceView.ViewData) })]
internal static class CountUpProviderPatch
{
	private static void Postfix(LimitedItemSourceView __instance, LimitedItemSourceView.ViewData __0)
	{
		CountUpViews.OnProvider(__instance, __0, QolGate.Extras);
	}
}

[HarmonyPatch(typeof(BinView), "UpdateData", new[] { typeof(BinView.ViewData) })]
internal static class CountUpBinPatch
{
	private static void Postfix(BinView __instance, BinView.ViewData __0)
	{
		CountUpViews.OnBin(__instance, __0, QolGate.Extras);
	}
}
