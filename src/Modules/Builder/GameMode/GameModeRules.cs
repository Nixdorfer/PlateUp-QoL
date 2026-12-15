using System;
using System.Collections.Generic;

namespace PlateUpQoL.Builder.GameMode;

/// <summary>The three game modes of F1 › Gameplay › General (setting <see cref="GameModeRules.SettingKey"/>, the host's value applies).</summary>
public enum GameModeKind
{
	/// <summary>Vanilla: a lost day can be retried on days 1–3, later it ends the run.</summary>
	Vanilla = 0,

	/// <summary>Every lost day offers vanilla's "retry this day?" popup (decline still ends the run).</summary>
	Softcore = 1,

	/// <summary>Long run: impatient customers only leave (no life lost, no game over, no retry); optional coin penalty.</summary>
	LongRun = 2
}

/// <summary>
/// Pure logic of the game modes (no Unity / game references; also compiled by tests/Builder/GameModeTests).
/// Vanilla <c>CheckGameOverFromLife.RescuedByDay</c> offers "retry this day" when <c>SDay.Day &lt;= 3</c>; softcore raises that
/// limit to every day. Long run never loses a life (see <c>GameModePatches</c>) and may charge
/// <see cref="Penalty"/> coins per group that leaves without being served.
/// Contract (design §1): <see cref="Current"/> (runtime: the host's setting, vanilla when the Builder module is off) and
/// <c>LongRunPenalty.Charge(int baseReward, float3 pos)</c>.
/// </summary>
public static class GameModeRules
{
	/// <summary>F1 setting (Choice, host).</summary>
	public const string SettingKey = "builder.gameMode";

	/// <summary>F1 setting (Float 0–10 step 0.25, host, only live while <see cref="SettingKey"/> = longrun).</summary>
	public const string PenaltyKey = "builder.gameMode.longRunPenalty";

	/// <summary>The removed Bool of batch 1/2 (true = softcore); settings.json migrates it once (QolSettings.Migrations).</summary>
	public const string OldSoftcoreKey = "builder.softcore.enabled";

	public const string VanillaId = "vanilla";

	public const string SoftcoreId = "softcore";

	public const string LongRunId = "longrun";

	/// <summary>Choice values in F1 order.</summary>
	public static readonly string[] Ids = { VanillaId, SoftcoreId, LongRunId };

	public const string DefaultId = VanillaId;

	public const float PenaltyMin = 0f;

	public const float PenaltyMax = 10f;

	public const float PenaltyStep = 0.25f;

	public const float PenaltyDefault = 0f;

	/// <summary>The constant in vanilla <c>RescuedByDay</c>: days 1–3 can be retried.</summary>
	public const int VanillaLastRetryDay = 3;

	/// <summary>Runtime: mode the host's simulation uses (set by GameModeRuntime). Null = vanilla (tests, before start-up).</summary>
	public static Func<GameModeKind> CurrentProvider;

	/// <summary>Runtime: long-run penalty factor of the host (set by GameModeRuntime). Null = 0.</summary>
	public static Func<float> PenaltyFactorProvider;

	/// <summary>Mode in force (host's setting; vanilla when the Builder module is off or nothing is wired).</summary>
	public static GameModeKind Current
	{
		get
		{
			try
			{
				return CurrentProvider?.Invoke() ?? GameModeKind.Vanilla;
			}
			catch
			{
				return GameModeKind.Vanilla;
			}
		}
	}

	/// <summary>Penalty factor in force (0 outside long run).</summary>
	public static float CurrentPenaltyFactor
	{
		get
		{
			if (Current != GameModeKind.LongRun)
			{
				return 0f;
			}
			try
			{
				return ClampFactor(PenaltyFactorProvider?.Invoke() ?? 0f);
			}
			catch
			{
				return 0f;
			}
		}
	}

	/// <summary>Setting value → mode; unknown / null → vanilla.</summary>
	public static GameModeKind Parse(string id)
	{
		return id switch
		{
			SoftcoreId => GameModeKind.Softcore,
			LongRunId => GameModeKind.LongRun,
			_ => GameModeKind.Vanilla
		};
	}

