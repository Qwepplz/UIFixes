using System;
using System.Reflection;
using System.Text.RegularExpressions;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;

namespace UIFixes;

public static partial class InspectWindowStatsPatches
{
    // These come from CompactCharacteristicPanel._increasingColor and _decreasingColor, which are hardcoded. Hardcoding here too because
    // CharacteristicPanel doesn't define and you get clear
    private const string IncreasingColorHex = "#5EC1FF";
    private const string DecreasingColorHex = "#C40000";
    private const float ValueZeroThreshold = 0.005f;
    private const float FractionPercentZeroThreshold = 0.0005f;
    private const float ExactDeltaAgreementTolerance = 0.501f;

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
                // CharacteristicPanel.SetValues() calls base.SetValues() first, then appends its own RangedItemAttribute delta.
                // Skip full bars here so FormatFullValuesPatch formats the final text once.
                if (__instance.TryCast<CharacteristicPanel>() != null)
                {
                    return;
                }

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
        // <changed> is just naively formatted with ToString("F2") or RoundToInt, so I have to figure out what it is and fix that
        // This method is a gnarly pile of regex and replacements, blame BSG
        if (!Settings.StyleItemPanel.Value || textMesh == null || !panel.Examined)
        {
            return;
        }

        ItemAttribute attribute = panel.ItemAttribute;
        if (attribute?.Id == null)
        {
            return;
        }

        attribute.Id.TryUnbox(out EItemAttributeId attributeId);
        bool percentAlreadyScaled = attributeId is EItemAttributeId.ChangeMovementSpeed
            or EItemAttributeId.ChangeTurningSpeed or EItemAttributeId.Ergonomics;
        var compareAttribute = panel.CompareItemAttribute;
        bool isComparing = compareAttribute != null && compareAttribute.Pointer != attribute.Pointer;

        // Holy shit did they mess up MOA. Half of the calculation is done in the StringValue() method, so calculating delta from Base() loses all that
        // Plus, they round the difference to the nearest integer (!?)
        // Completely redo it
        if (attributeId == EItemAttributeId.CenterOfImpact && isComparing)
        {
            string formattedMoa = FormatCenterOfImpact(
                attribute.StringValue?.Invoke(),
                compareAttribute.StringValue?.Invoke(),
                attribute.LessIsGood);
            if (formattedMoa != null)
            {
                textMesh.text = formattedMoa;
                return;
            }
        }

        float? exactDelta = fullBar && isComparing
            ? TryCalculateExactDelta(attribute, compareAttribute)
            : null;

