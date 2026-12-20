using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;
using Action = Il2CppSystem.Action;

namespace UIFixes;

public class TransferConfirmPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(ItemUiContext), nameof(ItemUiContext.ShowMessageWindow),
            [typeof(string), typeof(Action), typeof(Action), typeof(string), typeof(float),
                typeof(bool), typeof(TextAlignmentOptions), typeof(bool), typeof(bool)]);

    [PatchPrefix]
    public static bool Prefix(Action acceptAction)
    {
        if (Settings.ShowTransferConfirmations.Value != TransferConfirmationOption.Never ||
            acceptAction?.Target?.TryCast<TransferItemsScreen.__c__DisplayClass28_0>() == null)
        {
            return true;
        }

        acceptAction.Invoke();
        return false;
    }
}
