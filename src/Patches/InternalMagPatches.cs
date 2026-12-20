using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppTask = Il2CppSystem.Threading.Tasks.Task;
using Diz.LanguageExtensions;
using EFT.Builds;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class InternalMagPatches
{
    private static readonly List<LoadByTypeState> ActiveLoads = [];

    internal static bool IsLoadingAmmo(Magazine magazine, Ammo ammo)
    {
        lock (ActiveLoads)
        {
            return ActiveLoads.Exists(load => load.Magazine == magazine.Pointer &&
                ammo.TemplateId == load.AmmoTemplateId && load.Task?.IsCompleted != true);
        }
    }

    private sealed class LoadByTypeState(IntPtr magazine, string ammoTemplateId)
    {
        public IntPtr Magazine { get; } = magazine;
        public string AmmoTemplateId { get; } = ammoTemplateId;
        public Il2CppTask Task { get; set; }
    }

    private static void RemoveLoad(LoadByTypeState state)
    {
        lock (ActiveLoads)
        {
            ActiveLoads.Remove(state);
        }
    }

    public static void Enable()
    {
        new InternalReloadApplyItemPatch().Enable();
        new IsLoadAmmoByTypePatch().Enable();

        new AddLoadAmmoPatch().Enable();
        new LoadAmmoIsActivePatch().Enable();

        new UnloadChamberTooPatch().Enable();
    }

    public class InternalReloadApplyItemPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Magazine), nameof(Magazine.ApplyItem));
        }

        [PatchPrefix]
        public static bool Prefix(Magazine __instance, ItemController itemController, Item item, int count, bool simulate, ref OperationResult __result)
        {
            if (item is Ammo ammo && IsLoadingAmmo(__instance, ammo))
            {
                __result = __instance.ApplyWithoutRestrictions(itemController, ammo, count, simulate);
                return false;
            }

            return true;
        }
    }

    public class IsLoadAmmoByTypePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ItemUiContext), nameof(ItemUiContext.LoadAmmoByType),
                [typeof(Magazine), typeof(string), typeof(Il2CppSystem.Action)]);

        [PatchPrefix]
        private static void Prefix(Magazine magazine, string ammoTemplateId, out LoadByTypeState __state)
        {
            __state = new LoadByTypeState(magazine.Pointer, ammoTemplateId);
            lock (ActiveLoads)
            {
                ActiveLoads.Add(__state);
            }
        }

        [PatchPostfix]
        private static void Postfix(Il2CppTask __result, LoadByTypeState __state)
        {
            if (__result == null || __result.IsCompleted)
            {
                RemoveLoad(__state);
                return;
            }

            lock (ActiveLoads)
            {
                __state.Task = __result;
            }

            _ = __result.ContinueWith(_ => RemoveLoad(__state));
        }

        [PatchFinalizer]
        private static void Finalizer(Exception __exception, LoadByTypeState __state)
        {
            if (__exception != null)
            {
                RemoveLoad(__state);
            }
        }
    }

    public class AddLoadAmmoPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredProperty(typeof(Weapon), nameof(Weapon.ItemInteractionButtons)).GetMethod;
        }

        [PatchPostfix]
        public static void Postfix(Weapon __instance, ref Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> __result)
        {
            bool addLoadAmmo = Settings.LoadAmmoOnInternalMags.Value && !Plugin.InRaid() &&
                (__instance.SupportsInternalReload || __instance.ReloadMode == Weapon.EReloadMode.OnlyBarrel);
            bool hideReload = !Settings.ShowReloadOnInternalMags.Value &&
                __instance.ReloadMode is not (Weapon.EReloadMode.ExternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport);
            if (!addLoadAmmo && !hideReload)
            {
                return;
            }

            var buttons = new Il2CppSystem.Collections.Generic.List<EItemInfoButton>();
            foreach (var button in __result)
            {
                if (!hideReload || button is not (EItemInfoButton.Reload or EItemInfoButton.Load))
                {
                    buttons.Add(button);
                }
            }

            if (addLoadAmmo && !buttons.Contains(EItemInfoButton.LoadAmmo))
            {
                buttons.Add(EItemInfoButton.LoadAmmo);
            }

            __result = buttons;
        }
    }

    public class LoadAmmoIsActivePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MagBuildsStorage), nameof(MagBuildsStorage.TryFindPresetSource));
        }

        [PatchPrefix]
        public static bool Prefix(Item selectedItem, ref Option<Item> __result)
        {
            if (!Settings.LoadAmmoOnInternalMags.Value)
            {
                return true;
            }

            if (selectedItem is Weapon weapon && weapon.SupportsInternalReload)
            {
                __result = weapon.GetCurrentMagazine();
                return false;
            }
            else if (selectedItem is Magazine)
            {
                __result = selectedItem;
                return false;
            }

            return true;
        }
    }

    public class UnloadChamberTooPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemUiContext), nameof(ItemUiContext.UnloadAmmo));
        }

        [PatchPostfix]
        public static void Postfix(ItemUiContext __instance, ItemContext itemContext)
        {
            if (itemContext.Item is not Weapon weapon || !weapon.SupportsInternalReload)
            {
                return;
            }

            var chamber = weapon.FirstLoadedChamberSlot;
            if (chamber == null || chamber.ContainedItem == null)
            {
                return;
            }

            var equipmentBlocked = itemContext.ViewType == EItemViewType.InventoryDuringMatching;

            __instance.WaitOneFrame((Il2CppSystem.Action)new System.Action(() =>
                BarrelOnlyPatches.UnloadAmmoPatch.UnloadChamber(chamber, __instance._inventoryController, equipmentBlocked).ToIl2Cpp().HandleExceptions()));
        }
    }
}