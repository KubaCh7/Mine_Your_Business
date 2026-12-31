using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The ore bay test of NetSmoke:
    //     -netsmoke host|client -bay [-shots <folder>]     (host with -nomonster)
    // Ore is laid and thrown into the bay, pushed out of it and dropped out of the lobby. All of it has to be there
    // undamaged, also after a trip and for a client that joins later, and to count for the quota. Taken by hand it stays out.
    public sealed partial class NetSmoke
    {
        private const int BayPieces = 14;
        private bool bayRun;

        private static OreBay TheBay => FindFirstObjectByType<OreBay>();
        private static string BayText => TheBay ? "$" + TheBay.Value + " in " + TheBay.Pieces : "none";
        private static List<OreItem> InBay => Spawned<OreItem>().Where(o => o.Value > 0 && !o.IsCarried && TheBay.Holds(o.transform.position)).ToList();

        // The host writes what it reads, the client has to read the same and to see as many pieces in the bay.
        private IEnumerator SameBay(string point, int pieces)
        {
            yield return Meet("bay " + point, 240f);
            if (failed) yield break;
            if (Host)
            {
                yield return Until(() => TheBay.Pieces == pieces && InBay.Count == pieces, 6f, "bay " + point + ": " + pieces + " pieces lie in it");
                if (failed) yield break;
                Check(TheBay.Value == InBay.Sum(o => o.Value), "bay " + point + ": the screen shows their value, " + BayText);
                Write("BAY " + point + " " + BayText);
            }
            else
            {
                yield return Until(() => Read("host", "BAY " + point) != null, 30f, "bay " + point + ": the host has read it");
                if (failed) yield break;
                string theirs = Read("host", "BAY " + point);
                yield return Until(() => BayText == theirs && InBay.Count(o => Shown(o.NetworkObject)) == pieces, 6f, "bay " + point + ": the client sees the same, " + theirs);
                if (BayText != theirs) Step("  it reads " + BayText + " and sees " + InBay.Count);
            }
            yield return Meet("bay " + point + " done");
        }

        private IEnumerator LookAtBay(string picture, float aside = 0f)
        {
            var at = TheBay.transform;
            Stand(at.TransformPoint(aside, 0f, -4.2f), at.position);
            LookAt(at.TransformPoint(0f, 1f, 1f));
            yield return Wait(.6f);
            yield return Snap(picture);
        }

        private IEnumerator BayHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && TheBay, 90f, "the host sees 2 players and the ore bay");
            if (failed) yield break;
            var bay = TheBay.transform;
            GameServices.World.GetLobbyPlace(LobbyPlaces.OreBay, out var place, out float yaw);
            Check(Flat(bay.position, place) < .05f && Mathf.Abs(Mathf.DeltaAngle(bay.eulerAngles.y, yaw)) < .1f, "bay: it stands at its place " + Text(bay.position));
            yield return LookAtBay("bay_1_empty");
            yield return SameBay("empty", 0);
            if (failed) yield break;

            // ---------- in it, whole ----------
            var all = new List<OreItem>();
            for (int i = 0; i < BayPieces; i++)
            {
                int type = i % 2 == 0 ? GoldType : DiamondType;
                // Every third one flies at the back wall, much faster than what costs value elsewhere.
                bool thrown = i % 3 == 0;
                var from = bay.TransformPoint(.4f * (i - 6.5f), thrown ? .9f : .6f, thrown ? 0f : -.7f + .7f * (i % 3));
                var ore = PutOre(type, Weighing(type, 100 + 10 * i), from).GetComponent<OreItem>();
                all.Add(ore);
                if (thrown) ore.Throw(bay.forward * 12f);
                yield return Wait(.15f);
            }
            var worth = all.ToDictionary(o => o, o => o.Value);
            yield return Wait(3f);
            Check(all.All(o => o && o.IsSpawned && !o.Broken && o.Condition > .999f), "bay: nothing thrown into it was damaged");
            yield return SameBay("filled", BayPieces);
            if (failed) yield break;
            yield return LookAtBay("bay_2_filled");
            Check(Bill != null && Bill.Stash >= TheBay.Value, "bay: the quota counts it, stash " + (Bill != null ? Bill.Stash : -1) + " and bay " + TheBay.Value);

            // ---------- out of it by itself, or out of the lobby ----------
            all[1].Throw(-bay.forward * 9f + Vector3.up * 3f);
            all[2].ServerTeleport(bay.TransformPoint(0f, .4f, -3.5f));
            yield return Wait(3f);
            Check(all.All(o => o && o.IsSpawned && !o.Broken && TheBay.Holds(o.transform.position)), "bay: what left it without a hand is back");
            var lost = PutOre(GoldType, Weighing(GoldType, 650), new Vector3(-31f, LiftBottom - 20f, 30f)).GetComponent<OreItem>();
            all.Add(lost);
            worth[lost] = lost.Value;
            yield return Wait(3f);
            Check(lost && lost.IsSpawned && TheBay.Holds(lost.transform.position) && lost.Value == worth[lost], "bay: an ore that fell out of the lobby lies in it, whole");
            yield return SameBay("rescued", BayPieces + 1);
            if (failed) yield break;

            // ---------- a trip ----------
            var before = all.ToDictionary(o => o, o => o.transform.position);
            yield return QuickTrip(1);
            if (failed) yield break;
            yield return Wait(2f);
            float moved = all.Max(o => o ? Vector3.Distance(o.transform.position, before[o]) : 99f);
            Check(moved < .5f, "bay: after a trip every piece lies where it lay, at most " + moved.ToString("0.00", Plain) + " m off");
            Check(all.All(o => o && o.IsSpawned && o.Value == worth[o]), "bay: and is worth as much as before");
            yield return SameBay("home", BayPieces + 1);
            if (failed) yield break;
            yield return LookAtBay("bay_3_after_trip", 1.5f);

            // ---------- somebody joins later ----------
            yield return Until(() => Players == 1, 60f, "bay: the client left");
            yield return Until(() => Players == 2, 60f, "bay: the client came back");
            if (failed) yield break;
            yield return SameBay("joined", BayPieces + 1);
            if (failed) yield break;

            // ---------- taken by hand ----------
            var taker = Hands(Other().Body);
            Stand(bay.TransformPoint(3.6f, 0f, -4.2f), bay.position);
            yield return Wait(.5f);
            var taken = all[0];
            taken.ServerInteract(Other().ClientId);
            yield return Until(() => taken.IsCarried && TheBay.Pieces == BayPieces, 3f, "bay: a piece in somebody's hands does not count in it");
            yield return Wait(.5f);
            taker.ServerReleaseCargo();
            yield return Wait(2f);
            Check(taken && taken.IsSpawned && !taken.IsCarried && !TheBay.Holds(taken.transform.position), "bay: carried out and put down it stays outside, at " + (taken ? Text(taken.transform.position) : "nowhere"));
            yield return SameBay("taken", BayPieces);
        }

        private IEnumerator BayClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && TheBay, 30f, "the client stands in the lobby and sees the ore bay");
            if (failed) yield break;
            foreach (var (point, pieces) in new[] { ("empty", 0), ("filled", BayPieces), ("rescued", BayPieces + 1), ("home", BayPieces + 1) })
            {
                yield return SameBay(point, pieces);
                if (failed) yield break;
            }
            yield return Wait(2f);
            connection.Leave();
            yield return Until(InMenu, 15f, "bay: the client is in the menu");
            yield return Wait(3f);
            yield return Join("second join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && TheBay, 30f, "bay: the client is in the lobby again");
            if (failed) yield break;
            Stand(TheBay.transform.TransformPoint(0f, 0f, -3.8f), TheBay.transform.position);
            Self.GetComponent<Player.PlayerInteractor>().GripLocked = true;
            yield return Wait(1f);
            yield return SameBay("joined", BayPieces + 1);
            if (failed) yield break;
            yield return LookAtBay("bay_4_client");
            yield return SameBay("taken", BayPieces);
        }
    }
}
