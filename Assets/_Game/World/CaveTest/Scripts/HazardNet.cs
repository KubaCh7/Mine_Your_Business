using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CaveTest
{
    /// Carries the orders of cave events from the host to every machine (named messages, no prefab and no network object).
    /// The host keeps all orders of this cave. A machine that built its cave late asks for them and catches up, so nobody
    /// walks over a bridge that is gone for the others.
    public sealed class HazardNet : IDisposable
    {
        const string Orders = "MYB.CaveEvent", Ask = "MYB.CaveEventAsk"; const int Size = 40;
        readonly int cave; readonly int sites; readonly Action<HazardOrder> play; readonly List<HazardOrder> sent = new List<HazardOrder>(); readonly HashSet<ushort> seen = new HashSet<ushort>(); NetworkManager net; static HazardNet live;

        /// cave = checksum of the cave, so an order for another cave is never played
        public HazardNet(int cave, int sites, Action<HazardOrder> play)
        {
            this.cave = cave; this.sites = sites; this.play = play; net = NetworkManager.Singleton; if (!net || !net.IsListening || net.CustomMessagingManager == null) { net = null; return; }
            live = this;
            if (net.IsServer) net.CustomMessagingManager.RegisterNamedMessageHandler(Ask, OnAsk);
            else { net.CustomMessagingManager.RegisterNamedMessageHandler(Orders, OnOrder); using (var w = new FastBufferWriter(8, Allocator.Temp)) { w.WriteValueSafe(cave); net.CustomMessagingManager.SendNamedMessage(Ask, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced); } }
        }
        public bool Host { get { return net && net.IsServer; } }
        public static double Now { get { var t = GameServices.Train; return t != null ? t.Now : Time.timeAsDouble; } }

        /// Host: everybody plays this, this machine too
        public void Send(HazardOrder o)
        {
            if (!Host) return; sent.Add(o); foreach (ulong id in net.ConnectedClientsIds) if (id != net.LocalClientId) Send(id, o); play(o);
        }
        void Send(ulong id, HazardOrder o)
        {
            using (var w = new FastBufferWriter(Size, Allocator.Temp)) { w.WriteValueSafe(cave); w.WriteValueSafe(o.id); w.WriteValueSafe((byte)o.kind); w.WriteValueSafe(o.site); w.WriteValueSafe(o.way); w.WriteValueSafe(o.seed); w.WriteValueSafe(o.start); net.CustomMessagingManager.SendNamedMessage(Orders, id, w, NetworkDelivery.ReliableSequenced); }
        }
        void OnAsk(ulong from, FastBufferReader r) { int c; r.ReadValueSafe(out c); if (c != cave) return; foreach (var o in sent) Send(from, o); }
        void OnOrder(ulong from, FastBufferReader r)
        {
            if (from != NetworkManager.ServerClientId) return; int c; r.ReadValueSafe(out c); if (c != cave) return; var o = new HazardOrder(); byte k; r.ReadValueSafe(out o.id); r.ReadValueSafe(out k); r.ReadValueSafe(out o.site); r.ReadValueSafe(out o.way); r.ReadValueSafe(out o.seed); r.ReadValueSafe(out o.start); o.kind = (HazardKind)k;
            if (!seen.Add(o.id)) return; if (o.kind != HazardKind.RunawayCart && o.site >= sites) { Debug.LogWarning("Cave events: the host named place " + o.site + ", this cave has " + sites); return; } play(o);
        }
        public void Dispose()
        {
            // the next cave may already listen under the same names
            if (live == this && net && net.CustomMessagingManager != null) net.CustomMessagingManager.UnregisterNamedMessageHandler(net.IsServer ? Ask : Orders); if (live == this) live = null; net = null;
        }
    }
}
