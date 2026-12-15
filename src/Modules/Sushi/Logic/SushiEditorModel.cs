using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Logic;

/// <summary>What one editor gesture did (for the HUD / self-test).</summary>
public enum SushiGestureResult
{
	Nothing,
	/// <summary>A stroke laid lanes.</summary>
	Laid,
	/// <summary>A click on a lane set the whole loop to the tool's speed (U5: whole-loop upgrade / downgrade).</summary>
	Respeed,
	/// <summary>A right click / right drag removed lanes.</summary>
	Removed
}

/// <summary>
/// The belt editor's document (design §H "编辑器"): a draft track over the applied one, with the gestures of the Sushi document
/// mode of the F8 editor (left drag = lay a straight lane, drag direction = travel direction, the press point picks the half-tile
/// lane; left click on a lane = make its whole loop the tool's speed; right click = remove the lane piece; right drag = remove
/// every lane in the dragged line), undo / redo, validation against a site and the price of applying. Pure: the game adapter
/// feeds ground points (world x, z) and the site, and applies the result on the host.
/// <para>U5: a loop is all slow or all fast. A stroke that joins an existing lane gives the whole joined path the stroke's
/// speed, so a draft never mixes speeds by accident; the quote shows the upgrade cost / downgrade refund.</para>
/// </summary>
public sealed class SushiEditorModel
{
	/// <summary>A press-release shorter than this (world units) is a click, not a stroke.</summary>
	public const float ClickDistance = 0.2f;

	private readonly List<string> _undo = new List<string>();

	private readonly List<string> _redo = new List<string>();

	public SushiTrack Baseline { get; private set; }

	public SushiDraft Draft { get; private set; }

	public SushiTrack Track => Draft.Track;

	/// <summary>Bumped on every change of the draft or the baseline (caches key on it).</summary>
	public int Version { get; private set; }

	public SushiGestureResult LastResult { get; private set; }

	public SushiEditorModel(SushiTrack baseline)
	{
		Reset(baseline);
	}

	/// <summary>Starts over from <paramref name="baseline" /> (the applied track): draft = a copy, history cleared.</summary>
	public void Reset(SushiTrack baseline)
	{
		Baseline = (baseline ?? new SushiTrack()).Clone();
		Draft = new SushiDraft(Baseline.Clone());
		_undo.Clear();
		_redo.Clear();
		LastResult = SushiGestureResult.Nothing;
		Version++;
	}

	/// <summary>The applied track changed under the draft (applied by someone, loaded): keeps the draft when it still differs.</summary>
	public void Rebase(SushiTrack baseline)
	{
		bool edited = Changed;
		Baseline = (baseline ?? new SushiTrack()).Clone();
		if (!edited)
		{
			Draft = new SushiDraft(Baseline.Clone());
			_undo.Clear();
			_redo.Clear();
		}
		Version++;
	}

	public bool Changed => !Draft.Track.SameAs(Baseline);

	public bool CanUndo => _undo.Count > 0;

	public bool CanRedo => _redo.Count > 0;

	private void Push()
	{
		_undo.Add(SushiCodec.Encode(Draft.Track));
		if (_undo.Count > 200)
		{
			_undo.RemoveAt(0);
		}
		_redo.Clear();
	}

	private void Load(string code)
	{
		Draft = new SushiDraft(SushiCodec.TryDecode(code, out SushiTrack t, out _) ? t : new SushiTrack());
		Version++;
	}

	public bool Undo()
	{
		if (_undo.Count == 0)
		{
			return false;
		}
		_redo.Add(SushiCodec.Encode(Draft.Track));
		string code = _undo[_undo.Count - 1];
		_undo.RemoveAt(_undo.Count - 1);
		Load(code);
		return true;
	}

	public bool Redo()
	{
		if (_redo.Count == 0)
		{
			return false;
		}
		_undo.Add(SushiCodec.Encode(Draft.Track));
		string code = _redo[_redo.Count - 1];
		_redo.RemoveAt(_redo.Count - 1);
		Load(code);
		return true;
	}

	/// <summary>Drops the draft's changes (back to the applied track), as one undo step.</summary>
	public bool Revert()
	{
		if (!Changed)
		{
			return false;
		}
		Push();
		Draft = new SushiDraft(Baseline.Clone());
		Version++;
		return true;
	}

	/// <summary>
	/// Left press at <paramref name="press" />, release at <paramref name="release" /> with the tool of <paramref name="speed" />:
	/// a click on a lane sets its loop's speed, a drag lays a straight lane (joined paths take the stroke's speed).
	/// </summary>
	public SushiGestureResult Left(SushiVec2 press, SushiVec2 release, SushiSpeed speed)
	{
		LastResult = SushiGestureResult.Nothing;
		string before = SushiCodec.Encode(Draft.Track);
		if (SushiVec2.Distance(press, release) < ClickDistance)
		{
			SushiPiece? hit = Draft.Track.PieceAt(press) ?? Draft.Track.NearestIn(SushiTile.At(press), press);
			if (hit == null || PathHasSpeed(hit.Value, speed))
			{
				return LastResult;
			}
			bool respeed = Commit(before, () => Draft.SetSpeedOfPath(hit.Value, speed) > 0);
			LastResult = respeed ? SushiGestureResult.Respeed : SushiGestureResult.Nothing;
			return LastResult;
		}
		bool laid = Commit(before, delegate
		{
			SushiEdit edit = Draft.Stroke(press, release, speed);
			if (!edit.Changed)
			{
				return false;
			}
			// U5: one speed per loop; the stroke's speed wins on everything it joined
			foreach (SushiPiece p in edit.Added)
			{
				Draft.SetSpeedOfPath(p, speed);
			}
			return true;
		});
		LastResult = laid ? SushiGestureResult.Laid : SushiGestureResult.Nothing;
		return LastResult;
	}

