using System.Collections;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The crystal test of NetSmoke: two instances bring the big crystal home together.
    //     -netsmoke host|client -day -crystal -nomonster [-shift <seconds>] [-port <n>] [-out <folder>] [-shots <folder>]
    // The cave holds one big crystal and is still worth its pool. The host drags it alone and is slow and loud, the client
    // takes the other side. Both are moved into the train with it, ride home, walk with it over the square, then the client
    // lets go and the host has to drag it again, and at last it lies in the lobby.
    public sealed partial class NetSmoke
    {
        // Close enough for two hands on one crystal, facing the same way in the aisle of the first car.
        private static readonly Vector3 CrystalHostSeat = new Vector3(-2.24f, 1.13f, 0f), CrystalClientSeat = new Vector3(-4.3f, 1.13f, 0f);
        private bool crystalRun;
        private float crystalOff;
        private int crystalFrames;
        private string crystalWhen = "";

        private static ICrystal BigOne => Spawned<ICrystal>().FirstOrDefault();
        private static Vector3 BigAt => ((Component)BigOne).transform.position;

        private static float MetresPerSecond(Vector3 from, float seconds) => Flat(Self.position, from) / seconds;

        // How far the crystal is from the middle between the two bodies, as this machine draws it on the way home.
        private IEnumerator WatchCrystal()
        {
            var frame = new WaitForEndOfFrame();
            while (!(Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement) && !failed)
            {
                if (Application.isBatchMode) yield return null;
                else yield return frame;
                if (!(Stage(TrainStage.Leaving, false) || Stage(TrainStage.Arriving, false)) || BigOne is not { Paired: true } || Other() == null) continue;
                crystalFrames++;
                float off = Vector3.Distance(BigAt, (Self.position + Other().Body.position) * .5f + Vector3.up * 1.05f);
                if (off <= crystalOff) continue;
                crystalOff = off;
                var rider = Other().Body.GetComponent<PlatformRider>();
                crystalWhen = Line.Stage + " " + (Line.Now - Line.StageStart).ToString("0.00", Plain) + " s, cave " + GameServices.World.CaveReady + ", floors " + Platforms.Riding +
                              " and " + (rider ? rider.Platform : -1) + ", crystal " + Text(BigAt) + ", players " + Text(Self.position) + " and " + Text(Other().Body.position);
            }
        }

        private IEnumerator TakeCrystal(System.Func<bool> done)
        {
            var hand = Self.GetComponent<MineYourBusiness.Player.PlayerInteractor>();
            for (int i = 0; i < 6 && !done(); i++)
            {
                LookAt(BigAt);
                yield return Wait(.3f);
                hand.GripLocked = true;
                yield return RightClick();
                yield return Wait(.7f);
            }
        }

        // The direction with the most free floor, for a few steps.
        private static float FreeYaw(Vector3 from)
        {
            float best = 0f, yaw = 0f;
            for (int i = 0; i < 24; i++)
            {
                var way = Quaternion.AngleAxis(i * 15f, Vector3.up) * Vector3.forward;
                float free = Physics.SphereCast(from + Vector3.up * 1.1f, .5f, way, out var hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 8f;
                if (free <= best) continue;
                best = free;
                yaw = i * 15f;
            }
            return yaw;
        }

        private IEnumerator CrystalHost()
        {
            Devices();
            Player.PlayerLook.Unattended = Application.isBatchMode;
            int drags = 0;
            GameEvents.NoiseMade += noise => { if (noise.Kind == NoiseKind.CrystalDrag) drags++; };
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Seat(CrystalHostSeat);
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady && Veins.Placed, 150f,
                "the shift has begun and the ores stand");
            if (failed) yield break;

            // ---------- in the cave ----------
            Check(Veins.Crystal && Veins.CrystalPlace.HasValue, "the cave holds a big crystal");
            if (!Veins.Crystal) yield break;
            var place = Veins.CrystalPlace.Value;
            var cargo = Veins.Crystal.GetComponent<ICargo>();
            int sum = Spawned<IOreDeposit>().Sum(r => r.Value) + cargo.Value;
            Check(cargo.OreTypeId == OreCatalog.Main.HeavyTypeId && cargo.Value == place.Ore.Value, "it weighs " + cargo.WeightKg.ToString("0.0", Plain) + " kg and is worth $" + cargo.Value);
            Check(sum <= Veins.Pool && sum >= Veins.Pool * .98f - 1f, "with it the cave is worth $" + sum + " of $" + Veins.Pool);
            yield return Wait(1.5f);
            Check(Vector3.Distance(BigAt, place.Spot.Position) < 1f && cargo.Value == place.Ore.Value, "it lies whole at its place, " + place.Spot.Distance.ToString("0", Plain) + " m from the train");
            var body = GameServices.LocalBody;
            body.Teleport(place.Stand + Vector3.up * .08f, 0f);
            yield return Wait(.5f);
            yield return Grab();
            LookAt(BigAt);
            yield return Wait(.6f);
            yield return Snap("crystal_1_found");
            Check(BigOne.Buried && !cargo.IsCarried, "it is stuck in the rock");
            yield return TakeCrystal(() => cargo.IsCarried);
            Check(!cargo.IsCarried, "nobody can take it before it is dug out");
            int swings = 0;
            for (; swings < 25 && BigOne.Buried; swings++)
            {
                yield return Grab();
                LookAt(BigAt);
                yield return Click();
                yield return Wait(.8f);
                if (swings == 3) yield return Snap("crystal_1_digging");
            }
            Check(!BigOne.Buried, "it came loose after " + swings + " swings");
            if (BigOne.Buried) yield break;
            yield return Wait(1.5f);
            Check(cargo.Value == place.Ore.Value && Vector3.Distance(BigAt, place.Spot.Position) < 1.6f, "digging did not damage it");
            yield return Snap("crystal_1_loose");
            yield return TakeCrystal(() => cargo.IsCarried);
            Check(cargo.IsCarried && !BigOne.Paired, "one player holds it alone");
            if (!cargo.IsCarried) yield break;
            body.LookAt(FreeYaw(Self.position), 10f);
            yield return Wait(.6f);
            var from = Self.position;
            Walk(true);
            yield return Wait(4f);
            float alone = MetresPerSecond(from, 4f);
            yield return Snap("crystal_2_dragged");
            Walk(false);
            Check(alone > .1f && alone < 1.5f, "alone it is slow: " + alone.ToString("0.00", Plain) + " m/s");
            Check(drags > 0 || alone * 4f < .9f, "dragging makes a noise (" + drags + ")");
            Mark("join");
            yield return Until(() => BigOne.Paired, 30f, "the client helps");
            if (failed) yield break;
            yield return Wait(1f);
            Mark("paired");
            yield return Until(() => Marked("client", "seen"), 20f, "the client has looked");

            // ---------- the way home ----------
            Mark("aboard");
            Seat(CrystalHostSeat);
            yield return Wait(2f);
            Check(BigOne.Paired && GameServices.World.InTrain(BigAt), "moved into the train both still hold it");
            StartCoroutine(WatchCrystal());
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby(), Day.SecondsLeft + 120f, "home, settlement");
            if (failed) yield break;
            yield return Wait(1f);
            Check(BigOne != null && BigOne.Paired && cargo.IsCarried, "after the ride both still hold it");
            Check(crystalFrames > 60 && crystalOff < 1.2f, "on the ride it stays in the hands on the host, at most " + crystalOff.ToString("0.00", Plain) + " m off in " + crystalFrames + " frames (" + crystalWhen + ")");
            if (BigOne == null) yield break;

            // ---------- over the square ----------
            FindRange();
            var side = Vector3.Cross(Vector3.up, throwWay);
            Mark("square");
            Stand(throwFrom - side * .95f, throwFrom - side * .95f + throwWay);
            yield return Until(() => Marked("client", "onsquare"), 10f, "the client stands on the square");
            yield return Wait(1f);
            Check(BigOne.Paired, "on the square both still hold it");
            Mark("walk");
            from = Self.position;
            Walk(true);
            yield return Wait(2.5f);
            float together = MetresPerSecond(from, 2.5f);
            yield return Snap("crystal_4_together");
            Walk(false);
            Check(BigOne.Paired && together > alone * 1.8f, "together it is faster: " + together.ToString("0.00", Plain) + " m/s");
            yield return Until(() => Marked("client", "letgo"), 20f, "the client let go");
            yield return Until(() => !BigOne.Paired, 5f, "the host is alone with it again");
            Check(cargo.IsCarried, "it is still in the host's hands");
            Drop();
            yield return Until(() => !cargo.IsCarried, 5f, "the host put it down");
            yield return Wait(2f);
            Check(Mathf.Abs(BigAt.y - Floor(Self.position).y) < 1.2f && cargo.Value == place.Ore.Value, "it lies in the lobby and has lost nothing, $" + cargo.Value);
            Write("LYING " + Numbers(BigAt));
            yield return Until(() => Marked("client", "compared"), 20f, "the client has compared the place");
        }

        private IEnumerator CrystalClient()
        {
            Devices();
            Player.PlayerLook.Unattended = Application.isBatchMode;
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 30f, "the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Seat(CrystalClientSeat);
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 150f, "the shift has begun");
            if (failed) yield break;
            yield return Until(() => BigOne != null, 20f, "the client has the big crystal too");
            if (failed) yield break;
            yield return Until(() => Marked("host", "join"), 60f, "the host asks for help");
            if (failed) yield break;
            var body = GameServices.LocalBody;
            bool room = Beside(BigAt, out var stand);
            Check(room, "there is room for a second player at the crystal");
            if (!room) yield break;
            body.Teleport(stand, 0f);
            yield return Wait(.6f);
            yield return Grab();
            yield return TakeCrystal(() => BigOne.Paired);
            Check(BigOne.Paired && body.HeavyLoad, "the client holds the other side");
            yield return Until(() => Marked("host", "paired"), 20f, "the host sees it too");
            LookAt(OtherPosition() + Vector3.up * 1.2f);
            yield return Wait(.5f);
            yield return Snap("crystal_3_both");
            Mark("seen");
            yield return Until(() => Marked("host", "aboard"), 20f, "all aboard");
            Seat(CrystalClientSeat);
            StartCoroutine(WatchCrystal());
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby() && !GameServices.World.CaveReady, Day.SecondsLeft + 120f, "home, settlement");
            if (failed) yield break;
            yield return Wait(1f);
            Check(BigOne != null && BigOne.Paired && body.HeavyLoad, "after the ride the client still holds it");
            Check(crystalFrames > 60 && crystalOff < 1.2f, "on the ride it stays in the hands on the client, at most " + crystalOff.ToString("0.00", Plain) + " m off in " + crystalFrames + " frames (" + crystalWhen + ")");
            yield return Until(() => Marked("host", "square"), 20f, "over the square");
            if (failed) yield break;
            FindRange();
            var side = Vector3.Cross(Vector3.up, throwWay);
            Stand(throwFrom + side * .95f, throwFrom + side * .95f + throwWay);
            yield return Wait(.3f);
            Mark("onsquare");
            yield return Until(() => Marked("host", "walk"), 20f, "both walk");
            Walk(true);
            yield return Wait(2.5f);
            Walk(false);
            yield return Wait(1.2f);
            Drop();
            yield return Until(() => !BigOne.Paired, 5f, "the client let go");
            Mark("letgo");
            yield return Until(() => Read("host", "LYING") != null, 30f, "the host put it down");
            if (failed) yield break;
            yield return Wait(.5f);
            Check(Vector3.Distance(BigAt, Parse(Read("host", "LYING"))) < .2f, "both machines see it at the same place");
            Mark("compared");
        }
    }
}
