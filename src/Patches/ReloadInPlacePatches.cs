using System;
using System.Linq;
using System.Reflection;
using System.Text;
using AnimationSystem;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using Grid = EFT.InventoryLogic.Grid;

namespace UIFixes;

public static class ReloadInPlacePatches
{
    public static void Enable()
    {
        // These patch ItemUiContext.ReloadWeapon, which is called from the context menu Reload
        new ReloadInPlacePatch().Enable();

        // This patches the firearmsController code when you hit R in raid with an external magazine class
        new SwapIfNoSpacePatch().Enable();
        //new InsertMagDebugPatch().Enable();
    }

    public class ReloadInPlacePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ItemUiContext), nameof(ItemUiContext.ReloadWeapon),
                [typeof(Weapon), typeof(Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem>)]);

        [PatchPrefix]
        public static bool Prefix(ItemUiContext __instance, Weapon weapon, Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem> collections)
        {
            if (!Settings.SwapMags.Value || weapon.GetCurrentMagazine() is not Magazine currentMagazine)
            {
                return true;
            }

            var magazineSlot = weapon.GetMagazineSlot();
            var replacement = __instance.FindSuitableMagazine(magazineSlot, collections);
            if (replacement?.Parent is not GridItemAddress replacementAddress)
            {
                return true;
            }

            if (!Settings.AlwaysSwapMags.Value && collections.SelectMany(item => item.Grids)
                .Any(grid => grid.FindLocationForItem(currentMagazine) != null))
            {
                return true;
            }

            var controller = __instance._itemController;
            var swap = ItemManipulator.Swap(currentMagazine, replacementAddress, replacement,
                magazineSlot.CreateItemAddress(), controller, true);
            if (swap.Failed)
            {
                return true;
            }

            _ = controller.TryRunNetworkTransaction(swap, null);
            return false;
        }
    }

    public class SwapIfNoSpacePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadMag));
        }

        // By default this method will do a series of removes and adds, but not swap, to reload
        // This tied to a different animation state machine sequence than Swap(), and is faster than Swap.
        // So only use Swap if *needed*, otherwise its penalizing all reload speeds
        [PatchPrefix]
        public static bool Prefix(Player.FirearmController __instance, Magazine magazine, ItemAddress itemAddress, Callback callback)
        {
            // If itemAddress isn't null, it already found a place for the current mag, so let it run (unless always swap is enabled)
            if (!Settings.SwapMags.Value || (itemAddress != null && !Settings.AlwaysSwapMags.Value))
            {
                return true;
            }

            if (__instance._player.IsAI)
            {
                return true;
            }

            if (__instance.Blindfire)
            {
                return false;
            }

            __instance._player.RemoveLeftHandItem(3f);
            __instance._player.MovementContext.PlayerAnimator.AnimatedInteractions.ForceStopInteractions();
            if (__instance._player.MovementContext.PlayerAnimator.AnimatedInteractions.IsInteractionPlaying)
            {
                return false;
            }

            if (!__instance.CanStartReload())
            {
                callback?.Fail("Cant StartReload");
                return false;
            }

            // Weapon doesn't currently have a magazine, let the default run (will load one)
            Magazine currentMagazine = __instance.Weapon.GetCurrentMagazine();
            if (currentMagazine == null)
            {
                return true;
            }

            InventoryController controller = __instance.Weapon.Owner as InventoryController;
            ItemAddress magAddress = magazine.Parent;

            // Null address means it couldn't find a spot. Try to remove magazine (temporarily) and try again
            var operation = ItemManipulator.Remove(magazine, controller, false);
            if (operation.Failed)
            {
                return true;
            }

            itemAddress = controller.Inventory.Equipment.GetPrioritizedGridsForUnloadedObject(false)
                .Select(grid => grid.FindLocationForItem(currentMagazine))
                .Where(address => address != null)
                .OrderByDescending(address => Settings.AlwaysSwapMags.Value && address.Equals(magAddress)) // Prioritize swapping if desired
                .ThenBy(address => address.Grid.GridWidth * address.Grid.GridHeight)
                .FirstOrDefault(); // BSG's version checks null again, but there's no nulls already. If there's no matches, the enumerable is empty

            // Put the magazine back
            operation.Value.RollBack();

            if (itemAddress == null)
            {
                // Didn't work, nowhere to put magazine. Let it run (will drop mag on ground)
                return true;
            }

            controller.TryRunNetworkTransaction(
                ItemManipulator.Swap(currentMagazine, itemAddress, magazine, __instance.Weapon.GetMagazineSlot().CreateItemAddress(), controller, true),
                callback);
            return false;
        }
    }

    // Dumps the animator parameters, lol. Desparate times and all that
    public class InsertMagDebugPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Player.FirearmController.InsertMagOperation), nameof(Player.FirearmController.InsertMagOperation.Start));
        }

        [PatchPrefix]
        public static void Prefix(Player.FirearmController.InsertMagOperation __instance)
        {
            StringBuilder sb = new();
            if (__instance.FirearmsAnimator.Animator is UnityAnimatorWrapper animator)
            {
                for (int i = 0; i < animator.parameterCount; i++)
                {
                    AnimatorParameterInfo paramInfo = animator.GetParameter(i);
                    string name = animator.GetParameterName(paramInfo.nameHash);
                    string value = paramInfo.type switch
                    {
                        AnimatorControllerParameterType.Bool => animator.GetBool(paramInfo.nameHash).ToString(),
                        AnimatorControllerParameterType.Float => animator.GetFloat(paramInfo.nameHash).ToString(),
                        AnimatorControllerParameterType.Int => animator.GetInteger(paramInfo.nameHash).ToString(),
                        _ => "Unknown",
                    };

                    sb.AppendLine($"{name} ({paramInfo.type}) = {value}");
                }

                Plugin.Instance.Logger.LogInfo(sb.ToString());
            }
        }
    }
}