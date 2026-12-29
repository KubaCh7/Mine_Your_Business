using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Network game: the helmet lamps of the other players. Each machine gives every other living miner a cheap copy
    /// of the lamp while the crew is in the cave: a beam on the rock ahead and a small glow around the miner, both
    /// without shadows. Without them a crewmate would be a black shape in the dark. The local player's own lamp is
    /// made in Player.Attach.
    public class CrewLamps : MonoBehaviour
    {
        public Game game; float next; readonly Dictionary<Transform, GameObject> lamps = new Dictionary<Transform, GameObject>(); readonly List<Transform> gone = new List<Transform>();
        void Update()
        {
            if (Time.time < next) return; next = Time.time + .4f; var self = game.player ? game.player.transform : null; bool dark = game.world && !game.busy; var all = PlayerRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i]; if (!p.Body || p.Body == self) continue; GameObject g; if (!lamps.TryGetValue(p.Body, out g) || !g) lamps[p.Body] = g = Make(p.Body);
                var own = p.Body.GetComponent<ILamp>(); bool on = dark && p.IsAlive && (own == null || own.LampOn); if (g.activeSelf != on) g.SetActive(on);
            }
            gone.Clear(); foreach (var k in lamps.Keys) if (!k) gone.Add(k); foreach (var k in gone) lamps.Remove(k);
        }
        static GameObject Make(Transform body)
        {
            var g = new GameObject("Helmet lamp (crew)"); g.transform.SetParent(body, false); g.transform.localPosition = new Vector3(0, 1.7f, .36f); g.transform.localRotation = Quaternion.Euler(7, 0, 0);
            // it starts in front of the helmet of the miner, otherwise it would burn out the face and the brim
            // the beam: tuned like the local lamp for the world's own shaders, and kept off the standard models, which it would burn out
            var l = g.AddComponent<Light>(); l.type = LightType.Spot; l.range = 30; l.spotAngle = 66; l.innerSpotAngle = 30; l.intensity = Player.Beam * .55f; l.color = new Color(1, .94f, .85f); l.shadows = LightShadows.None; l.cookie = Props.cookie; l.GetUniversalAdditionalLightData().renderingLayers = (uint)128;
            // the glow: lights the miner and the floor around, so the others see who is there
            var h = new GameObject("Glow"); h.transform.SetParent(g.transform, false); h.transform.localPosition = new Vector3(0, .25f, -.1f); var s = h.AddComponent<Light>(); s.type = LightType.Point; s.range = 6; s.intensity = 2; s.color = new Color(1, .88f, .72f); s.shadows = LightShadows.None;
            g.SetActive(false); return g;
        }
        void OnDestroy() { foreach (var g in lamps.Values) if (g) Destroy(g); }
    }
}
