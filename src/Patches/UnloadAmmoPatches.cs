using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppSystem.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class UnloadAmmoPatches
{
    public static void Enable()
    {
        new TradingPlayerPatch().Enable();
        new TransferPlayerPatch().Enable();
        new UnloadScavTransferPatch().Enable();
        new NoScavStashPatch().Enable();
    }

    // Adds the unload action to items in the player trading window
    public class TradingPlayerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredProperty(typeof(TradingPlayerContextInteractions), nameof(TradingPlayerContextInteractions.AvailableInteractions)).GetMethod;
        }

        [PatchPostfix]
        public static void Postfix(ref Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> __result)
        {
            __result = WithUnloadAction(__result, EItemInfoButton.Repair);
        }
    }

    // Adds the unload action to items in the player transfer window
    public class TransferPlayerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredProperty(typeof(TransferItemPlayerContextInteractions), nameof(TransferItemPlayerContextInteractions.AvailableInteractions)).GetMethod;
        }

        [PatchPostfix]
        public static void Postfix(ref Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> __result)
        {
            __result = WithUnloadAction(__result, EItemInfoButton.Fold);
        }
    }

    private static Il2CppSystem.Collections.Generic.List<EItemInfoButton> WithUnloadAction(
        Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> interactions, EItemInfoButton before)
    {
        var list = new Il2CppSystem.Collections.Generic.List<EItemInfoButton>();
        foreach (var interaction in interactions)
        {
            list.Add(interaction);
        }

        if (!list.Contains(EItemInfoButton.UnloadAmmo))
        {
            int index = list.IndexOf(before);
            list.Insert(index < 0 ? list.Count : index, EItemInfoButton.UnloadAmmo);
        }

        return list;
    }

    // The scav inventory screen has two inventory controllers, the player's and the scav's. Unload always uses the player's, which causes issues
    // because the bullets are never marked as "known" by the scav, so if you click back/next they show up as unsearched, with no way to search
    // This patch forces unload to use the controller of whoever owns the magazine.
    // TODO: This new "equipmentBlocked" flag is interesting - it appears to be set only during matching, but might be useful here?
    public class UnloadScavTransferPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(InventoryController), nameof(InventoryController.UnloadMagazine));
        }

        [PatchPrefix]
        public static bool Prefix(InventoryController __instance, Magazine magazine, bool equipmentBlocked, ref Task<IResult> __result)
        {
            if (ItemUiContext.Instance.ContextType != EItemUiContextType.ScavengerInventoryScreen)
            {
                return true;
            }

            if (magazine.Owner is not InventoryController ownerInventoryController || ownerInventoryController.Pointer == __instance.Pointer)
            {
                return true;
            }

            __result = ownerInventoryController.UnloadMagazine(magazine, equipmentBlocked);
            return false;
        }
    }

    // Because of the above patch, unload uses the scav's inventory controller, which provides locations to unload ammo: equipment and stash. Why do scavs have a stash?
    // If the equipment is full, the bullets would go to the scav stash, aka a black hole, and are never seen again.
    // Remove the scav's stash
    public class NoScavStashPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredConstructor(typeof(ScavengerInventoryScreen.ScavengerInventoryScreenController),
                [typeof(OfflineInventoryController), typeof(OfflineInventoryController), typeof(IHealthController), typeof(Stash), typeof(IEftSession)]);
        }

        [PatchPrefix]
        public static void Prefix(OfflineInventoryController scavController)
        {
            scavController.Inventory.Stash = null;
        }
    }
}