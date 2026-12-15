using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kitchen;
using PlateUpQoL.Cards.Customs;
using KitchenData;
using KitchenLib.Utils;
using UnityEngine;

namespace PlateUpQoL.Cards.Helpers;

internal static class UnlockHelpers
{
	private static GameData _catalogData;

	private static object _catalogObjects;

	private static int _catalogObjectCount = -1;

	private static int _catalogRevision;

	private static int _presentationGrouping = int.MinValue;

	private static Locale _presentationLocale = (Locale)(-2147483648);

	private static Locale _presentationFallbackLocale = (Locale)(-2147483648);

	private static readonly Dictionary<int, Unlock> UnlockByID = new Dictionary<int, Unlock>();

	private static readonly Dictionary<int, string> ModNames = new Dictionary<int, string>();

	private static readonly Dictionary<int, string> CardGroups = new Dictionary<int, string>();

	private static Dictionary<int, DependencyPlanner.Node> _dependencyNodes;

	private static Dictionary<int, HashSet<int>> _reverseBlockers;

	private static Unlock[] _allUnlocks = Array.Empty<Unlock>();

	private static Unlock[] _unmoddedUnlocks = Array.Empty<Unlock>();

	private static Unlock[] _moddedUnlocks = Array.Empty<Unlock>();

	private static Unlock[] _displayUnlocks = Array.Empty<Unlock>();

	internal static int CatalogRevision
	{
		get
		{
			EnsurePresentation();
			return _catalogRevision;
		}
	}

	internal static void InvalidateCatalog()
	{
		_catalogObjectCount = -1;
		_presentationGrouping = int.MinValue;
		_dependencyNodes = null;
		_reverseBlockers = null;
		_catalogRevision++;
	}

	internal static void NotifyRegisteredPagesChanged()
	{
		_catalogRevision++;
	}

	private static void EnsureIndex()
	{
		GameData main = GameData.Main;
		int valueOrDefault = (main?.Objects?.Count).GetValueOrDefault();
		if ((object)main == _catalogData && main?.Objects == _catalogObjects && valueOrDefault == _catalogObjectCount)
		{
			return;
		}
		_catalogData = main;
		_catalogObjects = main?.Objects;
		_catalogObjectCount = valueOrDefault;
		UnlockByID.Clear();
		ModNames.Clear();
		CardGroups.Clear();
		_dependencyNodes = null;
		_reverseBlockers = null;
		if (main?.Objects != null)
		{
			foreach (KeyValuePair<int, GameDataObject> @object in main.Objects)
			{
				if (@object.Value is Unlock { ID: not 0 } unlock && unlock.ID == @object.Key)
				{
					UnlockByID[unlock.ID] = unlock;
					if (ResolveModName(unlock.ID, out var modName))
					{
						ModNames[unlock.ID] = modName;
					}
				}
			}
		}
		_presentationGrouping = int.MinValue;
		_catalogRevision++;
	}

	private static void EnsurePresentation()
	{
		EnsureIndex();
		int num = ReadPreference("dishCardsGrouping", 0);
		Locale currentLocale = Localisation.CurrentLocale;
		Locale fallbackLocale = Localisation.FallbackLocale;
		if (_presentationGrouping == num && _presentationLocale == currentLocale && _presentationFallbackLocale == fallbackLocale)
		{
			return;
		}
		_presentationGrouping = num;
		_presentationLocale = currentLocale;
		_presentationFallbackLocale = fallbackLocale;
		CardGroups.Clear();
		foreach (Unlock value in UnlockByID.Values)
		{
			CardGroups[value.ID] = BuildCardGroup(value, num);
		}
		_allUnlocks = (from unlock in UnlockByID.Values
			group unlock by CardGroups[unlock.ID] into @group
			orderby @group.Count() descending
			select @group).ThenBy((IGrouping<string, Unlock> group) => group.Key, StringComparer.Ordinal).SelectMany((IGrouping<string, Unlock> group) => group.OrderBy((Unlock unlock) => unlock.ID)).ToArray();
		_unmoddedUnlocks = _allUnlocks.Where((Unlock unlock) => !ModNames.ContainsKey(unlock.ID)).ToArray();
		_moddedUnlocks = _allUnlocks.Where((Unlock unlock) => ModNames.ContainsKey(unlock.ID)).ToArray();
		_displayUnlocks = _allUnlocks.Where(IsDisplayableCore).ToArray();
		_catalogRevision++;
	}

	internal static bool IsModded(int id, out string modName)
	{
		EnsureIndex();
		if (ModNames.TryGetValue(id, out modName))
		{
			return true;
		}
		if (!UnlockByID.ContainsKey(id))
		{
			return ResolveModName(id, out modName);
		}
		return false;
	}

