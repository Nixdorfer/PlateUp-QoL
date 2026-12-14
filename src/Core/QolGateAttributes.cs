using System;

namespace PlateUpQoL.Core;

/// <summary>
/// A Harmony patch method (prefix / postfix / finalizer / transpiler) that deliberately does NOT check <see cref="QolGate" />,
/// with the reason. Only for patches that are a no-op on vanilla data or pure bookkeeping, so the game still behaves like vanilla
/// while the module is off. tests/Core/GateTests fails on any other ungated patch method.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class QolGateExemptAttribute : Attribute
{
	public string Reason { get; }

	public QolGateExemptAttribute(string reason)
	{
		Reason = reason;
	}
}

/// <summary>
/// A method a transpiler inserts into game code (or any other patch callback whose name does not end in
/// Prefix / Postfix / Finalizer / Transpiler). tests/Core/GateTests checks it references <see cref="QolGate" /> like a patch method.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class QolPatchCallbackAttribute : Attribute
{
}
