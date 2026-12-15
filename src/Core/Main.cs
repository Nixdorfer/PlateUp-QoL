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
		// The one language resolver (game locale → QolLang) before any module reads a text.
		Core.L10n.QolLocale.Install();
		// The request / push channel of every module (QolNet); gated per module, so it is installed before the modules start.
		Core.Net.QolNetTransport.Install();
		// Settings first: module start-up and the gates read them.
		Core.Settings.QolSettingsRuntime.Init();
		ModuleRegistry.PostActivate(this, mod);
		UnityEngine.Application.onBeforeRender += ModuleRegistry.WatchGameData;
		Core.Settings.Runtime.QolSettingsBindings.Install();
		Core.UI.QolUiHost.Ensure();
		Sushi.Geometry.Game.SushiGeoSelfTest.StartIfRequested();
		Core.Models.QolModelAssetsSelfTest.StartIfRequested();
		Core.L10n.QolL10nSelfTest.StartIfRequested();
		Core.UI.QolModelPreviewSelfTest.StartIfRequested(this);
	}

	protected override void OnInitialise()
	{
		ModuleRegistry.OnGameDataBuilt(base.Data);
	}
}
