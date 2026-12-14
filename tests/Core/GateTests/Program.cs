using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;

namespace GateTests;

/// <summary>
/// Offline checks of the hot module gates over the built assembly's metadata and IL:
/// <list type="bullet">
/// <item>every type, ECS system (IModSystem / Kitchen / Unity.Entities system base) and view is in PlateUpQoL.*;</item>
/// <item>the module table (ModuleIds.All) matches the QolGate fields and the dictionary gate (IsOpen / Set) of every id;</item>
/// <item>every system's own OnUpdate reads its module's QolGate field, or calls QolGate.IsOpen("&lt;module id&gt;") (Desks: DesksModule.Active,
/// which the registry wires to QolGate.Desks); modules come from ModuleIds.All (namespace → id), Core / OrderHud are ungated;</item>
/// <item>every Harmony patch method (attribute patches, manually applied *Prefix/*Postfix/*Finalizer/*Transpiler methods and
/// [QolPatchCallback] methods) reads its module's QolGate field, unless it carries [QolGateExempt(reason)];</item>
/// <item>the QolChannels view-id table is distinct and in the high range.</item>
/// </list>
/// </summary>
public static class Program
{
	private static int _fail;

	private static int _pass;

	private static void Check(bool ok, string name, string detail = "")
	{
		if (ok)
		{
			_pass++;
		}
		else
		{
			_fail++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " - " + detail : ""));
	}

	private static readonly string[] PatchSuffixes = { "Prefix", "Postfix", "Finalizer", "Transpiler" };

	private static readonly HashSet<string> HarmonyKindAttributes = new HashSet<string>
	{
		"HarmonyLib.HarmonyPrefix", "HarmonyLib.HarmonyPostfix", "HarmonyLib.HarmonyFinalizer", "HarmonyLib.HarmonyTranspiler"
	};

	/// <summary>Ungated patches whose file this test must not require an attribute in (owned by other work), with the reason.</summary>
	private static readonly Dictionary<string, string> KnownUngated = new Dictionary<string, string>
	{
		["PlateUpQoL.Picker.ReLocalisePatch::Postfix"] = "re-translates the Picker pause-menu entries; NativeMenu.cs is being replaced by the F1 settings system"
	};

	/// <summary>Module gate accessors that read QolGate indirectly (Desks keeps its own delegate, set by the registry to QolGate.Desks). Value = module id.</summary>
	private static readonly Dictionary<string, string> GateAccessors = new Dictionary<string, string>
	{
		["PlateUpQoL.Desks.DesksModule::get_Active"] = ModuleIds.Desks
	};

	private static MetadataReader _md;

	private static PEReader _pe;

	public static int Main(string[] args)
	{
		string dll = args.Length > 0 ? args[0] : FindDll();
		if (dll == null || !File.Exists(dll))
		{
			Console.WriteLine("FAIL PlateUpQoL.dll not found (" + dll + "); build src/PlateUpQoL.csproj -c Release first");
			return 1;
		}
		Console.WriteLine("Assembly: " + dll);
		using FileStream stream = File.OpenRead(dll);
		using (_pe = new PEReader(stream))
		{
			_md = _pe.GetMetadataReader();
			TypeChecks();
			SystemChecks();
			PatchChecks();
		}
		ChannelChecks();
		TableChecks();
		DetectionChecks();
		Console.WriteLine();
		Console.WriteLine(_fail == 0 ? "ALL " + _pass + " CHECKS PASSED" : _fail + " CHECK(S) FAILED, " + _pass + " passed");
		return _fail == 0 ? 0 : 1;
	}

	private static string FindDll()
	{
		DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "PlateUpQoL.csproj")))
		{
			dir = dir.Parent;
		}
		if (dir == null)
		{
			return null;
		}
		string release = Path.Combine(dir.FullName, "src", "bin", "Release", "net472", "PlateUpQoL.dll");
		string debug = Path.Combine(dir.FullName, "src", "bin", "Debug", "net472", "PlateUpQoL.dll");
		return File.Exists(release) || !File.Exists(debug) ? release : debug;
	}

	// ---------------------------------------------------------------- types, systems, views

	private static void TypeChecks()
	{
		List<string> outside = new List<string>();
		int count = 0;
		foreach (TypeDefinitionHandle h in _md.TypeDefinitions)
		{
			TypeDefinition t = _md.GetTypeDefinition(h);
			if (!t.GetDeclaringType().IsNil)
			{
				continue;
			}
			string name = _md.GetString(t.Name);
			if (name == "<Module>" || name.StartsWith("<", StringComparison.Ordinal) || name.StartsWith("__", StringComparison.Ordinal))
			{
				continue;
			}
			if (Attributes(t.GetCustomAttributes()).Any(a => a.Type == "Microsoft.CodeAnalysis.EmbeddedAttribute" || a.Type == "System.Runtime.CompilerServices.CompilerGeneratedAttribute"))
			{
				continue; // compiler-emitted helper attributes
			}
			count++;
			string ns = _md.GetString(t.Namespace);
			if (ns != "PlateUpQoL" && !ns.StartsWith("PlateUpQoL.", StringComparison.Ordinal))
			{
				outside.Add(FullName(h));
			}
		}
		Check(count > 100 && outside.Count == 0, "every top-level type is in PlateUpQoL / PlateUpQoL.*", count + " types" + (outside.Count > 0 ? "; outside: " + string.Join(", ", outside) : ""));
	}

	private static void SystemChecks()
	{
		List<string> systems = new List<string>();
		List<string> views = new List<string>();
		List<string> outside = new List<string>();
		List<string> ungated = new List<string>();
		List<string> notCreated = new List<string>();
		foreach (TypeDefinitionHandle h in _md.TypeDefinitions)
		{
			TypeDefinition t = _md.GetTypeDefinition(h);
			string full = FullName(h);
			bool system = ImplementsModSystem(h) || BaseChainHas(h, (ns, n) => (ns.StartsWith("Kitchen", StringComparison.Ordinal) || ns == "Unity.Entities") && (n.EndsWith("System", StringComparison.Ordinal) || n.Contains("SystemBase")));
			bool view = !system && BaseChainHas(h, (ns, n) => ns.StartsWith("Kitchen", StringComparison.Ordinal) && n.Contains("View"));
			if (!system && !view)
			{
				continue;
			}
			(system ? systems : views).Add(full);
			if (!full.StartsWith("PlateUpQoL.", StringComparison.Ordinal))
			{
				outside.Add(full);
			}
			if (!system || (t.Attributes & TypeAttributes.Abstract) != 0)
			{
				continue;
			}
			// The game only creates mod systems that implement IModSystem (the assembly is not handed to KitchenLib): any other
			// concrete system silently never exists (smoke test 2026-12-14: Cards controller null, essentials / + Run dead).
			if (!ImplementsModSystem(h))
			{
				notCreated.Add(full);
			}
			string module = ModuleOf(full);
			if (ModuleIds.IsUngated(full))
			{
				continue; // Core (settings / net channel, F1) and the Core-gated order HUD are never switched off: no gate to read.
			}
			foreach (MethodDefinitionHandle mh in t.GetMethods())
			{
				MethodDefinition m = _md.GetMethodDefinition(mh);
				if (_md.GetString(m.Name) != "OnUpdate" || m.RelativeVirtualAddress == 0)
				{
					continue;
				}
				HashSet<string> gates = GateReads(m);
				if (module == null || !gates.Contains(module))
				{
					ungated.Add(full + " (module " + (module ?? "?") + ", reads " + (gates.Count == 0 ? "none" : string.Join("/", gates)) + ")");
				}
			}
		}
		Check(systems.Count > 20, "systems found", systems.Count + " systems, " + views.Count + " views");
		Check(outside.Count == 0, "every system / view is in PlateUpQoL.*", string.Join(", ", outside));
		Check(ungated.Count == 0, "every system OnUpdate reads its module's QolGate", string.Join("; ", ungated));
		Check(notCreated.Count == 0, "every concrete system implements IModSystem (else the game never creates it)", string.Join(", ", notCreated));
	}

	// ---------------------------------------------------------------- Harmony patches

	private static void PatchChecks()
	{
		Dictionary<string, int> gated = new Dictionary<string, int>();
		Dictionary<string, int> exempt = new Dictionary<string, int>();
		List<string> bad = new List<string>();
		List<string> exemptList = new List<string>();
		int patchClasses = 0;
		foreach (TypeDefinitionHandle h in _md.TypeDefinitions)
		{
			TypeDefinition t = _md.GetTypeDefinition(h);
			string full = FullName(h);
			if (!full.StartsWith("PlateUpQoL.", StringComparison.Ordinal) || _md.GetString(t.Name).StartsWith("<", StringComparison.Ordinal))
			{
				continue;
			}
			bool patchClass = Attributes(t.GetCustomAttributes()).Any(a => a.Type == "HarmonyLib.HarmonyPatch") || t.GetMethods().Any(mh => Attributes(_md.GetMethodDefinition(mh).GetCustomAttributes()).Any(a => a.Type == "HarmonyLib.HarmonyPatch"));
			if (patchClass)
			{
				patchClasses++;
			}
			foreach (MethodDefinitionHandle mh in t.GetMethods())
			{
				MethodDefinition m = _md.GetMethodDefinition(mh);
				string name = _md.GetString(m.Name);
				if (name.Contains('<'))
				{
					continue;
				}
				List<(string Type, string Arg)> attrs = Attributes(m.GetCustomAttributes());
				bool isPatch = (patchClass && (PatchSuffixes.Contains(name) || attrs.Any(a => HarmonyKindAttributes.Contains(a.Type))))
					|| PatchSuffixes.Any(s => name.EndsWith(s, StringComparison.Ordinal))
					|| attrs.Any(a => a.Type == "PlateUpQoL.Core.QolPatchCallbackAttribute");
				if (!isPatch)
				{
					continue;
				}
				string id = full + "::" + name;
				string module = ModuleOf(full) ?? "?";
				(string Type, string Arg) ex = attrs.FirstOrDefault(a => a.Type == "PlateUpQoL.Core.QolGateExemptAttribute");
				string reason = ex.Type != null ? ex.Arg : (KnownUngated.TryGetValue(id, out string known) ? known : null);
				if (reason != null)
				{
					exempt[module] = exempt.GetValueOrDefault(module) + 1;
					exemptList.Add(id + ": " + reason);
					if (string.IsNullOrWhiteSpace(reason))
					{
						bad.Add(id + " (exempt without a reason)");
					}
					continue;
				}
				HashSet<string> gates = GateReads(m);
				if (gates.Contains(module))
				{
					gated[module] = gated.GetValueOrDefault(module) + 1;
				}
				else
				{
					bad.Add(id + " (module " + module + ", reads " + (gates.Count == 0 ? "no gate" : string.Join("/", gates)) + ")");
				}
			}
		}
		foreach (ModuleIds.Entry e in ModuleIds.All)
		{
			Console.WriteLine("INFO " + e.Id + ": " + gated.GetValueOrDefault(e.Id) + " gated patch method(s), " + exempt.GetValueOrDefault(e.Id) + " exempt");
		}
		foreach (string e in exemptList)
		{
			Console.WriteLine("INFO exempt " + e);
		}
		Check(patchClasses >= 20, "Harmony patch classes found", patchClasses.ToString());
		// Floors: catch a discovery that silently finds nothing (counts at the time of writing: 26 / 4 / 8 / 2 gated).
		Check(gated.GetValueOrDefault(ModuleIds.Builder) >= 26 && gated.GetValueOrDefault(ModuleIds.Picker) >= 4 && gated.GetValueOrDefault(ModuleIds.Cards) >= 8 && gated.GetValueOrDefault(ModuleIds.Desks) >= 2, "gated patch methods found in every module");
		Check(bad.Count == 0, "every Harmony patch method reads its module's QolGate (or is exempt with a reason)", string.Join("; ", bad));
	}

	// ---------------------------------------------------------------- channel table

	private static void ChannelChecks()
	{
		int[] ids = QolChannels.All.Select(c => c.Id).ToArray();
		Check(ids.Length == 4 && ids.Distinct().Count() == ids.Length, "QolChannels: one distinct view id per channel", string.Join(",", ids));
		Check(ids.All(id => id > 0 && (id & 0x40000000) != 0), "QolChannels: ids positive and in the high range");
		Check(QolChannels.All.All(c => c.Id == QolChannels.StableId(c.Key)) && QolChannels.Fnv1a("a") == 0xE40C292Cu, "QolChannels: ids are the stable FNV-1a of the keys");
		Check(QolChannels.All.Select(c => c.Module).OrderBy(m => m).SequenceEqual(new[] { QolChannels.NetModule, ModuleIds.Cards, "core", ModuleIds.Picker }.OrderBy(m => m)), "QolChannels: Core net (every module's requests, ex-Builder) + Picker + Cards + Core settings (Desks has no channel)");
		Check(QolChannels.Net == QolChannels.StableId("PlateUpQoL.Core.Net.v1") && !QolChannels.IsOurs(QolChannels.StableId("PlateUpQoL.Builder.Channel.v1")), "QolChannels: the Builder channel moved to Core (old id retired)");
		Check(QolChannels.IsOurs(QolChannels.Cards) && !QolChannels.IsOurs(1), "QolChannels.IsOurs");
	}

	// ---------------------------------------------------------------- metadata helpers

	/// <summary>Module id of a type (from the ModuleIds table, by namespace), or null (Core / unknown).</summary>
	private static string ModuleOf(string fullName) => ModuleIds.OfType(fullName)?.Id;

	// ---------------------------------------------------------------- gate detection on known IL (this test assembly)

	private static bool SampleIsOpen() => QolGate.IsOpen(ModuleIds.Sushi);

	private static bool SampleField() => QolGate.Tables;

	private static bool SampleNone() => string.IsNullOrEmpty(ModuleIds.Sushi);

	private static bool SampleIsOpenVariable(string id) => QolGate.IsOpen(id);

	private static void DetectionChecks()
	{
		MetadataReader md = _md;
		PEReader pe = _pe;
		try
		{
			using FileStream stream = File.OpenRead(typeof(Program).Assembly.Location);
			using (_pe = new PEReader(stream))
			{
				_md = _pe.GetMetadataReader();
				Dictionary<string, HashSet<string>> reads = new Dictionary<string, HashSet<string>>();
				foreach (MethodDefinitionHandle h in _md.MethodDefinitions)
				{
					MethodDefinition m = _md.GetMethodDefinition(h);
					string name = _md.GetString(m.Name);
					if (name.StartsWith("Sample", StringComparison.Ordinal))
					{
						reads[name] = GateReads(m);
					}
				}
				Check(reads.TryGetValue("SampleIsOpen", out HashSet<string> a) && a.SetEquals(new[] { "sushi" }), "detection: QolGate.IsOpen(ModuleIds.Sushi) counts as the sushi gate", a == null ? "missing" : string.Join(",", a));
				Check(reads.TryGetValue("SampleField", out HashSet<string> b) && b.SetEquals(new[] { "tables" }), "detection: QolGate.Tables field counts as the tables gate", b == null ? "missing" : string.Join(",", b));
				Check(reads.TryGetValue("SampleNone", out HashSet<string> c) && c.Count == 0, "detection: an ldstr without IsOpen is no gate", c == null ? "missing" : string.Join(",", c));
				Check(reads.TryGetValue("SampleIsOpenVariable", out HashSet<string> d) && d.Count == 0, "detection: IsOpen of a variable id is no gate (module unknown)", d == null ? "missing" : string.Join(",", d));
			}
		}
		finally
		{
			_md = md;
			_pe = pe;
		}
	}

	// ---------------------------------------------------------------- module table / dictionary gate

	private static void TableChecks()
	{
		List<string> ids = ModuleIds.All.Select(e => e.Id).ToList();
		Check(ids.Distinct().Count() == ids.Count && ids.Take(4).SequenceEqual(new[] { "builder", "picker", "cards", "desks" }), "ModuleIds: distinct ids, the four first modules keep their order", string.Join(",", ids));
		Check(new[] { "extras", "tables", "conveyors", "takeout", "sushi", "buffet", "dishes" }.All(ids.Contains), "ModuleIds: batch 3 modules extras / tables / conveyors / takeout / sushi / buffet / dishes (design §1)");
		List<string> badField = new List<string>();
		foreach (ModuleIds.Entry e in ModuleIds.All)
		{
			FieldInfo f = typeof(QolGate).GetField(e.GateField, BindingFlags.Public | BindingFlags.Static);
			if (f == null || f.FieldType != typeof(bool) || e.Namespace != "PlateUpQoL." + e.GateField)
			{
				badField.Add(e.Id);
				continue;
			}
			bool before = (bool)f.GetValue(null);
			QolGate.Set(e.Id, false);
			bool closed = !(bool)f.GetValue(null) && !QolGate.IsOpen(e.Id);
			f.SetValue(null, true);
			bool open = QolGate.IsOpen(e.Id);
			QolGate.Set(e.Id, before);
			if (!closed || !open)
			{
				badField.Add(e.Id + "(set/isOpen)");
			}
		}
		Check(badField.Count == 0, "QolGate: one bool field per module, IsOpen / Set go through the dictionary to it", string.Join(",", badField));
		QolGate.Set("later.module", false);
		bool dyn = !QolGate.IsOpen("later.module") && QolGate.Ids.Contains("later.module");
		QolGate.Set("later.module", true);
		Check(dyn && QolGate.IsOpen("later.module") && QolGate.IsOpen("core") && QolGate.IsOpen(null), "QolGate: unknown ids are created on Set, core / null always open");
		Check(ModuleIds.OfType("PlateUpQoL.Sushi.Net.X")?.Id == "sushi" && ModuleIds.OfType("PlateUpQoL.SushiX.Y") == null && ModuleIds.IsUngated("PlateUpQoL.Core.Net.QolNetHost") && ModuleIds.IsUngated("PlateUpQoL.OrderHud.HudSystem") && !ModuleIds.IsUngated("PlateUpQoL.Builder.X"), "ModuleIds: namespace → module, Core / OrderHud ungated");
	}

	private static string FullName(TypeDefinitionHandle h)
	{
		TypeDefinition t = _md.GetTypeDefinition(h);
		TypeDefinitionHandle outer = t.GetDeclaringType();
		if (!outer.IsNil)
		{
			return FullName(outer) + "+" + _md.GetString(t.Name);
		}
		string ns = _md.GetString(t.Namespace);
		return (ns.Length > 0 ? ns + "." : "") + _md.GetString(t.Name);
	}

	private static (string Ns, string Name) RefName(EntityHandle h)
	{
		switch (h.Kind)
		{
		case HandleKind.TypeDefinition:
		{
			TypeDefinition t = _md.GetTypeDefinition((TypeDefinitionHandle)h);
			return (_md.GetString(t.Namespace), _md.GetString(t.Name));
		}
		case HandleKind.TypeReference:
		{
			TypeReference t = _md.GetTypeReference((TypeReferenceHandle)h);
			return (_md.GetString(t.Namespace), _md.GetString(t.Name));
		}
		case HandleKind.TypeSpecification:
			return RefName(GenericDefinition((TypeSpecificationHandle)h));
		default:
			return ("", "");
		}
	}

	/// <summary>The generic type of a GENERICINST type spec (base types like ResponsiveObjectView&lt;A, B&gt;).</summary>
	private static EntityHandle GenericDefinition(TypeSpecificationHandle h)
	{
		BlobReader blob = _md.GetBlobReader(_md.GetTypeSpecification(h).Signature);
		if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
		{
			return default;
		}
		blob.ReadSignatureTypeCode();
		return blob.ReadTypeHandle();
	}

	private static bool BaseChainHas(TypeDefinitionHandle h, Func<string, string, bool> externalMatch)
	{
		EntityHandle b = _md.GetTypeDefinition(h).BaseType;
		for (int depth = 0; depth < 20 && !b.IsNil; depth++)
		{
			if (b.Kind == HandleKind.TypeSpecification)
			{
				b = GenericDefinition((TypeSpecificationHandle)b);
				if (b.IsNil)
				{
					return false;
				}
			}
			if (b.Kind == HandleKind.TypeDefinition)
			{
				b = _md.GetTypeDefinition((TypeDefinitionHandle)b).BaseType;
				continue;
			}
			(string ns, string name) = RefName(b);
			return externalMatch(ns, name);
		}
		return false;
	}

	private static bool ImplementsModSystem(TypeDefinitionHandle h)
	{
		for (TypeDefinitionHandle cur = h; !cur.IsNil;)
		{
			TypeDefinition t = _md.GetTypeDefinition(cur);
			foreach (InterfaceImplementationHandle ih in t.GetInterfaceImplementations())
			{
				if (RefName(_md.GetInterfaceImplementation(ih).Interface).Name == "IModSystem")
				{
					return true;
				}
			}
			EntityHandle b = t.BaseType;
			if (b.Kind == HandleKind.TypeSpecification)
			{
				b = GenericDefinition((TypeSpecificationHandle)b);
			}
			cur = !b.IsNil && b.Kind == HandleKind.TypeDefinition ? (TypeDefinitionHandle)b : default;
		}
		return false;
	}

	private sealed class StringOnlyProvider : ICustomAttributeTypeProvider<string>
	{
		public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
		public string GetSystemType() => "System.Type";
		public string GetSZArrayType(string elementType) => elementType + "[]";
		public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => "def";
		public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => "ref";
		public string GetTypeFromSerializedName(string name) => name;
		public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
		public bool IsSystemType(string type) => type == "System.Type";
	}

	/// <summary>(attribute type full name, first string argument or null).</summary>
	private static List<(string Type, string Arg)> Attributes(CustomAttributeHandleCollection handles)
	{
		List<(string, string)> list = new List<(string, string)>();
		foreach (CustomAttributeHandle ah in handles)
		{
			CustomAttribute a = _md.GetCustomAttribute(ah);
			EntityHandle type = a.Constructor.Kind == HandleKind.MethodDefinition
				? (EntityHandle)_md.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType()
				: _md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent;
			(string ns, string name) = RefName(type);
			string arg = null;
			if (ns == "PlateUpQoL.Core")
			{
				try
				{
					CustomAttributeValue<string> v = a.DecodeValue(new StringOnlyProvider());
					arg = v.FixedArguments.Length > 0 ? v.FixedArguments[0].Value as string : null;
				}
				catch (Exception)
				{
				}
			}
			list.Add((ns + "." + name, arg));
		}
		return list;
	}

	private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
		.Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value, o => o);

	/// <summary>
	/// Module ids whose gate the method body reads: a QolGate field (by the ModuleIds table), <c>QolGate.IsOpen</c> right after
	/// <c>ldstr "&lt;id&gt;"</c> (ModuleIds constants compile to ldstr), or a gate accessor.
	/// </summary>
	private static HashSet<string> GateReads(MethodDefinition m)
	{
		HashSet<string> found = new HashSet<string>();
		string lastString = null;
		if (m.RelativeVirtualAddress == 0)
		{
			return found;
		}
		ImmutableArray<byte> il = _pe.GetMethodBody(m.RelativeVirtualAddress).GetILContent();
		int i = 0;
		while (i < il.Length)
		{
			// Only an ldstr immediately before the call counts as IsOpen's argument.
			string argument = lastString;
			lastString = null;
			short value = il[i];
			i++;
			if (value == 0xFE)
			{
				value = (short)(0xFE00 | il[i]);
				i++;
			}
			if (!OpCodesByValue.TryGetValue(value, out OpCode op))
			{
				throw new InvalidOperationException("unknown opcode 0x" + value.ToString("X") + " in " + _md.GetString(m.Name));
			}
			switch (op.OperandType)
			{
			case OperandType.InlineString:
			{
				int token = BitConverter.ToInt32(il.AsSpan(i, 4));
				i += 4;
				lastString = _md.GetUserString(MetadataTokens.UserStringHandle(token & 0x00FFFFFF));
				continue;
			}
			case OperandType.InlineNone:
				break;
			case OperandType.ShortInlineBrTarget:
			case OperandType.ShortInlineI:
			case OperandType.ShortInlineVar:
				i += 1;
				break;
			case OperandType.InlineVar:
				i += 2;
				break;
			case OperandType.InlineI8:
			case OperandType.InlineR:
				i += 8;
				break;
			case OperandType.InlineSwitch:
			{
				int n = BitConverter.ToInt32(il.AsSpan(i, 4));
				i += 4 + 4 * n;
				break;
			}
			case OperandType.InlineField:
			case OperandType.InlineMethod:
			{
				int token = BitConverter.ToInt32(il.AsSpan(i, 4));
				i += 4;
				EntityHandle h = MetadataTokens.EntityHandle(token);
				if (h.Kind == HandleKind.FieldDefinition)
				{
					FieldDefinition f = _md.GetFieldDefinition((FieldDefinitionHandle)h);
					if (FullName(f.GetDeclaringType()) == "PlateUpQoL.Core.QolGate")
					{
						string field = _md.GetString(f.Name);
						ModuleIds.Entry e = ModuleIds.All.FirstOrDefault(x => x.GateField == field);
						if (e != null)
						{
							found.Add(e.Id);
						}
					}
				}
				else if (h.Kind == HandleKind.MethodDefinition)
				{
					MethodDefinition md = _md.GetMethodDefinition((MethodDefinitionHandle)h);
					string owner = FullName(md.GetDeclaringType());
					if (owner == "PlateUpQoL.Core.QolGate")
					{
						if (_md.GetString(md.Name) == "IsOpen" && argument != null)
						{
							found.Add(argument);
						}
					}
					else if (GateAccessors.TryGetValue(owner + "::" + _md.GetString(md.Name), out string gateModule))
					{
						found.Add(gateModule);
					}
				}
				break;
			}
			default:
				i += 4;
				break;
			}
		}
		return found;
	}
}
