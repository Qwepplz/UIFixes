using System;
using System.CodeDom;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EFT;
using EFT.UI;
using EFT.UI.Ragfair;
using EFT.UI.Utilities.LightScroller;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.UI;

namespace UIFixes;

public static class FleaPrevSearchPatches
{
    private class HistoryEntry
    {
        public FilterRule FilterRule;
        public float ScrollPosition = 0f;
    }

    private static readonly Stack<HistoryEntry> History = new();

    private static string DelayedHandbookId = string.Empty;
    private static float PossibleScrollPosition = -1f;

    public static void Enable()
    {
        new RagfairScreenShowPatch().Enable();
        new OfferViewListCategoryPickedPatch().Enable();
        new OfferViewListDoneLoadingPatch().Enable();
        new ChangedViewListTypePatch().Enable();

        Settings.EnableFleaHistory.Subscribe(enabled =>
        {
            if (!enabled && PreviousFilterButton.Instance != null)
            {
                UnityEngine.Object.Destroy(PreviousFilterButton.Instance.gameObject);
                PreviousFilterButton.Instance = null;
                History.Clear();
            }
        });
    }

    public class PreviousFilterButton(System.IntPtr pointer) : MonoBehaviour(pointer)
    {
        private RagFair _ragfair;
        private RagfairScreen _ragfairScreen;
        private DefaultUIButton _button;
        private LayoutElement _layoutElement;

        private bool _goingBack = false;
        private Il2CppSystem.Action<RagFair.ESetFilterSource, bool, bool> _onFilterRuleChanged;

        public static PreviousFilterButton Instance;

        public void Awake()
        {
            Instance = this;
            _button = GetComponent<DefaultUIButton>();
            _layoutElement = GetComponent<LayoutElement>();

            _button.OnClick.RemoveAllListeners();
            _button.OnClick.AddListener(OnClick);
        }

        public void Show(RagfairScreen ragfairScreen, RagFair ragfair)
        {
            Close();

            _ragfair = ragfair;
            _ragfairScreen = ragfairScreen;

            _button.SetRawText("< " + "back".Localized(), 20);

            _layoutElement.minWidth = -1;
            _layoutElement.preferredWidth = -1;

            // Prime the first filter
            if (!History.Any())
            {
                History.Push(new HistoryEntry() { FilterRule = ragfair.GetPreferredRule(EViewListType.AllOffers) }); // Player's saved default rule
            }

            // Load what they're searching now, which may or may not be the same as the default
            OnFilterRuleChanged();

            _onFilterRuleChanged ??= (Il2CppSystem.Action<RagFair.ESetFilterSource, bool, bool>)new Action<RagFair.ESetFilterSource, bool, bool>(OnFilterRuleChanged);
            ragfair.add_OnFilterRuleChanged(_onFilterRuleChanged);

            _button.Interactable = History.Count >= 2;

            gameObject.SetActive(ragfair.FilterRule.ViewListType == EViewListType.AllOffers);
        }

        public void Close()
        {
            if (_ragfair != null && _onFilterRuleChanged != null)
            {
                _ragfair.remove_OnFilterRuleChanged(_onFilterRuleChanged);
            }

            DelayedHandbookId = string.Empty;
            _ragfair = null;
            _ragfairScreen = null;
        }

        public void OnDestroy()
        {
            Close();
        }

        public void OnOffersLoaded(OfferViewList offerViewList)
        {
            if (_ragfair == null || _ragfairScreen == null)
            {
                return;
            }

            if (!String.IsNullOrEmpty(DelayedHandbookId))
            {
                // Super important to clear DelayedHandbookId *before* calling HandbookNodeIdChangedHandler, or infinite loops can occur!
                string newHandbookId = DelayedHandbookId;
                DelayedHandbookId = string.Empty;

                _goingBack = true;
                try
                {
                    offerViewList.HandbookNodeIdChangedHandler(newHandbookId, false);
                }
                finally
                {
                    _goingBack = false;
                }

                return;
            }

            // Restore scroll position now that offers are loaded
            if (History.Any())
            {
                offerViewList._scroller.SetScrollPosition(History.Peek().ScrollPosition);
            }
        }