	public static string Id(GameModeKind mode)
	{
		return mode switch
		{
			GameModeKind.Softcore => SoftcoreId,
			GameModeKind.LongRun => LongRunId,
			_ => VanillaId
		};
	}

	/// <summary>
	/// Replaces the constant 3 in <c>SDay.Day &lt;= 3</c>. Long run returns the vanilla value: its lives never reach 0
	/// (the retry path is never asked), and if another mod forces 0 lives the long-run guard refills them first.
	/// </summary>
	public static int LastRetryDay(GameModeKind mode) => mode == GameModeKind.Softcore ? int.MaxValue : VanillaLastRetryDay;

	/// <summary>Whether a loss on <paramref name="day"/> offers vanilla's retry popup.</summary>
	public static bool OffersRetry(int day, GameModeKind mode) => mode != GameModeKind.LongRun && day <= LastRetryDay(mode);

	/// <summary>Whether a lost life is ignored (long run).</summary>
	public static bool KeepsLives(GameModeKind mode) => mode == GameModeKind.LongRun;

	/// <summary>The retry popup shows the mod's text (softcore) instead of vanilla's.</summary>
	public static bool ModPopupText(GameModeKind mode) => mode == GameModeKind.Softcore;

	/// <summary>Factor clamped to [0, 10] and snapped to the 0.25 grid (NaN → 0).</summary>
	public static float ClampFactor(float k)
	{
		if (float.IsNaN(k) || k <= PenaltyMin)
		{
			return 0f;
		}
		if (k >= PenaltyMax)
		{
			return PenaltyMax;
		}
		return (float)(Math.Round(k / PenaltyStep, MidpointRounding.AwayFromZero) * PenaltyStep);
	}

	/// <summary>Coins charged for a group that left unserved: ceil(base × k), 0 for a non-positive base or k.</summary>
	public static int Penalty(int baseReward, float k)
	{
		k = ClampFactor(k);
		if (baseReward <= 0 || k <= 0f)
		{
			return 0;
		}
		double p = Math.Ceiling(baseReward * (double)k - 1e-9);
		return p >= int.MaxValue ? int.MaxValue : (int)p;
	}

	/// <summary>Money after paying <paramref name="penalty"/> (never below 0); <paramref name="charged"/> = what was actually taken.</summary>
	public static int Pay(int money, int penalty, out int charged)
	{
		if (penalty <= 0 || money <= 0)
		{
			charged = 0;
			return money;
		}
		charged = Math.Min(money, penalty);
		return money - charged;
	}

	/// <summary>"The meal's price" of a group that has ordered: Σ Reward of every requested item of the current course (served or not).</summary>
	public static int MealBase(IEnumerable<int> rewards)
	{
		long sum = 0;
		if (rewards != null)
		{
			foreach (int r in rewards)
			{
				if (r > 0)
				{
					sum += r;
				}
			}
		}
		return sum > int.MaxValue ? int.MaxValue : (int)sum;
	}

	/// <summary>
	/// A group that left before ordering (seating / queue): members × the average Reward of the menu's main dishes (rounded half up),
	/// so letting a group walk out before it orders does not dodge the penalty. No main dish on the menu → 0.
	/// </summary>
	public static int UnorderedBase(int members, IList<int> mainRewards)
	{
		if (members <= 0 || mainRewards == null || mainRewards.Count == 0)
		{
			return 0;
		}
		double sum = 0;
		foreach (int r in mainRewards)
		{
			sum += Math.Max(0, r);
		}
		double b = Math.Round(members * sum / mainRewards.Count, MidpointRounding.AwayFromZero);
		return b >= int.MaxValue ? int.MaxValue : (int)b;
	}

	/// <summary>
	/// One-time migration of the removed Bool <see cref="OldSoftcoreKey"/>: true → softcore, anything else → nothing
	/// (the default vanilla applies and the old key is dropped).
	/// </summary>
	public static object MigrateOldSoftcore(object old) => old is bool b && b ? SoftcoreId : null;
}
