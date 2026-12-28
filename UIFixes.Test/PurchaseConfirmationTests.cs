using static UIFixes.ConfirmDialogKeysPatches;

namespace UIFixes.Test;

[TestClass]
public class PurchaseConfirmationTests
{
    [TestMethod]
    public void AllowsOwnQuantityOrNoTextbox()
    {
        Assert.IsTrue(CanConfirmPurchase(true, true, false, false));
        Assert.IsTrue(CanConfirmPurchase(false, false, false, false));
    }

    [TestMethod]
    public void RejectsForeignTextbox()
    {
        Assert.IsFalse(CanConfirmPurchase(true, false, false, false));
    }

    [TestMethod]
    public void RejectsProcessingOrAllShortcut()
    {
        Assert.IsFalse(CanConfirmPurchase(true, true, true, false));
        Assert.IsFalse(CanConfirmPurchase(false, false, true, false));
        Assert.IsFalse(CanConfirmPurchase(true, true, false, true));
        Assert.IsFalse(CanConfirmPurchase(false, false, false, true));
    }
}