        private void OnClick()
        {
            if (History.Count < 2 || _ragfair == null || _ragfairScreen == null)
            {
                _button.Interactable = false;
                return;
            }

            History.Pop(); // remove current
            _button.Interactable = History.Count >= 2;

            HistoryEntry previousEntry = History.Peek();

            // Manually update parts of the UI because BSG sucks
            UpdateColumnHeaders(_ragfairScreen.R().OfferViewList._filtersPanel, previousEntry.FilterRule.SortType, previousEntry.FilterRule.SortDirection);

            _goingBack = true;
            try
            {
                ApplyFullFilter(previousEntry.FilterRule);
            }
            finally
            {
                _goingBack = false;
            }
        }

        private void OnFilterRuleChanged(RagFair.ESetFilterSource source = 0, bool clear = false, bool updateCategories = false)
        {
            if (_ragfair == null || _ragfairScreen == null || _goingBack || !string.IsNullOrEmpty(DelayedHandbookId) || _ragfair.FilterRule.ViewListType != EViewListType.AllOffers)
            {
                return;
            }

            HistoryEntry current = History.Any() ? History.Peek() : null;
            if (current != null && current.FilterRule.IsSimilarTo(_ragfair.FilterRule))
            {
                // Minor filter change, just update the current one
                current.FilterRule = _ragfair.FilterRule;
                return;
            }

            // Save the current scroll position before pushing the new entry
            if (current != null)
            {
                if (PossibleScrollPosition >= 0f)
                {
                    current.ScrollPosition = PossibleScrollPosition;
                }
                else
                {
                    LightScroller scroller = _ragfairScreen.R().OfferViewList._scroller;
                    current.ScrollPosition = scroller.NormalizedScrollPosition;
                }
            }

            History.Push(new HistoryEntry() { FilterRule = _ragfair.FilterRule });

            if (History.Count >= 2)
            {
                _button.Interactable = true;
            }

            // Basic sanity to keep this from growing out of control
            if (History.Count > 50)
            {
                var tempStack = new Stack<HistoryEntry>();
                for (int i = History.Count / 2; i >= 0; i--)
                {
                    tempStack.Push(History.Pop());
                }

                History.Clear();

                while (tempStack.Any())
                {
                    History.Push(tempStack.Pop());
                }
            }
        }

        // Copied from RagFair.AddSearchesInRule, but actually all of the properties
        private void ApplyFullFilter(FilterRule filterRule)
        {
            // Order impacts the order the filters show in the UI
            var searches = new List<RagfairSearch>();

            // This part was tricky to figure out. Adding OR removing any of these ID filters will clear the others, so you can only do one of them.
            // When going to a state with no id filter, you MUST remove something (or all to be safe)
            if (!filterRule.FilterSearchId.IsNullOrEmpty())
            {
                searches.Add(new(EFilterType.FilterSearch, filterRule.FilterSearchId, true));
            }
            else if (!filterRule.NeededSearchId.IsNullOrEmpty())
            {
                searches.Add(new(EFilterType.NeededSearch, filterRule.NeededSearchId, true));
            }
            else if (!filterRule.LinkedSearchId.IsNullOrEmpty())
            {
                searches.Add(new(EFilterType.LinkedSearch, filterRule.LinkedSearchId, true));
            }
            else
            {
                searches.Add(new(EFilterType.FilterSearch, String.Empty, false));
                searches.Add(new(EFilterType.NeededSearch, String.Empty, false));
                searches.Add(new(EFilterType.LinkedSearch, String.Empty, false));
            }

            searches.Add(new(EFilterType.Currency, filterRule.CurrencyType, filterRule.CurrencyType != 0));
            searches.Add(new(EFilterType.PriceFrom, filterRule.PriceFrom, filterRule.PriceFrom != 0));
            searches.Add(new(EFilterType.PriceTo, filterRule.PriceTo, filterRule.PriceTo != 0));
            searches.Add(new(EFilterType.QuantityFrom, filterRule.QuantityFrom, filterRule.QuantityFrom != 0));
            searches.Add(new(EFilterType.QuantityTo, filterRule.QuantityTo, filterRule.QuantityTo != 0));
            searches.Add(new(EFilterType.ConditionFrom, filterRule.ConditionFrom, filterRule.ConditionFrom != 0));
            searches.Add(new(EFilterType.ConditionTo, filterRule.ConditionTo, filterRule.ConditionTo != 100));
            searches.Add(new(EFilterType.OneHourExpiration, filterRule.OneHourExpiration ? 1 : 0, filterRule.OneHourExpiration));
            searches.Add(new(EFilterType.RemoveBartering, filterRule.RemoveBartering ? 1 : 0, filterRule.RemoveBartering));
            searches.Add(new(EFilterType.OfferOwnerType, filterRule.OfferOwnerType, filterRule.OfferOwnerType != 0));
            searches.Add(new(EFilterType.OnlyFunctional, filterRule.OnlyFunctional ? 1 : 0, filterRule.OnlyFunctional));

            _ragfair.SetSearches(filterRule.ViewListType, searches.ToArray(), false, out FilterRule newRule);

            // These properties don't consistute a new search, so much as a different view of the same search
            newRule.Page = filterRule.Page;
            newRule.SortType = filterRule.SortType;
            newRule.SortDirection = filterRule.SortDirection;

            // Can't set handbookId yet - it limits the result set and that in turn limits what categories even display.
            // Clear any previous handbookId first so returning to an empty (root) handbookId resets properly.
            newRule.HandbookId = string.Empty;
            DelayedHandbookId = filterRule.HandbookId ?? string.Empty;

            _ragfair.SetFilterRule(newRule, true, true);
        }

