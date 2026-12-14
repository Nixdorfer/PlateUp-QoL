using System;
using System.Collections.Generic;
using System.Text;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using KitchenData;

namespace PlateUpQoL.Picker;

/// <summary>
/// Hover card content, built the same way as the game's own appliance info card (Kitchen.ApplianceInfoView):
/// name, description, decoration points and "highly flammable" from the properties, tags, sections, upgradable,
/// enchantable; then the picker's price line.
/// </summary>
public static class ApplianceDetails
{
	public static List<DetailRow> GetRows(PickerEntry entry, bool originalPrice)
	{
		List<DetailRow> rows = new List<DetailRow>();
		if (entry.Decor != null)
		{
			rows.Add(DetailRow.Of(DetailKind.Title, ApplianceRegistry.GetDisplayName(entry)));
			rows.Add(DetailRow.Of(DetailKind.Description, entry.IsFloor ? L10n.T("Floor covering for a whole room.") : L10n.T("Wallpaper for a whole room.")));
			rows.Add(DetailRow.Of(DetailKind.Price, L10n.T("Free (wallpapers and floors have no price)")));
			rows.Add(DetailRow.Of(DetailKind.Hint, L10n.T("Pick it up and press interact inside a room to apply it to the whole room.")));
			return rows;
		}
		Appliance a = entry.Appliance;
		GlobalLocalisation gl = GameData.Main?.GlobalLocalisation;
		rows.Add(DetailRow.Of(DetailKind.Title, ApplianceRegistry.GetDisplayName(entry)));
		rows.Add(DetailRow.Of(DetailKind.Description, a.Description));
		if (a.Properties != null)
		{
			foreach (IApplianceProperty property in a.Properties)
			{
				if (property is CGivesDecoration decoration)
				{
					rows.Add(new DetailRow
					{
						Kind = DetailKind.Section,
						Title = Global(gl, "ADDS_DECORATION"),
						Body = DecorationIcons(gl, decoration.DecorationValues),
						Range = "",
						Centre = true
					});
				}
				else if (property is CHighlyFlammable)
				{
					rows.Add(DetailRow.Of(DetailKind.Tag, Global(gl, "CHighlyFlammable")));
				}
			}
		}
		if (a.Tags != null)
		{
			foreach (string tag in a.Tags)
			{
				rows.Add(DetailRow.Of(DetailKind.Tag, tag));
			}
		}
		if (a.Sections != null)
		{
			foreach (Appliance.Section section in a.Sections)
			{
				rows.Add(new DetailRow
				{
					Kind = DetailKind.Section,
					Title = section.Title ?? "",
					Body = section.Description ?? "",
					Range = section.RangeDescription ?? ""
				});
			}
		}
		if (a.HasUpgrades)
		{
			rows.Add(DetailRow.Of(DetailKind.Tag, Global(gl, "Upgradable")));
		}
		if (a.HasEnchantments)
		{
			rows.Add(DetailRow.Of(DetailKind.Tag, Global(gl, "Enchantable")));
		}
		rows.Add(DetailRow.Of(DetailKind.Price, (originalPrice && a.PurchaseCost > 0) ? L10n.F("Price: {0}", FormatPrice(a.PurchaseCost)) : L10n.T("Free")));
		return rows;
	}

	/// <summary>A purchase cost as the picker shows it everywhere (cards, hover card, status line): "$20", or "Free" for 0.</summary>
	public static string FormatPrice(int cost)
	{
		return (cost > 0) ? ("$" + cost) : L10n.T("Free");
	}


	private static string Global(GlobalLocalisation gl, string key)
	{
		if (gl == null)
		{
			return key;
		}
		try
		{
			return gl[key];
		}
		catch (Exception)
		{
			return key;
		}
	}

	/// <summary>Same as ApplianceInfoView.AddDecorationInfo: one decoration icon per point.</summary>
	public static string DecorationIcons(GlobalLocalisation gl, DecorationValues values)
	{
		StringBuilder sb = new StringBuilder();
		foreach (DecorationType type in DecorationValues.Types)
		{
			int count = 0;
			try
			{
				count = values[type];
			}
			catch (Exception)
			{
			}
			for (int i = 0; i < count; i++)
			{
				sb.Append((gl != null) ? gl.GetIcon(type) : ("[" + type + "]")).Append(' ');
			}
		}
		return sb.ToString().TrimEnd();
	}
}
