namespace UIFixes.Test;

[TestClass]
public class RaidRulesTests
{
    [DataTestMethod]
    [DataRow(0, 0)]
    [DataRow(0, 1)]
    [DataRow(1, 0)]
    [DataRow(1, 1)]
    [DataRow(2, 0)]
    [DataRow(2, 1)]
    public void AcceptsOnlyCompleteMatchingRules(int weapon, int unsearched)
    {
        Assert.IsTrue(RaidRules.IsValid("6.0.5", 1, "6.0.5", (byte)weapon, (byte)unsearched));
        Assert.IsFalse(RaidRules.IsValid("6.0.5", 2, "6.0.5", 1, 0));
        Assert.IsFalse(RaidRules.IsValid("6.0.5", 1, "6.0.4", 1, 0));
        Assert.IsFalse(RaidRules.IsValid("6.0.5", 1, "6.0.5", 3, 0));
        Assert.IsFalse(RaidRules.IsValid("6.0.5", 1, "6.0.5", 0, 2));

        var rules = new RaidRules("6.0.5");
        rules.SetGuest(true);
        rules.Receive(1, "6.0.5", (byte)weapon, (byte)unsearched);
        Assert.AreEqual(((byte)weapon, (byte)unsearched), rules.Effective(1, 0));
    }

    [DataTestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 0)]
    [DataRow(-1, 0)]
    [DataRow(257, 0)]
    public void EncodesLocalWeaponRuleForHostAndGuest(int configuredWeapon, int expectedWeapon)
    {
        byte weapon = RaidRules.EncodeLocalWeaponRule((ModRaidWeapon)configuredWeapon);
        var host = new RaidRules("6.0.5");
        var guest = new RaidRules("6.0.5");
        guest.SetGuest(true);
        guest.Receive(1, "6.0.5", 1, 0);
        guest.Receive(1, "6.0.5", weapon, 1);

        var expected = ((byte)expectedWeapon, (byte)1);
        Assert.AreEqual(expected, host.Effective(weapon, 1));
        Assert.AreEqual(expected, guest.Effective(2, 0));
    }

    [TestMethod]
    public void RejectKeepsLastValidRules()
    {
        var rules = new RaidRules("6.0.5");
        rules.SetGuest(true);
        rules.Receive(0, string.Empty, 0, 0);
        Assert.AreEqual(((byte)0, (byte)0), rules.Effective(1, 1));

        rules.Receive(1, "6.0.5", 2, 1);
        rules.Receive(1, "6.0.4", 0, 0);
        rules.Receive(1, "6.0.5", 0, 2);
        Assert.AreEqual(((byte)2, (byte)1), rules.Effective(1, 0));
    }

    [TestMethod]
    public void LeavingRestoresLocalRules()
    {
        var rules = new RaidRules("6.0.5");
        rules.SetGuest(true);
        rules.Receive(1, "6.0.5", 2, 1);
        rules.SetGuest(false);
        rules.SetGuest(false);
        rules.Receive(1, "6.0.5", 2, 1);
        Assert.AreEqual(((byte)1, (byte)0), rules.Effective(1, 0));

        rules.SetGuest(true);
        Assert.AreEqual(((byte)0, (byte)0), rules.Effective(1, 1));
        rules.Receive(1, "6.0.5", 1, 0);
        Assert.AreEqual(((byte)1, (byte)0), rules.Effective(2, 1));

        rules.SetGuest(true);
        Assert.AreEqual(((byte)0, (byte)0), rules.Effective(1, 1));
    }
}
