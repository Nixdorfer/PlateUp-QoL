using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Extras.Logic;
using UnityEngine;

namespace PlateUpQoL.Extras.View;

/// <summary>
/// Price tags of the yard sale, on every player's machine: an appliance view the game marks for deletion (vanilla
/// <c>ApplianceView.ViewData.MarkedForDeletion</c>, the bin icon) whose kind is in the host's <c>ys.prices</c> table gets "$N" above
/// it. Same rule as the sale (the host computed the table with <see cref="YardSaleRules.SellPrice(in YardSaleFacts, int)"/>), no
/// component, no view data of our own. Drawn by <see cref="ExtrasOverlay"/>.
/// </summary>
public static class YardSaleTags
{
	public static readonly Color TagColour = new Color(1f, 0.85f, 0.2f, 1f);

	/// <summary>Offset of a tag above the appliance (world): over the vanilla bin icon.</summary>
	public static readonly Vector3 TagOffset = new Vector3(0f, 1.6f, -0.35f);

	private static readonly Dictionary<int, int> Prices = new Dictionary<int, int>();

	private static AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> _data;

	private static bool _dataFailed;

	private static readonly List<ApplianceView> Tagged = new List<ApplianceView>();

	/// <summary>Tables received (self-test).</summary>
	public static int Received;

	public static string LastPayload;

	public static int Percent;

	public static void Subscribe()
	{
		QolNet.Subscribe(ModuleIds.Extras, QolNetTopics.YsPrices, OnTable);
	}

	private static void OnTable(string payload)
	{
		if (!YardSaleRules.TryParseTable(payload, out int percent, out Dictionary<int, int> prices))
		{
			return;
		}
		Received++;
		LastPayload = payload;
		Percent = percent;
		Prices.Clear();
		foreach (KeyValuePair<int, int> kv in prices)
		{
			Prices[kv.Key] = kv.Value;
		}
	}

	/// <summary>Price of a kind in the latest table, 0 = none.</summary>
	public static int PriceOf(int kind) => Prices.TryGetValue(kind, out int p) ? p : 0;

	public static int TableCount => Prices.Count;

	private static bool Refs()
	{
		if (_data != null)
		{
			return true;
		}
		if (_dataFailed)
		{
			return false;
		}
		try
		{
			_data = AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");
			return true;
		}
		catch (Exception ex)
		{
			_dataFailed = true;
			ExtrasModule.Warn("appliance view data access failed: " + ex.Message);
			return false;
		}
	}

	/// <summary>Tags are drawn now: gate + F1 on, in a restaurant during preparation.</summary>
	public static bool Active()
	{
		return QolGate.Extras && ExtrasSettings.YardSaleOn && GameInfo.CurrentScene == SceneType.Kitchen && GameInfo.IsPreparationTime;
	}

	/// <summary>The tag an appliance view should show now ("" = none).</summary>
	public static string TagFor(ApplianceView view)
	{
		if (view == null || !Refs() || view.IsBeingDestroyed)
		{
			return "";
		}
		ApplianceView.ViewData d = _data(view);
		return d.MarkedForDeletion ? YardSaleRules.TagText(PriceOf(d.ApplianceID)) : "";
	}

	/// <summary>One pass over the appliance views (4 Hz, from the overlay).</summary>
	internal static void Scan(bool active)
	{
		if (!active)
		{
			Clear();
			return;
		}
		Tagged.RemoveAll(v => v == null);
		HashSet<ApplianceView> now = new HashSet<ApplianceView>();
		foreach (ApplianceView view in UnityEngine.Object.FindObjectsOfType<ApplianceView>())
		{
			string tag = TagFor(view);
			ExtrasLabel label = ExtrasLabel.For(view.transform, tag.Length > 0, ExtrasLabel.TagObjectName);
			if (label == null)
			{
				continue;
			}
			label.Show(tag, TagOffset, TagColour);
			if (tag.Length > 0)
			{
				now.Add(view);
			}
		}
		foreach (ApplianceView v in Tagged)
		{
			if (v != null && !now.Contains(v))
			{
				ExtrasLabel.For(v.transform, create: false, ExtrasLabel.TagObjectName)?.Hide();
			}
		}
		Tagged.Clear();
		Tagged.AddRange(now);
	}

	internal static void Clear()
	{
		foreach (ApplianceView v in Tagged)
		{
			if (v != null)
			{
				ExtrasLabel.For(v.transform, create: false, ExtrasLabel.TagObjectName)?.Hide();
			}
		}
		Tagged.Clear();
	}

	/// <summary>Views showing a tag now (self-test).</summary>
	public static IReadOnlyList<ApplianceView> TaggedViews => Tagged.Where(v => v != null).ToList();
}

/// <summary>
/// The end-of-day money row of the yard sale: its identifier is the Bin appliance (as TrashToCash / YardSale), so vanilla names it
/// "Bin"; while that popup is built with a Bin row, a row labelled with the Bin's name is renamed to the localised "Yard sale".
/// Off = the vanilla "Bin" row.
/// </summary>
[HarmonyPatch(typeof(EndOfDayPopupView), "FirstUpdate")]
internal static class YardSaleRowPatch
{
	/// <summary>The popup being built has a yard sale row (between Prefix and Postfix of FirstUpdate).</summary>
	internal static bool Building;

	/// <summary>Rows renamed since start (self-test).</summary>
	internal static int Renamed;

	private static void Prefix(EndOfDayPopupView.ViewData view_data)
	{
		Building = false;
		if (!QolGate.Extras)
		{
			return;
		}
		try
		{
			Building = view_data.Identifiers.Contains(YardSaleRules.MoneyRowId);
		}
		catch (Exception)
		{
			Building = false;
		}
	}

	private static void Postfix()
	{
		Building = false;
		_ = QolGate.Extras;
	}

	/// <summary>The row label (pure decision, also called by the self-test).</summary>
	internal static string Rename(string text)
	{
		if (!QolGate.Extras || string.IsNullOrEmpty(text))
		{
			return text;
		}
		string bin = GameData.Main != null && GameData.Main.TryGet<Appliance>(YardSaleRules.MoneyRowId, out Appliance gdo, warn_if_fail: false) ? gdo.Name : null;
		return bin != null && text == bin ? QolText.T("extras.yardSale.row") : text;
	}

	[HarmonyPatch(typeof(EndOfDayPopupView), "AddRow")]
	internal static class AddRowPatch
	{
		private static void Prefix(ref string text)
		{
			if (!QolGate.Extras || !Building)
			{
				return;
			}
			string renamed = Rename(text);
			if (!ReferenceEquals(renamed, text))
			{
				text = renamed;
				Renamed++;
			}
		}
	}
}
