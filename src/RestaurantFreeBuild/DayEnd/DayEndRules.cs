namespace RestaurantFreeBuild.DayEnd;

/// <summary>What the host's <c>AdvanceTime</c> does this frame (see <see cref="DayEndRules.Decide"/>).</summary>
public enum DayEndStep
{
	/// <summary>Run vanilla <c>AdvanceTime</c> unchanged (no closed state).</summary>
	Vanilla,
	/// <summary>The day would end now: create the closed state and skip vanilla this frame.</summary>
	Enter,
	/// <summary>Closed state: skip vanilla (time frozen, no night yet).</summary>
	Hold,
	/// <summary>Everyone is ready: run vanilla, which ends the day exactly as without the mod.</summary>
	Release,
	/// <summary>Closed state no longer applies (option off, game over, practice, not day): remove it, run vanilla.</summary>
	Drop
}

/// <summary>
/// Pure logic of "end the day manually" (no Unity / game references; also compiled by tests/DayEndTests).
/// Vanilla <c>AdvanceTime</c> ends the day when <c>TimeOfDayUnbounded &gt;= 1</c> and no customer group
/// is left (or at once in debug speedrun). With the option on, that moment becomes a "closed" state
/// instead: the night (preparation) starts only after every player readied up with the start-day
/// ready key (K), exactly like the start of a day.
/// </summary>
public static class DayEndRules
{
	/// <summary>PreferenceSystem key of the option (the host's value applies).</summary>
	public const string Key = "manualDayEnd";

	public const bool Default = true;

	/// <summary>
	/// Marker in <c>StartDayWarningView.ViewData.WarningLevel</c> of the closed banner. Vanilla only uses
	/// 0–3 (Unknown, Safe, Warning, Error); the warning itself is vanilla's <c>PlayersNotReady</c>, so a
	/// game without this mod still shows (and runs) the plain ready bar.
	/// </summary>
	public const int ClosedMarker = 0x4445;

	/// <summary>The time vanilla <c>AdvanceTime</c> would reach this frame.</summary>
	public static float NextTime(float timeOfDayUnbounded, float deltaTime, float dayLength, bool forcePause, bool isDay)
	{
		if (forcePause || !isDay || dayLength <= 0f)
		{
			return timeOfDayUnbounded;
		}
		return timeOfDayUnbounded + deltaTime / dayLength;
	}

	/// <summary>Vanilla's end-of-day test (without the debug speedrun shortcut).</summary>
	public static bool DayWouldEnd(float nextTime, bool customerGroupsEmpty) => nextTime >= 1f && customerGroupsEmpty;

	/// <summary>
	/// Decides one frame of the host's <c>AdvanceTime</c>.
	/// <paramref name="closed"/> = the closed state exists, <paramref name="released"/> = everyone readied in it.
	/// Game over, practice mode, debug speedrun and "not daytime" are always vanilla (they never get a closed state).
	/// </summary>
	public static DayEndStep Decide(bool enabled, bool isDay, bool gameOver, bool practice, bool speedrun, bool closed, bool released, bool dayWouldEnd)
	{
		bool blocked = !enabled || !isDay || gameOver || practice || speedrun;
		if (closed)
		{
			if (blocked)
			{
				return DayEndStep.Drop;
			}
			return released ? DayEndStep.Release : DayEndStep.Hold;
		}
		if (blocked || !dayWouldEnd)
		{
			return DayEndStep.Vanilla;
		}
		return DayEndStep.Enter;
	}

	/// <summary>Whether vanilla <c>AdvanceTime</c> runs in this step.</summary>
	public static bool RunsVanilla(DayEndStep step) => step == DayEndStep.Vanilla || step == DayEndStep.Release || step == DayEndStep.Drop;

	/// <summary>Whether a view update carries the closed banner.</summary>
	public static bool IsClosedBanner(int warningLevel) => warningLevel == ClosedMarker;

	/// <summary>
	/// Closed banner hint: the text with "{0}" replaced by the ready key as the game shows it (icon or
	/// name); falls back to "K" when no binding is known.
	/// </summary>
	public static string Hint(string format, string key)
	{
		if (string.IsNullOrEmpty(format))
		{
			return "";
		}
		return format.Replace("{0}", string.IsNullOrEmpty(key) ? "K" : key);
	}
}
