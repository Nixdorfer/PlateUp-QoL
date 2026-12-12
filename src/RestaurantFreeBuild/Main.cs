using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KitchenMods;
using UnityEngine;

namespace RestaurantFreeBuild;

public class Main : IModInitializer
{
	public void PreInject()
	{
	}

	public void PostInject()
	{
		Debug.Log("[FreeBuild] Systems injected");
	}

	public void PostActivate(Mod mod)
	{
		new Harmony("local.restaurant.freebuild").PatchAll(Assembly.GetExecutingAssembly());
		if (Environment.GetCommandLineArgs().Contains("--freebuild-smoketest"))
		{
			SmokeTests.Run();
		}
		BuilderPanel.Initialize();
		Pointer.PointerFeature.Initialize();
		Debug.Log("[FreeBuild] Loaded 0.4.2-rooms. All indoor restaurant rooms supported.");
	}
}
