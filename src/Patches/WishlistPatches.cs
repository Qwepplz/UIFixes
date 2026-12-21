using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UI.DragAndDrop.ItemViews;

namespace UIFixes;

public static class WishlistPatches
{
    private static readonly Dictionary<int, GridItemView> WishlistGridOwners = [];

    [ThreadStatic]
    private static bool InPatch;

    [ThreadStatic]
    private static Item _itemToCheck;

    public static void Enable()
    {
        new IsInHideoutQolWishlistPatch().Enable();
        new AreaDatasPatch().Enable();
        new RequirementsPatch().Enable();

        // The following are all to prevent non-FIR items that are auto-wishlisted for FIR hideout requirements
        new ItemSpecificationWishlistPatch().Enable();
        new ItemSpecificationRemoveWishlistPatch().Enable();
        new TraderPurchaseWishlistItemPatch().Enable();
        new GridItemViewWishlistPatch().Enable();
        new GridRemoveWishlistPatch().Enable();
        new GridExamineWishlistPatch().Enable();
    }

    public class IsInHideoutQolWishlistPatch : ModulePatch
    {
        private static bool? FiRRequired;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(WishlistManager), nameof(WishlistManager.IsInHideoutQolWishlist), [typeof(MongoID)]);
        }

        [PatchPrefix]
        public static void Prefix(out bool __state)
        {
            __state = InPatch;
            InPatch = true;
        }

        [PatchPostfix]
        public static void Postfix(WishlistManager __instance, MongoID templateId, ref bool __result)
        {
            var item = _itemToCheck;
            if (__result && Settings.AutoWishlistCheckFiR.Value && item != null && item.TemplateId == templateId &&
                !item.SpawnedInSession && !__instance._userItems.ContainsKey(templateId) && IsFiRRequired())
            {
                __result = false;
            }
        }

        [PatchFinalizer]
        public static void Finalizer(bool __state)
        {
            InPatch = __state;
        }

        private static bool IsFiRRequired()
        {
            if (FiRRequired.HasValue)
            {
                return FiRRequired.Value;
            }

            bool previous = InPatch;
            InPatch = false;
            try
            {
                var hideout = Singleton<HideoutRepresentation>.Instance;

                // Find the first ItemRequirement and assume all the others are the same
                foreach (var areaData in hideout?.AreaDatas ?? [])
                {
                    var stages = areaData?.Template?.Stages ?? [];
                    foreach (var stage in stages.Values)
                    {
                        foreach (var requirement in stage.Requirements ?? [])
                        {
                            // Not counting money, since that's never FIR
                            if (requirement is ItemRequirement itemRequirement && itemRequirement.Item is not Money)
                            {
                                FiRRequired = itemRequirement.IsSpawnedInSession;

                                Plugin.Instance.Logger.LogDebug($"UIFixes: Found item requirement with FiR = {FiRRequired.Value}");
                                return FiRRequired.Value;
                            }
                        }
                    }
                }

                Plugin.Instance.Logger.LogWarning("UIFixes: Failed to detect if hideout upgrades require FIR");
                FiRRequired = false;
                return false;
            }
            finally
            {
                InPatch = previous;
            }
        }
    }

    public class AreaDatasPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Property(typeof(HideoutRepresentation), nameof(HideoutRepresentation.AreaDatas)).GetMethod;
        }

        [PatchPostfix]
        public static void Postfix(ref Il2CppSystem.Collections.Generic.List<AreaData> __result)
        {
            if (!InPatch || Settings.AutoWishlistUpgrades.Value != AutoWishlistBehavior.Visible)
            {
                return;
            }

            var visibleAreas = new Il2CppSystem.Collections.Generic.List<AreaData>();
            foreach (var area in __result.Where(IsVisible))
            {
                visibleAreas.Add(area);
            }

            __result = visibleAreas;
        }

        // This logic copied from AreaWorldPanel.SetInfo(), which determines if the area icon is rendered in the hideout world
        private static bool IsVisible(AreaData data)
        {
            bool previous = InPatch;
            InPatch = false;
            try
            {
                var areaRequirements = data.NextStage.Requirements.OfType<AreaRequirement>();
                return (areaRequirements.All(r => r.Fulfilled) || data.CurrentLevel >= 1) &&
                    data.Requirements.All(r => r.Fulfilled);
            }
            finally
            {
                InPatch = previous;
            }
        }
    }

    public class RequirementsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(RelatedRequirements), nameof(RelatedRequirements.GetEnumerator), Type.EmptyTypes);
        }

        [PatchPostfix] // This is a postfix to avoid conflicting with HIP
        public static void Postfix(ref Il2CppSystem.Collections.Generic.IEnumerator<Requirement> __result)
        {
            if (!InPatch || Settings.AutoWishlistUpgrades.Value == AutoWishlistBehavior.Normal)
            {
                return;
            }

            using var original = __result;
            var filtered = new Il2CppSystem.Collections.Generic.List<Requirement>();
            while (((Il2CppSystem.Collections.IEnumerator)original).MoveNext())
            {
                if (original.Current?.TryCast<ItemRequirement>() is { } requirement)
                {
                    filtered.Add(requirement);
                }
            }

            __result = ((Il2CppSystem.Collections.Generic.IEnumerable<Requirement>)filtered).GetEnumerator();
        }
    }

    public class ItemSpecificationWishlistPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.Show));
        }

        [PatchPrefix]
        public static void Prefix(ItemContext itemContext, out Item __state)
        {
            __state = _itemToCheck;
            _itemToCheck = itemContext.Item;
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _itemToCheck = __state;
        }
    }

    public class ItemSpecificationRemoveWishlistPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.OnRemoveFromWishlist),
                [typeof(MongoID), typeof(EWishlistGroup)]);
        }

        [PatchPrefix]
        public static void Prefix(ItemSpecificationPanel __instance, out Item __state)
        {
            __state = _itemToCheck;
            _itemToCheck = __instance._item;
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _itemToCheck = __state;
        }
    }

    public class TraderPurchaseWishlistItemPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TraderDealScreen), nameof(TraderDealScreen.TryShowWishlistPurchaseNotification));
        }

        [PatchPrefix]
        public static void Prefix(Item item, out Item __state)
        {
            __state = _itemToCheck;
            _itemToCheck = item;
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _itemToCheck = __state;
        }
    }

    public class GridItemViewWishlistPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridItemView), nameof(GridItemView.NewGridItemView));
        }

        [PatchPrefix]
        public static void Prefix(Item item, out Item __state)
        {
            __state = _itemToCheck;
            _itemToCheck = item;
        }

        [PatchPostfix]
        public static void Postfix(GridItemView __result)
        {
            var wishlistView = __result?._wishlistView;
            if (wishlistView == null)
            {
                return;
            }

            int viewId = wishlistView.GetInstanceID();
            WishlistGridOwners[viewId] = __result;
            __result.CompositeDisposable.AddDisposable((Il2CppSystem.Action)new Action(() => WishlistGridOwners.Remove(viewId)));
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _itemToCheck = __state;
        }
    }

    private static Item GetWishlistGridItem(WishlistGridView view)
    {
        WishlistGridOwners.TryGetValue(view.GetInstanceID(), out var owner);
        return owner != null ? owner.Item : null;
    }

    public class GridRemoveWishlistPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(WishlistGridView), nameof(WishlistGridView.OnRemoveFromWishlist),
                [typeof(MongoID), typeof(EWishlistGroup)]);
        }

        [PatchPrefix]
        public static void Prefix(WishlistGridView __instance, out Item __state)
        {
            __state = _itemToCheck;
            _itemToCheck = GetWishlistGridItem(__instance);
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _itemToCheck = __state;
        }
    }

    public class GridExamineWishlistPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(WishlistGridView), nameof(WishlistGridView.SetExamined), [typeof(bool)]);
        }

        [PatchPrefix]
        public static void Prefix(WishlistGridView __instance, out Item __state)
        {
            __state = _itemToCheck;
            _itemToCheck = GetWishlistGridItem(__instance) ?? __state;
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _itemToCheck = __state;
        }
    }
}