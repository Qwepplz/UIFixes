using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace UIFixes;

public static class CursorPatches
{
    public static void Enable()
    {
        new UnlockCursorPatch().Enable();
    }

    public class UnlockCursorPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(CursorSwitcher), nameof(CursorSwitcher.SetCursorLockMode),
                [typeof(bool), typeof(FullScreenMode)]);
        }

        [PatchPostfix]
        public static void Postfix(bool cursorVisible, FullScreenMode fullscreenMode)
        {
            if (cursorVisible && Settings.UnlockCursor.Value &&
                fullscreenMode is FullScreenMode.Windowed or FullScreenMode.MaximizedWindow or FullScreenMode.FullScreenWindow)
            {
                Cursor.lockState = CursorLockMode.None;
            }
        }
    }
}
