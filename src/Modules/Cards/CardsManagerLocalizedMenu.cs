using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using PlateUpQoL.Cards.Helpers;
using KitchenLib;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Cards;

internal abstract class CardsManagerLocalizedMenu : KLMenu<MenuAction>
{
	private int LanguageRevision = -1;

	private bool RedrawQueued;

	/// <summary>Client: why the host refused the last shared setting change (shown at the end of the menu).</summary>
	private string SettingFailure;

	protected CardsManagerLocalizedMenu(Transform container, ModuleList moduleList)
		: base(container, moduleList)
	{
		DefaultElementSize = new Vector2(4.8f, 0.45f);
	}

	public override void Setup(int player_id)
	{
		SettingFailure = null;
		Redraw();
	}

	public override void Update()
	{
		if (LanguageRevision != CMText.Revision)
		{
			UnlockHelpers.InvalidateCatalog();
			CardsModule.BumpSettingsRevision();
			RedrawQueued = true;
		}
		if (RedrawQueued)
		{
			TriggerRedraw();
		}
	}

	public override void TearDown()
	{
		RedrawQueued = false;
	}

	protected override void Redraw()
	{
		int num = ((ModuleList.Selected == null) ? (-1) : ModuleList.Modules.IndexOf(ModuleList.Selected));
		ModuleList.Clear();
		BuildMenu();
		if (!string.IsNullOrEmpty(SettingFailure))
		{
			// Appended last so the selected item keeps its index.
			AddInfo(SettingFailure);
		}
		foreach (ModuleInstance module in ModuleList.Modules)
		{
			if (!(module.Module is Component component))
			{
				continue;
			}
			CMText.ApplyFonts(component.transform);
			TMP_Text[] componentsInChildren = component.GetComponentsInChildren<TMP_Text>(includeInactive: true);
			foreach (TMP_Text tMP_Text in componentsInChildren)
			{
				if (!tMP_Text.enableAutoSizing)
				{
					tMP_Text.fontSizeMax = tMP_Text.fontSize;
					tMP_Text.fontSizeMin = tMP_Text.fontSize * 0.75f;
					tMP_Text.enableAutoSizing = true;
				}
			}
		}
		LanguageRevision = CMText.Revision;
		RedrawQueued = false;
		if (num >= 0 && num < ModuleList.Modules.Count && ModuleList.Modules[num].Module.IsSelectable)
		{
			ModuleList.Select(ModuleList.Modules[num].Module);
		}
		ResetPanel();
	}

	protected abstract void BuildMenu();

	protected override InfoBoxElement AddInfo(string message)
	{
		InfoBoxElement infoBoxElement = New<InfoBoxElement>(add_to_module_list: false);
		int num = 0;
		foreach (char c in message)
		{
			num += ((c <= '\u007f') ? 1 : 2);
		}
		infoBoxElement.SetSize(DefaultElementSize.x, (num > 110) ? 1.35f : 0.9f);
		infoBoxElement.SetStyle(Style);
		infoBoxElement.SetLabel(message);
		TMP_Text[] componentsInChildren = infoBoxElement.GetComponentsInChildren<TMP_Text>(includeInactive: true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].enableWordWrapping = true;
		}
		ModuleList.AddModule(infoBoxElement);
		return infoBoxElement;
	}

	protected void QueueRedraw()
	{
		RedrawQueued = true;
	}

	protected void Back()
	{
		AddButton(CMText.Get("back"), delegate
		{
			RequestPreviousMenu();
		});
	}

	protected void Setting<T>(string labelKey, string preference, T[] values, string[] labels, int defaultIndex = 0, bool redraw = false)
	{
		AddLabel(CMText.Get(labelKey));
		T value;
		int num = (CardsModule.TryGetPreference<T>(preference, out value) ? Array.IndexOf(values, value) : (-1));
		if (num < 0)
		{
			num = defaultIndex;
		}
		AddSelect(new List<string>(labels), delegate(int index)
		{
			if (index >= 0 && index < values.Length)
			{
				// On a client the shared settings are changed on the host (request channel).
				if (Net.CardsNet.Connecting && Net.SharedPrefs.IsShared(preference))
				{
					// Just joined: neither the host's nor this computer's setting is changed yet.
					SettingFailure = CMText.Get("net.connecting");
					QueueRedraw();
					return;
				}
				if (Net.CardsNet.ClientMode && Net.SharedPrefs.IsShared(preference))
				{
					SendSharedSetting(preference, values[index], redraw);
					return;
				}
				CardsModule.PrefManager.Set(preference, values[index]);
				CardsModule.NotifyPreferencesChanged();
				if (redraw)
				{
					QueueRedraw();
				}
			}
		}, num);
	}

	private void SendSharedSetting(string preference, object value, bool redraw)
	{
		bool sent = Net.CardsNet.Send(new Net.CardsRequest
		{
			Op = Net.CardsRequest.OpPref,
			Key = preference,
			Text = Net.SharedPrefs.Format(value)
		}, delegate(Net.CardsResult result)
		{
			if (!result.Ok)
			{
				CardsModule.LogWarning("Host refused setting " + preference + ": " + Net.CardsNet.Describe(result));
				OperationLog.SetResult(Net.CardsNet.Describe(result), failure: true);
			}
			// The select snaps back to the host's value; the reason is shown in the menu itself.
			SettingFailure = result.Ok ? null : Net.CardsNet.Describe(result);
			QueueRedraw();
		});
		if (!sent)
		{
			OperationLog.SetResult(CMText.Get("net.unavailable"), failure: true);
			CardsModule.LogWarning("Cards Manager request channel unavailable; setting " + preference + " not changed.");
			SettingFailure = CMText.Get("net.unavailable");
		}
		else
		{
			SettingFailure = null;
		}
		if (redraw || !sent)
		{
			QueueRedraw();
		}
	}

	protected static string[] Labels(params string[] keys)
	{
		string[] array = new string[keys.Length];
		for (int i = 0; i < keys.Length; i++)
		{
			array[i] = CMText.Get(keys[i]);
		}
		return array;
	}

	protected void RegisterSubmenu<TMenu>(ref Dictionary<Type, Menu<MenuAction>> menus, Func<TMenu> create) where TMenu : Menu<MenuAction>
	{
		if (!menus.ContainsKey(typeof(TMenu)))
		{
			TMenu val = create();
			menus.Add(typeof(TMenu), val);
			val.CreateSubmenus(ref menus);
		}
	}
}
