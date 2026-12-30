using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // -netsmoke host|client -contact [-shots <folder>], also with -batchmode
    // Players do not walk through each other. First the host walks against the client, then the client against the host:
    // it is stopped, the one who stands is not moved, after a moment it squeezes past, out of the same place it walks
    // freely, and on a narrow beam high up nobody falls.
    public sealed partial class NetSmoke
    {
        // Steps away from lobby place 0: where one stands and where the other one starts.
        private static readonly Vector2 ContactStand = new Vector2(-3.6f, .8f), ContactStart = new Vector2(-5f, -.6f);
        private const float BeamHeight = 40f;
        private bool contactRun;

        private static Vector3 ContactWay
        {
            get { var way = At(ContactStand) - At(ContactStart); way.y = 0f; return way.normalized; }
        }

        private static Vector3 BeamStand => At(ContactStand) + Vector3.up * BeamHeight;

        // A beam one metre wide. Every machine has its own, like the rest of the world.
        private static void Beam()
        {
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beam.name = "Contact beam";
            beam.transform.SetPositionAndRotation(BeamStand + Vector3.down * .3f, Quaternion.LookRotation(ContactWay));
            beam.transform.localScale = new Vector3(1f, .5f, 14f);
            Physics.SyncTransforms();
        }

        private static float ContactYaw => Quaternion.LookRotation(ContactWay).eulerAngles.y;

        // How far this body has come along the way, measured from the one who stands.
        private static float Past => Vector3.Dot(Self.position - OtherPosition(), ContactWay);

        private IEnumerator Go(float seconds, float[] seen, params Key[] down)
        {
            seen[0] = float.MaxValue;
            Keep(down);
            for (float end = Time.time + seconds; Time.time < end;)
            {
                yield return null;
                seen[0] = Mathf.Min(seen[0], Flat(Self.position, OtherPosition()));
            }
        }

        private IEnumerator Walker(string mate)
        {
            var body = GameServices.LocalBody;
            var seen = new float[1];
            yield return Until(() => Marked(mate, "stands " + mode) && Flat(OtherPosition(), At(ContactStand)) < .1f, 30f, "contact: the other one stands in its place");
            if (failed) yield break;
            var there = OtherPosition();
            foreach (bool run in new[] { false, true })
            {
                string how = run ? "running" : "walking";
                Keep();
                body.Teleport(At(ContactStart), ContactYaw);
                yield return Wait(.6f);
                yield return Grab();
                yield return Go(run ? .7f : 1f, seen, run ? new[] { Key.W, Key.LeftShift } : new[] { Key.W });
                Check(seen[0] > .55f && seen[0] < .75f && Past < 0f, "contact: " + how + " it is stopped in front of the other one, " + seen[0].ToString("0.00", Plain) + " m between them");
                if (!run) yield return Snap(mode + "_contact");
                yield return Go(2.8f, seen, Key.W);
                Check(Past > .6f, "contact: " + how + " on, it squeezes past, " + Past.ToString("0.00", Plain) + " m behind the other one");
                Keep();
                Check(Vector3.Distance(OtherPosition(), there) < .06f, "contact: the one who stands was not moved");
            }

            body.Teleport(there, ContactYaw);
            yield return Wait(.6f);
            yield return Grab();
            yield return Go(.6f, seen, Key.W);
            Keep();
            Check(Past > 1.2f, "contact: out of the same place it walks freely, " + Past.ToString("0.00", Plain) + " m in 0.6 s");

            // Falls against the other one, gets up next to or inside it, and can still walk on.
            body.Teleport(there - ContactWay * .9f, ContactYaw);
            yield return Wait(.6f);
            Self.GetComponent<Player.PlayerMovement>().Tumble(ContactWay * 3f + Vector3.up);
            yield return Until(() => body.Down, 3f, "contact: it falls");
            yield return Until(() => !body.Down, 20f, "contact: it is up again");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Vector3.Distance(OtherPosition(), there) < .06f, "contact: the fall did not move the other one");
            body.LookAt(ContactYaw, 0f);
            yield return Grab();
            var from = Self.position;
            float apart = Flat(from, OtherPosition());
            yield return Go(2.8f, seen, Key.W);
            Keep();
            Check(Flat(Self.position, from) > 1.2f, "contact: up again, " + apart.ToString("0.00", Plain) + " m from the other one, it walks on, " +
                Flat(Self.position, from).ToString("0.00", Plain) + " m");

            // High up, a little beside the middle, so that sliding round the other one would lead off the beam.
            Mark("beam " + mode);
            yield return Until(() => Marked(mate, "high " + mode) && Vector3.Distance(OtherPosition(), BeamStand) < .3f, 20f, "contact: the other one stands on the beam");
            if (failed) yield break;
            var side = Vector3.Cross(Vector3.up, ContactWay);
            foreach (float off in new[] { .12f, -.2f })
            {
                body.Teleport(BeamStand - ContactWay * 1.8f + side * off, ContactYaw);
                yield return Wait(.6f);
                yield return Grab();
                yield return Go(3f, seen, Key.W);
                Keep();
                yield return Wait(.3f);
                Check(Mathf.Abs(Self.position.y - BeamStand.y) < .3f && Past > .3f, "contact: on the beam it gets past and nobody falls, " +
                    Past.ToString("0.00", Plain) + " m behind the other one, " + (Self.position.y - BeamStand.y).ToString("0.00", Plain) + " m up or down");
            }
            Check(Mathf.Abs(OtherPosition().y - BeamStand.y) < .3f, "contact: the other one is still on the beam");
            body.Teleport(At(ContactStart), ContactYaw);
            Mark("through " + mode);
        }

        private IEnumerator Stander(string mate)
        {
            var body = GameServices.LocalBody;
            body.Teleport(At(ContactStand), ContactYaw);
            yield return Wait(1f);
            var place = Self.position;
            Mark("stands " + mate);
            yield return Until(() => Marked(mate, "beam " + mate), 90f, "contact: the other one is through on the ground");
            if (failed) yield break;
            Check(Vector3.Distance(Self.position, place) < .03f, "contact: this body was not moved by the other one");
            body.Teleport(BeamStand, ContactYaw);
            yield return Wait(1f);
            Mark("high " + mate);
            yield return Until(() => Marked(mate, "through " + mate), 60f, "contact: the other one is through on the beam");
            Check(Vector3.Distance(Self.position, BeamStand) < .3f, "contact: this body still stands on the beam");
        }

        private IEnumerator ContactHost()
        {
            Devices();
            Player.PlayerLook.Unattended = Application.isBatchMode;
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;
            float nearest = float.MaxValue;
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < i; j++) nearest = Mathf.Min(nearest, Flat(Place(i), Place(j)));
            Check(nearest > .7f, "contact: the four starting places are " + nearest.ToString("0.00", Plain) + " m apart or more");
            yield return Wait(1f);
            Beam();
            yield return Walker("client");
            if (failed) yield break;
            yield return Stander("client");
            Mark("done");
            yield return Wait(3f);
        }

        private IEnumerator ContactClient()
        {
            Devices();
            Player.PlayerLook.Unattended = Application.isBatchMode;
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return Wait(1f);
            Beam();
            yield return Stander("host");
            if (failed) yield break;
            yield return Walker("host");
            yield return Until(() => Marked("host", "done"), 30f, "the host is done");
        }
    }
}
