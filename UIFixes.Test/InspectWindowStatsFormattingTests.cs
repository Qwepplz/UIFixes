namespace UIFixes.Test;

[TestClass]
public class InspectWindowStatsFormattingTests
{
    [TestMethod]
    public void CalculateEffectiveValueIncludesRangedDeltaMultiplier()
    {
        // Ergonomics: Base = 45, Delta = 15 / 45 -> 60
        Assert.AreEqual(60f, InspectWindowStatsPatches.CalculateEffectiveValue(45f, 15f / 45f)!.Value, 0.001f);

        // RecoilUp: Base = 120, Delta = -0.30 -> 84; -0.32 -> 81.6
        float currentRecoil = InspectWindowStatsPatches.CalculateEffectiveValue(120f, -0.30f)!.Value;
        float compareRecoil = InspectWindowStatsPatches.CalculateEffectiveValue(120f, -0.32f)!.Value;
        Assert.AreEqual(84f, currentRecoil, 0.001f);
        Assert.AreEqual(81.6f, compareRecoil, 0.001f);
        Assert.AreEqual(-2.4f, compareRecoil - currentRecoil, 0.001f);

        // SightingRange: Base = 500, Delta = 0 -> 500
        Assert.AreEqual(500f, InspectWindowStatsPatches.CalculateEffectiveValue(500f, 0f)!.Value, 0.001f);

        // Non-finite values return null
        Assert.IsNull(InspectWindowStatsPatches.CalculateEffectiveValue(float.NaN, 0f));
        Assert.IsNull(InspectWindowStatsPatches.CalculateEffectiveValue(10f, float.PositiveInfinity));
    }

