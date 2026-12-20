using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using EFT;
using EFT.UI.Ragfair;
using HarmonyLib;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public class AssortUnlocksPatch : ModulePatch
{
    private static bool Loading;
    private static Dictionary<string, string> AssortUnlocks;

    protected override MethodBase GetTargetMethod()
    {
        var target = AccessTools.DeclaredMethod(typeof(OfferView), nameof(OfferView.AvailableOfferStatus), Type.EmptyTypes);
        if (target is null || target.IsStatic || target.ReturnType != typeof(bool))
        {
            throw new MissingMethodException("EFT.UI.Ragfair.OfferView", "bool AvailableOfferStatus()");
        }

        return target;
    }

    [PatchPostfix]
    public static void Postfix(OfferView __instance)
    {
        if (!Settings.ShowRequiredQuest.Value)
        {
            return;
        }

        if (AssortUnlocks == null && !Loading)
        {
            _ = LoadAssortUnlocks();
        }

        var offer = __instance.Offer;
        if (offer is not { Locked: true } ||
            AssortUnlocks?.TryGetValue(offer.Item.Id, out string questName) != true)
        {
            return;
        }

        var area = __instance._hoverTooltipArea;
        string suffix = " (" + questName.Localized() + ")";
        if (area.Message?.EndsWith(suffix, StringComparison.Ordinal) != true)
        {
            area.SetMessageText(area.Message + suffix, true);
        }
    }

    private static async Task LoadAssortUnlocks()
    {
        Loading = true;
        try
        {
            string json = await RequestHandler.GetJsonAsync("/uifixes/assortUnlocks");
            AssortUnlocks = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception);
        }
        finally
        {
            Loading = false;
        }
    }
}
