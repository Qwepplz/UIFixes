using System;
using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace UIFixes;

public static class VariableScopeFixPatches
{
    public static void Enable()
    {
        if (Settings.VariableScopeFix.Value)
        {
            new FirearmsUpdateModsPatch().Enable();
            new FirearmsValidateScopeSmoothZoomPatch().Enable();
            new OpticReticleUpdateTransformPatch().Enable();
        }
    }

    public class FirearmsUpdateModsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Firearms), nameof(Firearms.UpdateModsVisualControllers), Type.EmptyTypes);
        }

        [PatchPrefix]
        public static bool Prefix(Firearms __instance)
        {
            if (__instance.Player != null && !__instance.Player.IsYourPlayer)
            {
                __instance._tacticalComboVisualControllers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<TacticalComboVisualController>(__instance._weaponHierarchy.GetComponentsInChildrenActiveIgnoreFirstLevel<TacticalComboVisualController>().AsEnumerable().ToArray());
                __instance._sightModVisualControllers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SightModVisualControllers>(__instance._weaponHierarchy.GetComponentsInChildrenActiveIgnoreFirstLevel<SightModVisualControllers>().AsEnumerable().ToArray());
                __instance._launcherViauslControllers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<LauncherViauslController>(__instance._weaponHierarchy.GetComponentsInChildrenActiveIgnoreFirstLevel<LauncherViauslController>().AsEnumerable().ToArray());
                __instance._bipodViewController = __instance._weaponHierarchy.GetComponentsInChildrenActiveIgnoreFirstLevel<BipodViewController>().FirstOrDefault();

                return false;
            }

            return true;
        }
    }
    public class FirearmsValidateScopeSmoothZoomPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Firearms), nameof(Firearms.ValidateScopeSmoothZoomUpdate), [typeof(bool)]);
        }

        [PatchPrefix]
        public static bool Prefix(Firearms __instance)
        {
            return __instance.Player == null || __instance.Player.IsYourPlayer;
        }
    }

    public class OpticReticleUpdateTransformPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(CrosshairOpticController), nameof(CrosshairOpticController.UpdateTransform),
            [typeof(Vector3), typeof(Vector3), typeof(float)]);

        [PatchPrefix]
        public static bool Prefix(CrosshairOpticController __instance) => __instance.Renderer != null;
    }
}