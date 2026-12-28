using System;
using System.Globalization;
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
    private const float ExactDeltaTolerance = 0.501f;
    private const float ZeroThreshold = 0.005f;

    public static string RemoveTrailingZeros(string input)
    {
        return Regex.Replace(input, @"(\d)(?:((?:\.|,(?!\d{3}\b))\d*[1-9])0+|\.0+|,0{1,2})\b", "$1$2");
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
                if (__instance.TryCast<CharacteristicPanel>() == null)
                {
                    FormatText(__instance, __instance.ValueText);
                }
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
        if (!Settings.StyleItemPanel.Value || textMesh == null || !panel.Examined)
        {
            return;
        }

        var attribute = panel.ItemAttribute;
        if (attribute?.Id == null)
        {
            return;
        }

        attribute.Id.TryUnbox(out EItemAttributeId attributeId);
        var compare = panel.CompareItemAttribute;
        bool comparing = compare != null && compare.Pointer != attribute.Pointer;
        if (comparing && attributeId == EItemAttributeId.CenterOfImpact)
        {
            string moa = FormatCenterOfImpact(attribute.StringValue?.Invoke(), compare.StringValue?.Invoke(), attribute.LessIsGood);
            if (moa != null)
            {
                textMesh.text = moa;
                return;
            }
        }

        bool percentAlreadyScaled = attributeId is EItemAttributeId.ChangeMovementSpeed
            or EItemAttributeId.ChangeTurningSpeed or EItemAttributeId.Ergonomics;
        float? exactDelta = fullBar && comparing ? EffectiveValue(compare) - EffectiveValue(attribute) : null;
        textMesh.text = FormatValueText(textMesh.text, percentAlreadyScaled, attribute.LessIsGood, fullBar, exactDelta);
    }

    private static float? EffectiveValue(ItemAttribute attribute)
    {
        if (attribute.Base == null)
        {
            return null;
        }

        var ranged = attribute.TryCast<RangedItemAttribute>();
        return CalculateEffectiveValue(attribute.Base.Invoke(), ranged?.Delta?.Invoke() ?? 0f);
    }

    internal static float? CalculateEffectiveValue(float baseValue, float deltaMultiplier)
    {
        float value = baseValue + baseValue * deltaMultiplier;
        return float.IsFinite(value) ? value : null;
    }

    private static bool TryReadNumber(string token, out float value)
    {
        return float.TryParse(token.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
    }

    private static string SignedNumber(float value, string format, string source)
    {
        string number = value.ToString(format, CultureInfo.InvariantCulture);
        return Regex.IsMatch(source, @"\d,\d") ? number.Replace('.', ',') : number;
    }

    private static string DeltaColor(float delta, bool lessIsGood) =>
        lessIsGood == (delta < 0) ? "#5EC1FF" : "#C40000";

    internal static string FormatCenterOfImpact(string current, string comparison, bool lessIsGood)
    {
        if (string.IsNullOrEmpty(current) || string.IsNullOrEmpty(comparison) ||
            !TryReadNumber(Regex.Match(current, @"^\S+").Value, out float moa) ||
            !TryReadNumber(Regex.Match(comparison, @"^\S+").Value, out float other))
        {
            return null;
        }

        float delta = other - moa;
        if (Math.Abs(delta) < ZeroThreshold)
        {
            return current;
        }

        string difference = SignedNumber(delta, "+0.0#;-0.0#", current);
        return $"{current} <color={DeltaColor(delta, lessIsGood)}>({difference})</color>";
    }

    internal static string FormatValueText(string text, bool percentAlreadyScaled, bool lessIsGood, bool fullBar, float? exactDelta)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var match = fullBar
            ? Regex.Match(text, @"(?:\((?<part>[+-]\d+(?:[.,]\d+)?|0)\))+$")
            : Regex.Match(text, @"\((?<part>[+-]\d+(?:[.,]\d+)?)\)");
        float delta = 0f;
        if (match.Success)
        {
            if (match.Value == "(0)" && !exactDelta.HasValue)
            {
                return RemoveTrailingZeros(text);
            }

            foreach (Capture part in match.Groups["part"].Captures)
            {
                if (!TryReadNumber(part.Value, out float value))
                {
                    return text;
                }
                delta += value;
            }
        }

        if (fullBar && exactDelta is float exact && Math.Abs(exact - delta) <= ExactDeltaTolerance)
        {
            delta = exact;
        }

        string prefix = match.Success ? text[..match.Index].TrimEnd() : text;
        string suffix = match.Success ? text[(match.Index + match.Length)..] : string.Empty;
        bool percent = prefix.EndsWith('%');
        bool fraction = percent && !percentAlreadyScaled && prefix.Length > 1 && char.IsWhiteSpace(prefix[^2]);
        if (percent)
        {
            prefix = prefix[..^1].TrimEnd() + "%";
        }

        prefix = RemoveTrailingZeros(prefix);
        if (Math.Abs(delta) < (fraction ? 0.0005f : ZeroThreshold))
        {
            return prefix + suffix;
        }

        if (fullBar && !percent && Math.Abs(delta) >= 1f)
        {
            delta = MathF.Round(delta);
        }

        string difference = fraction
            ? SignedNumber(delta * 100f, "+0.#;-0.#", text)
            : SignedNumber(delta, "+0.##;-0.##", text);
        if (percent)
        {
            difference += "%";
        }

        return $"{prefix}<color={DeltaColor(delta, lessIsGood)}> ({difference})</color>{suffix}";
    }
}
