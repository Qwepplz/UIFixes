using System;
using System.Reflection;
using EFT.UI.WeaponModding;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class WeaponPreviewPatches
{
    public static void Enable()
    {
        new WeaponPreviewCameraNearClipPatch().Enable();
    }

    public class WeaponPreviewCameraNearClipPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(WeaponPreview), nameof(WeaponPreview.CreateWeaponPreviewCamera), Type.EmptyTypes);

        [PatchPostfix]
        public static void Postfix(WeaponPreview __instance)
        {
            if (__instance.WeaponPreviewCamera != null)
            {
                __instance.WeaponPreviewCamera.nearClipPlane = 0.01f;
            }
        }
    }
}