	private static bool ResolveModName(int id, out string modName)
	{
		modName = null;
		if (GameData.Main?.Objects == null)
		{
			return false;
		}
		// CodelessModInterop is optional: look it up at runtime instead of linking against it.
		// Cards added through KitchenLib are recognised by their custom GDO registration.
		if (!SafeTryGetModdedGdoName(id, out modName) && !TryGetKitchenLibModName(id, out modName))
		{
			return false;
		}
		if (string.IsNullOrWhiteSpace(modName))
		{
			modName = "Modded";
		}
		return true;
	}

	private static bool SafeTryGetModdedGdoName(int id, out string modName)
	{
		try
		{
			return TryGetModdedGdoName(id, out modName);
		}
		catch (Exception)
		{
			modName = null;
			return false;
		}
	}

	private static bool TryGetKitchenLibModName(int id, out string modName)
	{
		modName = null;
		try
		{
			KitchenLib.Customs.CustomGameDataObject custom = GDOUtils.GetCustomGameDataObject(id);
			if (custom == null)
			{
				return false;
			}
			modName = string.IsNullOrWhiteSpace(custom.ModName) ? custom.ModID : custom.ModName;
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static System.Reflection.MethodInfo _tryGetModdedGdo;

	private static bool _tryGetModdedGdoResolved;

	private static bool TryGetModdedGdoName(int id, out string modName)
	{
		modName = null;
		if (!_tryGetModdedGdoResolved)
		{
			_tryGetModdedGdoResolved = true;
			System.Type registry = HarmonyLib.AccessTools.TypeByName("CodelessModInterop.ModdedResourceRegistry");
			System.Reflection.MethodInfo method = (registry != null) ? HarmonyLib.AccessTools.Method(registry, "TryGetModdedGDO") : null;
			_tryGetModdedGdo = ((method != null && method.IsGenericMethodDefinition) ? method.MakeGenericMethod(typeof(GameDataObject)) : method);
		}
		if (_tryGetModdedGdo == null)
		{
			return false;
		}
		object[] args = new object[4] { id, null, null, false };
		if (_tryGetModdedGdo.GetParameters().Length == 3)
		{
			args = new object[3] { id, null, null };
		}
		bool found = (bool)_tryGetModdedGdo.Invoke(null, args);
		modName = args[2] as string;
		return found;
	}

	internal static bool IsModded(GameDataObject gdo, out string modName)
	{
		modName = null;
		if (gdo != null)
		{
			return IsModded(gdo.ID, out modName);
		}
		return false;
	}

	internal static bool TryGetUnlock(int id, out Unlock unlock)
	{
		EnsureIndex();
		if (_catalogData?.Objects != null && _catalogData.Objects.TryGetValue(id, out var value) && value is Unlock unlock2 && unlock2.ID == id && id != 0)
		{
			if (!UnlockByID.TryGetValue(id, out unlock) || (object)unlock != unlock2)
			{
				InvalidateCatalog();
				EnsureIndex();
			}
			return UnlockByID.TryGetValue(id, out unlock);
		}
		if (UnlockByID.ContainsKey(id))
		{
			InvalidateCatalog();
			EnsureIndex();
		}
		unlock = null;
		return false;
	}

	internal static bool IsValidUnlock(int id)
	{
		Unlock unlock;
		return TryGetUnlock(id, out unlock);
	}

	internal static IEnumerable<Unlock> GetAllUnlocksEnumerable()
	{
		EnsurePresentation();
		return _allUnlocks;
	}

	internal static IEnumerable<Unlock> GetAllUnmoddedUnlocksEnumerable()
	{
		EnsurePresentation();
		return _unmoddedUnlocks;
	}

	internal static IEnumerable<Unlock> GetAllModdedUnlocksEnumerable()
	{
		EnsurePresentation();
		return _moddedUnlocks;
	}

	internal static IEnumerable<Unlock> GetDisplayUnlocksEnumerable()
	{
		EnsurePresentation();
		return _displayUnlocks;
	}

	internal static bool IsDisplayableUnlock(Unlock unlock)
	{
		if (unlock != null && TryGetUnlock(unlock.ID, out var unlock2))
		{
			return IsDisplayableCore(unlock2);
		}
		return false;
	}

	private static bool IsDisplayableCore(Unlock unlock)
	{
		if (GDOUtils.GetCustomGameDataObject(unlock.ID) is VariableParameterUnlockCard)
		{
			return false;
		}
		return (UnityEngine.Object)(object)GetDisplayInfo(unlock) != null;
	}

	private static bool HasDisplayName(UnlockInfo info)
	{
		if ((UnityEngine.Object)(object)info != null && !string.IsNullOrWhiteSpace(info.Name))
		{
			return info.Name.Trim() != "?";
		}
		return false;
	}

	private static UnlockInfo GetDisplayInfo(Unlock unlock)
	{
		if (unlock == null)
		{
			return null;
		}
		UnlockInfo unlockInfo = TryGetInfo(unlock, Localisation.CurrentLocale);
		if (HasDisplayName(unlockInfo))
		{
			return unlockInfo;
		}
		if (HasDisplayName(unlock.Localisation))
		{
			return unlock.Localisation;
		}
		if (unlock.Info == null)
		{
			return null;
		}
		unlockInfo = TryGetInfo(unlock, Locale.English);
		if (HasDisplayName(unlockInfo))
		{
			return unlockInfo;
		}
		try
		{
			foreach (Locale item in from locale in unlock.Info.GetLocales()
				orderby (int)locale
				select locale)
			{
				unlockInfo = TryGetInfo(unlock, item);
				if (HasDisplayName(unlockInfo))
				{
					return unlockInfo;
				}
			}
		}
		catch (NullReferenceException)
		{
		}
		return null;
	}

	private static UnlockInfo TryGetInfo(Unlock unlock, Locale locale)
	{
		try
		{
			return unlock.Info?.Get(locale);
		}
		catch (NullReferenceException)
		{
			return null;
		}
	}

	internal static string GetDisplayName(Unlock unlock)
	{
		if (unlock == null)
		{
			return CMText.Choose("Unknown card", "未知卡片", "Unbekannte Karte");
		}
		return GetDisplayInfo(unlock)?.Name ?? unlock.ID.ToString(CultureInfo.InvariantCulture);
	}

	internal static string GetDisplayDescription(Unlock unlock)
	{
		return GetDisplayInfo(unlock)?.Description ?? string.Empty;
	}

	internal static string GetCardGroup(Unlock unlock)
	{
		if (unlock == null)
		{
			return string.Empty;
		}
		EnsurePresentation();
		if (!CardGroups.TryGetValue(unlock.ID, out var value))
		{
			return BuildCardGroup(unlock, _presentationGrouping);
		}
		return value;
	}

	private static string BuildCardGroup(Unlock unlock, int grouping)
	{
		string value;
		string text = (ModNames.TryGetValue(unlock.ID, out value) ? value : "Vanilla");
		if (grouping == 1)
		{
			text = text + ":" + ((unlock is Dish dish) ? dish.Type.ToString() : "UnlockCard");
		}
		return text + $":{unlock.UnlockGroup}:{unlock.CardType}";
	}

	private static T ReadPreference<T>(string key, T defaultValue)
	{
		// On a client the host's settings are shown and edited (request channel).
		if (Net.CardsNet.TryReadMirror<T>(key, out var mirrored))
		{
			return mirrored;
		}
		if (CardsModule.PrefManager == null || !CardsModule.PrefManager.TryGet<T>(key, out var value))
		{
			return defaultValue;
		}
		return value;
	}

	internal static bool GetEnabledState(Unlock unlock)
	{
		if (unlock != null)
		{
			return ReadPreference(unlock.ID.ToString(CultureInfo.InvariantCulture), GetDefaultEnabledState(unlock));
		}
		return false;
	}

	internal static bool GetAutoAddState(Unlock unlock)
	{
		if (unlock != null)
		{
			return ReadPreference(unlock.ID + "_AutoAdd", defaultValue: false);
		}
		return false;
	}

	private static void EnsureDependencyNodes()
	{
		EnsureIndex();
		if (_dependencyNodes != null)
		{
			return;
		}
		_dependencyNodes = new Dictionary<int, DependencyPlanner.Node>();
		_reverseBlockers = new Dictionary<int, HashSet<int>>();
		foreach (Unlock value2 in UnlockByID.Values)
		{
			IEnumerable<Unlock> requires = value2.Requires;
			int[] requires2 = (requires ?? Enumerable.Empty<Unlock>()).Select((Unlock requirement) => requirement?.ID ?? 0).ToArray();
			requires = value2.BlockedBy;
			int[] array = (from blocker in requires ?? Enumerable.Empty<Unlock>()
				where blocker != null
				select blocker.ID).ToArray();
			_dependencyNodes[value2.ID] = new DependencyPlanner.Node(value2.ID, requires2, array, GetDefaultEnabledState(value2));
			int[] array2 = array;
			foreach (int key in array2)
			{
				if (!_reverseBlockers.TryGetValue(key, out var value))
				{
					value = new HashSet<int>();
					_reverseBlockers.Add(key, value);
				}
				value.Add(value2.ID);
			}
		}
	}

	internal static DependencyPlanner.Result PlanAutoAdd(IEnumerable<int> startingIDs)
	{
		EnsureDependencyNodes();
		return DependencyPlanner.Plan(_dependencyNodes, from unlock in GetAllUnlocksEnumerable().Where(GetAutoAddState)
			select unlock.ID, startingIDs, ReadPreference("AddRemoveValidityCheck", defaultValue: true));
	}

	internal static bool GetRequirementsAutoAddState(Unlock unlock)
	{
		return CheckSelectedRequirements(unlock, BeginRestaurantPatchController.GetKnownStartingUnlockIDs(), validateCombinations: true);
	}

	private static bool CheckSelectedRequirements(Unlock unlock, HashSet<int> starting, bool validateCombinations)
	{
		if (unlock == null || !TryGetUnlock(unlock.ID, out var _))
		{
			return false;
		}
		EnsureDependencyNodes();
		HashSet<int> visiting = new HashSet<int>();
		HashSet<int> completed = new HashSet<int>();
		return Visit(unlock.ID);
		bool Visit(int id)
		{
			if (starting.Contains(id) || completed.Contains(id))
			{
				return true;
			}
			if (!visiting.Add(id) || !_dependencyNodes.TryGetValue(id, out var value))
			{
				return false;
			}
			int[] requires = value.Requires;
			foreach (int num in requires)
			{
				if (!starting.Contains(num) || num == 0 || !UnlockByID.ContainsKey(num))
				{
					if (!UnlockByID.TryGetValue(num, out var value2) || !GetAutoAddState(value2))
					{
						if (validateCombinations)
						{
							return false;
						}
					}
					else if ((validateCombinations && (!GetDefaultEnabledState(value2) || IsBlockedForAutoAdd(value2, starting))) || !Visit(num))
					{
						return false;
					}
				}
			}
			visiting.Remove(id);
			completed.Add(id);
			return true;
		}
	}

	internal static bool GetBlockedBysAutoAddState(Unlock unlock)
	{
		if (unlock != null)
		{
			return IsBlockedForAutoAdd(unlock, BeginRestaurantPatchController.GetKnownStartingUnlockIDs());
		}
		return false;
	}

	private static bool IsBlockedForAutoAdd(Unlock unlock, HashSet<int> starting)
	{
		EnsureDependencyNodes();
		if (_dependencyNodes.TryGetValue(unlock.ID, out var value) && value.BlockedBy.Any(IsSelected))
		{
			return true;
		}
		if (_reverseBlockers.TryGetValue(unlock.ID, out var value2))
		{
			return value2.Any(IsSelected);
		}
		return false;
		bool IsSelected(int id)
		{
			if (!starting.Contains(id))
			{
				if (UnlockByID.TryGetValue(id, out var value3))
				{
					return GetAutoAddState(value3);
				}
				return false;
			}
			return true;
		}
	}

	internal static bool ShouldBeAutoAdded(Unlock unlock)
	{
		if (unlock == null || !IsValidUnlock(unlock.ID) || !GetAutoAddState(unlock))
		{
			return false;
		}
		HashSet<int> knownStartingUnlockIDs = BeginRestaurantPatchController.GetKnownStartingUnlockIDs();
		bool flag = ReadPreference("AddRemoveValidityCheck", defaultValue: true);
		if (!flag || (GetDefaultEnabledState(unlock) && !IsBlockedForAutoAdd(unlock, knownStartingUnlockIDs)))
		{
			return CheckSelectedRequirements(unlock, knownStartingUnlockIDs, flag);
		}
		return false;
	}

	internal static string GetAutoAddStatus(Unlock unlock)
	{
		if (unlock != null && !IsValidUnlock(unlock.ID))
		{
			return FormatAutoAddIssue(new DependencyPlanner.Issue(DependencyPlanner.IssueKind.InvalidCard, unlock.ID));
		}
		if (unlock == null || !GetAutoAddState(unlock))
		{
			return CMText.Choose("Auto add is off.", "未启用自动添加。", "Auto-Hinzufügen ist aus.");
		}
		HashSet<int> knownStartingUnlockIDs = BeginRestaurantPatchController.GetKnownStartingUnlockIDs();
		if (knownStartingUnlockIDs.Contains(unlock.ID))
		{
			return CMText.Choose("Already included in the starting cards.", "已包含在开局卡片中。", "Bereits in den Startkarten enthalten.");
		}
		if (!PlanAutoAdd(knownStartingUnlockIDs).Issues.TryGetValue(unlock.ID, out var value))
		{
			return CMText.Choose("Will be added when starting the next restaurant.", "将在下一次开局时自动添加。", "Wird beim Start des nächsten Restaurants hinzugefügt.");
		}
		return FormatAutoAddIssue(value);
	}

	internal static string FormatAutoAddIssue(DependencyPlanner.Issue issue)
	{
		switch (issue.Kind)
		{
		case DependencyPlanner.IssueKind.InvalidCard:
			return CMText.Choose($"Card {issue.CardID} is unavailable. Check that its mod is loaded.", $"卡片 {issue.CardID} 无效，请确认对应模组已加载。", $"Karte {issue.CardID} ist nicht verfügbar. Ist ihre Mod geladen?");
		case DependencyPlanner.IssueKind.UnavailableCard:
			return CMText.Choose(Name(issue.CardID) + " cannot be unlocked normally.", Name(issue.CardID) + " 无法通过正常解锁获得。", Name(issue.CardID) + " lässt sich nicht normal freischalten.");
		case DependencyPlanner.IssueKind.MissingRequirement:
			if (!IsValidUnlock(issue.RelatedID))
			{
				return CMText.Choose($"Prerequisite {issue.RelatedID} is unavailable. Check its mod or card definition.", $"前置卡 {issue.RelatedID} 不存在，请检查对应模组或卡片定义。", $"Voraussetzung {issue.RelatedID} ist nicht verfügbar. Mod oder Kartendefinition prüfen.");
			}
			return CMText.Choose("Enable auto add for the missing prerequisite: " + Name(issue.RelatedID) + ".", "请为缺少的前置卡启用自动添加：" + Name(issue.RelatedID) + "。", "Auto-Hinzufügen für die fehlende Voraussetzung aktivieren: " + Name(issue.RelatedID) + ".");
		case DependencyPlanner.IssueKind.Blocked:
			return CMText.Choose("Conflicts with " + Name(issue.RelatedID) + ". Remove that starting card or its auto-add selection.", "与 " + Name(issue.RelatedID) + " 冲突，请移除该开局卡片或取消其自动添加。", "Konflikt mit " + Name(issue.RelatedID) + ". Diese Startkarte oder ihr Auto-Hinzufügen entfernen.");
		case DependencyPlanner.IssueKind.Cycle:
		{
			string text = string.Join(" → ", issue.Cycle.Select(Name));
			return CMText.Choose("Circular prerequisites: " + text + ". The card definitions need to be fixed.", "前置条件形成循环：" + text + "。需要修正对应卡片的定义。", "Zirkuläre Voraussetzungen: " + text + ". Die Kartendefinitionen müssen korrigiert werden.");
		}
		case DependencyPlanner.IssueKind.RejectedRequirement:
			return CMText.Choose("Prerequisite " + Name(issue.RelatedID) + " was skipped. ", "前置卡 " + Name(issue.RelatedID) + " 无法添加。", "Voraussetzung " + Name(issue.RelatedID) + " wurde übersprungen. ") + FormatAutoAddIssue(issue.Cause);
		default:
			return CMText.Choose("Unable to auto-add this card.", "无法自动添加该卡片。", "Diese Karte kann nicht automatisch hinzugefügt werden.");
		}
		static string Name(int id)
		{
			if (!TryGetUnlock(id, out var unlock))
			{
				return id.ToString(CultureInfo.InvariantCulture);
			}
			return GetDisplayName(unlock) + " (" + id + ")";
		}
	}

	internal static void SetColor(UnlockCardElement card, Color color)
	{
		if (card != null && card.Card != null)
		{
			card.Card.material.SetColor(Shader.PropertyToID("_Title"), color);
		}
	}

	internal static Color GetColor(UnlockCardElement card)
	{
		if (!(card != null) || !(card.Card != null))
		{
			return Color.white;
		}
		return card.Card.material.GetColor(Shader.PropertyToID("_Title"));
	}

	internal static bool IsFranchiseCard(int unlockID)
	{
		if (TryGetUnlock(unlockID, out var unlock))
		{
			return unlock.CardType == CardType.FranchiseTier;
		}
		return false;
	}

	internal static bool GetDefaultEnabledState(Unlock unlock)
	{
		if (unlock != null)
		{
			if (!unlock.IsUnlockable)
			{
				return CardsModule.StartingUnlocks.Contains(unlock.ID);
			}
			return true;
		}
		return false;
	}

}
