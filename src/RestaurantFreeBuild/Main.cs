using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KitchenMods;
using UnityEngine;

namespace RestaurantFreeBuild;

public class Main : IModInitializer
{
	public const string Version = "0.7.0";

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
		Pointer.PointerFeature.Initialize();
		SelfTest.Init();
		Debug.Log("[FreeBuild] Loaded " + Version + ". F8 toggles the in-map layout editor.");
	}
}
