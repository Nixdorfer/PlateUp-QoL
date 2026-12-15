using System;
using PlateUpQoL.Builder;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Net;
using PlateUpQoL.Sushi.Runtime;
using PlateUpQoL.Sushi.View;
using UnityEngine;

namespace PlateUpQoL.Sushi.Editor;

/// <summary>
/// The belt editor (design §H "编辑器", U5: prep phase only): the Sushi document of the F8 editor (<see cref="IEditDocument"/>),
/// so the editor camera, input blocking and pointer suspension are the layout editor's. Left drag lays a lane (drag direction =
/// travel direction; the half of the tile pressed picks the lane), a left click on a lane makes its whole loop the tool's speed,
/// right click / right drag removes. Ctrl+Z / Ctrl+Y, Enter = apply, Esc = close. The draft is drawn as one procedural mesh;
/// the applied belt's tile views hide meanwhile. "Apply" is greyed with the reason (rule, coins) and runs on the host
/// (<see cref="SushiHost.Pending"/>). WP16: on a client the editor validates against the host's site (<c>sushi.site</c>, refreshed
/// every 2 s) and applies through <c>sushi.apply</c> (<see cref="SushiNet"/>); doors the lanes pass become hatches in the same apply.
/// </summary>
public sealed class SushiEditorDocument : IEditDocument
{
	public static readonly SushiEditorDocument Instance = new SushiEditorDocument();

	public string Id => "sushi";

	/// <summary>The host has not read the restaurant yet (first frames of the editor).</summary>
	public const string KeyWait = "sushi.edit.wait";

	public SushiEditorModel Model { get; private set; }

	public SushiSpeed Tool = SushiSpeed.Slow;

	/// <summary>The document is open (the editor shows it).</summary>
	public bool IsOpen { get; private set; }

	public SushiValidation Validation { get; private set; }

	public SushiQuote Quote { get; private set; }

	public string Blocker { get; private set; }

	private int _validatedVersion = -1;

	private int _validatedSiteReads = -1;

	private bool _leftDown;

	private bool _rightDown;

	private SushiVec2 _press;

	private GameObject _preview;

	private Mesh _previewMesh;

	private int _previewVersion = -1;

	private SushiHost.ApplyRequest _sent;

	/// <summary>Panel rect in GUI coordinates (last OnGUI).</summary>
	internal Rect Panel;

