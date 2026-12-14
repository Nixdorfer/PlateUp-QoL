using System;
using RestaurantFreeBuild.DayEnd;

internal static class Program
{
	private static int Failed;

	private static int Passed;

	private static void Check(string name, bool ok)
	{
		if (ok)
		{
			Passed++;
		}
		else
		{
			Failed++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
	}

	private static DayEndStep D(bool enabled = true, bool day = true, bool gameOver = false, bool practice = false, bool speedrun = false, bool closed = false, bool released = false, bool wouldEnd = true)
	{
		return DayEndRules.Decide(enabled, day, gameOver, practice, speedrun, closed, released, wouldEnd);
	}

	private static int Main()
	{
		// Vanilla AdvanceTime: TimeOfDayUnbounded += dt / DayLength while daytime and not ForcePause; ends at >= 1 with no customer group.
		Check("time advances like vanilla", Math.Abs(DayEndRules.NextTime(0.5f, 1f, 100f, false, true) - 0.51f) < 1e-6);
		Check("time frozen by ForcePause", DayEndRules.NextTime(0.5f, 1f, 100f, true, true) == 0.5f);
		Check("time frozen at night", DayEndRules.NextTime(0.5f, 1f, 100f, false, false) == 0.5f);
		Check("zero day length does not divide", DayEndRules.NextTime(0.5f, 1f, 0f, false, true) == 0.5f);
		Check("day ends at 1 with no customers", DayEndRules.DayWouldEnd(1f, true) && DayEndRules.DayWouldEnd(1.3f, true));
		Check("overtime: customers keep the day going", !DayEndRules.DayWouldEnd(1.3f, false));
		Check("before closing time never ends", !DayEndRules.DayWouldEnd(0.999f, true));

		Check("on: end of day enters the closed state", D() == DayEndStep.Enter);
		Check("on: before the end nothing changes", D(wouldEnd: false) == DayEndStep.Vanilla);
		Check("on: closed holds", D(closed: true, wouldEnd: false) == DayEndStep.Hold && D(closed: true) == DayEndStep.Hold);
		Check("on: everyone ready releases (vanilla runs)", D(closed: true, released: true) == DayEndStep.Release);
		Check("off: vanilla at the end of the day", D(enabled: false) == DayEndStep.Vanilla);
		Check("off while closed: dropped, vanilla ends the day at once (hot)", D(enabled: false, closed: true) == DayEndStep.Drop && DayEndRules.RunsVanilla(DayEndStep.Drop));
		Check("game over: never held", D(gameOver: true) == DayEndStep.Vanilla && D(gameOver: true, closed: true) == DayEndStep.Drop);
		Check("practice: never held", D(practice: true) == DayEndStep.Vanilla && D(practice: true, closed: true) == DayEndStep.Drop);
		Check("debug speedrun: never held", D(speedrun: true) == DayEndStep.Vanilla);
		Check("night: never held", D(day: false) == DayEndStep.Vanilla && D(day: false, closed: true) == DayEndStep.Drop);
		Check("only Enter and Hold skip vanilla", !DayEndRules.RunsVanilla(DayEndStep.Enter) && !DayEndRules.RunsVanilla(DayEndStep.Hold) && DayEndRules.RunsVanilla(DayEndStep.Vanilla) && DayEndRules.RunsVanilla(DayEndStep.Release));
		bool exhaustive = true;
		foreach (bool en in new[] { false, true })
		foreach (bool day in new[] { false, true })
		foreach (bool go in new[] { false, true })
		foreach (bool pr in new[] { false, true })
		foreach (bool sp in new[] { false, true })
		foreach (bool cl in new[] { false, true })
		foreach (bool rl in new[] { false, true })
		foreach (bool we in new[] { false, true })
		{
			DayEndStep s = DayEndRules.Decide(en, day, go, pr, sp, cl, rl, we);
			bool skips = !DayEndRules.RunsVanilla(s);
			// Vanilla is skipped only with the option on, in a normal day, and (closed and not released, or the day would end now).
			bool expected = en && day && !go && !pr && !sp && ((cl && !rl) || (!cl && we));
			exhaustive &= skips == expected;
		}
		Check("exhaustive: vanilla skipped only for a normal closed day", exhaustive);

		Check("marker is outside vanilla's warning levels (0-3)", DayEndRules.ClosedMarker > 3 && DayEndRules.IsClosedBanner(DayEndRules.ClosedMarker) && !DayEndRules.IsClosedBanner(3) && !DayEndRules.IsClosedBanner(0));
		Check("hint uses the ready key", DayEndRules.Hint("Press {0} to end the day", "<sprite=5>") == "Press <sprite=5> to end the day");
		Check("hint falls back to K", DayEndRules.Hint("按 {0} 结束今天", null) == "按 K 结束今天" && DayEndRules.Hint("x {0}", "") == "x K");
		Check("default on, key stable", DayEndRules.Default && DayEndRules.Key == "manualDayEnd");
		Console.WriteLine("DONE pass=" + Passed + " fail=" + Failed);
		return Failed == 0 ? 0 : 1;
	}
}