    [TestMethod]
    public void FormatFullBarWeaponModHoverDeltas()
    {
        // Ergonomics increased by grip (+7): better -> blue
        Assert.AreEqual(
            "54<color=#5EC1FF> (+7)</color>",
            InspectWindowStatsPatches.FormatValueText("54(+7)", percentAlreadyScaled: true, lessIsGood: false, fullBar: true, exactDelta: 7f));

        // Ergonomics decreased by grip (-3): worse -> red
        Assert.AreEqual(
            "54<color=#C40000> (-3)</color>",
            InspectWindowStatsPatches.FormatValueText("54(-3)", percentAlreadyScaled: true, lessIsGood: false, fullBar: true, exactDelta: -3f));

        // RecoilUp reduced by grip (-2.4 -> rounded to -2 since |delta| >= 1): better -> blue
        Assert.AreEqual(
            "84<color=#5EC1FF> (-2)</color>",
            InspectWindowStatsPatches.FormatValueText("84(-2)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: -2.4f));

        // RecoilBack worsened by grip (+6): worse -> red
        Assert.AreEqual(
            "210<color=#C40000> (+6)</color>",
            InspectWindowStatsPatches.FormatValueText("210(+6)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: 6f));
    }

    [TestMethod]
    public void FormatFullBarSmallFractionalDeltasAndVanillaZeroTokens()
    {
        // 0.5 <= |delta| < 1: preserve fractional delta instead of EFT's rounded (-1)
        Assert.AreEqual(
            "84<color=#5EC1FF> (-0.7)</color>",
            InspectWindowStatsPatches.FormatValueText("84(-1)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: -0.7f));

        // -0.5 < delta < 0: vanilla CharacteristicPanel writes "(0)" with no minus sign
        Assert.AreEqual(
            "40<color=#5EC1FF> (-0.4)</color>",
            InspectWindowStatsPatches.FormatValueText("40(0)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: -0.4f));

        // 0 < delta < 0.5: vanilla CharacteristicPanel writes "(+0)"
        Assert.AreEqual(
            "40<color=#C40000> (+0.4)</color>",
            InspectWindowStatsPatches.FormatValueText("40(+0)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: 0.4f));

        // Floating-point dust should be stripped rather than rendered as a red (0)
        Assert.AreEqual(
            "84",
            InspectWindowStatsPatches.FormatValueText("84(0)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: -0.001f));
        Assert.AreEqual(
            "84",
            InspectWindowStatsPatches.FormatValueText("84(+0)", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: 0.001f));

        // Zero delta with no suffix remains unchanged
        Assert.AreEqual(
            "84",
            InspectWindowStatsPatches.FormatValueText("84", percentAlreadyScaled: false, lessIsGood: true, fullBar: true, exactDelta: 0f));
    }

    [TestMethod]
    public void FormatFullBarBaseOnlyAndCombinedBasePlusDeltaChanges()
    {
        // Sighting range base-only change (Delta == 0)
        Assert.AreEqual(
            "500<color=#5EC1FF> (+300)</color>",
            InspectWindowStatsPatches.FormatValueText("500(+300.00)", percentAlreadyScaled: false, lessIsGood: false, fullBar: true, exactDelta: 300f));

        // Both Base and Delta changed (vanilla appends both baseDiff and deltaDiff)
        Assert.AreEqual(
            "880 m/s<color=#5EC1FF> (+65)</color>",
            InspectWindowStatsPatches.FormatValueText("880 m/s(+20.00)(+45)", percentAlreadyScaled: false, lessIsGood: false, fullBar: true, exactDelta: 65f));

        // Defensive fallback: if exactDelta disagrees with vanilla's displayed delta (e.g. custom stat), keep vanilla's delta
        Assert.AreEqual(
            "54<color=#5EC1FF> (+7)</color>",
            InspectWindowStatsPatches.FormatValueText("54(+7)", percentAlreadyScaled: true, lessIsGood: false, fullBar: true, exactDelta: 0f));
    }

    [TestMethod]
    public void FormatCompactPanelValuesAndNonDeltaParentheses()
    {
        // Weight compact stat
        Assert.AreEqual(
            "2.72<color=#C40000> (+0.57)</color>",
            InspectWindowStatsPatches.FormatValueText("2.72(+0.57)", percentAlreadyScaled: false, lessIsGood: true, fullBar: false, exactDelta: null));

        // Compact stat with zero delta stripped instead of red (0)
        Assert.AreEqual(
            "2.72",
            InspectWindowStatsPatches.FormatValueText("2.72(+0.00)", percentAlreadyScaled: false, lessIsGood: true, fullBar: false, exactDelta: null));

        // Compact percent without space (0-100 scale)
        Assert.AreEqual(
            "-3%<color=#C40000> (+1%)</color>",
            InspectWindowStatsPatches.FormatValueText("-3%(+1.00)", percentAlreadyScaled: false, lessIsGood: true, fullBar: false, exactDelta: null));

        // Compact percent with space (0-1 scale formatted with P1)
        Assert.AreEqual(
            "5%<color=#5EC1FF> (-2%)</color>",
            InspectWindowStatsPatches.FormatValueText("5.0 %(-0.02)", percentAlreadyScaled: false, lessIsGood: true, fullBar: false, exactDelta: null));

        // Compact percent with space, already scaled (0-100)
        Assert.AreEqual(
            "-5%<color=#C40000> (-2%)</color>",
            InspectWindowStatsPatches.FormatValueText("-5 %(-2.00)", percentAlreadyScaled: true, lessIsGood: false, fullBar: false, exactDelta: null));

        // Non-delta parentheses must not be touched or double-spaced
        Assert.AreEqual(
            "Class 3 (34)",
            InspectWindowStatsPatches.FormatValueText("Class 3 (34)", percentAlreadyScaled: false, lessIsGood: false, fullBar: false, exactDelta: null));
        Assert.AreEqual(
            "Class 3 (0)",
            InspectWindowStatsPatches.FormatValueText("Class 3 (0)", percentAlreadyScaled: false, lessIsGood: false, fullBar: true, exactDelta: null));
    }

    [TestMethod]
    public void FormatCenterOfImpactHandlesDeltasAndSuppressesZero()
    {
        Assert.AreEqual(
            "1.5 MOA <color=#5EC1FF>(-0.25)</color>",
            InspectWindowStatsPatches.FormatCenterOfImpact("1.5 MOA", "1.25 MOA", lessIsGood: true));

        Assert.AreEqual(
            "1.5 MOA <color=#C40000>(+0.25)</color>",
            InspectWindowStatsPatches.FormatCenterOfImpact("1.5 MOA", "1.75 MOA", lessIsGood: true));

        Assert.AreEqual(
            "1.5 MOA",
            InspectWindowStatsPatches.FormatCenterOfImpact("1.5 MOA", "1.5001 MOA", lessIsGood: true));
    }
}
