using System;
using System.Linq;
using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace UIFixes;

public class MoveTaskbarPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(MenuTaskBar), nameof(MenuTaskBar.Awake), Type.EmptyTypes);
    }

    [PatchPostfix]
    public static void Postfix(MenuTaskBar __instance)
    {
        var bottomPanel = __instance.GetComponentsInParent<RectTransform>().FirstOrDefault(parent => parent.name == "BottomPanel");
        if (bottomPanel != null)
        {
            bottomPanel.localPosition = new Vector3(0f, -3f, 0f);
        }
    }
}
