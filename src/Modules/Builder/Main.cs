using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KitchenMods;
using UnityEngine;

namespace RestaurantFreeBuild;

public class Main : IModInitializer
{
	public const string Version = "0.9.0";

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
		Softcore.SoftcoreMode.Initialize();
		try
		{
			Pointer.PointerFeature.Initialize();
		}
		catch (Exception ex)
		{
			// The layout editor and the self-test must load even if a pointer patch breaks after a game update.
			Debug.LogError("[FreeBuild] Pointer features failed to load: " + ex);
		}
		try
		{
			Collision.CollisionSync.Register();
			Options.PointerOptions.CollisionOriginalsInfo = Collision.CollisionRules.OriginalsInfo;
			Collision.CollisionRules.Create();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Collision options failed to load: " + ex);
		}
		try
		{
			Crane.CraneFeature.Initialize();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Build mode features failed to load: " + ex);
		}
		try
		{
			DayEnd.DayEndMode.Initialize();
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Day end feature failed to load: " + ex);
		}
		SelfTest.Init();
		Debug.Log("[FreeBuild] Loaded " + Version + ". F8 toggles the in-map layout editor.");
	}
}
