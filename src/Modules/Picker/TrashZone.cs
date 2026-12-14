using UnityEngine;

namespace PlateUpQoL.Picker;

public static class TrashZone
{
	private const float TileSize = 1f;

	/// <summary>F1 → Appliances → Deleter → zone size (set by the settings binding).</summary>
	internal static int ZoneTiles = 3;

	private static GameObject _outlineObject;

	private static LineRenderer _line;

	public static bool IsSet { get; private set; }

	public static Vector3 Corner { get; private set; }

	public static float Size => ZoneTiles;

	public static bool DeleteRequested { get; set; }

	public static void SetAtPosition(Vector3 worldPosition)
	{
		float x = Mathf.Floor(worldPosition.x / 1f) * 1f;
		float z = Mathf.Floor(worldPosition.z / 1f) * 1f;
		Corner = new Vector3(x, worldPosition.y, z);
		IsSet = true;
		DrawOutline();
	}

	public static bool Contains(Vector3 worldPosition)
	{
		return IsSet && Contains(Corner, Size, worldPosition);
	}

	public static bool Contains(Vector3 corner, float size, Vector3 worldPosition)
	{
		return worldPosition.x >= corner.x && worldPosition.x <= corner.x + size && worldPosition.z >= corner.z && worldPosition.z <= corner.z + size;
	}

	private static void DrawOutline()
	{
		if (_outlineObject == null)
		{
			_outlineObject = new GameObject("DorysAppliancePickerTrashZoneOutline");
			Object.DontDestroyOnLoad(_outlineObject);
			_line = _outlineObject.AddComponent<LineRenderer>();
			_line.loop = true;
			_line.positionCount = 4;
			_line.widthMultiplier = 0.08f;
			_line.useWorldSpace = true;
			_line.material = new Material(Shader.Find("Sprites/Default"));
			_line.startColor = Color.red;
			_line.endColor = Color.red;
		}
		float y = Corner.y + 0.05f;
		_line.SetPosition(0, new Vector3(Corner.x, y, Corner.z));
		_line.SetPosition(1, new Vector3(Corner.x + Size, y, Corner.z));
		_line.SetPosition(2, new Vector3(Corner.x + Size, y, Corner.z + Size));
		_line.SetPosition(3, new Vector3(Corner.x, y, Corner.z + Size));
	}
}
