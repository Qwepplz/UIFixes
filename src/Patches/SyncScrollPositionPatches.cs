using System;
using System.Collections;
using System.Reflection;
using EFT.InventoryLogic;
using EFT.HandBook;
using EFT.UI;
using EFT.UI.Ragfair;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UIFixes;

public static class SyncScrollPositionPatches
{
    private static float StashScrollPosition = 1f;

    public static void Enable()
    {
        new SyncStashScrollPatch().Enable();
        new SyncOfferStashScrollPatch().Enable();
    }

    private static void SynchronizeScrollRect(UIInputNode element)
    {
        if (!Settings.SynchronizeStashScrolling.Value)
        {
            return;
        }

        var scroller = element.GetComponentInChildren<ScrollRect>();
        if (scroller == null)
        {
            return;
        }

        var listening = true;
        var listener = (UnityAction<Vector2>)new Action<Vector2>(position =>
        {
            if (Settings.SynchronizeStashScrolling.Value)
            {
                StashScrollPosition = position.y;
            }
        });

        Il2CppSystem.Action unsubscribe = (Il2CppSystem.Action)new Action(() =>
        {
            listening = false;
            if (scroller != null)
            {
                scroller.onValueChanged.RemoveListener(listener);
            }
        });
        element.UI.AddDisposable(unsubscribe);
        element.StartCoroutine(RestoreAfterLayout());

        IEnumerator RestoreAfterLayout()
        {
            yield return new WaitForEndOfFrame();
            if (listening && scroller != null && Settings.SynchronizeStashScrolling.Value)
            {
                scroller.verticalNormalizedPosition = StashScrollPosition;
                scroller.onValueChanged.AddListener(listener);
            }
        }
    }

    public class SyncStashScrollPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SimpleStashPanel), nameof(SimpleStashPanel.Show),
            [typeof(CompoundItem), typeof(InventoryController), typeof(ItemContext), typeof(SortingTable),
                typeof(SimpleStashPanel.EStashSearchAvailability), typeof(InventoryController), typeof(ItemsPanel.EItemsTab)]);

        [PatchPostfix]
        public static void Postfix(SimpleStashPanel __instance)
        {
            SynchronizeScrollRect(__instance);
        }
    }

    public class SyncOfferStashScrollPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(AddOfferWindow), nameof(AddOfferWindow.Show),
            [typeof(InventoryController), typeof(Il2CppReferenceArray<CompoundItem>), typeof(RagFair), typeof(Handbook),
                typeof(ItemUiContext), typeof(WeaponPreviewPool), typeof(Item)]);

        [PatchPostfix]
        public static void Postfix(AddOfferWindow __instance)
        {
            SynchronizeScrollRect(__instance);
        }
    }
}
