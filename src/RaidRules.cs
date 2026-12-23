namespace UIFixes;

internal sealed class RaidRules(string expectedVersion)
{
    private bool _isGuest;
    private (byte Weapon, byte Unsearched)? _hostRules;

    internal bool HasHostRules => _hostRules.HasValue;

    internal static byte EncodeLocalWeaponRule(ModRaidWeapon weapon)
    {
        return weapon switch
        {
            ModRaidWeapon.WithTool or ModRaidWeapon.Always => (byte)weapon,
            _ => (byte)ModRaidWeapon.Never,
        };
    }

    internal static bool IsValid(string expected, byte protocol, string actual, byte weapon, byte unsearched)
    {
        return protocol == 1 && actual == expected && weapon <= 2 && unsearched <= 1;
    }

    internal void SetGuest(bool active)
    {
        _isGuest = active;
        _hostRules = null;
    }

    internal void Receive(byte protocol, string actual, byte weapon, byte unsearched)
    {
        if (_isGuest && IsValid(expectedVersion, protocol, actual, weapon, unsearched))
        {
            _hostRules = (weapon, unsearched);
        }
    }

    internal (byte Weapon, byte Unsearched) Effective(byte localWeapon, byte localUnsearched)
    {
        return _isGuest ? _hostRules.GetValueOrDefault() : (localWeapon, localUnsearched);
    }
}
