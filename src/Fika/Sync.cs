using System;
using EFT;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using UIFixes.Net;

namespace UIFixes.Fika;

public static class Sync
{
    public static bool IsHeadless => FikaBackendUtils.IsHeadless;

    public static Action Init(string version, Func<(byte Weapon, byte Unsearched)> readHost,
        Action<bool> setGuest, Action<byte, string, byte, byte> receive, Action onGuestRaidStarted)
    {
        IFikaNetworkManager manager = null;
        NetPeer hostPeer = null;

        FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnManagerCreated);
        FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(OnManagerDestroyed);
        return BroadcastRules;

        bool IsCurrent(IFikaNetworkManager candidate)
        {
            return ReferenceEquals(manager, candidate) && ReferenceEquals(FikaGlobals.NetworkManager, candidate);
        }

        RaidRulesPacket ReadPacket()
        {
            var (weapon, unsearched) = readHost();
            return new RaidRulesPacket(version, weapon, unsearched);
        }

        void BroadcastRules()
        {
            if (manager is FikaServer server && IsCurrent(server))
            {
                var packet = ReadPacket();
                server.SendData(ref packet, DeliveryMethod.ReliableOrdered);
            }
        }

        void OnManagerCreated(FikaNetworkManagerCreatedEvent ev)
        {
            if (ReferenceEquals(manager, ev.Manager) || !ReferenceEquals(FikaGlobals.NetworkManager, ev.Manager))
            {
                return;
            }

            ClearSession();

            if (ev.Manager is FikaServer server)
            {
                server.RegisterPacket<RaidRulesPacket>(_ => { });
            }
            else if (ev.Manager is FikaClient client)
            {
                client.RegisterPacket<RaidRulesPacket, NetPeer>((packet, peer) =>
                {
                    if (IsCurrent(client) && ReferenceEquals(hostPeer, peer) && packet.Protocol != 0)
                    {
                        receive(packet.Protocol, packet.Version, packet.Weapon, packet.Unsearched);
                    }
                });
                setGuest(true);
            }

            manager = ev.Manager;
            FikaEventDispatcher.SubscribeEvent<PeerConnectedEvent>(OnPeerConnected);
            FikaEventDispatcher.SubscribeEvent<PeerDisconnectedEvent>(OnPeerDisconnected);
            FikaEventDispatcher.SubscribeEvent<FikaRaidStartedEvent>(OnRaidStarted);
            FikaEventDispatcher.SubscribeEvent<FikaGameEndedEvent>(OnGameEnded);
        }

        void OnPeerConnected(PeerConnectedEvent ev)
        {
            if (!IsCurrent(ev.NetworkManager))
            {
                return;
            }

            if (ev.NetworkManager is FikaServer server)
            {
                var packet = ReadPacket();
                server.SendDataToPeer(ref packet, DeliveryMethod.ReliableOrdered, ev.Peer);
            }
            else if (ev.NetworkManager is FikaClient && !ReferenceEquals(hostPeer, ev.Peer))
            {
                hostPeer = ev.Peer;
                setGuest(true);
            }
        }

        void OnPeerDisconnected(PeerDisconnectedEvent ev)
        {
            if (manager is FikaClient && IsCurrent(ev.NetworkManager) && ReferenceEquals(hostPeer, ev.Peer))
            {
                hostPeer = null;
                setGuest(true);
            }
        }

        void OnRaidStarted(FikaRaidStartedEvent ev)
        {
            if (!ev.IsServer && manager is FikaClient client && IsCurrent(client))
            {
                onGuestRaidStarted();
            }
        }

        void OnGameEnded(FikaGameEndedEvent ev)
        {
            if (manager is not null && IsCurrent(manager) &&
                ev.IsServer == (manager is FikaServer) && ev.ExitStatus != ExitStatus.Transit)
            {
                ClearSession();
            }
        }

        void OnManagerDestroyed(FikaNetworkManagerDestroyedEvent ev)
        {
            if (ReferenceEquals(manager, ev.Manager))
            {
                ClearSession();
            }
        }

        void ClearSession()
        {
            if (manager is null)
            {
                return;
            }

            bool wasGuest = manager is FikaClient;
            manager = null;
            hostPeer = null;
            FikaEventDispatcher.UnsubscribeEvent<PeerConnectedEvent>(OnPeerConnected);
            FikaEventDispatcher.UnsubscribeEvent<PeerDisconnectedEvent>(OnPeerDisconnected);
            FikaEventDispatcher.UnsubscribeEvent<FikaRaidStartedEvent>(OnRaidStarted);
            FikaEventDispatcher.UnsubscribeEvent<FikaGameEndedEvent>(OnGameEnded);

            if (wasGuest)
            {
                setGuest(false);
            }
        }
    }
}
