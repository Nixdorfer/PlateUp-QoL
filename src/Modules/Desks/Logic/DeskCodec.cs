using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Desks.Logic;

public enum DeskOpType
{
	Move = 1,
	Enable = 2,
	Choose = 3,
	SetAll = 4,
	Reset = 5
}

/// <summary>
/// One edit from the F5 window. Move: Arg = cabinet to insert before (0 = end). Enable / SetAll: Arg = 1 on, 0 off.
/// Choose: Arg = 1 enchantment, 0 upgrade; Arg2 = ApplianceID (0 = random). Reset: kind only.
/// </summary>
public struct DeskOp
{
	public DeskOpType Type;

	public DeskKind Kind;

	public int Cab;

	public int Arg;

	public int Arg2;

	public static DeskOp Move(DeskKind kind, int cab, int before)
	{
		return new DeskOp { Type = DeskOpType.Move, Kind = kind, Cab = cab, Arg = before };
	}

	public static DeskOp Enable(DeskKind kind, int cab, bool on)
	{
		return new DeskOp { Type = DeskOpType.Enable, Kind = kind, Cab = cab, Arg = on ? 1 : 0 };
	}

	public static DeskOp Choose(int cab, bool enchant, int appliance)
	{
		return new DeskOp { Type = DeskOpType.Choose, Cab = cab, Arg = enchant ? 1 : 0, Arg2 = appliance };
	}

	public static DeskOp SetAll(DeskKind kind, bool on)
	{
		return new DeskOp { Type = DeskOpType.SetAll, Kind = kind, Arg = on ? 1 : 0 };
	}

	public static DeskOp Reset(DeskKind kind)
	{
		return new DeskOp { Type = DeskOpType.Reset, Kind = kind };
	}
}

public static class DeskOps
{
	/// <summary>Applies an edit (host: authoritative; client: optimistic until the next snapshot). True when the model changed.</summary>
	public static bool Apply(DeskModel model, DeskOp op)
	{
		if (model == null)
		{
			return false;
		}
		switch (op.Type)
		{
		case DeskOpType.Move:
			return model.Move(op.Kind, op.Cab, op.Arg);
		case DeskOpType.Enable:
			return model.SetEnabled(op.Kind, op.Cab, op.Arg != 0);
		case DeskOpType.Choose:
			return model.Choose(op.Cab, op.Arg != 0, op.Arg2);
		case DeskOpType.SetAll:
			return model.SetAll(op.Kind, op.Arg != 0);
		case DeskOpType.Reset:
			model.Reset(op.Kind);
			return true;
		default:
			return false;
		}
	}
}

/// <summary>
/// Wire format for the host channel (all strings start with "desk."):
/// <code>desk.op|type|kind|cab|arg|arg2</code>
/// <code>desk.snap|version|desksPresent|nextId|cabs|order0|disabled0|order1|disabled1|order2|disabled2|order3|disabled3</code>
/// cabs = "id,x,z,appliance,price,flags,chosenUp,chosenEnch,chosenFor,targetedBy" joined by ';'; lists are ids joined by ','.
/// </summary>
public static class DeskCodec
{
	public const string Prefix = "desk.";

	public const string OpTag = "desk.op";

	public const string SnapTag = "desk.snap";

	public static string EncodeOp(DeskOp op)
	{
		return string.Join("|", OpTag, I((int)op.Type), I((int)op.Kind), I(op.Cab), I(op.Arg), I(op.Arg2));
	}

	public static bool TryDecodeOp(string text, out DeskOp op)
	{
		op = default(DeskOp);
		if (text == null)
		{
			return false;
		}
		string[] parts = text.Split('|');
		if (parts.Length != 6 || parts[0] != OpTag)
		{
			return false;
		}
		if (!TryI(parts[1], out var type) || !TryI(parts[2], out var kind) || !TryI(parts[3], out var cab) || !TryI(parts[4], out var arg) || !TryI(parts[5], out var arg2))
		{
			return false;
		}
		if (type < 1 || type > 5 || !DeskKinds.IsValid(kind))
		{
			return false;
		}
		op = new DeskOp { Type = (DeskOpType)type, Kind = (DeskKind)kind, Cab = cab, Arg = arg, Arg2 = arg2 };
		return true;
	}

	public static string EncodeSnapshot(DeskModel model)
	{
		StringBuilder sb = new StringBuilder(256);
		sb.Append(SnapTag).Append('|').Append(I(model.Version)).Append('|').Append(I(model.DesksPresent)).Append('|').Append(I(model.NextId)).Append('|');
		List<int> ids = new List<int>(model.Cabinets.Keys);
		ids.Sort();
		for (int i = 0; i < ids.Count; i++)
		{
			CabinetInfo c = model.Cabinets[ids[i]];
			if (i > 0)
			{
				sb.Append(';');
			}
			sb.Append(string.Join(",", I(c.Id), I(c.PosX), I(c.PosZ), I(c.ApplianceId), I(c.Price), I((int)c.Flags), I(c.ChosenUpgrade), I(c.ChosenEnchant), I(c.ChosenFor), I(c.TargetedBy)));
		}
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			sb.Append('|').Append(JoinIds(model.Order[k]));
			List<int> disabled = new List<int>(model.Disabled[k]);
			disabled.Sort();
			sb.Append('|').Append(JoinIds(disabled));
		}
		return sb.ToString();
	}

	public static bool TryDecodeSnapshot(string text, out DeskModel model)
	{
		model = null;
		if (text == null)
		{
			return false;
		}
		string[] parts = text.Split('|');
		if (parts.Length != 5 + 2 * DeskKinds.Count || parts[0] != SnapTag)
		{
			return false;
		}
		DeskModel m = new DeskModel();
		if (!TryI(parts[1], out m.Version) || !TryI(parts[2], out m.DesksPresent) || !TryI(parts[3], out m.NextId))
		{
			return false;
		}
		if (parts[4].Length > 0)
		{
			foreach (string entry in parts[4].Split(';'))
			{
				string[] f = entry.Split(',');
				if (f.Length != 10)
				{
					return false;
				}
				int[] v = new int[10];
				for (int i = 0; i < 10; i++)
				{
					if (!TryI(f[i], out v[i]))
					{
						return false;
					}
				}
				m.Cabinets[v[0]] = new CabinetInfo
				{
					Id = v[0], PosX = v[1], PosZ = v[2], ApplianceId = v[3], Price = v[4], Flags = (CabFlags)v[5],
					ChosenUpgrade = v[6], ChosenEnchant = v[7], ChosenFor = v[8], TargetedBy = v[9]
				};
			}
		}
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			if (!TrySplitIds(parts[5 + 2 * k], m.Order[k]))
			{
				return false;
			}
			List<int> disabled = new List<int>();
			if (!TrySplitIds(parts[6 + 2 * k], disabled))
			{
				return false;
			}
			m.Disabled[k].UnionWith(disabled);
		}
		model = m;
		return true;
	}

	private static string JoinIds(IEnumerable<int> ids)
	{
		StringBuilder sb = new StringBuilder();
		foreach (int id in ids)
		{
			if (sb.Length > 0)
			{
				sb.Append(',');
			}
			sb.Append(I(id));
		}
		return sb.ToString();
	}

	private static bool TrySplitIds(string text, List<int> into)
	{
		if (text.Length == 0)
		{
			return true;
		}
		foreach (string s in text.Split(','))
		{
			if (!TryI(s, out var id))
			{
				return false;
			}
			into.Add(id);
		}
		return true;
	}

	private static string I(int value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}

	private static bool TryI(string s, out int value)
	{
		return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
	}
}
