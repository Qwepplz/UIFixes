using System;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.Matchmaker;
using EFT.UI.UI.Matchmaker;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

// If a player is inspected during loading after the SinglePlayerInventoryController is constructed, the controller is 
// overwritten and bugs ensue. Block the eye from doing anything once the controller has been created
public class FixPlayerInspectPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(PartyPlayerItem), nameof(PartyPlayerItem.Show), [typeof(RaidPlayer)]);
    }

    [PatchPostfix]
    public static void Postfix(PartyPlayerItem __instance)
    {
        var onClick = __instance._eyeButton?._onClick;
        var original = onClick?._onChangeField;
        if (original == null)
        {
            return;
        }

        Il2CppSystem.Action guarded = new Action(() =>
        {
            var equipment = __instance._raidPlayer?.PlayerVisualRepresentation?.Equipment;
            if (equipment?.CurrentAddress?.GetOwnerOrNull() is Player.PlayerOwnerInventoryController)
            {
                return;
            }

            original.Invoke();
        });

        onClick._onChangeField = guarded;
        __instance.UI.AddDisposable((Il2CppSystem.Action)new Action(() =>
        {
            if (onClick._onChangeField?.Pointer == guarded.Pointer)
            {
                onClick._onChangeField = null;
            }
            else if (onClick._onChangeField != null)
            {
                onClick.remove__onChange(guarded);
            }
        }));
    }
}