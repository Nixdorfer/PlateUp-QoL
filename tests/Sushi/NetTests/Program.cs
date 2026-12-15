using System;
using System.Globalization;
using PlateUpQoL.Sushi.Net.Logic;

namespace SushiNetTests;

/// <summary>Runs <see cref="SushiNetChecks" /> (the same checks the in-game sushinet self-test repeats) in two cultures.</summary>
public static class Program
{
	private static int _pass;

	private static int _fail;

	public static int Main()
	{
		foreach (string culture in new[] { "en-US", "de-DE" })
		{
			CultureInfo.CurrentCulture = new CultureInfo(culture);
			Console.WriteLine("== culture " + culture);
			SushiNetChecks.Run(delegate(string name, bool ok, string detail)
			{
				if (ok)
				{
					_pass++;
				}
				else
				{
					_fail++;
				}
				Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || string.IsNullOrEmpty(detail) ? "" : " - " + detail));
			});
		}
		Console.WriteLine("passed=" + _pass + " failed=" + _fail);
		return _fail == 0 ? 0 : 1;
	}
}
