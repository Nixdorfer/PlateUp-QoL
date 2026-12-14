using System;
using System.Reflection;

namespace PlateUpQoL.Core.Net;

/// <summary>
/// The mod is loaded with Assembly.Load(byte[]), so assembly-qualified type names sent over the network
/// (ResponseUpdateCommand.HandleType) do not resolve by default. One resolver for the whole mod.
/// </summary>
public static class AssemblyResolve
{
	private static bool _installed;

	public static void Install()
	{
		if (_installed)
		{
			return;
		}
		_installed = true;
		Assembly me = typeof(AssemblyResolve).Assembly;
		string name = me.GetName().Name;
		AppDomain.CurrentDomain.AssemblyResolve += (object sender, ResolveEventArgs e) => (new AssemblyName(e.Name).Name == name) ? me : null;
	}
}
