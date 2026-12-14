using KitchenData;
using KitchenMods;

namespace PlateUpQoL.Core.Modules;

/// <summary>One merged module (Builder / Picker / Cards). Its Harmony patches are the [HarmonyPatch] classes in <see cref="Namespace" />.</summary>
public interface IQolModule
{
	string Id { get; }

	string Namespace { get; }

	void PostActivate(Main main, Mod mod);

	void OnGameDataBuilt(GameData data);
}
