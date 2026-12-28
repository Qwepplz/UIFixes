using System.Reflection;
using EFT;
using EFT.InventoryLogic;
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
        return AccessTools.Method(typeof(PartyPlayerItem), nameof(PartyPlayerItem._Show_b__13_0));
    }

    [PatchPrefix]
    public static bool Prefix(PartyPlayerItem __instance)
    {
        var equipment = __instance._raidPlayer?.PlayerVisualRepresentation?.Equipment;
        return equipment?.CurrentAddress?.GetOwnerOrNull() is not Player.PlayerOwnerInventoryController;
    }
}