        private static void UpdateColumnHeaders(FiltersPanel filtersPanel, ESortType sortType, bool sortDirection)
        {
            RagfairFilterButton button = sortType switch
            {
                ESortType.Barter => filtersPanel._barterButton,
                ESortType.Rating => filtersPanel._ratingButton,
                ESortType.OfferItem => filtersPanel._offerItemButton,
                ESortType.ExpirationDate => filtersPanel._expirationButton,
                _ => filtersPanel._priceButton
            };
            filtersPanel.Ascending = sortDirection;
            filtersPanel.UpdateVisualStateButtons(button);
        }
    }

    public class RagfairScreenShowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(RagfairScreen), nameof(RagfairScreen.Show));
        }

        [PatchPrefix]
        public static void Prefix(RagfairScreen __instance, ref PreviousFilterButton __state)
        {
            // Create previous button
            if (!Settings.EnableFleaHistory.Value)
            {
                return;
            }

            __state = __instance._addOfferButton.transform.parent.Find("PreviousFilterButton")?.GetComponent<PreviousFilterButton>();
            if (__state == null)
            {
                var clone = UnityEngine.Object.Instantiate(__instance._addOfferButton, __instance._addOfferButton.transform.parent, false);
                clone.name = "PreviousFilterButton";
                clone.transform.SetAsFirstSibling();

                DeactivateClonedChild(__instance._addOfferButton.transform, clone.transform, __instance._playerLevelLabel?.transform);
                DeactivateClonedChild(__instance._addOfferButton.transform, clone.transform, __instance._offerButtonLockIcon?.transform);

                __state = clone.GetOrAddComponent<PreviousFilterButton>();
            }
        }

        private static void DeactivateClonedChild(Transform sourceRoot, Transform cloneRoot, Transform sourceChild)
        {
            if (sourceChild == null || sourceChild == sourceRoot || !sourceChild.IsChildOf(sourceRoot))
            {
                return;
            }

            var siblingPath = new Stack<int>();
            for (var current = sourceChild; current != null && current != sourceRoot; current = current.parent)
            {
                siblingPath.Push(current.GetSiblingIndex());
            }

            var target = cloneRoot;
            while (siblingPath.Count > 0 && target != null)
            {
                int index = siblingPath.Pop();
                if (index < 0 || index >= target.childCount)
                {
                    return;
                }

                target = target.GetChild(index);
            }

            target?.gameObject.SetActive(false);
        }

        [PatchPostfix]
        public static void Postfix(RagfairScreen __instance, IEftSession session, PreviousFilterButton __state)
        {
            // Delete the upper right display options, since they aren't even implemented
            var tabs = __instance.transform.Find("TopRightPanel/Tabs");
            tabs?.gameObject.SetActive(false);

            if (!Settings.EnableFleaHistory.Value)
            {
                return;
            }

            __state.Show(__instance, session.RagFair);
            __instance.R().UI.AddDisposable((Il2CppSystem.Action)new Action(__state.Close));

            // Resize the Add Offer button to use less extra space
            var addOfferLayout = __instance._addOfferButton.GetComponent<LayoutElement>();
            addOfferLayout.minWidth = -1;
            addOfferLayout.preferredWidth = -1;

            // Recenter the add offer text
            var addOfferLabel = __instance._addOfferButton.transform.Find("SizeLabel");
            addOfferLabel.localPosition = new Vector3(0f, 0f, 0f);

            // Tighten up the spacing
            var layoutGroup = PreviousFilterButton.Instance.transform.parent.GetComponent<HorizontalLayoutGroup>();
            layoutGroup.spacing = 5f;
        }
    }

    public class ChangedViewListTypePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(RagfairScreen), nameof(RagfairScreen.SelectTab));
        }

        [PatchPostfix]
        public static void Postfix(EViewListType type)
        {
            if (type != EViewListType.AllOffers)
            {
                DelayedHandbookId = string.Empty;
            }

            if (PreviousFilterButton.Instance != null)
            {
                PreviousFilterButton.Instance.gameObject.SetActive(type == EViewListType.AllOffers);
            }
        }
    }

    public class OfferViewListCategoryPickedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(OfferViewList), nameof(OfferViewList.HandbookNodeIdChangedHandler));
        }

        // The first thing this method does is set scrollposition to 0, so grab it first
        [PatchPrefix]
        public static void Prefix(OfferViewList __instance)
        {
            PossibleScrollPosition = __instance._scroller.NormalizedScrollPosition;
        }

        [PatchPostfix]
        public static void Postfix()
        {
            PossibleScrollPosition = -1f;
        }
    }

    public class OfferViewListDoneLoadingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(OfferViewList), nameof(OfferViewList.GetOffers), [typeof(bool), typeof(Il2CppSystem.Action)]);
        }

        [PatchPostfix]
        public static async void Postfix(OfferViewList __instance, Il2CppSystem.Threading.Tasks.Task __result)
        {
            await __result.AsManaged();

            if (__instance._viewListType != EViewListType.AllOffers)
            {
                return;
            }

            if (PreviousFilterButton.Instance != null)
            {
                PreviousFilterButton.Instance.OnOffersLoaded(__instance);
            }

            if (Settings.AutoExpandCategories.Value)
            {
                __instance._browseCategoriesPanel.AutoExpandCategories();
            }
        }
    }

    // Commented out properties just affect the view, so consider the two filters to be a single history entry
    public static bool IsSimilarTo(this FilterRule one, FilterRule two)
    {
        return one.ViewListType == two.ViewListType &&
            // one.Page == two.Page &&
            // one.SortType == two.SortType &&
            // one.SortDirection == two.SortDirection &&
            SameId(one.HandbookId, two.HandbookId) &&
            one.CurrencyType == two.CurrencyType &&
            one.PriceFrom == two.PriceFrom &&
            one.PriceTo == two.PriceTo &&
            one.QuantityFrom == two.QuantityFrom &&
            one.QuantityTo == two.QuantityTo &&
            one.ConditionFrom == two.ConditionFrom &&
            one.ConditionTo == two.ConditionTo &&
            one.OneHourExpiration == two.OneHourExpiration &&
            one.RemoveBartering == two.RemoveBartering &&
            one.OfferOwnerType == two.OfferOwnerType &&
            one.OnlyFunctional == two.OnlyFunctional &&
            SameId(one.FilterSearchId, two.FilterSearchId) &&
            SameId(one.LinkedSearchId, two.LinkedSearchId) &&
            SameId(one.NeededSearchId, two.NeededSearchId);
    }

    private static bool SameId(string a, string b) =>
        string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.Ordinal);
}