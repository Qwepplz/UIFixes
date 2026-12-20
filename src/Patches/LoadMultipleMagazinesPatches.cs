using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EFT.Builds;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace UIFixes;

public static class LoadMultipleMagazinesPatches
{
    [System.ThreadStatic]
    private static ItemFilter[] CombinedFilters;

    private static void BeginCombinedFilters(out ItemFilter[] previous)
    {
        previous = CombinedFilters;
        CombinedFilters = MultiSelect.Active
            ? MultiSelect.SortedItemContexts()
                .Select(context => context.Item)
                .OfType<Magazine>()
                .SelectMany(magazine => magazine.Cartridges.Filters)
                .ToArray()
            : null;
    }

    public static void Enable()
    {
        new MultiMagazineAmmoOptionsPatch().Enable();
        new CheckItemFilterPatch().Enable();
        new LoadAmmoPatch().Enable();
        new FilterMagPresetsPatch().Enable();
        new LoadPresetPatch().Enable();
    }

    public class MultiMagazineAmmoOptionsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredConstructor(typeof(LoadMagContextInteractions), [typeof(Magazine), typeof(ItemContext), typeof(ItemUiContext)]);
        }

        [PatchPrefix]
        public static void Prefix(out ItemFilter[] __state) => BeginCombinedFilters(out __state);

        [PatchFinalizer]
        public static void Finalizer(ItemFilter[] __state) => CombinedFilters = __state;
    }

    public class CheckItemFilterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemFilterExtension), nameof(ItemFilterExtension.CheckItem));
        }

        [PatchPrefix]
        public static void Prefix(Item item, bool checkOnlyExclusive, ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<ItemFilter> filters)
        {
            if (CombinedFilters == null || item is not Ammo || checkOnlyExclusive)
            {
                return;
            }

            filters = CombinedFilters;
        }
    }

    public class LoadAmmoPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(LoadMagContextInteractions), nameof(LoadMagContextInteractions.Load));
        }

        [PatchPrefix]
        public static bool Prefix(LoadMagContextInteractions __instance, string ammoTemplateId, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (!MultiSelect.Active)
            {
                return true;
            }

            __result = MultiSelect.LoadAmmoAll(__instance.UIContext, ammoTemplateId, false).ToIl2Cpp();
            return false;
        }
    }

    public class FilterMagPresetsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MagPresetContextInteractions), nameof(MagPresetContextInteractions.IsPresetCompatible));
        }

        [PatchPrefix]
        public static void Prefix(out ItemFilter[] __state) => BeginCombinedFilters(out __state);

        [PatchFinalizer]
        public static void Finalizer(ItemFilter[] __state) => CombinedFilters = __state;
    }

    public class LoadPresetPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MagPresetContextInteractions), nameof(MagPresetContextInteractions.PresetSelectHandler));
        }

        [PatchPrefix]
        public static bool Prefix(MagPresetContextInteractions __instance, MagPreset preset)
        {
            if (!MultiSelect.Active)
            {
                return true;
            }

            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                return true;
            }

            var magazines = new Il2CppSystem.Collections.Generic.List<Magazine>();
            foreach (var magazine in MultiSelect.SortedItemContexts().Select(itemContext => itemContext.Item).OfType<Magazine>())
            {
                magazines.Add(magazine);
            }

            __instance._uiContext.ApplyMagPreset(preset, magazines).HandleExceptions();

            return false;
        }
    }
}