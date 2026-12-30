using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CaveTest
{
    // The little that the things of a cave send: where the cart is, what lies in it, and that somebody tips it. Ropes and
    // water need nothing: each machine moves its own around the bodies it sees.
    // Named messages, so no network prefab changes. Every one starts with the seed of the cave it is about.
    sealed class RigNet
    {
        const string ToAll = "cave.rig", ToHost = "cave.rig.ask"; const byte Place = 1, Load = 2, Tipped = 3, Wrecked = 4, AtWreck = 255; const int MostPins = 40;
        CaveRig rig; NetworkManager nm; CustomMessagingManager on; readonly List<ulong> others = new List<ulong>();

        // Alone, without a network, this machine decides too.
        public static bool Host { get { var n = NetworkManager.Singleton; return !n || !n.IsListening || n.IsServer; } }

        public void Tick(CaveRig r)
        {
            rig = r; var n = NetworkManager.Singleton; var m = n && n.IsListening ? n.CustomMessagingManager : null; if (m == on) return; Close(); if (m == null) return;
            nm = n; on = m; if (n.IsServer) m.RegisterNamedMessageHandler(ToHost, Asked); else m.RegisterNamedMessageHandler(ToAll, Heard);
        }
        public void Close() { if (on != null && nm && nm.CustomMessagingManager == on) { if (nm.IsServer) on.UnregisterNamedMessageHandler(ToHost); else on.UnregisterNamedMessageHandler(ToAll); } on = null; nm = null; }

        bool Crew() { others.Clear(); if (on == null || !nm || !nm.IsServer) return false; foreach (var id in nm.ConnectedClientsIds) if (id != NetworkManager.ServerClientId) others.Add(id); return others.Count > 0; }

        public void Cart(OreCart c, bool sure)
        {
            if (!Crew()) return; using (var w = new FastBufferWriter(64, Allocator.Temp))
            {
                w.WriteValueSafe(rig.Stamp); w.WriteValueSafe(Place); w.WriteValueSafe((byte)c.Id); w.WriteValueSafe(c.Sim.S); w.WriteValueSafe(c.Moving ? c.Sim.V : 0f); w.WriteValueSafe(c.Bumps); w.WriteValueSafe(c.Sim.Blow); w.WriteValueSafe((byte)Mathf.Min(255, c.Cargo));
                on.SendNamedMessage(ToAll, others, w, sure ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
            }
        }
        public void Pins(OreCart c, List<OreCart.Pin> pins)
        {
            if (!Crew()) return; int n = pins == null ? 0 : Mathf.Min(MostPins, pins.Count); using (var w = new FastBufferWriter(32 + n * 40, Allocator.Temp))
            {
                w.WriteValueSafe(rig.Stamp); w.WriteValueSafe(Load); w.WriteValueSafe((byte)c.Id); w.WriteValueSafe((byte)n); for (int i = 0; i < n; i++) { w.WriteValueSafe(pins[i].id); w.WriteValueSafe(pins[i].at); w.WriteValueSafe(pins[i].turn); }
                on.SendNamedMessage(ToAll, others, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }
        public void Tip(OreCart c, int side)
        {
            if (!Crew()) return; using (var w = new FastBufferWriter(16, Allocator.Temp)) { w.WriteValueSafe(rig.Stamp); w.WriteValueSafe(Tipped); w.WriteValueSafe((byte)c.Id); w.WriteValueSafe((sbyte)side); on.SendNamedMessage(ToAll, others, w, NetworkDelivery.ReliableSequenced); }
        }
        public void AskTip(OreCart c, int side)
        {
            if (Host) { c.AskTip(side); return; } if (on == null) return; using (var w = new FastBufferWriter(16, Allocator.Temp)) { w.WriteValueSafe(rig.Stamp); w.WriteValueSafe((byte)c.Id); w.WriteValueSafe((sbyte)side); on.SendNamedMessage(ToHost, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced); }
        }

        // Where a wreck lies, and whether it has been shoved off the rails
        public void Wreck(RailWreck x, Vector3 at, Quaternion turn)
        {
            if (!rig || !Crew()) return; using (var w = new FastBufferWriter(64, Allocator.Temp)) { w.WriteValueSafe(rig.Stamp); w.WriteValueSafe(Wrecked); w.WriteValueSafe(AtWreck); w.WriteValueSafe(x.Key); w.WriteValueSafe(x.Off); w.WriteValueSafe(at); w.WriteValueSafe(turn); on.SendNamedMessage(ToAll, others, w, NetworkDelivery.ReliableSequenced); }
        }
        public void AskShove(RailWreck x)
        {
            if (Host) { var own = MineYourBusiness.Core.GameServices.LocalBody; x.AskShove(own != null && own.Root ? own.Root.position : x.transform.position); return; } if (on == null) return; using (var w = new FastBufferWriter(16, Allocator.Temp)) { w.WriteValueSafe(rig.Stamp); w.WriteValueSafe(AtWreck); w.WriteValueSafe((sbyte)0); w.WriteValueSafe(x.Key); on.SendNamedMessage(ToHost, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced); }
        }

        void Asked(ulong from, FastBufferReader r)
        {
            int stamp; byte id; sbyte side; r.ReadValueSafe(out stamp); r.ReadValueSafe(out id); r.ReadValueSafe(out side); if (!rig || stamp != rig.Stamp) return;
            if (id == AtWreck) { int key; r.ReadValueSafe(out key); foreach (var x in rig.wrecks) if (x && x.Key == key) foreach (var m in rig.crew) if (m.Body && m.Player.ClientId == from && m.Player.IsAlive && (m.Body.position - x.transform.position).magnitude < 4) { x.AskShove(m.Body.position); return; } return; }
            if (id >= rig.carts.Count) return; var c = rig.carts[id];
            // only somebody who stands at the cart
            foreach (var m in rig.crew) if (m.Body && m.Player.ClientId == from && m.Player.IsAlive && (m.Body.position - c.transform.position).magnitude < 4) { c.AskTip(side); return; }
        }
        void Heard(ulong from, FastBufferReader r)
        {
            if (from != NetworkManager.ServerClientId) return; int stamp; byte kind, id; r.ReadValueSafe(out stamp); r.ReadValueSafe(out kind); r.ReadValueSafe(out id); if (!rig || stamp != rig.Stamp) return;
            if (kind == Wrecked) { int key; bool off; Vector3 at; Quaternion turn; r.ReadValueSafe(out key); r.ReadValueSafe(out off); r.ReadValueSafe(out at); r.ReadValueSafe(out turn); rig.Heard(key, off, at, turn); return; }
            if (id >= rig.carts.Count) return; var c = rig.carts[id];
            if (kind == Place) { float s, v, blow; int bumps; byte cargo; r.ReadValueSafe(out s); r.ReadValueSafe(out v); r.ReadValueSafe(out bumps); r.ReadValueSafe(out blow); r.ReadValueSafe(out cargo); c.Heard(s, v, bumps, blow, cargo); }
            else if (kind == Load) { byte n; r.ReadValueSafe(out n); var l = new List<OreCart.Pin>(); for (int i = 0; i < n; i++) { OreCart.Pin p; r.ReadValueSafe(out p.id); r.ReadValueSafe(out p.at); r.ReadValueSafe(out p.turn); l.Add(p); } c.Pinned(l); }
            else if (kind == Tipped) { sbyte side; r.ReadValueSafe(out side); c.Tip(side); }
        }
    }
}
