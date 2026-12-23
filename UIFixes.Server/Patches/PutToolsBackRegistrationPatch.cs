using System;
using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Hideout;

namespace UIFixes.Server;

[Injectable]
public class PutToolsBackRegistrationPatch : AbstractPatch
{
    private static ISptLogger<PutToolsBackRegistrationPatch> Logger;
    private static ProfileDataHelper ProfileDataHelper;

    public PutToolsBackRegistrationPatch(ISptLogger<PutToolsBackRegistrationPatch> logger, ProfileDataHelper profileDataHelper)
    {
        Logger = logger;
        ProfileDataHelper = profileDataHelper;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(
            typeof(HideoutHelper),
            nameof(HideoutHelper.RegisterProduction),
            [typeof(PmcData), typeof(HideoutSingleProductionStartRequestData), typeof(MongoId)]);
    }

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, HideoutSingleProductionStartRequestData productionRequest)
    {
        if (productionRequest.Tools is not { Count: > 0 } requestedTools ||
            pmcData.Hideout?.Production?.TryGetValue(productionRequest.RecipeId, out var production) != true ||
            production.SptRequiredTools is not { Count: > 0 } storedTools)
        {
            return;
        }

        try
        {
            var profileData = ProfileDataHelper.GetProfileData(pmcData.Id.Value);
            bool dirty = false;
            int storedIndex = 0;

            foreach (var requested in requestedTools)
            {
                var original = pmcData.Inventory.Items.Find(item => item.Id == requested.Id);
                if (original == null)
                {
                    continue;
                }

                if (storedIndex >= storedTools.Count)
                {
                    break;
                }

                var stored = storedTools[storedIndex++];
                if (original.ParentId == pmcData.Inventory.Stash && original.SlotId == "hideout")
                {
                    continue;
                }

                profileData.OriginalToolLocations[stored.Id] = new Location
                {
                    ParentId = original.ParentId,
                    SlotId = original.SlotId,
                    Position = original.GetParsedLocation() is ItemLocation position ? position with { } : null
                };

                dirty = true;
            }

            if (dirty)
            {
                ProfileDataHelper.SaveProfileData(pmcData.Id.Value);
            }
        }
        catch (Exception e)
        {
            Logger.Error("UIFixes: Failed to save tool origin", e);
        }
    }
}
