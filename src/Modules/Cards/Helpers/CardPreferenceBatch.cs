using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using KitchenData;
using PreferenceSystem;
using PreferenceSystem.Preferences;

namespace PlateUpQoL.Cards.Helpers;

internal static class CardPreferenceBatch
{
	private static readonly FieldInfo BackingManagerField = typeof(PreferenceSystemManager).GetField("_prefManager", BindingFlags.Instance | BindingFlags.NonPublic);

	internal static int Set(IEnumerable<Unlock> cards, bool autoAdd, bool value)
	{
		if (cards == null)
		{
			throw new ArgumentNullException("cards");
		}
		PreferenceSystemManager manager = CardsModule.PrefManager;
		if (manager == null)
		{
			throw new InvalidOperationException(CMText.Choose("Card settings are not ready yet.", "卡片设置尚未就绪。"));
		}
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.Ordinal);
		foreach (Unlock card in cards)
		{
			if (card == null)
			{
				continue;
			}
			string key = GetKey(card.ID, autoAdd);
			if (!dictionary.ContainsKey(key))
			{
				if (!manager.TryGet<bool>(key, out var value2))
				{
					throw new InvalidOperationException(CMText.Choose("Some card settings are unavailable. Reopen the cards menu before trying again.", "部分卡片设置不可用，请重新打开卡片菜单后重试。"));
				}
				dictionary.Add(key, value2);
			}
		}
		if (TryCreateBackingAccess(manager, dictionary.Keys, out var setValue, out var save))
		{
			return ApplyChanges(dictionary, value, setValue, save);
		}
		return ApplyChanges(dictionary, value, delegate(string key2, bool chosen)
		{
			manager.Set(key2, chosen);
		}, delegate
		{
		});
	}

	internal static string GetKey(int cardID, bool autoAdd)
	{
		return cardID.ToString(CultureInfo.InvariantCulture) + (autoAdd ? "_AutoAdd" : string.Empty);
	}

	private static bool TryCreateBackingAccess(PreferenceSystemManager manager, IEnumerable<string> keys, out Action<string, bool> setValue, out Action save)
	{
		setValue = null;
		save = null;
		try
		{
			return CreateBackingAccess(manager, keys, out setValue, out save);
		}
		catch (MissingMethodException)
		{
			return false;
		}
		catch (TypeLoadException)
		{
			return false;
		}
		catch (MemberAccessException)
		{
			return false;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static bool CreateBackingAccess(PreferenceSystemManager manager, IEnumerable<string> keys, out Action<string, bool> setValue, out Action save)
	{
		setValue = null;
		save = null;
		if (!(BackingManagerField?.GetValue(manager) is PreferenceManager preferenceManager))
		{
			return false;
		}
		Dictionary<string, PreferenceBool> preferences = new Dictionary<string, PreferenceBool>(StringComparer.Ordinal);
		foreach (string key in keys)
		{
			if (!preferenceManager.HasPreference<PreferenceBool>(key))
			{
				return false;
			}
			PreferenceBool preference = preferenceManager.GetPreference<PreferenceBool>(key);
			if (preference == null)
			{
				return false;
			}
			preferences.Add(key, preference);
		}
		setValue = delegate(string key, bool chosen)
		{
			preferences[key].Set(chosen);
		};
		save = preferenceManager.Save;
		return true;
	}

	internal static int ApplyChanges(IDictionary<string, bool> previous, bool value, Action<string, bool> setValue, Action save)
	{
		if (previous == null)
		{
			throw new ArgumentNullException("previous");
		}
		if (setValue == null)
		{
			throw new ArgumentNullException("setValue");
		}
		if (save == null)
		{
			throw new ArgumentNullException("save");
		}
		List<KeyValuePair<string, bool>> list = new List<KeyValuePair<string, bool>>();
		foreach (KeyValuePair<string, bool> previou in previous)
		{
			if (previou.Value != value)
			{
				list.Add(previou);
			}
		}
		if (list.Count == 0)
		{
			return 0;
		}
		try
		{
			foreach (KeyValuePair<string, bool> item3 in list)
			{
				setValue(item3.Key, value);
			}
			save();
			return list.Count;
		}
		catch (Exception ex)
		{
			List<Exception> list2 = new List<Exception> { ex };
			foreach (KeyValuePair<string, bool> item4 in list)
			{
				try
				{
					setValue(item4.Key, item4.Value);
				}
				catch (Exception item)
				{
					list2.Add(item);
				}
			}
			try
			{
				save();
			}
			catch (Exception item2)
			{
				list2.Add(item2);
			}
			if (list2.Count > 1)
			{
				throw new AggregateException(CMText.Choose("Unable to save or fully restore card settings. Check that the preferences file is writable.", "无法保存或完整还原卡片设置，请检查配置文件是否可写。"), list2);
			}
			throw new InvalidOperationException(CMText.Choose("The card settings could not be saved. Previous settings were restored.", "无法保存卡片设置，已恢复操作前的设置。"), ex);
		}
	}
}
