using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Rzeczy wlozone do wagonow jada razem z graczami: z lobby do jaskini i z powrotem.
    /// Na czas jazdy sa przypiete do podlogi i nie licza fizyki, dzieki czemu nie wypadaja przez sciany i nic nie kosztuja.
    public class TrainCargo
    {
        readonly Train train; readonly List<Loose> load = new List<Loose>(); Loose inHand;
        public int Count { get { return load.Count; } }
        public TrainCargo(Train t) { train = t; }

        /// Drzwi zamkniete: zabieramy wszystko, co jest w srodku, takze rzecz trzymana przez gracza
        public void Pin()
        {
            var g = train.game; inHand = null; load.Clear(); var held = !train.Aboard ? null : g.world ? g.world.hand : g.lobby.life.hand; if (held) { if (g.world) g.world.hand = null; else g.lobby.life.hand = null; held.Hold(false); }
            foreach (var l in Object.FindObjectsByType<Loose>(FindObjectsSortMode.None))
            {
                if (!l || l.Gone || l.rb.isKinematic || l.held && l != held || l != held && !train.Holds(l.rb.worldCenterOfMass)) continue; l.rb.linearVelocity = l.rb.angularVelocity = Vector3.zero; l.rb.interpolation = RigidbodyInterpolation.None; l.rb.isKinematic = true; load.Add(l);
                if (l == held) { inHand = l; l.gameObject.layer = Loose.Small; l.transform.SetParent(g.player.cam.transform, true); l.transform.localPosition += new Vector3(.22f, -.26f, 1.15f) - g.player.cam.transform.InverseTransformPoint(l.rb.worldCenterOfMass); } else l.transform.SetParent(train.transform, true);
            }
        }
        /// Drzwi sie otwieraja: rzeczy znow maja fizyke, a trzymana wraca do reki
        public void Release()
        {
            var g = train.game;
            foreach (var l in load) { if (!l) continue; l.transform.SetParent(Place(l), true); l.rb.isKinematic = false; l.rb.interpolation = RigidbodyInterpolation.Interpolate; l.rb.WakeUp(); }
            if (inHand) { inHand.Hold(true); if (g.world) g.world.hand = inHand; else g.lobby.life.hand = inHand; } inHand = null; load.Clear();
        }
        /// Rzecz z lobby nie moze zniknac razem z jaskinia, wiec w jaskini nie ma rodzica. Rzecz z jaskini nalezy do miejsca, w ktorym lezy.
        Transform Place(Loose l) { var g = train.game; return g.world ? l.life ? null : g.world.transform : g.lobby.transform; }
        /// Rzeczy z lobby zostawione w jaskini wracaja na swoje miejsca. Te w wagonie jada dalej.
        public void Strays() { var lobby = train.game.lobby; foreach (var l in lobby.life.loose) if (l && !load.Contains(l) && l.transform.parent != lobby.transform && !l.transform.IsChildOf(lobby.transform)) { l.transform.SetParent(lobby.transform, true); l.Home(); } }
        /// Pociag znika (omdlenie, skok do innej jaskini): rzeczy z lobby wracaja na miejsce, reszta przepada
        public void Clear()
        {
            foreach (var l in load) { if (!l) continue; l.rb.isKinematic = false; l.rb.interpolation = RigidbodyInterpolation.Interpolate; if (l.life) { l.transform.SetParent(train.game.lobby.transform, true); l.Home(); } else Object.Destroy(l.gameObject); }
            load.Clear(); inHand = null; var hand = train.game.lobby.life.hand;
            foreach (var l in Object.FindObjectsByType<Loose>(FindObjectsSortMode.None)) if (l != hand && !l.Gone && train.Holds(l.rb.worldCenterOfMass)) { if (l.life) l.Home(); else Object.Destroy(l.gameObject); }
            Strays();
        }
    }
}
