using System;
using RestaurantFreeBuild.Softcore;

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

	// Vanilla CheckGameOverFromLife.RescuedByDay: SDay.Day <= 3 offers the retry.
	private static void RuleTests()
	{
		Check("vanilla limit is 3", SoftcoreRules.LastRetryDay(false) == 3);
		for (int day = 0; day <= 3; day++)
		{
			Check("off: day " + day + " offers retry (vanilla early-day protection)", SoftcoreRules.OffersRetry(day, false));
		}
		foreach (int day in new[] { 4, 5, 10, 15, 16, 30, 1000 })
		{
			Check("off: day " + day + " is game over", !SoftcoreRules.OffersRetry(day, false));
			Check("on: day " + day + " offers retry", SoftcoreRules.OffersRetry(day, true));
		}
		Check("on: day int.MaxValue offers retry", SoftcoreRules.OffersRetry(int.MaxValue, true));
		Check("on: days 1-3 unchanged", SoftcoreRules.OffersRetry(1, true) && SoftcoreRules.OffersRetry(3, true));
		Check("default off", !SoftcoreRules.Default);
		Check("wire on/off", SoftcoreRules.Decode(SoftcoreRules.Encode(true)) == true && SoftcoreRules.Decode(SoftcoreRules.Encode(false)) == false);
		Check("wire rejects garbage", !SoftcoreRules.Decode("").HasValue && !SoftcoreRules.Decode(null).HasValue && !SoftcoreRules.Decode("ON").HasValue);
	}

	// Client mirror of the host-authoritative option.
	private static void MirrorTests()
	{
		SoftcoreMirror m = new SoftcoreMirror();
		Check("single player / host: nothing to do", m.Step(false, null, true, 0f).IsNone && !m.IsMirroring);
		Check("joined, host value unknown: wait", m.Step(true, null, false, 1f).IsNone && !m.IsMirroring);
		SoftcoreAction a = m.Step(true, true, false, 2f);
		Check("host on, local off: show host value", a.SetLocal == true && !a.Request.HasValue && m.IsMirroring);
		Check("mirroring starts: own value (off) persisted", a.SaveOwn == false && !a.ClearOwn);
		Check("mirrored: stable", m.Step(true, true, true, 3f).IsNone);
		a = m.Step(true, true, false, 4f);
		Check("player switches off: request to host", a.Request == false && !a.SetLocal.HasValue);
		Check("waiting for confirmation: host value does not flip it back", m.Step(true, true, false, 5f).IsNone);
		Check("host confirmed", m.Step(true, false, false, 6f).IsNone);
		Check("host switched on by someone else: follow", m.Step(true, true, false, 7f).SetLocal == true);
		a = m.Step(true, true, false, 8f);
		Check("request again", a.Request == false);
		Check("no confirmation within timeout: still waiting", m.Step(true, true, false, 8f + SoftcoreRules.RequestTimeout - 0.5f).IsNone);
		Check("no confirmation after timeout: host value wins", m.Step(true, true, false, 8f + SoftcoreRules.RequestTimeout + 0.5f).SetLocal == true);
		Check("host value goes stale: keep", m.Step(true, null, true, 20f).IsNone && m.IsMirroring);
		Check("left the game: grace period, nothing yet", m.Step(false, null, true, 21f).IsNone && m.IsMirroring);
		Check("still within grace", m.Step(false, null, true, 21f + SoftcoreRules.LeaveGrace - 0.1f).IsNone);
		a = m.Step(false, null, true, 21f + SoftcoreRules.LeaveGrace + 0.1f);
		Check("left the game: own value (off) restored, backup cleared", a.SetLocal == false && a.ClearOwn && !m.IsMirroring);
		Check("after restore: nothing", m.Step(false, null, false, 40f).IsNone);

		SoftcoreMirror same = new SoftcoreMirror();
		a = same.Step(true, false, false, 0f);
		Check("own value equals host: no option write (backup only)", !a.SetLocal.HasValue && !a.Request.HasValue && a.SaveOwn == false);
		Check("leave with same value: grace", same.Step(false, null, false, 1f).IsNone);
		a = same.Step(false, null, false, 1f + SoftcoreRules.LeaveGrace + 0.1f);
		Check("leave with same value: no option write, backup cleared", !a.SetLocal.HasValue && a.ClearOwn);

		SoftcoreMirror on = new SoftcoreMirror();
		on.Step(true, false, true, 0f);
		on.Step(false, null, false, 1f);
		Check("own on, host off: restored to on after leaving", on.Step(false, null, false, 1f + SoftcoreRules.LeaveGrace + 0.1f).SetLocal == true);
	}

	// Scene changes briefly drop the channel: no restore + re-mirror (each write is saved to disk).
	private static void GraceTests()
	{
		SoftcoreMirror m = new SoftcoreMirror();
		m.Step(true, true, false, 0f);
		bool quiet = true;
		for (int i = 0; i < 5; i++)
		{
			float t = 10f + i * 10f;
			quiet &= m.Step(false, null, true, t).IsNone;
			quiet &= m.Step(false, null, true, t + 1f).IsNone;
			quiet &= m.Step(true, true, true, t + 2f).IsNone;
		}
		Check("five scene changes: no writes at all", quiet && m.IsMirroring);
		Check("grace timer restarts after returning", m.Step(false, null, true, 100f).IsNone && m.Step(false, null, true, 100f + SoftcoreRules.LeaveGrace - 0.1f).IsNone);

		SoftcoreMirror t2 = new SoftcoreMirror();
		t2.Step(true, true, false, 0f);
		t2.Step(false, null, true, 1f);
		SoftcoreAction a = t2.Step(false, null, false, 2f);
		Check("toggled in the menu after leaving: kept as own value", !a.SetLocal.HasValue && a.ClearOwn && !t2.IsMirroring);
		Check("toggled after leaving: no later restore", t2.Step(false, null, false, 2f + SoftcoreRules.LeaveGrace + 1f).IsNone);

		SoftcoreMirror again = new SoftcoreMirror();
		again.Step(true, true, false, 0f);
		again.Step(false, null, true, 1f);
		again.Step(false, null, true, 1f + SoftcoreRules.LeaveGrace + 0.1f);
		a = again.Step(true, false, false, 20f);
		Check("joining another game: mirroring again, new own value persisted", a.SaveOwn == false && again.IsMirroring);
	}

	// Game closed while in a host's game: the option file holds the host's value, the backup the own one.
	private static void StartupTests()
	{
		Check("startup: backup off, option on -> write off", SoftcoreRules.StartupRestore("off", true) == false);
		Check("startup: backup on, option off -> write on", SoftcoreRules.StartupRestore("on", false) == true);
		Check("startup: backup equals option -> no write", !SoftcoreRules.StartupRestore("on", true).HasValue && !SoftcoreRules.StartupRestore("off", false).HasValue);
		Check("startup: corrupt / empty backup -> no write", !SoftcoreRules.StartupRestore("garbage", true).HasValue && !SoftcoreRules.StartupRestore("", false).HasValue && !SoftcoreRules.StartupRestore(null, false).HasValue);
	}

	private static int Main()
	{
		RuleTests();
		MirrorTests();
		GraceTests();
		StartupTests();
		Console.WriteLine("DONE pass=" + Passed + " fail=" + Failed);
		return Failed == 0 ? 0 : 1;
	}
}
