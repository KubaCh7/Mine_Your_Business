using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The look of a stack of cash: one bundle of notes for every $100, the last one thinner. Built in code like the ores.
    internal static class CashStack
    {
        private const float Width = .32f, Depth = .15f, Bundle = .034f, Thinnest = .009f;
        private static Material[] paint;

        internal static Material[] Materials(Material template)
        {
            if (paint != null && paint[0]) return paint;
            paint = new[]
            {
                OreShapes.Paint(template, new Color(.36f, .56f, .34f), 0f, .12f),
                OreShapes.Paint(template, new Color(.93f, .86f, .66f), 0f, .2f),
                OreShapes.Paint(template, new Color(.13f, .27f, .15f), 0f, .1f)
            };
            return paint;
        }

        private static float Height(int amount)
        {
            float height = amount / 100 * Bundle;
            return amount % 100 == 0 ? height : height + Mathf.Max(Thinnest, Bundle * (amount % 100) / 100f);
        }

        internal static Mesh Build(int amount)
        {
            var random = new System.Random(amount);
            var draft = new Draft();
            float low = -Height(amount) * .5f;
            for (int left = amount; left > 0; left -= 100)
            {
                float thick = left >= 100 ? Bundle : Mathf.Max(Thinnest, Bundle * left / 100f);
                float Loose(float by) => ((float)random.NextDouble() - .5f) * by;
                var turn = Quaternion.Euler(0f, Loose(5f), 0f);
                var middle = new Vector3(Loose(.012f), low + thick * .5f, Loose(.01f));
                // A thin gap between two bundles, so they can be counted.
                float notes = thick - .003f;
                draft.Box(0, middle, turn, new Vector3(Width, notes, Depth));
                draft.Box(1, middle, turn, new Vector3(Width * .17f, notes + .012f, Depth + .004f));
                // The print on the notes: a frame with a seal on both sides of the band.
                foreach (float side in new[] { -1f, 1f })
                {
                    draft.Box(2, middle + turn * new Vector3(side * Width * .29f, 0f, 0f), turn, new Vector3(Width * .33f, notes + .004f, Depth * .8f));
                    draft.Box(0, middle + turn * new Vector3(side * Width * .29f, 0f, 0f), turn, new Vector3(Width * .28f, notes + .007f, Depth * .66f));
                    draft.Box(2, middle + turn * new Vector3(side * Width * .29f, 0f, 0f), turn * Quaternion.Euler(0f, 45f, 0f),
                        new Vector3(Depth * .3f, notes + .010f, Depth * .3f));
                }
                low += thick;
            }
            return draft.Finish("Cash $" + amount, 3);
        }

        // Simple convex shape for physics.
        internal static Mesh Hull(int amount)
        {
            var draft = new Draft();
            draft.Box(0, Vector3.zero, Quaternion.identity, new Vector3(Width, Mathf.Max(.02f, Height(amount)), Depth));
            return draft.Finish("Cash hull", 1);
        }

        private sealed class Draft
        {
            private static readonly Vector3[] Sides = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            private readonly List<Vector3> points = new(), normals = new();
            private readonly List<int>[] triangles = { new(), new(), new() };

            internal void Box(int part, Vector3 middle, Quaternion turn, Vector3 size)
            {
                foreach (var side in Sides)
                {
                    var up = Mathf.Abs(side.y) > .5f ? Vector3.forward : Vector3.up;
                    var across = Vector3.Cross(up, side);
                    int first = points.Count;
                    for (int i = 0; i < 4; i++)
                    {
                        var corner = side + across * (i == 0 || i == 3 ? -1f : 1f) + up * (i < 2 ? -1f : 1f);
                        points.Add(middle + turn * Vector3.Scale(corner, size * .5f));
                        normals.Add(turn * side);
                    }
                    // Clockwise seen from outside.
                    triangles[part].AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                }
            }

            internal Mesh Finish(string name, int parts)
            {
                var mesh = new Mesh { name = name, subMeshCount = parts };
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                for (int i = 0; i < parts; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }

    // A stack of cash is carried, thrown and kept like an ore, so it is an OreItem of a kind of its own.
    // It has no value as ore, does not break, and says its amount through ICash.
    public sealed partial class OreItem : ICash
    {
        private const byte CashKind = byte.MaxValue;
        private readonly NetworkVariable<int> amount = new();
        private int setupCash;

        public int Amount => amount.Value;
        private bool IsCash => kind.Value == CashKind;
        int IOreInfo.Cash => amount.Value;

        // Host only, between Instantiate and Spawn, in place of ServerSetup.
        public void ServerSetupCash(int dollars)
        {
            setupCash = Mathf.Max(1, dollars);
            ServerSetup(CashKind, KgOf(setupCash), 1);
        }

        public void ServerTake() => ServerConsume();

        // Host only: a part of the stack is paid, the rest stays where it is.
        public void ServerSpend(int dollars)
        {
            if (!IsServer || !IsSpawned || dollars <= 0) return;
            if (dollars >= amount.Value)
            {
                ServerTake();
                return;
            }
            amount.Value -= dollars;
            weight.Value = KgOf(amount.Value);
            if (!IsCarried) body.WakeUp();
        }

        private static float KgOf(int dollars) => .4f + dollars * .001f;

        private void AmountChanged(int before, int now)
        {
            Dress(true);
            if (before > now && now > 0) OrePopup.Show(((IOreInfo)this).LabelPoint, "-$" + (before - now), new Color(1f, .36f, .26f), 1f);
        }

        private void DressCash(bool withCollider)
        {
            if (amount.Value <= 0) return;
            var old = look;
            look = CashStack.Build(amount.Value);
            model.GetComponent<MeshFilter>().sharedMesh = look;
            model.sharedMaterials = CashStack.Materials(Template);
            if (withCollider)
            {
                var hull = (MeshCollider)shape;
                var before = cashHull;
                cashHull = CashStack.Hull(amount.Value);
                hull.sharedMesh = null;
                hull.sharedMesh = cashHull;
                body.mass = 1f;
                body.ResetInertiaTensor();
                if (before) Destroy(before);
            }
            if (old) Destroy(old);
        }

        private Mesh cashHull;
    }
}
