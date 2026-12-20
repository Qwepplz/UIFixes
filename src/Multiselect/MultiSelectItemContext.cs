using System;
using System.Collections.Generic;
using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

internal static class MultiSelectItemContext
{
    private static readonly Dictionary<IntPtr, Action> ParentDisposals = [];

    public static DragItemContext Create(ItemContext source, ItemRotation rotation)
    {
        var context = new DragItemContext(source, rotation);
        if (context.Source != null)
        {
            void OnParentDispose()
            {
                var currentAddress = context.Item.CurrentAddress;
                if (currentAddress == null || currentAddress.Container.ParentItem is Magazine and not CylinderMagazine)
                {
                    MultiSelect.Deselect(context);
                }
            }

            ParentDisposals.Add(context.Pointer, OnParentDispose);
            context.Source.OnDisposed += OnParentDispose;
            context.Source.OnCloseDependentWindow -= context.CloseDependentWindows;
        }

        return context;
    }

    public static DragItemContext Refresh(this DragItemContext context)
    {
        var source = context.Source;
        return source != null && context.Item == source.Item ? Create(source, context.ItemRotation) : null;
    }

    public static void UpdateDragContext(this DragItemContext context, DragItemContext current)
    {
        context.SetPosition(current.CursorPosition, current.ItemPosition);
        context.ItemRotation = current.ItemRotation;
    }

    public static void DisposeSelection(this DragItemContext context)
    {
        if (ParentDisposals.Remove(context.Pointer, out var onParentDispose) && context.Source != null)
        {
            context.Source.OnDisposed -= onParentDispose;
        }

        context.Dispose();
    }

    internal class CanQuickMovePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ItemContext), nameof(ItemContext.CanQuickMoveTo), [typeof(ETargetContainer)]);

        [PatchPrefix]
        private static bool Prefix(ItemContext __instance, ETargetContainer targetContainer, ref bool __result)
        {
            if (!ParentDisposals.ContainsKey(__instance.Pointer) || __instance.Source == null)
            {
                return true;
            }

            __result = __instance.Source.CanQuickMoveTo(targetContainer);
            return false;
        }
    }
}
