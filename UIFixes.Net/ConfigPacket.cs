using Fika.Core.Networking.LiteNetLib.Utils;

namespace UIFixes.Net;

public struct RaidRulesPacket(string version, byte weapon, byte unsearched) : INetSerializable
{
    public byte Protocol = 1;
    public string Version = version;
    public byte Weapon = weapon;
    public byte Unsearched = unsearched;

    public void Deserialize(NetDataReader reader)
    {
        this = default;
        if (!reader.TryGetByte(out byte protocol) ||
            !reader.TryGetString(out string version) ||
            !reader.TryGetByte(out byte weapon) ||
            !reader.TryGetByte(out byte unsearched))
        {
            reader.GetRemainingBytesSpan(advance: true);
            return;
        }

        Protocol = protocol;
        Version = version;
        Weapon = weapon;
        Unsearched = unsearched;
    }

    public readonly void Serialize(NetDataWriter writer)
    {
        writer.Put(Protocol);
        writer.Put(Version);
        writer.Put(Weapon);
        writer.Put(Unsearched);
    }
}
