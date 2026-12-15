using System.Collections.Generic;

namespace PlateUpQoL.Cards;

/// <summary>
/// The result of the most recent add/remove request, shown in the cards window status bar and,
/// in full, in Settings → Last operation details.
/// </summary>
internal static class OperationLog
{
	internal static string ResultText = "";

	internal static bool ResultFailure;

	internal static int Revision;

	internal static readonly HashSet<int> PendingIds = new HashSet<int>();

	static OperationLog()
	{
		CardsManagerController.OperationCompleted += delegate(int id, bool success, string message)
		{
			PendingIds.Remove(id);
			SetResult(message, !success);
		};
	}

	/// <summary>Touches the type so its static constructor subscribes to operation results.</summary>
	internal static void Initialise()
	{
	}

	/// <summary>Host: another player's operation finished; its result is theirs, so the last result here stays.</summary>
	internal static void Settle(int id)
	{
		PendingIds.Remove(id);
		Revision++;
	}

	internal static void SetResult(string message, bool failure)
	{
		ResultText = message ?? "";
		ResultFailure = failure;
		Revision++;
	}

	/// <summary>First line of the last result, with a pointer to the details menu when it is longer.</summary>
	internal static string Summary
	{
		get
		{
			string text = ResultTextPager.FirstLine(ResultText);
			if (ResultTextPager.NeedsDetails(ResultText))
			{
				text += CMText.Choose(" · Settings: last operation details", " · 设置中查看上次操作详情", " · Einstellungen: Details der letzten Aktion");
			}
			return text;
		}
	}
}
