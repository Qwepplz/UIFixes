using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Insurance;

namespace UIFixes;

public sealed class InsuranceInteractions(IEnumerable<Item> items, ItemUiContext uiContext, int playerRubles)
{
    public ContextInteractions<EItemInfoButton> Menu { get; } = DynamicContextInteractions.Create(uiContext);

    private readonly InsuranceCompany _insurance = uiContext.Session.InsuranceCompany;
    private readonly List<Item> _items = [.. items];
    private Il2CppSystem.Collections.Generic.List<InsuredItem> _insurableItems;
    private readonly Dictionary<string, int> _prices = [];

    public InsuranceInteractions(Item item, ItemUiContext uiContext, int playerRubles) : this([item], uiContext, playerRubles) { }

    public void LoadAsync(Action callback)
    {
        _insurableItems = new();
        foreach (var item in _insurance.GetUninsuredItems(_items))
        {
            _insurableItems.Add(item);
        }

        _insurance.GetInsurePriceAsync(_insurableItems,
            (Il2CppSystem.Action<Il2CppReferenceArray<InsuredItem>>)new Action<Il2CppReferenceArray<InsuredItem>>(_ =>
        {
            foreach (var insurer in _insurance.Insurers)
            {
                int price = _insurableItems.Select(i => _insurance.InsureSummary[insurer.Id][i]).Where(s => s.Loaded).Sum(s => s.Amount);
                _prices[insurer.Id] = price;

                string priceColor = price > playerRubles ? "#FF0000" : "#ADB8BC";

                string text = string.Format("<b><color=#C6C4B2>{0}</color> <color={1}>({2} ₽)</color></b>", insurer.LocalizedName, priceColor, price);

                Menu.AddDynamicInteraction(MakeInteractionId(insurer.Id), text,
                    (Il2CppSystem.Action)new Action(() => Insure(insurer.Id)), null, null, null);
            }

            if (!_insurance.Insurers.Any())
            {
                Menu.AddDynamicInteraction("UIFixesNoInsurers", "None", null, null, null, "No insurers?");
            }

            callback();
        }));
    }

    private void Insure(string insurerId)
    {
        _insurance.SelectedInsurerId = insurerId;
        _insurance.InsureItems(_insurableItems, (Callback)new Action<IResult>(_ => { }));
    }

    public IResult GetButtonInteraction(string interactionId)
    {
        string traderId = interactionId.Split(':')[1];
        if (_prices[traderId] > playerRubles)
        {
            return new FailedResult("ragfair/Not enough money", 0);
        }

        return SuccessfulResult.New;
    }

    private static string MakeInteractionId(string traderId)
    {
        return "UIFixesInsurerId:" + traderId;
    }

    public static bool IsInsuranceInteractionId(string id)
    {
        return id.StartsWith("UIFixesInsurerId:");
    }
}

public static class InsuranceExtensions
{
    public static IEnumerable<InsuredItem> GetUninsuredItems(this InsuranceCompany insurance, IEnumerable<Item> items)
    {
        var visited = new HashSet<InsuredItem>();
        var pending = new Stack<InsuredItem>(items.Select(InsuredItem.FindOrCreate));
        while (pending.TryPop(out var item))
        {
            if (!visited.Add(item))
            {
                continue;
            }

            if (insurance.ItemTypeAvailableForInsurance(item) && !insurance.InsuredItems.Contains(item))
            {
                yield return item;
            }

            foreach (var child in insurance.GetItemChildren(item))
            {
                pending.Push(child);
            }
        }
    }

    public static bool IsInsuranceInteraction(this DynamicContextInteraction interaction)
    {
        return interaction.Id.StartsWith("UIFixesInsurerId:");
    }
}