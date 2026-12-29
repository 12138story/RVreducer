using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 显示层“原输入控件 → 实际可见卡片控件”的弱引用映射。
    /// 仅由 ShellParameterDiscovery 在发现后替换 entry.Control 使用，不改变原控件、原网格或数据对象。
    /// 按页面对象分别登记，避免单轮页与齿轮副总览页的同名/同源控件跨页串用。
    /// </summary>
    internal static class ShellVisibleParameterRegistry
    {
        private sealed class PageMappings
        {
            private readonly ConditionalWeakTable<FrameworkElement, PresentationInfo> mBySource = new();

            public void Register(FrameworkElement sourceControl, FrameworkElement presentedControl, string? ownerDisplayNameOverride)
            {
                if (sourceControl == null || presentedControl == null || ReferenceEquals(sourceControl, presentedControl))
                    return;

                mBySource.Remove(sourceControl);
                mBySource.Add(sourceControl, new PresentationInfo(presentedControl, ownerDisplayNameOverride));
            }

            public bool TryGet(FrameworkElement sourceControl, out PresentationInfo? info)
            {
                return mBySource.TryGetValue(sourceControl, out info);
            }
        }

        private sealed class PresentationInfo
        {
            public PresentationInfo(FrameworkElement presentedControl, string? ownerDisplayNameOverride)
            {
                PresentedControl = presentedControl;
                OwnerDisplayNameOverride = ownerDisplayNameOverride;
            }

            public FrameworkElement PresentedControl { get; }
            public string? OwnerDisplayNameOverride { get; }
        }

        private sealed class SharedGridOwners
        {
            private readonly List<WeakReference<CTANBasicContentPageObj>> mOwners = new();

            public void AddOwner(CTANBasicContentPageObj owner)
            {
                for (int i = mOwners.Count - 1; i >= 0; i--)
                {
                    if (!mOwners[i].TryGetTarget(out CTANBasicContentPageObj? existing) || existing == null)
                    {
                        mOwners.RemoveAt(i);
                        continue;
                    }
                    if (ReferenceEquals(existing, owner))
                        return;
                }

                mOwners.Add(new WeakReference<CTANBasicContentPageObj>(owner));
            }

            public List<CTANBasicContentPageObj> GetLiveOwners()
            {
                var live = new List<CTANBasicContentPageObj>(mOwners.Count);
                for (int i = mOwners.Count - 1; i >= 0; i--)
                {
                    if (!mOwners[i].TryGetTarget(out CTANBasicContentPageObj? owner) || owner == null)
                    {
                        mOwners.RemoveAt(i);
                        continue;
                    }
                    live.Add(owner);
                }
                live.Reverse();
                return live;
            }
        }

        private static readonly ConditionalWeakTable<CTANBasicContentPageObj, PageMappings> sPageMappings = new();
        private static readonly ConditionalWeakTable<CTANGrid, SharedGridOwners> sSharedGridOwners = new();
        private static readonly object sSharedGridOwnersGate = new();

        internal static void Register(
            CTANBasicContentPageObj? pageObject,
            FrameworkElement? sourceControl,
            FrameworkElement? presentedControl,
            string? ownerDisplayNameOverride = null)
        {
            if (pageObject == null || sourceControl == null || presentedControl == null)
                return;
            if (ReferenceEquals(sourceControl, presentedControl))
                return;

            PageMappings mappings = sPageMappings.GetValue(pageObject, _ => new PageMappings());
            mappings.Register(sourceControl, presentedControl, ownerDisplayNameOverride);
            RegisterSharedGridOwner(pageObject);
        }

        private static void RegisterSharedGridOwner(CTANBasicContentPageObj pageObject)
        {
            CTANGrid? inputGrid = pageObject.mInputPageGrid;
            if (inputGrid == null)
                return;

            SharedGridOwners owners = sSharedGridOwners.GetValue(inputGrid, _ => new SharedGridOwners());
            lock (sSharedGridOwnersGate)
            {
                owners.AddOwner(pageObject);
            }
        }

        internal static bool TryGetPresentedControl(
            CTANBasicContentPageObj? pageObject,
            FrameworkElement? sourceControl,
            out FrameworkElement? presentedControl,
            out string? ownerDisplayNameOverride)
        {
            presentedControl = null;
            ownerDisplayNameOverride = null;
            if (pageObject == null || sourceControl == null)
                return false;
            if (sPageMappings.TryGetValue(pageObject, out PageMappings? mappings) && mappings != null
                && mappings.TryGet(sourceControl, out PresentationInfo? info) && info != null)
            {
                presentedControl = info.PresentedControl;
                ownerDisplayNameOverride = info.OwnerDisplayNameOverride;
                return presentedControl != null;
            }

            return TryGetSharedGridPresentedControl(
                pageObject, sourceControl, out presentedControl, out ownerDisplayNameOverride);
        }

        private static bool TryGetSharedGridPresentedControl(
            CTANBasicContentPageObj pageObject,
            FrameworkElement sourceControl,
            out FrameworkElement? presentedControl,
            out string? ownerDisplayNameOverride)
        {
            presentedControl = null;
            ownerDisplayNameOverride = null;
            CTANGrid? inputGrid = pageObject.mInputPageGrid;
            CTANDict? dataStorage = pageObject.mDataStorageDict;
            if (inputGrid == null || dataStorage == null)
                return false;
            if (!sSharedGridOwners.TryGetValue(inputGrid, out SharedGridOwners? owners) || owners == null)
                return false;

            List<CTANBasicContentPageObj> candidates;
            lock (sSharedGridOwnersGate)
            {
                candidates = owners.GetLiveOwners();
            }

            foreach (CTANBasicContentPageObj owner in candidates)
            {
                if (ReferenceEquals(owner, pageObject))
                    continue;
                if (!ReferenceEquals(owner.mInputPageGrid, inputGrid))
                    continue;
                if (!ReferenceEquals(owner.mDataStorageDict, dataStorage))
                    continue;
                if (!sPageMappings.TryGetValue(owner, out PageMappings? ownerMappings) || ownerMappings == null)
                    continue;
                if (!ownerMappings.TryGet(sourceControl, out PresentationInfo? info) || info == null)
                    continue;
                if (info.PresentedControl == null)
                    continue;

                presentedControl = info.PresentedControl;
                ownerDisplayNameOverride = info.OwnerDisplayNameOverride;
                return true;
            }
            return false;
        }
    }
}