        textMesh.text = FormatValueText(textMesh.text, percentAlreadyScaled, attribute.LessIsGood, fullBar, exactDelta);
    }

    private static float? TryCalculateExactDelta(ItemAttribute attribute, ItemAttribute compareAttribute)
    {
        float? currentValue = TryGetEffectiveValue(attribute);
        float? compareValue = TryGetEffectiveValue(compareAttribute);
        if (currentValue is not float current || compareValue is not float compare)
        {
            return null;
        }

        float delta = compare - current;
        return float.IsNaN(delta) || float.IsInfinity(delta) ? null : delta;
    }

    private static float? TryGetEffectiveValue(ItemAttribute attribute)
    {
        if (attribute?.Base == null)
        {
            return null;
        }

        float baseValue = attribute.Base.Invoke();
        var ranged = attribute.TryCast<RangedItemAttribute>();
        float deltaMultiplier = ranged?.Delta != null ? ranged.Delta.Invoke() : 0f;
        return CalculateEffectiveValue(baseValue, deltaMultiplier);
    }

    internal static float? CalculateEffectiveValue(float baseValue, float deltaMultiplier)
    {
        float total = baseValue + (baseValue * deltaMultiplier);
        return float.IsNaN(total) || float.IsInfinity(total) ? null : total;
    }

    internal static string FormatCenterOfImpact(string currentStringValue, string compareStringValue, bool lessIsGood)
    {
        if (string.IsNullOrEmpty(currentStringValue) || string.IsNullOrEmpty(compareStringValue))
        {
            return null;
        }

        var currentMatch = Regex.Match(currentStringValue, @"^(\S+)");
        var compareMatch = Regex.Match(compareStringValue, @"^(\S+)");
        if (!float.TryParse(currentMatch.Groups[1].Value, out float moa) ||
            !float.TryParse(compareMatch.Groups[1].Value, out float compareMoa))
        {
            return null;
        }

        float delta = compareMoa - moa;
        if (Math.Abs(delta) < ValueZeroThreshold)
        {
            return currentStringValue;
        }

        string sign = delta > 0 ? "+" : "";
        string color = GetDeltaColor(delta, lessIsGood);
        return currentStringValue + " <color=" + color + ">(" + sign + delta.ToString("0.0#") + ")</color>";
    }

    internal static string FormatValueText(string text, bool percentAlreadyScaled, bool lessIsGood, bool fullBar, float? exactDelta)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        // Some percents are formatted with ToString("P1"), which puts a space before the %. These are percents from 0-1, so the <changed> value needs to be converted
        var match = Regex.Match(text, @" %\(([+-][^()]*)\)");
        if (match.Success)
        {
            if (float.TryParse(match.Groups[1].Value, out float parsed))
            {
                float value = ResolveDelta(parsed, exactDelta, fullBar);
                float zeroThreshold = percentAlreadyScaled ? ValueZeroThreshold : FractionPercentZeroThreshold;
                if (Math.Abs(value) < zeroThreshold)
                {
                    text = Regex.Replace(text, @" %\([+-][^()]*\)", " %");
                }
                else
                {
                    string sign = value > 0 ? "+" : "";
                    string color = GetDeltaColor(value, lessIsGood);

                    // Except some that have a space weren't actually formatted with P1 and are 0-100 with a manually added " %"
                    string formatted = percentAlreadyScaled ? value.ToString("0.0#") + "%" : value.ToString("P1");
                    text = Regex.Replace(text, @"%\([+-][^()]*\)", "%<color=" + color + ">(" + sign + formatted + ")</color>");
                }
            }
        }
        else
        {
            // Others are rendered as num + "%", so there's no space before the %. These are percents but are from 0-100, not 0-1.
            match = Regex.Match(text, @"(\S)%\(([+-][^()]*)\)");
            if (match.Success)
            {
                if (float.TryParse(match.Groups[2].Value, out float parsed))
                {
                    float value = ResolveDelta(parsed, exactDelta, fullBar);
                    if (Math.Abs(value) < ValueZeroThreshold)
                    {
                        text = Regex.Replace(text, @"(\S)%\([+-][^()]*\)", match.Groups[1].Value + "%");
                    }
                    else
                    {
                        string sign = value > 0 ? "+" : "";
                        string color = GetDeltaColor(value, lessIsGood);
                        text = Regex.Replace(text, @"(\S)%\([+-][^()]*\)", match.Groups[1].Value + "%<color=" + color + ">(" + sign + value.ToString("0.0#") + "%)</color>");
                    }
                }
            }
            else if (TryFormatNonPercentDelta(text, percentAlreadyScaled, lessIsGood, fullBar, exactDelta, out string updatedText))
            {
                text = updatedText;
            }
        }

        // Remove trailing 0s
        text = RemoveTrailingZeros(text);

        // Fix spacing
        text = text.Replace(" %", "%");
        text = Regex.Replace(text, @"(?<! )\(", " (");

        return text;
    }

    private static bool TryFormatNonPercentDelta(
        string text,
        bool percentAlreadyScaled,
        bool lessIsGood,
        bool fullBar,
        float? exactDelta,
        out string updatedText)
    {
        // Full bars can have one or two trailing deltas: base.SetValues() appends (+baseDiff) and CharacteristicPanel.SetValues()
        // appends (+deltaDiff) or (0) when a small negative delta rounds to 0 without a minus sign.
        if (fullBar)
        {
            var fullMatch = Regex.Match(text, @"(?:\((?<part>[+-][^()]*|0)\))+$");
            if (fullMatch.Success)
            {
                var captures = fullMatch.Groups["part"].Captures;
                bool hasSignedPart = false;
                float parsedSum = 0f;
                bool allParsed = true;
                foreach (Capture capture in captures)
                {
                    if (capture.Value.StartsWith("+", StringComparison.Ordinal) || capture.Value.StartsWith("-", StringComparison.Ordinal))
                    {
                        hasSignedPart = true;
                    }

                    if (!float.TryParse(capture.Value, out float part))
                    {
                        allParsed = false;
                        break;
                    }

                    parsedSum += part;
                }

                // Only interpret an unsigned trailing "(0)" when an active full-bar comparison produced exactDelta.
                if (allParsed && (hasSignedPart || exactDelta.HasValue))
                {
                    float value = ResolveDelta(parsedSum, exactDelta, fullBar: true);
                    string prefix = text[..fullMatch.Index];
                    if (Math.Abs(value) < ValueZeroThreshold)
                    {
                        updatedText = prefix;
                        return true;
                    }

                    if (Math.Abs(value) >= 1f)
                    {
                        value = MathF.Round(value);
                    }

                    string sign = value > 0 ? "+" : "";
                    string color = GetDeltaColor(value, lessIsGood);
                    updatedText = prefix + "<color=" + color + ">(" + sign + value.ToString("0.0#") + ")</color>";
                    return true;
                }
            }

            if (exactDelta is float delta && Math.Abs(delta) >= ValueZeroThreshold && Math.Abs(delta) <= ExactDeltaAgreementTolerance)
            {
                string sign = delta > 0 ? "+" : "";
                string color = GetDeltaColor(delta, lessIsGood);
                bool isPercent = text.EndsWith("%", StringComparison.Ordinal);
                bool percentUsesFraction = isPercent && text.EndsWith(" %", StringComparison.Ordinal) && !percentAlreadyScaled;
                string difference = percentUsesFraction ? delta.ToString("P1") : delta.ToString("0.0#") + (isPercent ? "%" : "");
                updatedText = text + "<color=" + color + ">(" + sign + difference + ")</color>";
                return true;
            }

            updatedText = text;
            return false;
        }

        // Compact panels: single (+...) or (-...) delta
        var compactMatch = Regex.Match(text, @"\(([+-][^()]*)\)");
        if (compactMatch.Success && float.TryParse(compactMatch.Groups[1].Value, out float compactValue))
        {
            if (Math.Abs(compactValue) < ValueZeroThreshold)
            {
                updatedText = Regex.Replace(text, @"\([+-][^()]*\)", "");
                return true;
            }

            string sign = compactValue > 0 ? "+" : "";
            string color = GetDeltaColor(compactValue, lessIsGood);
            updatedText = Regex.Replace(text, @"\([+-][^()]*\)", "<color=" + color + ">(" + sign + compactValue.ToString("0.0#") + ")</color>");
            return true;
        }

        updatedText = text;
        return false;
    }

    private static float ResolveDelta(float parsedSum, float? exactDelta, bool fullBar)
    {
        if (fullBar && exactDelta is float exact && Math.Abs(exact - parsedSum) <= ExactDeltaAgreementTolerance)
        {
            return exact;
        }

        return parsedSum;
    }

    private static string GetDeltaColor(float value, bool lessIsGood)
    {
        return (lessIsGood && value < 0) || (!lessIsGood && value > 0)
            ? IncreasingColorHex
            : DecreasingColorHex;
    }
}
