using System;
using System.Collections.Generic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Runtime;
using UnityEngine;

namespace PlateUpQoL.Sushi.View;

/// <summary>Materials and Unity meshes of the procedural belt (design §4.4: blue = slow, yellow = fast, dark belt surface).</summary>
public static class SushiBeltLook
{
	/// <summary>Material set of a tile with no lane yet (prefab default).</summary>
	public const int Speedless = -1;

	public const float PlateY = 0.715f;

	public const string SlowMaterial = "Plastic - Blue";

	public const string FastMaterial = "Plastic - Yellow";

	public const string BeltMaterial = "Plastic - Black Dark";

	public static Material[] Materials(int speed)
	{
		return new[] { QolMaterials.Get(speed == (int)SushiSpeed.Fast ? FastMaterial : SlowMaterial), QolMaterials.Get(BeltMaterial) };
	}

	/// <summary>A Unity mesh of pure mesh data (two sub-meshes: body / belt).</summary>
	public static Mesh ToMesh(SushiBeltMeshData data, Mesh into = null)
	{
		Mesh mesh = into ?? new Mesh { name = "Sushi belt" };
		mesh.Clear();
		if (data.Positions.Count > 65000)
		{
			mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
		}
		Vector3[] v = new Vector3[data.Positions.Count];
		Vector3[] n = new Vector3[data.Normals.Count];
		for (int i = 0; i < v.Length; i++)
		{
			SushiVec3 p = data.Positions[i];
			v[i] = new Vector3(p.X, p.Y, p.Z);
			SushiVec3 q = data.Normals[i];
			n[i] = new Vector3(q.X, q.Y, q.Z);
		}
		mesh.vertices = v;
		mesh.normals = n;
		mesh.subMeshCount = 2;
		mesh.SetTriangles(data.Body, 0);
		mesh.SetTriangles(data.Belt, 1);
		mesh.RecalculateBounds();
		return mesh;
	}

	/// <summary>The speed of the lanes in a tile (a tile shows the colour of its first lane; two lanes of two loops may differ).</summary>
	public static int SpeedOf(IReadOnlyList<SushiPiece> pieces)
	{
		return pieces.Count == 0 ? Speedless : (int)pieces[0].Speed;
	}
}

/// <summary>
/// The view of a belt tile proxy: builds the lanes of its tile from the running belt (<see cref="SushiHost.Layout"/>) and
/// rebuilds when the belt changes. Hidden while the belt editor is open (the editor draws the draft).
/// </summary>
public class SushiTileView : MonoBehaviour
{
	private MeshFilter _filter;

	private MeshRenderer _renderer;

	private Mesh _mesh;

	private int _version = -1;

	private SushiTile _tile;

	private int _speed = int.MinValue;

	/// <summary>Tile views that built a mesh (self-test).</summary>
	public static int Built;

	/// <summary>Live tile views with lanes (self-test).</summary>
	public static readonly HashSet<SushiTileView> Live = new HashSet<SushiTileView>();

	public int Lanes { get; private set; }

	private void OnDisable()
	{
		Live.Remove(this);
	}

	private void OnDestroy()
	{
		Live.Remove(this);
		if (_mesh != null)
		{
			Destroy(_mesh);
		}
	}

	private void LateUpdate()
	{
		try
		{
			if (_filter == null)
			{
				_filter = GetComponent<MeshFilter>();
				_renderer = GetComponent<MeshRenderer>();
			}
			if (_renderer != null)
			{
				_renderer.enabled = QolGate.Sushi && !SushiHost.EditorOpen && Lanes > 0;
			}
			SushiTile tile = new SushiTile(Mathf.RoundToInt(transform.position.x), Mathf.RoundToInt(transform.position.z));
			if (_version == SushiHost.Version && tile == _tile)
			{
				return;
			}
			_version = SushiHost.Version;
			_tile = tile;
			IReadOnlyList<SushiPiece> pieces = SushiHost.Track.In(tile);
			Lanes = pieces.Count;
			// the tile view's transform turns with the appliance (fixed rotation = identity); build in world axes anyway
			SushiBeltMeshData data = SushiBeltMeshData.Build(pieces, tile.Centre);
			_mesh = SushiBeltLook.ToMesh(data, _mesh);
			if (_filter != null)
			{
				_filter.sharedMesh = _mesh;
			}
			transform.rotation = Quaternion.identity;
			int speed = SushiBeltLook.SpeedOf(pieces);
			if (speed != _speed && _renderer != null)
			{
				_speed = speed;
				_renderer.sharedMaterials = SushiBeltLook.Materials(speed);
			}
			if (Lanes > 0)
			{
				Live.Add(this);
				Built++;
			}
			else
			{
				Live.Remove(this);
			}
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("tile view", ex);
		}
	}
}

/// <summary>
/// The view side of a belt plate: finds its slot by the rest position of its entity (the slot's place at phase 0) and every
/// frame puts the plate (and the hold point, so the food follows) at the slot's place on the moving loop: smooth, equally
/// spaced (U5). Without a slot (stale view) the plate stays at rest.
/// </summary>
public class SushiCarrierMotion : MonoBehaviour
{
	public Transform Moving;

	private int _version = -1;

	private SushiSlotRef _slot = SushiSlotRef.None;

	private Vector3 _rest;

	/// <summary>Plate views that found their slot (self-test).</summary>
	public static readonly HashSet<SushiCarrierMotion> Identified = new HashSet<SushiCarrierMotion>();

	public SushiSlotRef Slot => _slot;

	private void OnDisable()
	{
		Identified.Remove(this);
	}

	private void OnDestroy()
	{
		Identified.Remove(this);
	}

	private void LateUpdate()
	{
		if (Moving == null)
		{
			return;
		}
		try
		{
			SushiRunLayout layout = SushiHost.Layout;
			Vector3 rest = transform.position;
			if (_version != SushiHost.Version || (rest - _rest).sqrMagnitude > 1e-4f)
			{
				_version = SushiHost.Version;
				_rest = rest;
				if (!layout.TryIdentify(new SushiVec2(rest.x, rest.z), out _slot))
				{
					_slot = SushiSlotRef.None;
				}
				if (_slot.Valid)
				{
					Identified.Add(this);
				}
				else
				{
					Identified.Remove(this);
				}
			}
			if (!_slot.Valid || _slot.Loop >= layout.Loops.Count)
			{
				Moving.localPosition = Vector3.zero;
				Moving.localRotation = Quaternion.identity;
				return;
			}
			SushiPose pose = layout.Pose(_slot);
			Moving.position = new Vector3(pose.Position.X, transform.position.y, pose.Position.Y);
			Moving.rotation = SushiSiteReader.Rotation(pose);
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("plate view", ex);
		}
	}
}
