using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Cards.Helpers;
using KitchenData;

namespace PlateUpQoL.Cards;

public static class CardsManagerUtil
{
	internal struct UnlockPageData
	{
		internal string Name;

		internal Dictionary<int, List<int>> Order;

		internal Dictionary<int, List<Unlock>> Rows;

		internal int RowCount => Order?.Count ?? 0;

		internal UnlockPageData(string name)
		{
			Name = name;
			Order = new Dictionary<int, List<int>>();
			Rows = new Dictionary<int, List<Unlock>>();
		}

		internal bool Add(int row_index, Unlock unlock, int order)
		{
			if (Rows.Values.Any((List<Unlock> row) => row.Any((Unlock card) => card.ID == unlock.ID)))
			{
				return false;
			}
			if (!Rows.ContainsKey(row_index))
			{
				Rows.Add(row_index, new List<Unlock>());
				Order.Add(row_index, new List<int>());
			}
			Order[row_index].Add(order);
			Rows[row_index].Add(unlock);
			return true;
		}
	}

	private static readonly Dictionary<string, int> RegisteredPageNames = new Dictionary<string, int>(StringComparer.Ordinal);

	private static readonly List<UnlockPageData> RegisteredUnlockPages = new List<UnlockPageData>();

	private static void RegisterUnlock(string page_guid, int row_index, Unlock unlock, int unlock_order = 0)
	{
		if (!RegisteredPageNames.TryGetValue(page_guid, out var value))
		{
			value = RegisteredUnlockPages.Count;
			RegisteredPageNames.Add(page_guid, value);
			RegisteredUnlockPages.Add(new UnlockPageData(page_guid));
		}
		if (RegisteredUnlockPages[value].Add(row_index, unlock, unlock_order))
		{
			UnlockHelpers.NotifyRegisteredPagesChanged();
			CardsModule.LogInfo(CMText.Choose($"Registered {UnlockHelpers.GetDisplayName(unlock)} ({unlock.ID}) on card page {page_guid}.", $"已将 {UnlockHelpers.GetDisplayName(unlock)}（{unlock.ID}）注册至卡片页 {page_guid}。", $"{UnlockHelpers.GetDisplayName(unlock)} ({unlock.ID}) auf Kartenseite {page_guid} registriert."));
		}
	}

	public static void RegisterUnlock(string page_guid, int row_index, int moddedUnlockID, int unlock_order = 0)
	{
		if (string.IsNullOrWhiteSpace(page_guid) || row_index < 0)
		{
			CardsModule.LogWarning(CMText.Choose("Cannot register a card page with an empty name or a negative row index.", "无法注册卡片页：页面名称不能为空，行号不能小于零。", "Kartenseite kann nicht registriert werden: Name leer oder Zeilenindex negativ."));
			return;
		}
		if (!UnlockHelpers.TryGetUnlock(moddedUnlockID, out var unlock) || !UnlockHelpers.IsModded(moddedUnlockID, out var modName))
		{
			UnlockHelpers.InvalidateCatalog();
			if (!UnlockHelpers.TryGetUnlock(moddedUnlockID, out unlock) || !UnlockHelpers.IsModded(moddedUnlockID, out modName))
			{
				CardsModule.LogWarning(CMText.Choose($"Modded card {moddedUnlockID} was not found. Register its page after game data is initialized.", $"未找到模组卡片 {moddedUnlockID}，请在游戏数据初始化后注册卡片页。", $"Mod-Karte {moddedUnlockID} nicht gefunden. Seite erst nach dem Laden der Spieldaten registrieren."));
				return;
			}
		}
		if (!UnlockHelpers.IsDisplayableUnlock(unlock))
		{
			CardsModule.LogWarning(CMText.Choose($"Card {moddedUnlockID} has no display information and cannot be registered on a card page.", $"卡片 {moddedUnlockID} 没有有效的显示信息，无法注册到卡片页。", $"Karte {moddedUnlockID} hat keine Anzeigedaten und kann nicht auf einer Kartenseite registriert werden."));
		}
		else
		{
			RegisterUnlock(page_guid.Trim(), row_index, unlock, unlock_order);
		}
	}

	internal static IEnumerable<UnlockPageData> GetRegisteredPages()
	{
		return RegisteredUnlockPages.ToArray();
	}

	public static bool AddProgressionUnlockToRun(int unlockID)
	{
		string statusMessage;
		return AddProgressionUnlockToRun(unlockID, out statusMessage);
	}

	public static bool AddProgressionUnlockToRun(int unlockID, out string statusMessage)
	{
		return CardsManagerController.AddProgressionUnlock(unlockID, out statusMessage);
	}

	public static bool RemoveProgressionUnlockFromRun(int unlockID)
	{
		string statusMessage;
		return RemoveProgressionUnlockFromRun(unlockID, out statusMessage);
	}

	public static bool RemoveProgressionUnlockFromRun(int unlockID, out string statusMessage)
	{
		return CardsManagerController.RemoveProgressionUnlock(unlockID, out statusMessage);
	}
}
