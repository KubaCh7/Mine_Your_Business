using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Ore as a stake. Whatever ore lies on the low green table beside the wheel is worth its price, and E on a field
    // of the felt puts all of it on that field. It stays where it lies. After a win the crew keeps it and gets the
    // winnings as chips, after a loss the house takes it. While the wheel spins nobody can take it away.
    // The table is made in code when the prefab wakes up, out of the materials of the prefab.
    public sealed partial class RouletteTable : IOreStand
    {
        // In the space of the roulette table, at the end where the wheel is.
        private static readonly Vector3 StandAt = new(-2.95f, .5f, -.35f);   // the middle of the top
        private const float StandWide = 1.6f, StandDeep = 1.5f, StandRim = .06f, StandPile = 1.2f;
        private const float ScanEvery = .25f;

        private readonly NetworkVariable<int> oreWorth = new();    // what lies on the stand, while the wheel spins what is at stake
        private readonly NetworkVariable<int> oreField = new(RouletteLayout.Nothing);
        private readonly List<OreItem> staked = new();             // host: taken into the running spin
        private readonly List<OreItem> cashOnStand = new();
        private static readonly RaycastHit[] below = new RaycastHit[16];
        private PixelPlate orePlate;
        private GameObject oreToken;
        private Material felt;
        private float scanAt;

        internal int OreWorth => oreWorth.Value;
        internal int OreField => oreField.Value;
        internal Vector3 StandTop => transform.TransformPoint(StandAt);

        // With chips in the rack E goes on placing chips once the ore has its field. Without any it moves the ore.
        private bool StakesOre(int field) => field >= 0 && field < RouletteLayout.Fields && OreWorth > 0 &&
                                             (OreField < 0 || OreField != field && Credit < Mathf.Max(1, ChipSize));

        private void OreSpawned()
        {
            GameServices.OreStand = this;
            oreWorth.OnValueChanged += SumChanged;
            oreField.OnValueChanged += OreMoved;
        }

        private void OreDespawned()
        {
            if (ReferenceEquals(GameServices.OreStand, this)) GameServices.OreStand = null;
            oreWorth.OnValueChanged -= SumChanged;
            oreField.OnValueChanged -= OreMoved;
            staked.Clear();
        }

        private void OreMoved(int before, int now)
        {
            dirty = true;
            if (now >= 0) Hear("chip_lay", .8f);
        }

        // ---------- where it is put down ----------

        // The point of the top under the crosshair, in the space of the table.
        private bool OnStand(Vector3 from, Vector3 along, float reach, out Vector3 point)
        {
            point = default;
            if (along.y > -.01f) return false;
            float far = (StandAt.y - from.y) / along.y;
            if (far <= 0f || far > reach) return false;
            point = from + along * far;
            return Mathf.Abs(point.x - StandAt.x) < StandWide / 2f && Mathf.Abs(point.z - StandAt.z) < StandDeep / 2f;
        }

        public bool OrePlace(Vector3 from, Vector3 direction, float reach, float radius, out Vector3 middle)
        {
            middle = default;
            if (!IsSpawned || !OnStand(transform.InverseTransformPoint(from), transform.InverseTransformDirection(direction), reach, out var point)) return false;
            float x = Mathf.Max(0f, StandWide / 2f - StandRim - radius), z = Mathf.Max(0f, StandDeep / 2f - StandRim - radius);
            point.x = StandAt.x + Mathf.Clamp(point.x - StandAt.x, -x, x);
            point.z = StandAt.z + Mathf.Clamp(point.z - StandAt.z, -z, z);
            // On top of what lies there already.
            float height = StandPile + .2f, free = height - radius;
            int count = Physics.SphereCastNonAlloc(transform.TransformPoint(point + Vector3.up * height), radius, Vector3.down, below, height, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (below[i].distance <= 0f || below[i].collider is CharacterController) return false;
                free = Mathf.Min(free, below[i].distance);
            }
            middle = transform.TransformPoint(point + Vector3.up * (height - free + .03f));
            return true;
        }

        // ---------- the host decides ----------

        private bool LiesOnStand(OreItem ore)
        {
            if (!ore || !ore.IsSpawned || ore.IsCarried || ore.Broken) return false;
            var at = transform.InverseTransformPoint(ore.transform.position) - StandAt;
            return at.y > -.05f && at.y < StandPile && Mathf.Abs(at.x) < StandWide / 2f && Mathf.Abs(at.z) < StandDeep / 2f;
        }

        private void Scan()
        {
            scanAt = Time.time + ScanEvery;
            staked.Clear();
            cashOnStand.Clear();
            long worth = 0;
            foreach (var ore in OreItem.All)
            {
                if (!LiesOnStand(ore)) continue;
                if (ore.Amount > 0)
                {
                    if (ore.CanPickUp) cashOnStand.Add(ore);
                    continue;
                }
                if (ore.Value <= 0) continue;
                worth += ore.Value;
                staked.Add(ore);
            }
            oreWorth.Value = (int)System.Math.Min(worth, int.MaxValue);
            if (worth == 0) oreField.Value = RouletteLayout.Nothing;
            // Money tipped out of the trolley along with the ore buys chips, like everywhere else on the table.
            foreach (var cash in cashOnStand) ServerTakeCash(cash);
        }

        private void PledgeOre()
        {
            if (OreField < 0) staked.Clear();
            foreach (var ore in staked) ore.Pledged = true;
        }

        // What the ore brings on top of itself. The ore of a lost bet is gone.
        private long SettleOre(int n)
        {
            long won = 0;
            if (OreField >= 0 && OreWorth > 0)
            {
                bool hit = RouletteLayout.Covers(OreField, n);
                if (hit) won = (long)OreWorth * (RouletteLayout.Pays(OreField) - 1);
                OreSettledRpc(hit ? (int)System.Math.Min(won, int.MaxValue) : -OreWorth);
                if (!hit)
                {
                    foreach (var ore in staked)
                        if (ore && ore.IsSpawned) ore.ServerConsume();
                    oreWorth.Value = 0;
                }
            }
            FreeOre();
            return won;
        }

        private void FreeOre()
        {
            foreach (var ore in staked)
                if (ore && ore.IsSpawned) ore.Pledged = false;
            staked.Clear();
            oreField.Value = RouletteLayout.Nothing;
            scanAt = 0f;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void OreSettledRpc(int dollars) =>
            OrePopup.Show(StandTop + Vector3.up * .6f, (dollars > 0 ? "+$" : "-$") + Mathf.Abs(dollars), dollars > 0 ? GameFont.Green : new Color(1f, .36f, .26f), 1.4f);

        // ---------- what everybody sees ----------

        private void BuildStand()
        {
            var wood = PaintOf("Tray");
            var steel = PaintOf("Tray leg");
            var gold = PaintOf("Carpet edge");
            felt = new Material(wood) { name = "Ore table felt" };
            felt.SetColor("_BaseColor", new Color(.07f, .30f, .17f));

            var stand = new GameObject("Ore table").transform;
            stand.SetParent(transform, false);
            stand.localPosition = new Vector3(StandAt.x, 0f, StandAt.z);
            float top = StandAt.y;
            Block(stand, "Top", new Vector3(0f, top - .06f, 0f), new Vector3(StandWide, .12f, StandDeep), wood, true);
            Block(stand, "Felt", new Vector3(0f, top - .001f, 0f), new Vector3(StandWide - 2f * StandRim, .006f, StandDeep - 2f * StandRim), felt, false);
            foreach (float side in new[] { -1f, 1f })
            {
                // A low edge, so nothing round rolls off.
                Block(stand, "Edge", new Vector3(side * (StandWide - StandRim) / 2f, top + .03f, 0f), new Vector3(StandRim, .06f, StandDeep), gold, true);
                Block(stand, "Edge", new Vector3(0f, top + .03f, side * (StandDeep - StandRim) / 2f), new Vector3(StandWide - 2f * StandRim, .06f, StandRim), gold, true);
                foreach (float end in new[] { -1f, 1f })
                    Block(stand, "Leg", new Vector3(side * .68f, (top - .12f) / 2f, end * .63f), new Vector3(.12f, top - .12f, .12f), steel, true);
                Block(stand, "Sign post", new Vector3(side * .5f, 1f, StandDeep / 2f + .03f), new Vector3(.05f, 1.1f, .05f), steel, false);
            }
            Block(stand, "Sign case", new Vector3(0f, 1.3f, StandDeep / 2f + .03f), new Vector3(1.38f, .55f, .05f), steel, false);
            // The chip button is a plate without a fixed text. It has not been painted yet.
            orePlate = Instantiate(chipPlate, stand);
            orePlate.name = "Ore sign";
            orePlate.Resize(104, 40);
            orePlate.transform.SetLocalPositionAndRotation(new Vector3(0f, 1.3f, StandDeep / 2f - .001f), Quaternion.identity);
            orePlate.transform.localScale = new Vector3(1.3f, .5f, 1f);

            // Lies on the field that the ore is on.
            var glow = marker.GetChild(0).GetComponent<Renderer>().sharedMaterial;
            oreToken = new GameObject("Ore token");
            oreToken.transform.SetParent(chipHolder, false);
            Block(oreToken.transform, "Plate", new Vector3(0f, .006f, 0f), new Vector3(.075f, .012f, .075f), gold, false);
            var nugget = Block(oreToken.transform, "Nugget", new Vector3(0f, .03f, 0f), Vector3.one * .034f, glow, false);
            nugget.localRotation = Quaternion.Euler(35f, 20f, 45f);
            oreToken.SetActive(false);
        }

        private Material PaintOf(string part) => transform.Find(part).GetComponent<Renderer>().sharedMaterial;

        private static Transform Block(Transform parent, string name, Vector3 position, Vector3 size, Material material, bool solid)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            // Destroy would leave the collider in place until the end of the frame.
            if (!solid) DestroyImmediate(block.GetComponent<Collider>());
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            block.GetComponent<Renderer>().sharedMaterial = material;
            return block.transform;
        }

        private void PaintOre()
        {
            var amber = TermTheme.Amber;
            var c = orePlate.C;
            c.Clear(amber.Back);
            c.Box(0, 0, c.W, 13, amber.Deep);
            c.Mid(3, "PLACE ORE HERE", amber.Pale);
            c.Mid(17, "$" + OreWorth, OreWorth > 0 ? amber.Pale : amber.Mid);
            c.Mid(28, OreWorth == 0 ? "NO ORE" : OreField < 0 ? "PICK A FIELD" : "ON " + RouletteLayout.Name(OreField).ToUpperInvariant(), OreWorth > 0 ? amber.Ink : amber.Mid);
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            orePlate.Show();

            oreToken.SetActive(OreField >= 0);
            if (OreField < 0) return;
            // Behind the number, the chips lie in front of it.
            var middle = RouletteLayout.Place(OreField).center;
            oreToken.transform.localPosition = new Vector3(middle.x - .02f * RouletteLayout.Scale, .004f, middle.y + .035f * RouletteLayout.Scale);
        }

        public override void OnDestroy()
        {
            if (felt) Destroy(felt);
            base.OnDestroy();
        }
    }
}
