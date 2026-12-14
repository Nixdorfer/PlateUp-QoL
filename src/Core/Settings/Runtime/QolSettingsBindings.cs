using System;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using UnityEngine;

namespace PlateUpQoL.Core.Settings.Runtime;

/// <summary>
/// Pushes registry values into the modules' plain static knobs (pure files that the offline tests compile
/// without the registry: camera tween, auto-centre size, zoom range, shop / loadout caps, toast time,
/// deleter size, the Desks settings) once at start and again on every change, registers the module windows
/// with the Core window stack and wires the F1 action buttons. Hot: nothing here needs a restart.
/// </summary>
public static class QolSettingsBindings
{
	private static bool _done;

	public static void Install()
	{
		if (_done)
		{
			return;
		}
		_done = true;
		Push();
		QolSettings.Changed += _ => Push();
		Windows();
		Openers();
		Actions();
	}

	private static void Push()
	{
		try
		{
			global::PlateUpQoL.Builder.CameraControl.QuickTween.Setting = BuilderSettings.TransitionMs.Value / 1000f;
			global::PlateUpQoL.Builder.Pointer.PointerMath.AutoCentreMaxX = BuilderSettings.AutoCentreWidth.Value;
			global::PlateUpQoL.Builder.Pointer.PointerMath.AutoCentreMaxY = BuilderSettings.AutoCentreHeight.Value;
			float min = BuilderSettings.ZoomMin.Value;
			float max = Math.Max(min + 0.1f, BuilderSettings.ZoomMax.Value);
			global::PlateUpQoL.Builder.Pointer.PointerMath.WheelMinZoom = min;
			global::PlateUpQoL.Builder.Pointer.PointerMath.WheelMaxZoom = max;

			global::PlateUpQoL.Picker.Logic.FreeBuyCart.MaxPerItem = PickerSettings.NightShopMaxPerItem.Value;
			global::PlateUpQoL.Picker.Logic.FreeBuyCart.MaxTotal = PickerSettings.NightShopMaxTotal.Value;
			global::PlateUpQoL.Picker.Logic.LoadoutList.MaxPerEntry = PickerSettings.LoadoutMaxPerEntry.Value;
			global::PlateUpQoL.Picker.Logic.LoadoutList.MaxTotal = PickerSettings.LoadoutMaxTotal.Value;
			global::PlateUpQoL.Picker.Logic.ToastTiming.Lifetime = GeneralSettings.ToastSeconds.Value;
			global::PlateUpQoL.Picker.TrashZone.ZoneTiles = PickerSettings.DeleterSize.Value;

			global::PlateUpQoL.Desks.DesksSettings.Targeting = DesksOptions.Targeting.Value;
			global::PlateUpQoL.Desks.DesksSettings.Scope = (global::PlateUpQoL.Desks.Logic.DeskScope)DesksOptions.Range.Index;
			global::PlateUpQoL.Desks.DesksSettings.UsePriority = DesksOptions.Priority.Value;
			global::PlateUpQoL.Desks.DesksSettings.AvoidSameCabinet = DesksOptions.NoSharedTarget.Value;
			global::PlateUpQoL.Desks.DesksSettings.NewCabinets = (global::PlateUpQoL.Desks.Logic.NewCabinetPolicy)DesksOptions.NewCabinet.Index;
			global::PlateUpQoL.Desks.DesksSettings.UpgradeChoice = DesksOptions.UpgradeChoice.Value;
			global::PlateUpQoL.Desks.DesksSettings.KindEnabled[0] = DesksOptions.Research.Value;
			global::PlateUpQoL.Desks.DesksSettings.KindEnabled[1] = DesksOptions.Discount.Value;
			global::PlateUpQoL.Desks.DesksSettings.KindEnabled[2] = DesksOptions.Copy.Value;
			global::PlateUpQoL.Desks.DesksSettings.KindEnabled[3] = DesksOptions.Enchant.Value;
			global::PlateUpQoL.Desks.DesksSettings.ClientsCanEdit = DesksOptions.ClientsEdit.Value;
			global::PlateUpQoL.Desks.DesksSettings.Hotkey = QolKeys.CodeOf(QolAction.Desks);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] Settings binding failed: " + ex.Message);
		}
	}

	/// <summary>Module windows not (yet) built on QolWindow: the stack, the input blocker and Builder's UiBlockers see them.</summary>
	private static void Windows()
	{
		QolWindowStack.RegisterExternal("picker", () => global::PlateUpQoL.Picker.PickerModule.ShowMenu);
		QolWindowStack.RegisterExternal("nightShop", () => global::PlateUpQoL.Picker.FreeBuy.FreeBuyWindow.IsOpen);
		QolWindowStack.RegisterExternal("cards", () => global::PlateUpQoL.Cards.CardsModal.IsOpen);
		QolWindowStack.RegisterExternal("desks", () => global::PlateUpQoL.Desks.UI.DeskWindow.IsOpen, blocksInput: true);
		// One F-key window at a time (F1 "settings" registers in QolUiHost). Core reads all their keys; the night shop is a
		// blocker: never closed by an F-key, nothing opens over it.
		QolExclusiveWindows.Register("desks", QolAction.Desks, () => global::PlateUpQoL.Desks.UI.DeskWindow.IsOpen,
			() => global::PlateUpQoL.Desks.UI.DeskWindow.Instance?.Open(), () => global::PlateUpQoL.Desks.UI.DeskWindow.Instance?.Close(),
			() => global::PlateUpQoL.Desks.DesksModule.Active && global::PlateUpQoL.Desks.UI.DeskWindow.Instance != null);
		QolExclusiveWindows.Register("picker", QolAction.Picker, () => global::PlateUpQoL.Picker.PickerModule.ShowMenu,
			() => global::PlateUpQoL.Picker.ApplianceGUI.Instance?.SetOpen(open: true), () => global::PlateUpQoL.Picker.ApplianceGUI.Instance?.SetOpen(open: false),
			() => QolGate.Picker && (PickerSettings.Window?.On ?? true) && global::PlateUpQoL.Picker.ApplianceGUI.Instance != null);
		QolExclusiveWindows.Register("cards", QolAction.Cards, () => global::PlateUpQoL.Cards.CardsModal.IsOpen,
			() => global::PlateUpQoL.Cards.CardsModal.Open(null), () => global::PlateUpQoL.Cards.CardsModal.Close(),
			() => QolGate.Cards && (CardsSettings.Window?.On ?? true));
		QolExclusiveWindows.Register("editor", QolAction.Editor, () => global::PlateUpQoL.Builder.EditMode.IsActive || global::PlateUpQoL.Builder.EditMode.EnterPending,
			global::PlateUpQoL.Builder.EditMode.HotkeyEnter, global::PlateUpQoL.Builder.EditMode.HotkeyClose,
			() => QolGate.Builder && (BuilderSettings.Editor?.On ?? true) && global::PlateUpQoL.Builder.EditMode.Ticking,
			// The window that just closed blocks game input for a few frames: the editor would refuse with "close menus".
			() => !global::PlateUpQoL.Builder.CameraControl.UiBlockers.OtherUiOpen());
		QolExclusiveWindows.RegisterBlocker("nightShop", () => global::PlateUpQoL.Picker.FreeBuy.FreeBuyWindow.IsOpen);
	}

	/// <summary>"Open" buttons of the module rows (F1 → System → Modules): the same routines the hotkeys call.</summary>
	private static void Openers()
	{
		QolModuleWindows.Register("builder", QolAction.Editor, () => global::PlateUpQoL.Builder.EditMode.RequestEnter(), () => global::PlateUpQoL.Builder.EditMode.IsActive, () => (BuilderSettings.Editor?.On ?? true) && Kitchen.GameInfo.CurrentScene == Kitchen.SceneType.Kitchen, "editor");
		QolModuleWindows.Register("picker", QolAction.Picker, () => global::PlateUpQoL.Picker.ApplianceGUI.Instance.SetOpen(true), () => global::PlateUpQoL.Picker.ApplianceGUI.IsOpen, () => (PickerSettings.Window?.On ?? true) && global::PlateUpQoL.Picker.ApplianceGUI.Instance != null, "picker");
		QolModuleWindows.Register("cards", QolAction.Cards, () => global::PlateUpQoL.Cards.CardsModal.Open(null), () => global::PlateUpQoL.Cards.CardsModal.IsOpen, () => CardsSettings.Window?.On ?? true, "cards");
		QolModuleWindows.Register("desks", QolAction.Desks, () => global::PlateUpQoL.Desks.UI.DeskWindow.Instance.Open(), () => global::PlateUpQoL.Desks.UI.DeskWindow.IsOpen, () => global::PlateUpQoL.Desks.UI.DeskWindow.Instance != null && global::PlateUpQoL.Desks.DesksModule.Active, "desks");
	}

	private static void Actions()
	{
		GeneralSettings.OpenFolder.Run = () =>
		{
			System.IO.Directory.CreateDirectory(SettingsStore.Folder);
			Application.OpenURL("file:///" + SettingsStore.Folder.Replace('\\', '/'));
		};
		PickerSettings.ClearFavourites.Run = () => global::PlateUpQoL.Picker.ApplianceRegistry.ClearFavourites();
		CardsSettings.ClearFavourites.Run = () =>
		{
			global::PlateUpQoL.Cards.CardsModule.PrefManager?.Set("Favourites", "");
			global::PlateUpQoL.Cards.CardsModule.NotifyPreferencesChanged();
		};
		CardsSettings.ResetCards.Run = () => global::PlateUpQoL.Cards.CardsModule.ResetCardSettings();
		CardsSettings.OpenWindow.Run = () =>
		{
			QolUiHost.Settings?.Close();
			global::PlateUpQoL.Cards.CardsModal.Open(null);
		};
	}
}
