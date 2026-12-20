using System;
using System.Reflection;
using System.Text.RegularExpressions;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;

namespace UIFixes;

public static partial class InspectWindowStatsPatches
{
    public static string RemoveTrailingZeros(string input)
    {
        return Regex.Replace(input, @"(?<integer>\d)((?<significantDecimals>\.[0-9]*[1-9])0*\b)?(\.0+\b)?", "${integer}${significantDecimals}");
    }

    internal static void EnableFormatting()
    {
        new FormatCompactValuesPatch().Enable();
        new FormatFullValuesPatch().Enable();
    }

    public class FormatCompactValuesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(CompactCharacteristicPanel), nameof(CompactCharacteristicPanel.SetValues), Type.EmptyTypes);

        [PatchPostfix]
        public static void Postfix(CompactCharacteristicPanel __instance)
        {
            try
            {
                FormatText(__instance, __instance.ValueText);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception);
            }
        }
    }

    public class FormatFullValuesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(CharacteristicPanel), nameof(CharacteristicPanel.SetValues), Type.EmptyTypes);

        [PatchPostfix]
        public static void Postfix(CharacteristicPanel __instance)
        {
            try
            {
                FormatText(__instance, __instance.ValueText, true);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception);
            }
        }
    }

    private static void FormatText(CompactCharacteristicPanel panel, TextMeshProUGUI textMesh, bool fullBar = false)
    {
        // Comparisons are shown as <value>(<changed>)
        // <value> is from each attribute type's StringValue() function, so is formatted *mostly* ok
        // <changed> is just naively formatted with ToString("F2"), so I have to figure out what it is and fix that
        // This method is a gnarly pile of regex and replacements, blame BSG
        if (!Settings.StyleItemPanel.Value)
        {
            return;
        }

        // These come from CompactCharacteristicPanel._increasingColor and _decreasingColor, which are hardcoded. Hardcoding here too because 
        // CharacteristicPanel doesn't define and you get clear
        const string increasingColorHex = "#5EC1FF";
        const string decreasingColorHex = "#C40000";

        string text = textMesh.text;
        ItemAttribute attribute = panel.ItemAttribute;
        if (attribute?.Id == null)
        {
            return;
        }

        attribute.Id.TryUnbox(out EItemAttributeId attributeId);
        bool percentAlreadyScaled = attributeId is EItemAttributeId.ChangeMovementSpeed
            or EItemAttributeId.ChangeTurningSpeed or EItemAttributeId.Ergonomics;
        var compareAttribute = panel.CompareItemAttribute;
        float? exactDelta = fullBar && attribute.Base != null && compareAttribute?.Base != null
            ? compareAttribute.Base.Invoke() - attribute.Base.Invoke()
            : null;

        // Holy shit did they mess up MOA. Half of the calculation is done in the StringValue() method, so calculating delta from Base() loses all that
        // Plus, they round the difference to the nearest integer (!?)
        // Completely redo it
        if (attributeId == EItemAttributeId.CenterOfImpact)
        {
            if (compareAttribute != null)
            {
                string currentStringValue = attribute.StringValue.Invoke();
                var moaMatch = Regex.Match(currentStringValue, @"^(\S+)");
                if (float.TryParse(moaMatch.Groups[1].Value, out float moa))
                {
                    string compareStringValue = compareAttribute.StringValue.Invoke();
                    moaMatch = Regex.Match(compareStringValue, @"^(\S+)");
                    if (float.TryParse(moaMatch.Groups[1].Value, out float compareMoa))
                    {
                        float delta = compareMoa - moa;
                        string final = currentStringValue;
                        if (Math.Abs(delta) > 0)
                        {
                            string sign = delta > 0 ? "+" : "";
                            string color = (attribute.LessIsGood && delta < 0) || (!attribute.LessIsGood && delta > 0) ? increasingColorHex : decreasingColorHex;
                            final += " <color=" + color + ">(" + sign + delta.ToString("0.0#") + ")</color>";
                        }

                        textMesh.text = final;
                        return;
                    }
                }
            }
        }

        // Some percents are formatted with ToString("P1"), which puts a space before the %. These are percents from 0-1, so the <changed> value need to be converted
        var match = Regex.Match(text, @" %\(([+-].*)\)");
        if (match.Success)
        {
            // If this fails to parse, I don't know what it is, leave it be
            if (float.TryParse(match.Groups[1].Value, out float value))
            {
                value = exactDelta ?? value;
                string sign = value > 0 ? "+" : "";
                string color = (attribute.LessIsGood && value < 0) || (!attribute.LessIsGood && value > 0) ? increasingColorHex : decreasingColorHex;

                // Except some that have a space weren't actually formatted with P1 and are 0-100 with a manually added " %"
                text = percentAlreadyScaled
                    ? Regex.Replace(text, @"%\([+-].*\)", "%<color=" + color + ">(" + sign + value + "%)</color>")
                    : Regex.Replace(text, @"%\([+-].*\)", "%<color=" + color + ">(" + sign + value.ToString("P1") + ")</color>");
            }
        }
        else
        {
            // Others are rendered as num + "%", so there's no space before the %. These are percents but are from 0-100, not 0-1.
            match = Regex.Match(text, @"(\S)%\(([+-].*)\)");
            if (match.Success)
            {
                // If this fails to parse, I don't know what it is, leave it be
                if (float.TryParse(match.Groups[2].Value, out float value))
                {
                    value = exactDelta ?? value;
                    string sign = value > 0 ? "+" : "";
                    string color = (attribute.LessIsGood && value < 0) || (!attribute.LessIsGood && value > 0) ? increasingColorHex : decreasingColorHex;
                    text = Regex.Replace(text, @"(\S)%\(([+-].*)\)", match.Groups[1].Value + "%<color=" + color + ">(" + sign + value + "%)</color>");
                }
            }
            else
            {
                // Finally the ones that aren't percents
                match = Regex.Match(text, @"\(([+-].*)\)");
                if (match.Success)
                {
                    // If this fails to parse, I don't know what it is, leave it be
                    if (float.TryParse(match.Groups[1].Value, out float value))
                    {
                        value = exactDelta ?? value;
                        string sign = value > 0 ? "+" : "";
                        string color = (attribute.LessIsGood && value < 0) || (!attribute.LessIsGood && value > 0) ? increasingColorHex : decreasingColorHex;
                        if (fullBar && Math.Abs(value) >= 1)
                        {
                            value = Mathf.RoundToInt(value);
                        }
                        text = Regex.Replace(text, @"\(([+-].*)\)", "<color=" + color + ">(" + sign + value.ToString("0.0#") + ")</color>");
                    }
                }
                else if (exactDelta is float delta && Math.Abs(delta) >= 0.005f)
                {
                    string sign = delta > 0 ? "+" : "";
                    string color = attribute.LessIsGood == (delta < 0) ? increasingColorHex : decreasingColorHex;
                    bool isPercent = text.EndsWith("%", StringComparison.Ordinal);
                    bool percentUsesFraction = isPercent && text.EndsWith(" %", StringComparison.Ordinal) && !percentAlreadyScaled;
                    if (!isPercent && Math.Abs(delta) >= 1)
                    {
                        delta = Mathf.RoundToInt(delta);
                    }

                    var difference = percentUsesFraction ? delta.ToString("P1") : delta.ToString("0.0#") + (isPercent ? "%" : "");
                    text += "<color=" + color + ">(" + sign + difference + ")</color>";
                }
            }
        }

        // Remove trailing 0s
        text = RemoveTrailingZeros(text);

        // Fix spacing
        text = text.Replace(" %", "%");
        text = text.Replace("(", " (");

        textMesh.text = text;
    }

}
