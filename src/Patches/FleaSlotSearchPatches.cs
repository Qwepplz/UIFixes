using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Comfort.Common;
using EFT;
using EFT.HandBook;
using EFT.UI.Ragfair;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Newtonsoft.Json.Linq;
using SPTushonka.Reflection.Patching;
using BuildItems = Il2CppSystem.Collections.Generic.Dictionary<string, int>;
using OffersTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.Result<EFT.UI.Ragfair.OffersList>>;

namespace UIFixes;

public static class FleaSlotSearchPatches
{
    public static void Enable()
    {
        new HandbookWorkaroundPatch().Enable();
        new LinkedSlotSearchPatch().Enable();
        new MyOffersPatch().Enable();
        EmptySlotMenuTrigger.EnablePatches();
    }

    public class HandbookWorkaroundPatch : ModulePatch
    {
        public record HandbookState(string TemplateId, HandbookNode Node, string PreviousId, bool Added);

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(RagFair), nameof(RagFair.SetSearches),
                [typeof(EViewListType), typeof(Il2CppReferenceArray<RagfairSearch>), typeof(bool), typeof(FilterRule).MakeByRefType()]);
        }

        [PatchPrefix]
        public static void Prefix(RagFair __instance, Il2CppReferenceArray<RagfairSearch> searches, out HandbookState __state)
        {
            __state = null;
            if (!Settings.EnableSlotSearch.Value)
            {
                return;
            }

            for (int index = 0; index < searches.Length; index++)
            {
                var search = searches[index];
                if (search.Type != EFilterType.LinkedSearch || search.StringValue?.IndexOf(':') is not > 0)
                {
                    continue;
                }

                var slotId = search.StringValue;
                var templateId = slotId[..slotId.IndexOf(':')];
                var node = __instance._handbook[templateId];
                if (node == null)
                {
                    node = new HandbookNode { Data = new HandbookData { Id = slotId }, IsDummy = true };
                    __instance._handbook.StructuredItems.AddVirtual(templateId, node);
                    __state = new HandbookState(templateId, node, null, true);
                }
                else
                {
                    __state = new HandbookState(templateId, node, node.Data.Id, false);
                    node.Data.Id = slotId;
                }

                searches[index] = new RagfairSearch(EFilterType.LinkedSearch, templateId, search.Add);
                return;
            }
        }

        [PatchFinalizer]
        public static void Finalizer(RagFair __instance, HandbookState __state)
        {
            if (__state == null)
            {
                return;
            }

            if (__state.Added)
            {
                __instance._handbook.StructuredItems.RemoveVirtual(__state.TemplateId);
            }
            else
            {
                __state.Node.Data.Id = __state.PreviousId;
            }
        }
    }

    public class LinkedSlotSearchPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(EftClientBackendSession), nameof(EftClientBackendSession.GetOffers),
                [typeof(int), typeof(int), typeof(int), typeof(bool), typeof(int), typeof(int), typeof(int),
                    typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool), typeof(int),
                    typeof(bool), typeof(string), typeof(string), typeof(string), typeof(BuildItems), typeof(int), typeof(bool)]);
        }

        [PatchPrefix]
        public static bool Prefix(EftClientBackendSession __instance, ref OffersTask __result, int page, int limit,
            int sortType, bool direction, int currency, int priceFrom, int priceTo, int quantityFrom, int quantityTo,
            int conditionFrom, int conditionTo, bool oneHourExpiration, bool removeBartering, int offerOwnerType,
            bool onlyFunctional, string handbookId, string linkedSearchId, string neededSearchId, BuildItems buildItems,
            int buildCount, bool updateOfferCount)
        {
            if (!Settings.EnableSlotSearch.Value || linkedSearchId?.IndexOf(':') is not > 0)
            {
                return true;
            }

            var parameters = new
            {
                page,
                limit,
                sortType,
                sortDirection = direction ? 1 : 0,
                currency,
                priceFrom,
                priceTo,
                quantityFrom,
                quantityTo,
                conditionFrom,
                conditionTo,
                oneHourExpiration,
                removeBartering,
                offerOwnerType,
                onlyFunctional,
                updateOfferCount,
                handbookId,
                linkedSearchId,
                neededSearchId,
                buildItems = buildItems?.ToDictionary(item => item.Key, item => item.Value),
                buildCount,
                tm = 18,
                reload = 11
            };

            __result = __instance.SendLegacy<OffersList>(new SendRequest
            {
                Url = __instance._backendUrls.RagFair + "/uifixes/ragfair/find",
                ParseInBackground = true,
                Params = JObject.Parse(JsonSerializer.Serialize(parameters)),
                Retries = new Il2CppSystem.Nullable<byte>(1)
            });
            return false;
        }
    }

    public class MyOffersPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(RagFair), nameof(RagFair.FilterMyOffers), Type.EmptyTypes);
        }

        [PatchPrefix]
        public static bool Prefix(RagFair __instance)
        {
            return __instance.FilterRule.ViewListType == EViewListType.MyOffers;
        }
    }
}
