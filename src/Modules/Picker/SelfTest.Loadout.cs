using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker;

/// <summary>
/// Self-test of the starting loadout's modes: the "Original furniture" switch (--apcn-selftest-original=off runs the
/// new restaurant without the game's own furniture; default on = vanilla) and blueprint mode per entry (Hob: blueprint
/// letters at the door; Belt and a table: placed in the restaurant).
/// </summary>
public partial class SelfTest
{
	/// <summary>The loadout's table entry (placed in the restaurant), or null.</summary>
	private PickerEntry _loadoutTable;

	private bool _originalOffRun;

	private static bool OriginalOffRequested => string.Equals(ArgValue("--apcn-selftest-original"), "off", StringComparison.OrdinalIgnoreCase);

	/// <summary>Window controls and persistence of both modes; then configures the new-run loadout.</summary>
	private void LoadoutModeChecks(PickerEntry hob, PickerEntry belt)
	{
		PickerEntry wallpaper = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.IsDecor && !e.IsFloor);
		HashSet<int> generic = TrimOriginalFurniture.GenericFurniture();
		_loadoutTable = ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.Appliance != null && !generic.Contains(e.Id) && e.Appliance.GetProperty<CApplianceTable>(out var t) && !t.IsWaitingTable && t.MaxSeats >= 2);
		Info("loadout modes: generic furniture = " + string.Join(", ", generic.Select(TrimOriginalFurniture.Name).ToArray()) + "; test table = " + ((_loadoutTable == null) ? "none" : ApplianceRegistry.AssetName(_loadoutTable.Appliance)));
		// Default since 2026-12-14 (user): no original furniture; the switch is also F1 picker.loadout.originalFurniture.
		Check("loadout modes: defaults (original furniture off, blueprint mode off)", !StartingLoadout.OriginalFurniture && !global::PlateUpQoL.Core.Settings.Registry.PickerSettings.OriginalFurniture.Value && !StartingLoadout.IsBlueprint(hob.Id) && !StartingLoadout.IsBlueprint(belt.Id), StartingLoadout.Current.Encode());
		if (_gui != null && ApplianceGUI.IsOpen)
		{
			_gui.TestSelect(PickerCategories.StartLoadout);
			_gui.TestUpdateLoadoutHeader();
			Rect search = _gui.SearchRect;
			Rect original = _gui.OriginalFurnitureRect;
			Rect clear = _gui.ClearButtonRect;
			Check("window: \"Original furniture\" button in the Starting loadout header (top right)", _gui.OriginalFurnitureButton != null && _gui.OriginalFurnitureButton.gameObject.activeSelf && original.y < 64f && original.x > 600f, original.ToString());
			Check("window: header controls do not overlap (search | original furniture | clear | close)", search.xMax < original.xMin && original.xMax < clear.xMin && clear.xMax < 1160f - 60f, search + " " + original + " " + clear);
			Check("window: \"Original furniture\" shows its state", _gui.OriginalFurnitureLabel == LoadoutText.T("Original furniture: Off"), _gui.OriginalFurnitureLabel);
			_gui.OriginalFurnitureButton.onClick.Invoke();
			_gui.TestUpdateLoadoutHeader();
			bool onOk = StartingLoadout.OriginalFurniture && global::PlateUpQoL.Core.Settings.Registry.PickerSettings.OriginalFurniture.Value && _gui.OriginalFurnitureLabel == LoadoutText.T("Original furniture: On") && !StartingLoadout.SavedText.Contains("orig:0");
			_gui.OriginalFurnitureButton.onClick.Invoke();
			_gui.TestUpdateLoadoutHeader();
			Check("window: clicking \"Original furniture\" toggles on / off (saved, F1 setting follows)", onOk && !StartingLoadout.OriginalFurniture && !global::PlateUpQoL.Core.Settings.Registry.PickerSettings.OriginalFurniture.Value && _gui.OriginalFurnitureLabel == LoadoutText.T("Original furniture: Off") && StartingLoadout.SavedText.Contains("orig:0"), StartingLoadout.SavedText);
			ApplianceGUI.Card hobCard = _gui.Cards.FirstOrDefault((ApplianceGUI.Card c) => c.Entry == hob);
			ApplianceGUI.Card wallCard = (wallpaper == null) ? null : _gui.Cards.FirstOrDefault((ApplianceGUI.Card c) => c.Entry == wallpaper);
			Check("window: appliance cards in Starting loadout have a blueprint-mode switch, wallpapers / floors none", hobCard != null && hobCard.BlueprintButton != null && hobCard.BlueprintButton.gameObject.activeSelf && hobCard.BlueprintText.text == LoadoutText.T("Blueprint mode: Off") && (wallCard == null || wallCard.BlueprintButton == null));
			if (hobCard?.BlueprintButton != null)
			{
				hobCard.BlueprintButton.onClick.Invoke();
				Check("window: blueprint-mode switch turns it on (label and saved)", StartingLoadout.IsBlueprint(hob.Id) && hobCard.BlueprintText.text == LoadoutText.T("Blueprint mode: On") && StartingLoadout.SavedText.Contains("bp:" + hob.Id), StartingLoadout.SavedText);
				_gui.TestSelect("All");
				Check("window: no blueprint-mode switch / original-furniture button outside Starting loadout", !hobCard.BlueprintButton.gameObject.activeSelf && !_gui.OriginalFurnitureButton.gameObject.activeSelf && _gui.SearchRect.width > search.width);
				_gui.TestSelect(PickerCategories.StartLoadout);
				hobCard.BlueprintButton.onClick.Invoke();
				Check("window: blueprint-mode switch turns it off again", !StartingLoadout.IsBlueprint(hob.Id) && hobCard.BlueprintText.text == LoadoutText.T("Blueprint mode: Off"));
			}
			_gui.TestSelect("All");
		}
		RefusedChangeChecks(belt);
		// The new-run configuration: Hob ×2 as blueprints at the door, Belt ×1 and a table placed in the restaurant,
		// the wallpaper as a roll at the door; original furniture as requested on the command line.
		if (_loadoutTable != null)
		{
			StartingLoadout.Add(_loadoutTable.Id, 1);
		}
		StartingLoadout.SetBlueprint(hob.Id, on: true);
		StartingLoadout.SetBlueprint(belt.Id, on: false);
		_originalOffRun = OriginalOffRequested;
		StartingLoadout.SetOriginalFurniture(!_originalOffRun);
		string text = StartingLoadout.Current.Encode();
		StartingLoadout.ReloadFromPrefs();
		Check("loadout modes: blueprint mode and the original-furniture switch survive reloading from PlayerPrefs", StartingLoadout.Current.Encode() == text && StartingLoadout.IsBlueprint(hob.Id) && !StartingLoadout.IsBlueprint(belt.Id) && StartingLoadout.OriginalFurniture == !_originalOffRun, text);
		Check("loadout modes: blueprint mode only for entries in the loadout", StartingLoadout.SetBlueprint(123456789, on: true) == StartingLoadout.Outcome.Unchanged && !StartingLoadout.IsBlueprint(123456789));
		Info("loadout modes: this run uses original furniture " + (_originalOffRun ? "OFF" : "ON") + " (--apcn-selftest-original=" + (_originalOffRun ? "off" : "on") + ")");
	}

	/// <summary>
	/// A client whose host runs an older version (no lo_bp / lo_orig: it answers "unknown request" without a loadout):
	/// the optimistic change is taken back, the status line says why, and the host's next broadcast is not held back.
	/// Runs the client-side reply handling directly (this machine is the host, so no real client exists).
	/// </summary>
	private void RefusedChangeChecks(PickerEntry belt)
	{
		LoadoutList old = new LoadoutList();
		old.Add(belt.Id, 1);
		string hostText = old.Encode();
		string refused = null;
		Action<string> listener = delegate(string op)
		{
			refused = op;
		};
		StartingLoadout.Refused += listener;
		try
		{
			string rid = StartingLoadout.TestClientChange(hostText, PickerRequest.OpLoadoutBlueprint, belt.Id, 1);
			bool optimistic = StartingLoadout.SharedForTest.IsBlueprint(belt.Id);
			StartingLoadout.HandleReply(new PickerResult
			{
				RequestId = rid,
				Ok = false,
				Message = "unknown request " + PickerRequest.OpLoadoutBlueprint
			});
			Check("client, older host: refused blueprint mode is taken back", optimistic && !StartingLoadout.SharedForTest.IsBlueprint(belt.Id) && StartingLoadout.SharedForTest.Encode() == hostText && refused == PickerRequest.OpLoadoutBlueprint, StartingLoadout.SharedForTest.Encode() + " refused=" + refused);
			if (_gui != null)
			{
				Check("client, older host: status line says the host's version lacks the setting", _gui.StatusMessage == LoadoutText.T("The host runs an older version of this mod without this setting, so nothing changed."), _gui.StatusMessage);
			}
			refused = null;
			string rid2 = StartingLoadout.TestClientChange(hostText, PickerRequest.OpLoadoutOriginal, 0, 0);
			bool optimistic2 = !StartingLoadout.SharedForTest.OriginalFurniture;
			StartingLoadout.HandleReply(new PickerResult
			{
				RequestId = rid2,
				Ok = false,
				Message = "unknown request " + PickerRequest.OpLoadoutOriginal
			});
			// The host's next broadcast (another player's change) must show at once: nothing of ours is outstanding.
			LoadoutList next = new LoadoutList();
			next.Add(belt.Id, 2);
			StartingLoadout.HandleReply(new PickerResult
			{
				RequestId = "",
				Ok = true,
				HasLoadout = true,
				Loadout = next.Encode()
			});
			Check("client, older host: refused original-furniture switch taken back, next host broadcast not held back", optimistic2 && refused == PickerRequest.OpLoadoutOriginal && StartingLoadout.SharedForTest.OriginalFurniture && StartingLoadout.SharedForTest.Encode() == next.Encode(), StartingLoadout.SharedForTest.Encode());
		}
		finally
		{
			StartingLoadout.Refused -= listener;
			StartingLoadout.TestClientReset();
		}
	}

	// ---------------------------------------------------------------- new run

	private bool _loadoutToastsCaptured;

	/// <summary>Appliances this run brings from the HQ storage (added by <see cref="AddHqStorageItems" />).</summary>
	private readonly List<int> _storageInjected = new List<int>();

	/// <summary>
	/// HQ storage for the new run. The game's normal start (BeginRestaurant.OnUpdate) turns every appliance standing on
	/// an HQ loadout pedestal (CProvidesLoadoutItem) into a CStartingItem of the chosen layout; the self-test's
	/// InitialiseRandomRestaurant skips that step, so a run never brought any. This does the same step by hand, for
	/// every layout map on the HQ pedestals (the random start picks one of them): a Countertop (a generic piece, which
	/// "Original furniture: Off" takes out of the layout) and one appliance that is not starting furniture. Both must
	/// still arrive as parcels at the door, whatever the switch.
	/// </summary>
	private void AddHqStorageItems()
	{
		_storageInjected.Clear();
		World world = World.DefaultGameObjectInjectionWorld;
		if (world == null || GameInfo.CurrentScene != SceneType.Franchise)
		{
			Info("HQ storage items: not in the HQ (" + GameInfo.CurrentScene + ")");
			return;
		}
		HashSet<int> generic = TrimOriginalFurniture.GenericFurniture();
		HashSet<int> inLoadout = new HashSet<int>(StartingLoadout.Local.Items.Select((KeyValuePair<int, int> p) => p.Key));
		PickerEntry counter = Find("Countertop");
		PickerEntry other = Find("Freezer") ?? ApplianceRegistry.Entries.FirstOrDefault((PickerEntry e) => e.Appliance != null && !generic.Contains(e.Id) && !inLoadout.Contains(e.Id) && !SpawnPlacer.IsTable(e.Id) && e.Appliance.IsPurchasable);
		foreach (PickerEntry entry in new PickerEntry[2] { counter, other })
		{
			if (entry != null && !inLoadout.Contains(entry.Id) && !_storageInjected.Contains(entry.Id))
			{
				_storageInjected.Add(entry.Id);
			}
		}
		EntityManager em = world.EntityManager;
		int layouts = 0;
		using (EntityQuery query = em.CreateEntityQuery(typeof(CItemLayoutMap)))
		{
			using NativeArray<CItemLayoutMap> maps = query.ToComponentDataArray<CItemLayoutMap>(Allocator.Temp);
			foreach (CItemLayoutMap map in maps)
			{
				if (map.Layout == Entity.Null || !em.Exists(map.Layout) || !em.HasComponent<CStartingItem>(map.Layout))
				{
					continue;
				}
				DynamicBuffer<CStartingItem> buffer = em.GetBuffer<CStartingItem>(map.Layout);
				foreach (int id in _storageInjected)
				{
					buffer.Add(new CStartingItem
					{
						ID = id
					});
				}
				layouts++;
			}
		}
		if (layouts == 0)
		{
			_storageInjected.Clear();
		}
		Info("HQ storage items for the new run: " + string.Join(", ", _storageInjected.Select(TrimOriginalFurniture.Name).ToArray()) + " on " + layouts + " layout map(s)");
	}

	/// <summary>
	/// The starting loadout's toasts are shown 2.5 s into the new restaurant and last 3 s; with a fast load they are
	/// gone before the restaurant checks get to them. This captures toast_loadout.png as soon as they are on screen.
	/// </summary>
	private IEnumerator WatchLoadoutToasts()
	{
		int start = _historyAtStart;
		float until = Time.realtimeSinceStartup + 300f;
		while (Time.realtimeSinceStartup < until && !(GameInfo.CurrentScene == SceneType.Kitchen && SpawnToast.History.Count > start && SpawnToast.Active.Count > 0))
		{
			yield return null;
		}
		if (Time.realtimeSinceStartup >= until || SpawnToast.Canvas == null)
		{
			yield break;
		}
		// Let the rest of the loadout's toasts come in (one per blueprint and place).
		yield return new WaitForSecondsRealtime(0.6f);
		Info("loadout toasts on screen: " + SpawnToast.Active.Count);
		yield return CaptureCanvas(SpawnToast.Canvas, "toast_loadout");
		_loadoutToastsCaptured = true;
	}

	/// <summary>The new run's checks of both modes (after the starting loadout's toast checks).</summary>
	private IEnumerator LoadoutModeRunChecks()
	{
		if (!InRestaurant(out var em))
		{
			yield break;
		}
		Step("original furniture in the new run", delegate
		{
			NewRunModeChecks(em);
		});
		yield return DishReadyChecks();
		if (InRestaurant(out em))
		{
			Step("loadout modes: placement", delegate
			{
				LoadoutModePlacementChecks(em);
			});
		}
	}

	/// <summary>Right after the new restaurant was created: the layout's furniture, the placed and the blueprint entries.</summary>
	private void NewRunModeChecks(EntityManager em)
	{
		FurnitureReport report = TrimOriginalFurniture.LastReport;
		if (report == null)
		{
			Check("original furniture: the new restaurant's layout was inspected", ok: false, "no report");
			return;
		}
		Info("original furniture: " + report.Items.Count + " layout pieces; generic " + report.Count(OriginalFurnitureRules.Verdict.Removed) + " (" + Describe(report, OriginalFurnitureRules.Verdict.Removed) + "), kept for the dish " + report.Count(OriginalFurnitureRules.Verdict.DishNeeds) + " (" + Describe(report, OriginalFurnitureRules.Verdict.DishNeeds) + "), scenery " + report.Count(OriginalFurnitureRules.Verdict.Scenery) + " (" + Describe(report, OriginalFurnitureRules.Verdict.Scenery) + "); dishes " + string.Join(",", report.Dishes.Select(SourceName).ToArray()) + "; dish needs " + string.Join(", ", report.Needs.Select((KeyValuePair<int, int> p) => TrimOriginalFurniture.Name(p.Key) + "x" + p.Value).ToArray()) + "; HQ storage items " + string.Join(", ", report.StorageItems.Select(TrimOriginalFurniture.Name).ToArray()));
		Check("original furniture: switch applied as configured (" + (_originalOffRun ? "off" : "on") + ")", report.Applied == _originalOffRun);
		Check("original furniture: layout has generic furniture to judge by", report.Count(OriginalFurnitureRules.Verdict.Removed) + report.Count(OriginalFurnitureRules.Verdict.DishNeeds) > 0);
		int bufferLength = LayoutBufferLength(em);
		int created = 0;
		List<string> missing = new List<string>();
		List<string> present = new List<string>();
		// HQ storage items come as parcels on random free tiles (with "letters inside" any inside tile once the tiles
		// near the chef are taken) and get opened there: one can land on the spot of a removed layout piece.
		Dictionary<int, int> storageLeft = report.StorageItems.GroupBy((int id) => id).ToDictionary((IGrouping<int, int> g) => g.Key, (IGrouping<int, int> g) => g.Count());
		List<string> storageThere = new List<string>();
		List<string> paddedAway = new List<string>();
		// Ingredient slots ("Item Source Reservation") are consumed by the dish setup (the equipment / ingredient box
		// takes the slot's place during the first night): judged separately.
		List<FurnitureReport.Item> slots = report.Items.Where((FurnitureReport.Item i) => TrimOriginalFurniture.IsIngredientSlot(i.Appliance)).ToList();
		Check("original furniture: the kitchen's ingredient slots are kept for the dish setup (" + slots.Count + ")", slots.All((FurnitureReport.Item i) => i.Verdict != OriginalFurnitureRules.Verdict.Removed));
		Info("ingredient slots now hold: " + string.Join(", ", slots.Select((FurnitureReport.Item i) => Key(i.Position) + "=" + string.Join("+", AppliancesAt(em, i.Position).Select(TrimOriginalFurniture.Name).ToArray())).ToArray()));
		foreach (FurnitureReport.Item item in report.Items)
		{
			if (TrimOriginalFurniture.IsIngredientSlot(item.Appliance))
			{
				continue;
			}
			bool there = ApplianceAt(em, item.Appliance, item.Position);
			bool expected = !report.Applied || item.Verdict != OriginalFurnitureRules.Verdict.Removed;
			if (there)
			{
				created++;
			}
			if (expected && !there)
			{
				// Builder start padding (F1, on by default) grows the new lot and rebuilds its outdoor ground, which takes
				// the game's outdoor scenery away: that is the padding's job, not the loadout's (round 2: trees / rocks on
				// the padded lot's outer rows "missing" once the padding worked).
				if (item.Verdict == OriginalFurnitureRules.Verdict.Scenery && global::PlateUpQoL.Builder.StartPadding.Applied > 0 && !global::PlateUpQoL.Builder.StartPadding.LastIndoor.Contains(new Kitchen.Layouts.LayoutPosition(Mathf.RoundToInt(item.Position.x), Mathf.RoundToInt(item.Position.z))))
				{
					paddedAway.Add(TrimOriginalFurniture.Name(item.Appliance) + "@" + Key(item.Position));
					continue;
				}
				missing.Add(TrimOriginalFurniture.Name(item.Appliance) + "@" + Key(item.Position));
			}
			if (!expected && there)
			{
				if (storageLeft.TryGetValue(item.Appliance, out var left) && left > 0)
				{
					storageLeft[item.Appliance] = left - 1;
					storageThere.Add(TrimOriginalFurniture.Name(item.Appliance) + "@" + Key(item.Position));
				}
				else
				{
					present.Add(TrimOriginalFurniture.Name(item.Appliance) + "@" + Key(item.Position));
				}
			}
		}
		if (!_originalOffRun)
		{
			Check("original furniture on: the layout is left as it is (vanilla)", bufferLength == report.Items.Count, bufferLength + " of " + report.Items.Count);
			Check("original furniture on: every layout piece created where the game put it", missing.Count == 0 && created == report.Items.Count - slots.Count, created + "/" + (report.Items.Count - slots.Count) + "; missing " + string.Join(" ", missing.ToArray()));
		}
		else
		{
			int removed = report.Count(OriginalFurnitureRules.Verdict.Removed);
			Check("original furniture off: generic pieces taken out of the layout before creation", bufferLength == report.Items.Count - removed && removed > 0, bufferLength + " left of " + report.Items.Count + ", " + removed + " removed");
			Check("original furniture off: no generic counter / sink / table / cabinet created", present.Count == 0, string.Join(" ", present.ToArray()) + ((storageThere.Count > 0) ? (" (HQ storage item opened on a removed piece's tile: " + string.Join(" ", storageThere.ToArray()) + ")") : ""));
			if (paddedAway.Count > 0)
			{
				Info("outdoor scenery taken away by the start padding (" + global::PlateUpQoL.Builder.StartPadding.LastChange + "): " + string.Join(" ", paddedAway.ToArray()));
			}
			Check("original furniture off: dish needs and scenery created where the game put them", missing.Count == 0, string.Join(" ", missing.ToArray()));
			int replaceable = report.Items.Count((FurnitureReport.Item i) => i.Verdict == OriginalFurnitureRules.Verdict.Removed);
			int handedOut = ProvideStartingLoadout.LastReplacements.Values.Sum();
			Check("original furniture off: the removed pieces come as " + (ProvideStartingLoadout.Paid ? "original-price" : "free") + " blueprints at the door", handedOut == replaceable && ProvideStartingLoadout.LastReplacements.All((KeyValuePair<int, int> p) => FreeLetters(em, p.Key).Count((ValueTuple<Vector3, int> l) => l.Item2 == (ProvideStartingLoadout.Paid ? GameData.Main.Get<Appliance>(p.Key).PurchaseCost : 0)) >= p.Value), handedOut + "/" + replaceable + ": " + string.Join(", ", ProvideStartingLoadout.LastReplacements.Select((KeyValuePair<int, int> p) => TrimOriginalFurniture.Name(p.Key) + "x" + p.Value + " letters " + FreeLetters(em, p.Key).Count).ToArray()));
			List<string> tables = report.Items.Where((FurnitureReport.Item i) => i.Verdict == OriginalFurnitureRules.Verdict.Removed && SpawnPlacer.IsTable(i.Appliance)).Select((FurnitureReport.Item i) => Key(i.Position)).ToList();
			Info("original furniture off: removed tables at " + string.Join(" ", tables.ToArray()));
		}
		// HQ storage items arrive as parcels (CreateStartingItems), whatever the switch.
		if (report.StorageItems.Count == 0)
		{
			if (_storageInjected.Count > 0)
			{
				Check("original furniture: HQ storage items reached the new run", ok: false, "added " + string.Join(", ", _storageInjected.Select(TrimOriginalFurniture.Name).ToArray()) + ", none in the scene's starting items");
			}
			else
			{
				Skip("original furniture: HQ storage items still delivered", "this run brought no appliance from the HQ storage");
			}
		}
		else
		{
			Check("original furniture: HQ storage items reached the new run", _storageInjected.All(report.StorageItems.Contains), string.Join(", ", report.StorageItems.Select(TrimOriginalFurniture.Name).ToArray()));
			List<string> lost = new List<string>();
			foreach (IGrouping<int, int> group in report.StorageItems.GroupBy((int id) => id))
			{
				// Parcels from CreateStartingItems, or what they became (AutoOpenEnvelopes-style mods open them at once).
				// The layout's own copies of the same appliance (a Countertop kept for the dish, or all of them with
				// the switch on) are counted on top, so a layout piece cannot stand in for a lost storage item.
				int layout = report.Items.Count((FurnitureReport.Item i) => i.Appliance == group.Key && (!_originalOffRun || i.Verdict != OriginalFurnitureRules.Verdict.Removed));
				int expected = layout + group.Count();
				int n = CountParcels(em, group.Key) + CountAppliances(em, group.Key);
				Info("HQ storage item " + TrimOriginalFurniture.Name(group.Key) + ": parcels " + CountParcels(em, group.Key) + " (bonus " + CountBonusParcels(em, group.Key) + "), appliances " + CountAppliances(em, group.Key) + ", layout copies " + layout + ", storage " + group.Count());
				if (n < expected)
				{
					lost.Add(TrimOriginalFurniture.Name(group.Key) + " " + n + "/" + expected);
				}
			}
			Check("original furniture: HQ storage items still delivered (" + report.StorageItems.Count + ")", lost.Count == 0, string.Join(", ", lost.ToArray()));
		}
	}

	/// <summary>Blueprint-mode entries: free letters on the game's post tiles; others: ready furniture inside, reachable.</summary>
	private void LoadoutModePlacementChecks(EntityManager em)
	{
		SpawnPlacer placer = SpawnPlacer.For(World.DefaultGameObjectInjectionWorld);
		if (placer == null || !placer.HasDoor)
		{
			Skip("loadout modes: placement", "no restaurant door");
			return;
		}
		// The game's tile cache is not up to date in the first seconds of a new restaurant (every tile read NoRoom).
		placer.GameTiles.InvalidateTileCache();
		HashSet<(int x, int z)> post = placer.PostTileKeys();
		bool lettersInside = Preferences.Get<bool>(Pref.LettersSpawnInside);
		foreach (KeyValuePair<int, int> item in _expectedLoadout)
		{
			PickerEntry entry = ApplianceRegistry.GetEntry(item.Key);
			if (entry == null || entry.IsDecor)
			{
				continue;
			}
			string name = ApplianceRegistry.GetDisplayName(entry);
			if (StartingLoadout.Local.IsBlueprint(item.Key))
			{
				List<(Vector3 position, int price)> letters = FreeLetters(em, item.Key);
				// Removed original furniture of the same appliance also comes as letters (original furniture off).
				ProvideStartingLoadout.LastReplacements.TryGetValue(item.Key, out var replaced);
				int price = ProvideStartingLoadout.Paid ? entry.Appliance.PurchaseCost : 0;
				Check("blueprint mode: " + name + " ×" + item.Value + (replaced > 0 ? (" (+" + replaced + " replacing original furniture)") : "") + " as blueprint letters, cost " + price, letters.Count == item.Value + replaced && letters.All(((Vector3 position, int price) l) => l.price == price), string.Join(" ", letters.Select(((Vector3 position, int price) l) => Key(l.position) + "$" + l.price).ToArray()));
				Check("blueprint mode: " + name + " letters on the game's post tiles (where its own deliveries go)", letters.Count > 0 && letters.All(((Vector3 position, int price) l) => post.Contains(PlacementPlanner.Key(l.position.x, l.position.z))), string.Join(" ", letters.Select(((Vector3 position, int price) l) => Key(l.position)).ToArray()));
				Check("blueprint mode: " + name + " not placed in the restaurant", StartingLoadout.LastPlaced.All(((int id, Vector3 position) p) => p.id != item.Key));
			}
			else
			{
				List<Vector3> placed = StartingLoadout.LastPlaced.Where(((int id, Vector3 position) p) => p.id == item.Key).Select(((int id, Vector3 position) p) => p.position).ToList();
				Check("placed: " + name + " ×" + item.Value + " placed in the restaurant as furniture", placed.Count == item.Value && placed.All((Vector3 p) => ApplianceAt(em, item.Key, p)), placed.Count + " placed; " + string.Join(" ", placed.Select(Key).ToArray()));
				Check("placed: " + name + " not as a letter", FreeLetters(em, item.Key).Count == 0);
				// With the game's "letters inside" option the post tiles are the indoor floor near the players.
				Check("placed: " + name + " inside the building" + (lettersInside ? "" : ", off the post tiles"), placed.All((Vector3 p) => placer.IsInsideTile(p) && (lettersInside || !post.Contains(PlacementPlanner.Key(p.x, p.z)))), string.Join(" ", placed.Select(Key).ToArray()));
			}
		}
		// Every placed item can be used (a free side the players reach from the door) and cuts nothing off.
		TileManager tm = placer.GameTiles;
		Vector3 door = placer.FrontDoor;
		(int x, int z) entrance = PlacementPlanner.Key(door.x, door.z);
		HashSet<(int x, int z)> reach = GameReachable(tm, entrance);
		List<(int x, int z)> placedKeys = StartingLoadout.LastPlaced.Select(((int id, Vector3 position) p) => PlacementPlanner.Key(p.position.x, p.position.z)).ToList();
		List<(int x, int z)> unusable = placedKeys.Where(((int x, int z) k) => !Neighbours(k).Any(((int x, int z) n) => reach.Contains(n) && tm.CanReach(new Vector3(k.x, 0f, k.z), new Vector3(n.x, 0f, n.z)))).ToList();
		DoorCheck("placed: every placed item has a free side the players can reach from the door (TileManager)", placedKeys.Count > 0 && unusable.Count == 0, reach.Count + " walkable; unusable " + string.Join(" ", unusable.Select(((int x, int z) k) => k.ToString()).ToArray()), reach.Count);
		List<(int x, int z)> cutOff = placedKeys.SelectMany(Neighbours).Distinct().Where(((int x, int z) n) => placer.IsInsideTile(new Vector3(n.x, 0f, n.z)) && !BlocksWalking(tm, new Vector3(n.x, 0f, n.z)) && !reach.Contains(n)).ToList();
		DoorCheck("placed: no free floor next to a placed item is cut off from the door", cutOff.Count == 0, string.Join(" ", cutOff.Select(((int x, int z) k) => k.ToString()).ToArray()), reach.Count);
		Check("placed: never on the entrance tile", !placedKeys.Contains(entrance));
		if (_loadoutTable != null)
		{
			List<(int x, int z)> tableKeys = StartingLoadout.LastPlaced.Where(((int id, Vector3 position) p) => p.id == _loadoutTable.Id).Select(((int id, Vector3 position) p) => PlacementPlanner.Key(p.position.x, p.position.z)).ToList();
			Check("placed: the table has free sides for chairs", tableKeys.Count > 0 && tableKeys.All(((int x, int z) k) => Neighbours(k).Count(((int x, int z) n) => placer.IsInsideTile(new Vector3(n.x, 0f, n.z)) && !BlocksWalking(tm, new Vector3(n.x, 0f, n.z))) >= 1), string.Join(" ", tableKeys.Select(((int x, int z) k) => k.ToString()).ToArray()));
		}
	}

	/// <summary>
	/// After the first night's dish setup (HandleNewDish / GrantNecessaryAppliances): every process and every minimum
	/// ingredient of the starting dish is available (appliance, parcel or ingredient letter), whatever the switch.
	/// </summary>
	private IEnumerator DishReadyChecks()
	{
		float until = Time.realtimeSinceStartup + 20f;
		while (Time.realtimeSinceStartup < until && InRestaurant(out var em0) && Count(em0, typeof(CNewDish)) + Count(em0, typeof(CNeedsNewIngredient)) > 0)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(1f);
		if (!InRestaurant(out var em))
		{
			Skip("original furniture: the dish can be cooked", "left the restaurant");
			yield break;
		}
		FurnitureReport report = TrimOriginalFurniture.LastReport;
		if (report == null || report.Dishes.Count == 0)
		{
			Skip("original furniture: the dish can be cooked", "no starting dish found");
			yield break;
		}
		Step("dish ready", delegate
		{
			HashSet<int> processes = new HashSet<int>();
			HashSet<int> applianceIds = new HashSet<int>();
			foreach (int id in AllApplianceIds(em))
			{
				applianceIds.Add(id);
				if (GameData.Main.TryGet<Appliance>(id, out var appliance, warn_if_fail: false) && appliance?.Processes != null)
				{
					foreach (Appliance.ApplianceProcesses process in appliance.Processes)
					{
						if (process.Validity != ProcessValidity.DoesNotRegister && process.Process != null)
						{
							processes.Add(process.Process.ID);
						}
					}
				}
			}
			HashSet<int> items = ProvidedItems(em);
			foreach (int dishId in report.Dishes)
			{
				Dish dish = GameData.Main.Get<Dish>(dishId);
				List<string> noProcess = dish.RequiredProcesses.Where((Process p) => p != null && !processes.Contains(p.ID)).Select((Process p) => p.name).ToList();
				List<string> noIngredient = dish.MinimumIngredients.Where((Item i) => i != null && !items.Contains(i.ID) && (i.DedicatedProvider == null || !applianceIds.Contains(i.DedicatedProvider.ID))).Select((Item i) => i.name).ToList();
				string mode = _originalOffRun ? "off" : "on";
				Check("original furniture " + mode + ": " + SourceName(dishId) + " - every required process has an appliance or parcel", noProcess.Count == 0, string.Join(", ", noProcess.ToArray()));
				Check("original furniture " + mode + ": " + SourceName(dishId) + " - every minimum ingredient has a provider or parcel", noIngredient.Count == 0, string.Join(", ", noIngredient.ToArray()));
			}
			List<string> parcels = new List<string>();
			using (EntityQuery query = em.CreateEntityQuery(typeof(CLetterAppliance)))
			{
				using NativeArray<CLetterAppliance> letters = query.ToComponentDataArray<CLetterAppliance>(Allocator.Temp);
				parcels.AddRange(letters.Select((CLetterAppliance l) => TrimOriginalFurniture.Name(l.ApplianceID)));
			}
			Info("dish ready: appliance parcels now " + string.Join(", ", parcels.ToArray()) + "; ingredient letters " + Count(em, typeof(CLetterIngredient)));
		});
	}

	/// <summary>The modes over the request channel (lo_bp / lo_orig), looped back: the host applies them, the reply carries them.</summary>
	private IEnumerator LoadoutModeChannelChecks(PickerEntry belt)
	{
		if (PickerNet.IsClient || belt == null || StartingLoadout.Count(belt.Id) == 0)
		{
			yield break;
		}
		bool before = StartingLoadout.IsBlueprint(belt.Id);
		PickerResult reply = null;
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutBlueprint,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = belt.Id,
			Count = before ? 0 : 1
		}, delegate(PickerResult r)
		{
			reply = r;
		});
		Check("loadout over the request channel: lo_bp switches blueprint mode, reply carries it", StartingLoadout.IsBlueprint(belt.Id) == !before && reply != null && reply.HasLoadout && LoadoutList.Parse(reply.Loadout).IsBlueprint(belt.Id) == !before, (reply == null) ? "no reply" : reply.Loadout);
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutBlueprint,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = belt.Id,
			Count = before ? 1 : 0
		}, null);
		bool original = StartingLoadout.OriginalFurniture;
		PickerResult reply2 = null;
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutOriginal,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Count = original ? 0 : 1
		}, delegate(PickerResult r)
		{
			reply2 = r;
		});
		Check("loadout over the request channel: lo_orig switches original furniture, reply carries it", StartingLoadout.OriginalFurniture == !original && reply2 != null && reply2.HasLoadout && LoadoutList.Parse(reply2.Loadout).OriginalFurniture == !original, (reply2 == null) ? "no reply" : reply2.Loadout);
		yield return SendAndWait(new PickerRequest
		{
			Op = PickerRequest.OpLoadoutOriginal,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Count = original ? 1 : 0
		}, null);
		Check("loadout over the request channel: both undone", StartingLoadout.IsBlueprint(belt.Id) == before && StartingLoadout.OriginalFurniture == original, StartingLoadout.Local.Encode());
	}

	// ---------------------------------------------------------------- helpers

	private static string Describe(FurnitureReport report, OriginalFurnitureRules.Verdict verdict)
	{
		return string.Join(", ", (from i in report.Items
			where i.Verdict == verdict
			group i by i.Appliance into g
			select TrimOriginalFurniture.Name(g.Key) + "x" + g.Count()).ToArray());
	}

	private static string Key(Vector3 p)
	{
		(int x, int z) k = PlacementPlanner.Key(p.x, p.z);
		return k.x + "," + k.z;
	}

	private static int Count(EntityManager em, Type type)
	{
		using EntityQuery query = em.CreateEntityQuery(type);
		return query.CalculateEntityCount();
	}

	private static int LayoutBufferLength(EntityManager em)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(SSceneData), typeof(CLayoutAppliancePlacement));
		if (query.IsEmptyIgnoreFilter)
		{
			return -1;
		}
		return em.GetBuffer<CLayoutAppliancePlacement>(query.GetSingletonEntity()).Length;
	}

	/// <summary>An appliance (created, or still waiting to be created) with this ID or its weak variant on the tile.</summary>
	private static bool ApplianceAt(EntityManager em, int applianceId, Vector3 position)
	{
		HashSet<int> ids = new HashSet<int> { applianceId };
		if (GameData.Main.TryGet<Appliance>(applianceId, out var appliance, warn_if_fail: false) && appliance?.WeakVariant != null)
		{
			ids.Add(appliance.WeakVariant.ID);
		}
		(int x, int z) key = PlacementPlanner.Key(position.x, position.z);
		using (EntityQuery query = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition)))
		{
			using NativeArray<CAppliance> apps = query.ToComponentDataArray<CAppliance>(Allocator.Temp);
			using NativeArray<CPosition> positions = query.ToComponentDataArray<CPosition>(Allocator.Temp);
			for (int i = 0; i < apps.Length; i++)
			{
				if (ids.Contains(apps[i].ID) && PlacementPlanner.Key(positions[i].Position.x, positions[i].Position.z) == key)
				{
					return true;
				}
			}
		}
		using (EntityQuery query2 = em.CreateEntityQuery(typeof(CCreateAppliance), typeof(CPosition)))
		{
			using NativeArray<CCreateAppliance> creates = query2.ToComponentDataArray<CCreateAppliance>(Allocator.Temp);
			using NativeArray<CPosition> positions2 = query2.ToComponentDataArray<CPosition>(Allocator.Temp);
			for (int j = 0; j < creates.Length; j++)
			{
				if (ids.Contains(creates[j].ID) && PlacementPlanner.Key(positions2[j].Position.x, positions2[j].Position.z) == key)
				{
					return true;
				}
			}
		}
		return false;
	}

	/// <summary>IDs of the appliances (created or waiting) on a tile.</summary>
	private static List<int> AppliancesAt(EntityManager em, Vector3 position)
	{
		(int x, int z) key = PlacementPlanner.Key(position.x, position.z);
		List<int> ids = new List<int>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition)))
		{
			using NativeArray<CAppliance> apps = query.ToComponentDataArray<CAppliance>(Allocator.Temp);
			using NativeArray<CPosition> positions = query.ToComponentDataArray<CPosition>(Allocator.Temp);
			for (int i = 0; i < apps.Length; i++)
			{
				if (PlacementPlanner.Key(positions[i].Position.x, positions[i].Position.z) == key)
				{
					ids.Add(apps[i].ID);
				}
			}
		}
		return ids;
	}

	private static int CountAppliances(EntityManager em, int applianceId)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(CAppliance));
		using NativeArray<CAppliance> apps = query.ToComponentDataArray<CAppliance>(Allocator.Temp);
		return apps.Count((CAppliance a) => a.ID == applianceId);
	}

	private static int CountBonusParcels(EntityManager em, int applianceId)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(CLetterAppliance), typeof(CreateStartingItems.CIsBonusItem));
		using NativeArray<CLetterAppliance> letters = query.ToComponentDataArray<CLetterAppliance>(Allocator.Temp);
		return letters.Count((CLetterAppliance l) => l.ApplianceID == applianceId);
	}

	private static int CountParcels(EntityManager em, int applianceId)
	{
		using EntityQuery query = em.CreateEntityQuery(typeof(CLetterAppliance));
		using NativeArray<CLetterAppliance> letters = query.ToComponentDataArray<CLetterAppliance>(Allocator.Temp);
		return letters.Count((CLetterAppliance l) => l.ApplianceID == applianceId);
	}

	/// <summary>Unopened blueprint letters of an appliance (position, price) plus opened blueprints lying around.</summary>
	private static List<(Vector3 position, int price)> FreeLetters(EntityManager em, int applianceId)
	{
		List<(Vector3, int)> list = new List<(Vector3, int)>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CLetterBlueprint), typeof(CPosition)))
		{
			using NativeArray<CLetterBlueprint> letters = query.ToComponentDataArray<CLetterBlueprint>(Allocator.Temp);
			using NativeArray<CPosition> positions = query.ToComponentDataArray<CPosition>(Allocator.Temp);
			for (int i = 0; i < letters.Length; i++)
			{
				if (letters[i].ApplianceID == applianceId)
				{
					list.Add((positions[i].Position, letters[i].Price));
				}
			}
		}
		using (EntityQuery opened = em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale), typeof(CPosition)))
		{
			using NativeArray<CApplianceBlueprint> blueprints = opened.ToComponentDataArray<CApplianceBlueprint>(Allocator.Temp);
			using NativeArray<CForSale> prices = opened.ToComponentDataArray<CForSale>(Allocator.Temp);
			using NativeArray<CPosition> positions2 = opened.ToComponentDataArray<CPosition>(Allocator.Temp);
			for (int j = 0; j < blueprints.Length; j++)
			{
				if (blueprints[j].Appliance == applianceId)
				{
					list.Add((positions2[j].Position, prices[j].Price));
				}
			}
		}
		return list;
	}

	/// <summary>Appliances, parcels and appliances waiting to be created, by appliance ID.</summary>
	private static List<int> AllApplianceIds(EntityManager em)
	{
		List<int> ids = new List<int>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CAppliance)))
		{
			using NativeArray<CAppliance> apps = query.ToComponentDataArray<CAppliance>(Allocator.Temp);
			ids.AddRange(apps.Select((CAppliance a) => a.ID));
		}
		using (EntityQuery query2 = em.CreateEntityQuery(typeof(CLetterAppliance)))
		{
			using NativeArray<CLetterAppliance> letters = query2.ToComponentDataArray<CLetterAppliance>(Allocator.Temp);
			ids.AddRange(letters.Select((CLetterAppliance l) => l.ApplianceID));
		}
		using (EntityQuery query3 = em.CreateEntityQuery(typeof(CCreateAppliance)))
		{
			using NativeArray<CCreateAppliance> creates = query3.ToComponentDataArray<CCreateAppliance>(Allocator.Temp);
			ids.AddRange(creates.Select((CCreateAppliance c) => c.ID));
		}
		return ids;
	}

	/// <summary>Items the restaurant provides (item providers, variable providers, ingredient letters), like HandleNewDish.</summary>
	private static HashSet<int> ProvidedItems(EntityManager em)
	{
		HashSet<int> items = new HashSet<int>();
		using (EntityQuery query = em.CreateEntityQuery(typeof(CItemProvider)))
		{
			using NativeArray<CItemProvider> providers = query.ToComponentDataArray<CItemProvider>(Allocator.Temp);
			foreach (CItemProvider provider in providers)
			{
				items.Add(provider.ProvidedItem);
			}
		}
		using (EntityQuery query2 = em.CreateEntityQuery(typeof(CVariableProvider)))
		{
			using NativeArray<CVariableProvider> variable = query2.ToComponentDataArray<CVariableProvider>(Allocator.Temp);
			foreach (CVariableProvider v in variable)
			{
				items.Add(v.Provide1);
				items.Add(v.Provide2);
				items.Add(v.Provide3);
			}
		}
		using (EntityQuery query3 = em.CreateEntityQuery(typeof(CLetterIngredient)))
		{
			using NativeArray<CLetterIngredient> letters = query3.ToComponentDataArray<CLetterIngredient>(Allocator.Temp);
			foreach (CLetterIngredient l in letters)
			{
				items.Add(l.IngredientID);
			}
		}
		items.Remove(0);
		return items;
	}
}
