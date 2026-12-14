using KitchenLib;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Modules;

namespace PlateUpQoL;

/// <summary>
/// The only mod entry point (the only IModInitializer) of PlateUp QoL. The assembly is NOT handed to KitchenLib, so
/// KitchenLib does not PatchAll it: <see cref="ModuleRegistry" /> patches each module with its own Harmony id.
/// KitchenLib also creates this type as an ECS system; OnInitialise runs there once game data is built.
/// </summary>
public class Main : BaseMod
{
	public Main()
		: base(QolInfo.ModId, QolInfo.ModName, QolInfo.Author, QolInfo.Version, QolInfo.GameVersion, null)
	{
	}

	protected override void OnPostActivate(Mod mod)
	{
		Core.Net.AssemblyResolve.Install();
		ModuleRegistry.PostActivate(this, mod);
	}

	protected override void OnInitialise()
	{
		ModuleRegistry.OnGameDataBuilt(base.Data);
	}
}
