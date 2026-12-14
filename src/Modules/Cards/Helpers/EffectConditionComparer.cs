using Kitchen;

namespace KitchenCardsManager.Helpers;

internal static class EffectConditionComparer
{
	public static class CEffectAlwaysComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CEffectAlways)x, (CEffectAlways)y);
		}

		public static bool IsEqual(CEffectAlways x, CEffectAlways y)
		{
			return true;
		}

		public static int GetHashCode(CEffectAlways obj)
		{
			return 17;
		}
	}

	public static class CEffectWhileBeingUsedComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CEffectWhileBeingUsed)x, (CEffectWhileBeingUsed)y);
		}

		public static bool IsEqual(CEffectWhileBeingUsed x, CEffectWhileBeingUsed y)
		{
			return true;
		}

		public static int GetHashCode(CEffectWhileBeingUsed obj)
		{
			return 17;
		}
	}

	public static class CEffectAtNightComparer
	{
		public static bool CompareEqual(object x, object y)
		{
			return IsEqual((CEffectAtNight)x, (CEffectAtNight)y);
		}

		public static bool IsEqual(CEffectAtNight x, CEffectAtNight y)
		{
			return x.DaytimeOnly == y.DaytimeOnly;
		}

		public static int GetHashCode(CEffectAtNight obj)
		{
			return obj.DaytimeOnly.GetHashCode();
		}
	}
}