	/// <summary>Right click: removes the lane piece under <paramref name="world" />.</summary>
	public SushiGestureResult RightClick(SushiVec2 world)
	{
		LastResult = SushiGestureResult.Nothing;
		string before = SushiCodec.Encode(Draft.Track);
		bool removed = Commit(before, () => Draft.RemoveAt(world) != null);
		LastResult = removed ? SushiGestureResult.Removed : SushiGestureResult.Nothing;
		return LastResult;
	}

	/// <summary>Right drag: removes every lane in the tiles of the straight line from the press tile along the major axis.</summary>
	public SushiGestureResult RightDrag(SushiVec2 press, SushiVec2 release)
	{
		if (SushiVec2.Distance(press, release) < ClickDistance)
		{
			return RightClick(press);
		}
		LastResult = SushiGestureResult.Nothing;
		string before = SushiCodec.Encode(Draft.Track);
		List<SushiTile> tiles = LineTiles(press, release);
		bool removed = Commit(before, () => Draft.RemoveTiles(tiles) > 0);
		LastResult = removed ? SushiGestureResult.Removed : SushiGestureResult.Nothing;
		return LastResult;
	}

	/// <summary>Tiles of a straight drag along its major axis (what a stroke would cover).</summary>
	public static List<SushiTile> LineTiles(SushiVec2 press, SushiVec2 release)
	{
		SushiTile from = SushiTile.At(press);
		SushiTile to = SushiTile.At(release);
		List<SushiTile> tiles = new List<SushiTile>();
		int dx = to.X - from.X;
		int dy = to.Y - from.Y;
		if (dx == 0 && dy == 0)
		{
			tiles.Add(from);
			return tiles;
		}
		SushiDirs.TryFromDelta(dx, dy, out SushiDir dir);
		int count = (dir.Vertical() ? Math.Abs(dy) : Math.Abs(dx)) + 1;
		for (int i = 0; i < count; i++)
		{
			tiles.Add(from.Step(dir, i));
		}
		return tiles;
	}

	private bool Commit(string before, Func<bool> change)
	{
		bool changed;
		try
		{
			changed = change();
		}
		catch (Exception)
		{
			Load(before);
			throw;
		}
		if (!changed || SushiCodec.Encode(Draft.Track) == before)
		{
			if (changed)
			{
				Load(before);
			}
			return false;
		}
		_undo.Add(before);
		if (_undo.Count > 200)
		{
			_undo.RemoveAt(0);
		}
		_redo.Clear();
		Version++;
		return true;
	}

	/// <summary>True when the clicked piece and every piece of its loop already run at <paramref name="speed" />.</summary>
	private bool PathHasSpeed(SushiPiece hit, SushiSpeed speed)
	{
		if (hit.Speed != speed)
		{
			return false;
		}
		SushiTopology topo = SushiTopology.Build(Draft.Track);
		int loop = topo.LoopOf(hit);
		return loop >= 0 && topo.Loops[loop].Pieces.All(p => p.Speed == speed);
	}

	/// <summary>Validation of the draft against <paramref name="site" /> (null = geometry only).</summary>
	public SushiValidation Validate(SushiSite site, SushiRuleOptions options = null) => SushiRules.Validate(Draft.Track, site, options);

	/// <summary>Price of applying the draft (per tile lane; upgrade = difference, downgrade = refund, removal free).</summary>
	public SushiQuote Quote(SushiPrices prices) => SushiRules.Quote(Baseline, Draft.Track, prices);

	/// <summary>
	/// The first reason the draft cannot be applied (an L10n key of <see cref="SushiApplyRules" />), or null. Unchanged drafts
	/// are "nothing to apply".
	/// </summary>
	public string Blocker(SushiValidation v, SushiQuote quote, bool chargeCosts, int? balance)
	{
		return SushiApplyRules.Blocker(Changed, v, quote, chargeCosts, balance);
	}
}

/// <summary>The host's apply rules (shared by the editor's "apply" button and the host apply).</summary>
public static class SushiApplyRules
{
	public const string KeyNothing = "sushi.edit.nothing";

	/// <summary>A lane crosses an ordinary door while <see cref="ConvertDoors"/> is off: make it a half wall in F8 first.</summary>
	public const string KeyDoor = "sushi.why.doorFirst";

	/// <summary>WP16: the crossed doors could not be turned into hatches (F8 busy / not ready); nothing was applied.</summary>
	public const string KeyDoorsFailed = "sushi.edit.doorsFailed";

	/// <summary>The host failed to apply (exception); nothing changed.</summary>
	public const string KeyFailed = "sushi.edit.failed";

	public const string KeyCoins = "sushi.edit.notEnoughCoins";

	public const string KeyBalance = "sushi.edit.balanceUnknown";

	/// <summary>Converting crossed doors to hatches on apply (WP16: on; the Builder guard keeps doors off crossed edges afterwards).</summary>
	public static bool ConvertDoors = true;

	public static string Blocker(bool changed, SushiValidation v, SushiQuote quote, bool chargeCosts, int? balance)
	{
		if (!changed)
		{
			return KeyNothing;
		}
		if (v != null && !v.Ok)
		{
			return v.First.Key;
		}
		if (v != null && v.DoorsToHatch.Count > 0 && !ConvertDoors)
		{
			return KeyDoor;
		}
		if (chargeCosts && quote.Net > 0)
		{
			if (balance == null)
			{
				return KeyBalance;
			}
			if (balance.Value < quote.Net)
			{
				return KeyCoins;
			}
		}
		return null;
	}
}
