using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KitchenMods;
using UnityEngine;

namespace RestaurantFreeBuild;

public class Main : IModInitializer
{
	public const string Version = "0.6.0-shape";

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
		NetChannel.InstallAssemblyResolve();
		FreeBuildService.Register();
		SelfTest.Init();
		Debug.Log("[FreeBuild] Loaded " + Version + ". F8 toggles the in-map layout editor.");
	}
}