	/// <summary>Opens the editor on the belt (ping at the console / a belt tile, the self-test).</summary>
	public static void Open()
	{
		if (!QolGate.Sushi)
		{
			EditHud.Toast(QolText.T("sushi.edit.moduleOff"), error: true);
			return;
		}
		if (!QolGate.Builder)
		{
			// the editor runs inside the F8 layout editor (camera, input, HUD), which only ticks while the Builder module is on
			EditHud.Toast(QolText.T("sushi.edit.needBuilder"), error: true);
			return;
		}
		if (SushiNet.Remote && !Core.Net.QolNet.Connected)
		{
			EditHud.Toast(QolText.T(SushiNet.KeyNoHost), error: true);
			return;
		}
		if (!Kitchen.GameInfo.IsPreparationTime)
		{
			EditHud.Toast(QolText.T("sushi.edit.prepOnly"), error: true);
			return;
		}
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
		}
		EditMode.RequestEnter(Instance);
	}

	public void Enter()
	{
		Model = new SushiEditorModel(SushiHost.Track);
		IsOpen = true;
		SushiHost.EditorOpen = true;
		SushiHost.SiteWanted = true;
		SushiHost.Site = null;
		_validatedVersion = -1;
		_previewVersion = -1;
		_leftDown = _rightDown = false;
		_sent = null;
		if (SushiNet.Remote)
		{
			SushiHost.Balance = null;
			SushiNet.RequestSite();
		}
		SushiEditorGui.Keep();
		SushiModule.Log("belt editor opened (" + SushiHost.Track.Count + " lanes)");
	}

	public void Exit()
	{
		if (Model != null && Model.Changed)
		{
			EditHud.Toast(QolText.T("sushi.edit.unsaved"));
		}
		IsOpen = false;
		SushiHost.EditorOpen = false;
		SushiHost.SiteWanted = false;
		_leftDown = _rightDown = false;
		if (_preview != null)
		{
			UnityEngine.Object.Destroy(_preview);
			_preview = null;
		}
	}

	public bool PointerOverPanel(Vector2 screen)
	{
		// screen: origin bottom-left; GUI: origin top-left
		Vector2 gui = new Vector2(screen.x, Screen.height - screen.y);
		return IsOpen && Panel.Contains(gui);
	}

	public void Tick()
	{
		if (!QolGate.Sushi)
		{
			EditHud.Toast(QolText.T("sushi.edit.moduleOff"), error: true);
			EditMode.Exit(null);
			return;
		}
		if (_sent != null && _sent.Done)
		{
			Finish(_sent);
			_sent = null;
		}
		if (Model != null && !Model.Changed && !Model.Track.SameAs(SushiHost.Track))
		{
			Model.Rebase(SushiHost.Track);
		}
		HandleKeys();
		if (!IsOpen)
		{
			return;
		}
		HandleMouse();
		Revalidate();
		DrawPreview();
	}

	private void HandleKeys()
	{
		if (EditInput.KeyDown(KeyCode.Escape))
		{
			EditMode.Exit(null);
			return;
		}
		bool ctrl = EditInput.Ctrl;
		if (ctrl && EditInput.KeyDown(KeyCode.Z))
		{
			Model.Undo();
		}
		if (ctrl && EditInput.KeyDown(KeyCode.Y))
		{
			Model.Redo();
		}
		if (EditInput.KeyDown(KeyCode.Alpha1) || EditInput.KeyDown(KeyCode.Keypad1))
		{
			Tool = SushiSpeed.Slow;
		}
		if (EditInput.KeyDown(KeyCode.Alpha2) || EditInput.KeyDown(KeyCode.Keypad2))
		{
			Tool = SushiSpeed.Fast;
		}
		if (EditInput.KeyDown(KeyCode.Return) || EditInput.KeyDown(KeyCode.KeypadEnter))
		{
			RequestApply();
		}
	}

	private void HandleMouse()
	{
		Vector2 mouse = EditInput.MousePosition;
		bool overPanel = PointerOverPanel(mouse);
		if (EditInput.MouseDown(0) && !overPanel && Ground(mouse, out SushiVec2 p))
		{
			_leftDown = true;
			_press = p;
		}
		if (_leftDown && !EditInput.MouseHeld(0))
		{
			_leftDown = false;
			if (Ground(mouse, out SushiVec2 release))
			{
				Model.Left(_press, release, Tool);
			}
		}
		if (EditInput.MouseDown(1) && !overPanel && Ground(mouse, out SushiVec2 r))
		{
			_rightDown = true;
			_press = r;
		}
		if (_rightDown && !EditInput.MouseHeld(1))
		{
			_rightDown = false;
			if (Ground(mouse, out SushiVec2 release))
			{
				Model.RightDrag(_press, release);
			}
		}
	}

	/// <summary>World floor point (x, z) under a screen point (tile coordinates = world coordinates).</summary>
	public static bool Ground(Vector2 screen, out SushiVec2 point)
	{
		point = default;
		Camera cam = Camera.main;
		if (cam == null)
		{
			return false;
		}
		Ray ray = cam.ScreenPointToRay(screen);
		Plane plane = new Plane(Vector3.up, Vector3.zero);
		if (!plane.Raycast(ray, out float enter))
		{
			return false;
		}
		Vector3 hit = ray.GetPoint(enter);
		point = new SushiVec2(hit.x, hit.z);
		return true;
	}

	private void Revalidate()
	{
		if (Model == null || (_validatedVersion == Model.Version && _validatedSiteReads == SushiHost.SiteReads))
		{
			return;
		}
		_validatedVersion = Model.Version;
		_validatedSiteReads = SushiHost.SiteReads;
		Validation = Model.Validate(SushiHost.Site);
		Quote = Model.Quote(SushiHost.Prices);
		Blocker = Model.Blocker(Validation, Quote, SushiHost.ChargeCosts, SushiHost.Balance);
		if (Blocker == null && SushiHost.Site == null)
		{
			Blocker = KeyWait;
		}
	}

	public void RequestApply()
	{
		if (Model == null || _sent != null)
		{
			return;
		}
		Revalidate();
		if (Blocker != null)
		{
			EditHud.Toast(QolText.T(Blocker), error: true);
			return;
		}
		SushiHost.ApplyRequest req = new SushiHost.ApplyRequest { Track = Model.Track.Clone() };
		if (SushiNet.Remote)
		{
			// a client: the host applies (same rules, coins, doors) on the belt this draft was drawn on
			if (!SushiNet.SendApply(Model.Baseline, req))
			{
				EditHud.Toast(QolText.T(SushiNet.KeyNoHost), error: true);
				return;
			}
			_sent = req;
			return;
		}
		if (SushiHost.Pending != null)
		{
			EditHud.Toast(QolText.T(SushiNet.KeyBusy), error: true);
			return;
		}
		req.Baseline = Model.Baseline.Clone();
		_sent = req;
		SushiHost.Pending = req;
	}

	/// <summary>The apply request in flight (self-test).</summary>
	public SushiHost.ApplyRequest Sent => _sent;

	/// <summary>The last finished apply request (self-test).</summary>
	public SushiHost.ApplyRequest LastFinished { get; private set; }

	private void Finish(SushiHost.ApplyRequest req)
	{
		LastFinished = req;
		if (req.Result != null)
		{
			EditHud.Toast(QolText.T(req.Result), error: true);
			if (req.Result == SushiNet.KeyConflict && Model != null)
			{
				// the draft stays; its baseline becomes the belt applied meanwhile, so price, doors and checks are current and the
				// next apply (a deliberate one, after this toast) goes through
				Model.Rebase(SushiHost.Track);
				_validatedVersion = -1;
				if (SushiNet.Remote)
				{
					SushiNet.RequestSite();
				}
			}
			return;
		}
		Model.Reset(SushiHost.Track);
		_validatedVersion = -1;
		if (SushiNet.Remote)
		{
			// the host's restaurant changed (doors, coins): read it again
			SushiNet.RequestSite();
		}
		EditHud.Toast(req.DoorsConverted > 0 ? QolText.F("sushi.edit.appliedDoors", req.DoorsConverted) : QolText.T("sushi.edit.applied"));
	}

	private void DrawPreview()
	{
		if (Model == null)
		{
			return;
		}
		if (_preview == null)
		{
			_preview = new GameObject("PlateUpQoL.SushiDraft");
			_preview.AddComponent<MeshFilter>();
			_preview.AddComponent<MeshRenderer>();
			_previewVersion = -1;
		}
		if (_previewVersion == Model.Version)
		{
			return;
		}
		_previewVersion = Model.Version;
		// one sub-mesh pair per speed: slow lanes blue, fast lanes yellow
		SushiBeltMeshData slow = SushiBeltMeshData.Build(Model.Track.Pieces.FindAll(p => p.Speed == SushiSpeed.Slow), new SushiVec2(0f, 0f));
		SushiBeltMeshData fast = SushiBeltMeshData.Build(Model.Track.Pieces.FindAll(p => p.Speed == SushiSpeed.Fast), new SushiVec2(0f, 0f));
		int offset = slow.Positions.Count;
		slow.Positions.AddRange(fast.Positions);
		slow.Normals.AddRange(fast.Normals);
		_previewMesh = _previewMesh ?? new Mesh { name = "Sushi draft" };
		_previewMesh.Clear();
		Vector3[] v = new Vector3[slow.Positions.Count];
		Vector3[] n = new Vector3[slow.Normals.Count];
		for (int i = 0; i < v.Length; i++)
		{
			v[i] = new Vector3(slow.Positions[i].X, slow.Positions[i].Y, slow.Positions[i].Z);
			n[i] = new Vector3(slow.Normals[i].X, slow.Normals[i].Y, slow.Normals[i].Z);
		}
		if (v.Length > 65000)
		{
			_previewMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
		}
		_previewMesh.vertices = v;
		_previewMesh.normals = n;
		_previewMesh.subMeshCount = 4;
		_previewMesh.SetTriangles(slow.Body, 0);
		_previewMesh.SetTriangles(slow.Belt, 1);
		_previewMesh.SetTriangles(fast.Body.ConvertAll(i => i + offset), 2);
		_previewMesh.SetTriangles(fast.Belt.ConvertAll(i => i + offset), 3);
		_previewMesh.RecalculateBounds();
		_preview.GetComponent<MeshFilter>().sharedMesh = _previewMesh;
		Material[] s = SushiBeltLook.Materials((int)SushiSpeed.Slow);
		Material[] f = SushiBeltLook.Materials((int)SushiSpeed.Fast);
		_preview.GetComponent<MeshRenderer>().sharedMaterials = new[] { s[0], s[1], f[0], f[1] };
	}

	/// <summary>Draft triangles drawn by the preview (self-test).</summary>
	public int PreviewTriangles => _previewMesh == null ? 0 : (int)(_previewMesh.GetIndexCount(0) + _previewMesh.GetIndexCount(1) + _previewMesh.GetIndexCount(2) + _previewMesh.GetIndexCount(3)) / 3;
}

