using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EFT;
using EFT.Achievements;
using EFT.HealthSystem;
using EFT.Prestige;
using EFT.Quests;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace UIFixes;

public static class WindowPatches
{
    private static InventoryScreen PendingInventoryRestore;
    private static int InventoryOpenVersion;

    public static void Enable()
    {
        new WindowOpenPatch(nameof(ItemUiContext.Inspect)).Enable();
        new WindowOpenPatch(nameof(ItemUiContext.OpenItem)).Enable(); // grids
        new WindowClosePatch(typeof(GridWindow)).Enable();
        new WindowClosePatch(typeof(InfoWindow)).Enable();

        new InventoryOpenPatch().Enable();
        new InventoryShowPatch().Enable();
        new InventoryClosePatch().Enable();

        new KeepWindowOnScreenPatch(nameof(ItemUiContext.Inspect)).Enable();
        new KeepWindowOnScreenPatch(nameof(ItemUiContext.EditTag)).Enable();
        new KeepWindowOnScreenPatch(nameof(ItemUiContext.OpenInsuranceWindow)).Enable();
        new KeepWindowOnScreenPatch(nameof(ItemUiContext.OpenRepairWindow)).Enable();
        new KeepWindowOnScreenPatch(nameof(ItemUiContext.OpenItem)).Enable(); // grids

        new KeepTopOnScreenPatch().Enable();

        new BorderPrioritizedWindow().Enable();
    }

    public class WindowOpenPatch(string methodName) : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemUiContext), methodName);
        }

        [PatchPostfix]
        public static void Postfix(ItemUiContext __instance)
        {
            if (__instance._windows.LastOrDefault() is ItemUiContext.WindowData windowData)
            {
                WindowManager.Instance.OnOpen(windowData);
            }
        }
    }

    public class WindowClosePatch(Type windowType) : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(windowType, nameof(UIInputNode.Close), Type.EmptyTypes);
        }

        [PatchPrefix]
        public static void Prefix(UIInputNode __instance)
        {
            WindowManager.Instance.OnClose(__instance);
        }
    }

    public class InventoryOpenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(InventoryScreen), nameof(InventoryScreen.Show),
                [typeof(IHealthController), typeof(InventoryController), typeof(QuestController),
                    typeof(AchievementsController), typeof(PrestigeController), typeof(CompoundItem),
                    typeof(EInventoryTab), typeof(IEftSession), typeof(ItemContext), typeof(bool)]);

        [PatchPrefix]
        public static void Prefix(InventoryScreen __instance)
        {
            InventoryOpenVersion++;
            PendingInventoryRestore = null;
            if (Plugin.InRaid())
            {
                WindowManager.Instance.Clear();
                return;
            }

            PendingInventoryRestore = __instance;
        }
    }

    public class InventoryShowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(InventoryScreen), nameof(InventoryScreen.TrySwitchTab), [typeof(EInventoryTab)]);

        [PatchPostfix]
        public static void Postfix(InventoryScreen __instance, Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (PendingInventoryRestore != __instance)
            {
                return;
            }

            PendingInventoryRestore = null;
            var itemContext = __instance._itemContext;
            if (__result != null && itemContext != null)
            {
                _ = RestoreAfterTab(__instance, itemContext, __result, InventoryOpenVersion);
            }
        }

        private static async Task RestoreAfterTab(InventoryScreen screen, ItemContext itemContext, Il2CppSystem.Threading.Tasks.Task switchTask, int version)
        {
            try
            {
                await switchTask.AsManaged();

                void Restore()
                {
                    if (version == InventoryOpenVersion && screen != null && screen.isActiveAndEnabled && itemContext == screen._itemContext)
                    {
                        WindowManager.Instance.RestoreWindows(itemContext);
                    }
                }

                if (MainThread.IsCurrent)
                {
                    Restore();
                }
                else
                {
                    MainThread.Post(Restore);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Plugin.Instance.Logger.LogError(exception);
            }
        }
    }

    public class InventoryClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(InventoryScreen), nameof(InventoryScreen.Close));
        }

        [PatchPrefix]
        public static void Prefix()
        {
            InventoryOpenVersion++;
            PendingInventoryRestore = null;
            WindowManager.Instance.SaveWindows();
        }
    }

    public class KeepWindowOnScreenPatch(string methodName) : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemUiContext), methodName);
        }

        [PatchPostfix]
        public static void Postfix(ItemUiContext __instance)
        {
            if (__instance._children.LastOrDefault() is UIInputNode newWindow)
            {
                newWindow.CorrectPosition();
            }
        }
    }

    // Duplicates the function but specifically checks top only.
    // The existing code checks bottom before top, which prefers to keep bottom on screen
    // We want the top on the screen
    public class KeepTopOnScreenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(
                typeof(RectTransformExtensions),
                nameof(RectTransformExtensions.CorrectPositionResolution),
                [typeof(RectTransform), typeof(RectTransform), typeof(MarginsRect)]);
        }

        [PatchPostfix]
        public static void Postfix(RectTransform transform, RectTransform referenceTransform, MarginsRect margins)
        {
            MarginsRect distanceToBorders = transform.GetDistanceToBorders(referenceTransform, margins);
            if (distanceToBorders.Top.Negative())
            {
                Vector2 vector = transform.position;
                vector.y += distanceToBorders.Top;
                Vector2 vector2 = transform.GetTopLeftToPivotDelta() * transform.lossyScale;
                Vector2 vector3 = vector + vector2;
                Vector2 vector4 = new((float)Math.Round(vector3.x), (float)Math.Round(vector3.y));
                transform.position = vector4 - vector2;
            }
        }
    }

    public class BorderPrioritizedWindow : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridWindow), nameof(GridWindow.SetSelectedAsTargetVisual));
        }

        [PatchPostfix]
        public static void Postfix(GridWindow __instance, bool selected)
        {
            if (!Settings.HighlightPrioritizedWindowBorder.Value)
            {
                return;
            }

            // border is not normally changed so I couldn't find a cached property
            var border = __instance.transform.Find("Border")?.GetComponent<Image>();
            if (border == null)
            {
                return;
            }

            border.color = selected ? __instance._iconColorSelected : __instance._iconColorIdle;
        }
    }
}