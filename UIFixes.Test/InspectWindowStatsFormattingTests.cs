using System.Globalization;
using static UIFixes.InspectWindowStatsPatches;

namespace UIFixes.Test;

[TestClass]
public class InspectWindowStatsFormattingTests
{
    [TestMethod]
    public void IncludesRangedMultiplierInComparison()
    {
        Assert.AreEqual(60f, CalculateEffectiveValue(45f, 15f / 45f)!.Value, 0.001f);
        float current = CalculateEffectiveValue(120f, -0.30f)!.Value;
        float preview = CalculateEffectiveValue(120f, -0.32f)!.Value;
        Assert.AreEqual(-2.4f, preview - current, 0.001f);
        Assert.AreEqual(500f, CalculateEffectiveValue(500f, 0f));
        Assert.IsNull(CalculateEffectiveValue(float.NaN, 0f));
        Assert.IsNull(CalculateEffectiveValue(10f, float.PositiveInfinity));
    }

    [DataTestMethod]
    [DataRow("54(+7)", 7f, false, "54<color=#5EC1FF> (+7)</color>")]
    [DataRow("54(-3)", -3f, false, "54<color=#C40000> (-3)</color>")]
    [DataRow("84(-2)", -2.4f, true, "84<color=#5EC1FF> (-2)</color>")]
    [DataRow("210(+6)", 6f, true, "210<color=#C40000> (+6)</color>")]
    [DataRow("84(-1)", -0.7f, true, "84<color=#5EC1FF> (-0.7)</color>")]
    [DataRow("40(0)", -0.4f, true, "40<color=#5EC1FF> (-0.4)</color>")]
    [DataRow("40(+0)", 0.4f, true, "40<color=#C40000> (+0.4)</color>")]
    [DataRow("84(0)", -0.001f, true, "84")]
    [DataRow("84(+0)", 0.001f, true, "84")]
    [DataRow("84", 0f, true, "84")]
    [DataRow("84", -0.3f, true, "84<color=#5EC1FF> (-0.3)</color>")]
    [DataRow("880 m/s(+20.00)(+45)", 65f, false, "880 m/s<color=#5EC1FF> (+65)</color>")]
    [DataRow("54(+7)", 0f, false, "54<color=#5EC1FF> (+7)</color>")]
    [DataRow("5.0 %(0)", -0.004f, true, "5%<color=#5EC1FF> (-0.4%)</color>")]
    [DataRow("5.0 %(+0)", 0.004f, true, "5%<color=#C40000> (+0.4%)</color>")]
    public void FormatsFullBarComparison(string text, float exact, bool lessIsGood, string expected)
    {
        Assert.AreEqual(expected, FormatValueText(text, false, lessIsGood, true, exact));
    }

    [DataTestMethod]
    [DataRow("2.72(+0.57)", false, true, "2.72<color=#C40000> (+0.57)</color>")]
    [DataRow("2.72(+0.00)", false, true, "2.72")]
    [DataRow("-3%(+1.00)", false, true, "-3%<color=#C40000> (+1%)</color>")]
    [DataRow("5.0 %(-0.02)", false, true, "5%<color=#5EC1FF> (-2%)</color>")]
    [DataRow("-5 %(-2.00)", true, false, "-5%<color=#C40000> (-2%)</color>")]
    [DataRow("Class 3 (34)", false, false, "Class 3 (34)")]
    public void FormatsCompactComparison(string text, bool scaled, bool lessIsGood, string expected)
    {
        Assert.AreEqual(expected, FormatValueText(text, scaled, lessIsGood, false, null));
    }

    [TestMethod]
    public void PreservesNonComparisonValues()
    {
        Assert.AreEqual("Class 3 (0)", FormatValueText("Class 3 (0)", false, false, true, null));
        Assert.AreEqual("1.5 MOA", FormatCenterOfImpact("1.5 MOA", "1.5001 MOA", true));
        Assert.AreEqual("1.5 MOA <color=#C40000>(+0.25)</color>", FormatCenterOfImpact("1.5 MOA", "1.75 MOA", true));
    }

    [DataTestMethod]
    [DataRow("zh-CN")]
    [DataRow("de-DE")]
    [DataRow("ru-RU")]
    public void ReadsDecimalSeparatorsWithoutThousandsGrouping(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.AreEqual("500<color=#5EC1FF> (+300)</color>", FormatValueText("500(+300.00)", false, false, true, 300f));
            Assert.AreEqual("2.72<color=#C40000> (+0.57)</color>", FormatValueText("2.72(+0.57)", false, true, false, null));
            Assert.AreEqual("2,72<color=#C40000> (+0,57)</color>", FormatValueText("2,72(+0,57)", false, true, false, null));
            Assert.AreEqual("5%<color=#5EC1FF> (-2%)</color>", FormatValueText("5,0 %(-0,02)", false, true, false, null));
            Assert.AreEqual("1.5 MOA <color=#5EC1FF>(-0.25)</color>", FormatCenterOfImpact("1.5 MOA", "1.25 MOA", true));
            Assert.AreEqual("1,5 MOA <color=#5EC1FF>(-0,25)</color>", FormatCenterOfImpact("1,5 MOA", "1,25 MOA", true));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
