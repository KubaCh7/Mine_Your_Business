using System.Collections.Generic;
using CaveTest;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player
{
    // The own player in a mirror: the whole miner with its tool, as the others see it. The body the owner looks down at
    // has no head and no arms, so a second miner takes its pose. It is drawn only while a mirror draws.
    internal sealed class MinerReflection
    {
        private readonly Miner miner;
        private readonly Transform[] from, to;
        private readonly List<Renderer> found = new(), hidden = new();

        internal Miner Miner => miner;

        internal static MinerReflection Create(Miner own, Transform player, bool cave)
        {
            var miner = Miner.Create("Body (mirror)", player, cave);
            return miner ? new MinerReflection(miner, own) : null;
        }

        private MinerReflection(Miner miner, Miner own)
        {
            this.miner = miner;
            miner.enabled = false;
            miner.GetComponent<Animator>().enabled = false;
            foreach (var part in miner.parts)
            {
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.updateWhenOffscreen = true;
                part.gameObject.layer = 2;
                part.forceRenderingOff = true;
            }
            // Both come from the same prefab, so the bones match by their path.
            var sources = new List<Transform>();
            var targets = new List<Transform>();
            Pair(own.pose.hips, miner.pose.hips, sources, targets);
            from = sources.ToArray();
            to = targets.ToArray();
        }

        private static void Pair(Transform a, Transform b, List<Transform> sources, List<Transform> targets)
        {
            sources.Add(a);
            targets.Add(b);
            foreach (Transform child in b)
            {
                var twin = a.Find(child.name);
                if (twin) Pair(twin, child, sources, targets);
            }
        }

        internal void Copy()
        {
            for (int i = 0; i < from.Length; i++)
            {
                from[i].GetLocalPositionAndRotation(out var position, out var rotation);
                to[i].SetLocalPositionAndRotation(position, rotation);
            }
        }

        internal void Show(bool on)
        {
            foreach (var part in miner.parts) part.forceRenderingOff = !on;
        }

        // The hands in front of the camera do not belong in the mirror. What they carry is moved to the reflection.
        internal void Hide(Transform view, Transform keep)
        {
            hidden.Clear();
            view.GetComponentsInChildren(false, found);
            foreach (var part in found)
            {
                if (part.forceRenderingOff || keep && part.transform.IsChildOf(keep)) continue;
                part.forceRenderingOff = true;
                hidden.Add(part);
            }
        }

        internal void Restore()
        {
            foreach (var part in hidden)
                if (part) part.forceRenderingOff = false;
            hidden.Clear();
        }

        internal void Dispose()
        {
            if (miner) Object.Destroy(miner.gameObject);
        }
    }
}
