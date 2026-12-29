using System;

namespace RVReducerDesignApp
{
    public partial class CTANMainBearing
    {
        internal const string LeftMainBearingDisplayName = "左主轴承";
        internal const string RightMainBearingDisplayName = "右主轴承";
        private const string MainBearingExtraKeyPrefix = "主轴承_";

        internal static string GetMainBearingSideDisplayName(bool left)
        {
            return left ? LeftMainBearingDisplayName : RightMainBearingDisplayName;
        }

        internal static string GetMainBearingSideDataKey(bool left)
        {
            return left ? LeftMainBearingDisplayName : RightMainBearingDisplayName;
        }

        internal static bool IsMainBearingDedicatedDataKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;
            return string.Equals(key, LeftMainBearingDisplayName, StringComparison.Ordinal)
                || string.Equals(key, RightMainBearingDisplayName, StringComparison.Ordinal)
                || key!.StartsWith(MainBearingExtraKeyPrefix, StringComparison.Ordinal);
        }

        internal static string GetMainBearingSideRoleName(bool left, int bearingType)
        {
            if (bearingType == CTANBearing.AngularContactBallBearing)
            {
                return left
                    ? BearingMenuHelper.LeftAngularContactRoleName
                    : BearingMenuHelper.RightAngularContactRoleName;
            }
            return left
                ? BearingMenuHelper.LeftTaperedRoleName
                : BearingMenuHelper.RightTaperedRoleName;
        }

        internal static string GetMainBearingSideTypeDisplayName(int bearingTypeCode)
        {
            if (bearingTypeCode == CTANBearing.AngularContactBallBearing)
                return "角接触球轴承";
            if (bearingTypeCode == CTANBearing.TaperedRollerBearing)
                return "圆锥滚子轴承";
            return string.Empty;
        }

        internal static bool IsMainBearingRoleName(string? name)
        {
            return TryGetMainBearingSideFromRoleName(name, out _);
        }

        internal static bool TryGetMainBearingSideFromRoleName(string? name, out bool left)
        {
            left = false;
            if (string.IsNullOrWhiteSpace(name))
                return false;
            string trimmed = name.Trim();
            if (string.Equals(trimmed, BearingMenuHelper.LeftTaperedRoleName, StringComparison.Ordinal)
                || string.Equals(trimmed, BearingMenuHelper.LeftAngularContactRoleName, StringComparison.Ordinal))
            {
                left = true;
                return true;
            }
            if (string.Equals(trimmed, BearingMenuHelper.RightTaperedRoleName, StringComparison.Ordinal)
                || string.Equals(trimmed, BearingMenuHelper.RightAngularContactRoleName, StringComparison.Ordinal))
            {
                left = false;
                return true;
            }
            return false;
        }

        internal static bool TryGetMainBearingSideFromText(string? text, out bool left)
        {
            left = false;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string trimmed = text.Trim();
            if (TryGetMainBearingSideFromRoleName(trimmed, out left))
                return true;
            if (string.Equals(trimmed, LeftMainBearingDisplayName, StringComparison.Ordinal))
            {
                left = true;
                return true;
            }
            if (string.Equals(trimmed, RightMainBearingDisplayName, StringComparison.Ordinal))
            {
                left = false;
                return true;
            }
            return false;
        }

        internal static int ResolveMainBearingSideIdentity(CTANBearing? bearing)
        {
            if (bearing == null)
                return CTANBearing.MainBearingSideUnspecified;
            if (bearing.MainBearingSide == CTANBearing.MainBearingSideLeft
                || bearing.MainBearingSide == CTANBearing.MainBearingSideRight)
            {
                return bearing.MainBearingSide;
            }
            string?[] candidates =
            {
                bearing.mTreeViewItem?.Name,
                bearing.mDataKey,
                bearing.mTreeViewItem?.Header?.ToString()
            };
            foreach (string? candidate in candidates)
            {
                if (TryGetMainBearingSideFromText(candidate, out bool left))
                    return left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
            }
            return CTANBearing.MainBearingSideUnspecified;
        }

        internal int ResolveMainBearingSideTypeCode()
        {
            if (mDataStorageDict != null
                && mDataStorageDict.TryGetValue("主轴承类型", out CTANDouble? typeEntry)
                && typeEntry != null)
            {
                double raw = typeEntry.Value;
                if (raw == 1d || raw == CTANBearing.AngularContactBallBearing)
                    return CTANBearing.AngularContactBallBearing;
            }
            return CTANBearing.TaperedRollerBearing;
        }

        internal CTANBearing? GetMainBearingSide(bool left)
        {
            if (mBearingList == null)
                return null;
            int expectedSide = left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
            CTANBearing? legacyMatch = null;
            foreach (CTANBearing bearing in mBearingList)
            {
                if (bearing == null)
                    continue;
                if (ResolveMainBearingSideIdentity(bearing) != expectedSide)
                    continue;
                if (bearing.MainBearingSide == expectedSide)
                    return bearing;
                legacyMatch ??= bearing;
            }
            return legacyMatch;
        }

        internal CTANBearing EnsureMainBearingSide(bool left)
        {
            CTANBearing? existing = GetMainBearingSide(left);
            if (existing != null)
            {
                mBearingMenuHelper.NormalizeMainBearingSideBearing(existing, left);
                RefreshMainDesignState();
                return existing;
            }
            CTANBearing created = mBearingMenuHelper.CreateMainBearingSideBearing(left, ResolveMainBearingSideTypeCode());
            RefreshMainDesignState();
            return created;
        }
    }
}
