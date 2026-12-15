using UnityEngine;

namespace PlateUpQoL.Builder;

/// <summary>
/// Another document the F8 editor can open instead of the restaurant layout (batch 3 WP14: the conveyor sushi belt, design §H
/// "Builder EditMode Document=Sushi"). While a document is open <see cref="EditMode.IsActive"/> is true, so the editor camera,
/// the input blocker, the pointer suspension, F8 / Esc closing and the map overlay work as for the layout; the layout HUD stays
/// hidden and the layout gestures / keys do not run. The document reads the mouse itself (<see cref="EditMode.GroundPoint"/>) and
/// draws its own panel.
/// </summary>
public interface IEditDocument
{
	/// <summary>Short id for logs / self-tests ("sushi").</summary>
	string Id { get; }

	/// <summary>The editor opened on this document (after the layout session and map overlay are ready).</summary>
	void Enter();

	/// <summary>The editor closes (Esc, F8, another window, scene change, the Builder module switched off).</summary>
	void Exit();

	/// <summary>Every frame while open: keys, mouse, preview. Call <see cref="EditMode.Exit"/> to close.</summary>
	void Tick();

	/// <summary>True when the screen point is over the document's own panel (no world gesture there).</summary>
	bool PointerOverPanel(Vector2 screen);
}
