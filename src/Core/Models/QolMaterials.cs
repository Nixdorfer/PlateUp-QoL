using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlateUpQoL.Core.Models;

/// <summary>
/// Vanilla material lookup by name (models-pipeline.md §6, WP03). Every model uses the game's own materials (all "Simple Flat",
/// colour <c>_Color0</c>, measured by the WP04 self-test), so outlines / night fade / palette match vanilla.
/// <list type="bullet">
/// <item><see cref="Get" />: the loaded vanilla material of that exact name (index of <c>Resources.FindObjectsOfTypeAll&lt;Material&gt;</c>,
/// rebuilt once on a miss when it is older than a few seconds), else a magenta fallback and one log line per name;</item>
/// <item><see cref="Tinted" />: a cached copy of a vanilla material with another colour (for colours the palette lacks);</item>
/// <item><see cref="Missing" />: names that fell back (self-test check).</item>
/// </list>
/// Main thread only.
/// </summary>
public static class QolMaterials
{
	private static readonly Dictionary<string, Material> Index = new Dictionary<string, Material>(StringComparer.Ordinal);

	private static readonly Dictionary<string, Material> Tints = new Dictionary<string, Material>(StringComparer.Ordinal);

	private static readonly HashSet<string> MissingNames = new HashSet<string>(StringComparer.Ordinal);

	private static float _indexedAt = -1000f;

	private static Material _fallback;

	/// <summary>Names that were asked for and not found (they render magenta).</summary>
	public static IReadOnlyCollection<string> Missing => MissingNames;

	/// <summary>The colour property of the game's Simple Flat shader (KitchenLib MaterialUtils.CreateFlat writes it too).</summary>
	public const string ColorProperty = "_Color0";

	private static void Reindex()
	{
		Index.Clear();
		foreach (Material m in Resources.FindObjectsOfTypeAll<Material>())
		{
			if (m == null || string.IsNullOrEmpty(m.name) || Index.ContainsKey(m.name))
			{
				continue;
			}
			if (m.name.StartsWith("QoL ", StringComparison.Ordinal))
			{
				continue; // our own tints / fallback are never "vanilla"
			}
			Index[m.name] = m;
		}
		_indexedAt = Time.realtimeSinceStartup;
	}

	/// <summary>True when a vanilla material of this exact name is loaded.</summary>
	public static bool TryGet(string name, out Material material)
	{
		material = null;
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		if (Index.TryGetValue(name, out material) && material != null)
		{
			return true;
		}
		if (Time.realtimeSinceStartup - _indexedAt > 5f || Index.Count == 0)
		{
			Reindex();
			if (Index.TryGetValue(name, out material) && material != null)
			{
				return true;
			}
		}
		material = null;
		return false;
	}

	/// <summary>The vanilla material, or the magenta fallback (logged once per name).</summary>
	public static Material Get(string name)
	{
		if (TryGet(name, out Material m))
		{
			return m;
		}
		if (MissingNames.Add(name ?? ""))
		{
			Debug.LogWarning("[QoL/Models] material '" + name + "' not found, using magenta");
		}
		return Fallback;
	}

	/// <summary>Magenta "missing material" (a copy of a vanilla flat material when one exists, so it still gets outlines).</summary>
	public static Material Fallback
	{
		get
		{
			if (_fallback == null)
			{
				Material basis = null;
				TryGet("Plastic - White", out basis);
				_fallback = basis != null ? new Material(basis) : new Material(Shader.Find("Standard"));
				_fallback.name = "QoL missing material";
				SetColour(_fallback, Color.magenta);
			}
			return _fallback;
		}
	}

	/// <summary>A copy of vanilla <paramref name="basis" /> with colour <paramref name="colour" /> (cached per basis + colour).</summary>
	public static Material Tinted(string basis, Color colour)
	{
		string key = basis + "|" + ColorUtility.ToHtmlStringRGBA(colour);
		if (Tints.TryGetValue(key, out Material m) && m != null)
		{
			return m;
		}
		m = new Material(Get(basis)) { name = "QoL " + basis + " #" + ColorUtility.ToHtmlStringRGB(colour) };
		SetColour(m, colour);
		Tints[key] = m;
		return m;
	}

	/// <summary>Sets the flat colour (<c>_Color0</c>, else <c>_Color</c>); false when the shader has neither.</summary>
	public static bool SetColour(Material m, Color colour)
	{
		if (m == null)
		{
			return false;
		}
		if (m.HasProperty(ColorProperty))
		{
			m.SetColor(ColorProperty, colour);
			return true;
		}
		if (m.HasProperty("_Color"))
		{
			m.color = colour;
			return true;
		}
		return false;
	}

	/// <summary>The flat colour of a material (<c>_Color0</c> / <c>_Color</c>), magenta when it has none.</summary>
	public static Color ColourOf(Material m)
	{
		if (m != null && m.HasProperty(ColorProperty))
		{
			return m.GetColor(ColorProperty);
		}
		if (m != null && m.HasProperty("_Color"))
		{
			return m.color;
		}
		return Color.magenta;
	}

	/// <summary>Materials for a submesh name list (Get per name).</summary>
	public static Material[] For(IEnumerable<string> names)
	{
		List<Material> list = new List<Material>();
		foreach (string n in names)
		{
			list.Add(Get(n));
		}
		return list.ToArray();
	}
}