/// <summary>The editor's IMGUI panel (tools, counts, price, apply / undo / close, the first problem).</summary>
public sealed class SushiEditorGui : MonoBehaviour
{
	private const string KeeperName = "sushi.editor";

	private static SushiEditorGui _instance;

	private static int _lastUpdateFrame;

	private GUIStyle _label;

	private GUIStyle _bad;

	public static void Keep()
	{
		if (_instance != null)
		{
			return;
		}
		QolKeeper.Keep(KeeperName, () => _instance, () => _lastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject("PlateUpQoL.SushiEditor");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<SushiEditorGui>();
		});
		if (_instance == null)
		{
			GameObject host = new GameObject("PlateUpQoL.SushiEditor");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<SushiEditorGui>();
		}
	}

	private void Update()
	{
		_lastUpdateFrame = Time.frameCount;
	}

	private void OnGUI()
	{
		SushiEditorDocument doc = SushiEditorDocument.Instance;
		if (!doc.IsOpen || doc.Model == null)
		{
			return;
		}
		try
		{
			Draw(doc);
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("editor gui", ex);
		}
	}

	private void Draw(SushiEditorDocument doc)
	{
		GUI.depth = -900;
		float scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 2f);
		if (_label == null)
		{
			_label = new GUIStyle(GUI.skin.label) { wordWrap = true };
			_bad = new GUIStyle(_label);
			_bad.normal.textColor = new Color(1f, 0.55f, 0.45f);
		}
		int fontSize = Mathf.RoundToInt(16 * scale);
		_label.fontSize = fontSize;
		_bad.fontSize = fontSize;
		GUI.skin.button.fontSize = fontSize;
		float w = 380f * scale;
		float line = fontSize * 1.9f;
		float h = line * 10.4f;
		Rect panel = new Rect(16f * scale, 16f * scale, w, h);
		doc.Panel = panel;
		GUI.Box(panel, QolText.T("sushi.edit.title"));
		float x = panel.x + 10f * scale;
		float y = panel.y + line;
		float inner = w - 20f * scale;
		float half = (inner - 8f * scale) / 2f;
		Color old = GUI.backgroundColor;
		GUI.backgroundColor = doc.Tool == SushiSpeed.Slow ? new Color(0.35f, 0.55f, 1f) : old;
		if (GUI.Button(new Rect(x, y, half, line), "1  " + QolText.T("sushi.edit.slow")))
		{
			doc.Tool = SushiSpeed.Slow;
		}
		GUI.backgroundColor = doc.Tool == SushiSpeed.Fast ? new Color(1f, 0.85f, 0.25f) : old;
		if (GUI.Button(new Rect(x + half + 8f * scale, y, half, line), "2  " + QolText.T("sushi.edit.fast")))
		{
			doc.Tool = SushiSpeed.Fast;
		}
		GUI.backgroundColor = old;
		y += line * 1.15f;
		GUI.Label(new Rect(x, y, inner, line * 2.2f), QolText.T("sushi.edit.help"), _label);
		y += line * 2.2f;
		int loops = doc.Validation?.Topology?.Loops.Count ?? 0;
		GUI.Label(new Rect(x, y, inner, line), QolText.F("sushi.edit.loops", loops, doc.Model.Track.Count), _label);
		y += line * 0.9f;
		string price;
		if (!SushiHost.ChargeCosts || doc.Quote.Net == 0)
		{
			price = QolText.T("sushi.edit.free");
		}
		else if (doc.Quote.Net > 0)
		{
			price = QolText.F("sushi.edit.cost", doc.Quote.Net);
		}
		else
		{
			price = QolText.F("sushi.edit.refund", -doc.Quote.Net);
		}
		string balance = SushiHost.Balance.HasValue ? "   " + QolText.F("sushi.edit.balance", SushiHost.Balance.Value) : "";
		GUI.Label(new Rect(x, y, inner, line), price + balance, _label);
		y += line * 0.9f;
		int doors = doc.Validation?.DoorsToHatch.Count ?? 0;
		GUI.Label(new Rect(x, y, inner, line), doors > 0 && SushiApplyRules.ConvertDoors ? QolText.F("sushi.edit.doors", doors) : "", _label);
		y += line * 0.9f;
		string why = doc.Blocker;
		GUI.Label(new Rect(x, y, inner, line * 1.2f), why == null ? QolText.T("sushi.edit.ready") : QolText.T(why), why == null || why == SushiApplyRules.KeyNothing ? _label : _bad);
		y += line * 1.3f;
		float third = (inner - 16f * scale) / 4f;
		GUI.enabled = why == null;
		if (GUI.Button(new Rect(x, y, third, line), QolText.T("sushi.edit.apply")))
		{
			doc.RequestApply();
		}
		GUI.enabled = doc.Model.CanUndo;
		if (GUI.Button(new Rect(x + (third + 5f * scale), y, third, line), QolText.T("sushi.edit.undo")))
		{
			doc.Model.Undo();
		}
		GUI.enabled = doc.Model.Changed;
		if (GUI.Button(new Rect(x + 2f * (third + 5f * scale), y, third, line), QolText.T("sushi.edit.revert")))
		{
			doc.Model.Revert();
		}
		GUI.enabled = true;
		if (GUI.Button(new Rect(x + 3f * (third + 5f * scale), y, third, line), QolText.T("sushi.edit.close")))
		{
			EditMode.Exit(null);
		}
	}
}
