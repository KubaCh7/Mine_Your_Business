using System.Collections;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The faces of the players, seen from the other machine.
    //     -netsmoke host|client -faces -shots <folder> [-port <n>] [-out <folder>]     (client with -look 0 to 3)
    // The client puts on one expression after another, the host checks that it arrives and that the face really moves,
    // and takes a picture of each. Then the reasons themselves: a voice, a blow, a win, a loss, a fall, death.
    public sealed partial class NetSmoke
    {
        private bool facesRun;

        // A movement each expression cannot do without.
        private static (FaceMood mood, string part, float least)[] FaceList => new[]
        {
            (FaceMood.Calm, FaceShapes.Jaw, 0f), (FaceMood.Scared, FaceShapes.Worried, 80f), (FaceMood.Terror, FaceShapes.Jaw, 80f),
            (FaceMood.Pain, FaceShapes.Angry, 80f), (FaceMood.Weak, FaceShapes.Frown, 80f), (FaceMood.Drunk, FaceShapes.Skew, 80f),
            (FaceMood.Tired, FaceShapes.Worried, 60f), (FaceMood.Strain, FaceShapes.Angry, 80f), (FaceMood.Happy, FaceShapes.Smile, 80f),
            (FaceMood.Sad, FaceShapes.Frown, 80f), (FaceMood.Drinking, FaceShapes.Round, 70f), (FaceMood.Dazed, FaceShapes.RightOfLeft, 80f)
        };

        private static bool Shows(FaceMood mood) => OtherMiner && OtherMiner.Mood == mood && OtherMiner.ShownFace != null && OtherMiner.ShownFace.Mood == mood;

        private IEnumerator FacePicture(string name)
        {
            Aim(12f, 1f, 1.52f);
            yield return Wait(.35f);
            Aim(12f, 1f, 1.52f);
            yield return Wait(.1f);
            yield return Snap("face_" + name);
        }

        private IEnumerator FacesHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && TheShop && OtherMiner && OtherMiner.Body, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Until(() => Marked("client", "faces_ready"), 20f, "faces: the client is ready");
            if (failed) yield break;
            yield return Wait(.5f);
            foreach (var (mood, part, least) in FaceList)
            {
                Mark("faces_" + mood);
                yield return Until(() => Shows(mood), 4f, "faces: the host sees the client " + mood);
                if (failed) yield break;
                yield return Wait(.7f);
                float weight = OtherMiner.ShownFace.Weight(part);
                Check(weight >= least, "faces: " + mood + " moves " + part + " to " + weight.ToString("0", Plain));
                yield return FacePicture(mood.ToString().ToLowerInvariant());
            }
            Mark("faces_real");
            yield return Until(() => Shows(FaceMood.Calm), 6f, "faces: the client is calm again");
            if (failed) yield break;

            // A voice, as this machine would hear it.
            float widest = 0f;
            OtherMiner.TestVoice = .8f;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                widest = Mathf.Max(widest, OtherMiner.ShownFace.Weight(FaceShapes.Jaw));
                yield return null;
            }
            Check(widest > 45f, "faces: the voice opens the mouth to " + widest.ToString("0", Plain));
            yield return FacePicture("talking");
            OtherMiner.TestVoice = 0f;
            yield return Wait(.6f);
            Check(OtherMiner.ShownFace.Weight(FaceShapes.Jaw) < 5f, "faces: the mouth closes after the voice");
            OtherMiner.TestVoice = null;

            // A blow.
            Other().ServerTakeDamage(20, DeathCause.Other);
            yield return Until(() => Shows(FaceMood.Pain), 2f, "faces: a blow hurts");
            yield return Until(() => Shows(FaceMood.Calm), 5f, "faces: the pain passes");
            // Luck and a fall come from the client's own machine.
            foreach (var (step, mood) in new[] { ("won", FaceMood.Happy), ("lost", FaceMood.Sad), ("thrown", FaceMood.Terror) })
            {
                Mark("faces_" + step);
                yield return Until(() => Shows(mood), 4f, "faces: " + step + " looks " + mood);
                if (step == "thrown") yield return Until(() => Shows(FaceMood.Dazed), 5f, "faces: after the fall it is dazed");
                yield return Until(() => Shows(FaceMood.Calm), 16f, "faces: calm after " + step);
                if (failed) yield break;
            }
            Other().ServerKill(DeathCause.Other);
            yield return Until(() => Shows(FaceMood.Dead), 3f, "faces: a dead player has a dead face");
            yield return Wait(1.6f);
            var head = OtherMiner.Body.pose.head.position;
            StandAt(head + new Vector3(.9f, -head.y + .06f, .5f), head);
            yield return Wait(.5f);
            yield return Snap("face_dead");
            Mark("faces_done");
            yield return Until(() => Players == 1, 20f, "the client left");
            connection.Leave();
        }

        private IEnumerator FacesClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && TheShop && MinerOf(Self) && MinerOf(Self).Body, 30f, "the client stands in the lobby");
            if (failed) yield break;
            var place = AtShop(-1.2f, -5.4f);
            place.y = .06f;
            GameServices.LocalBody.Teleport(place, 180f);
            yield return Wait(1f);
            var me = MinerOf(Self);
            me.TestMood = FaceMood.Calm;
            Mark("faces_ready");
            foreach (var (mood, _, _) in FaceList)
            {
                yield return Until(() => Marked("host", "faces_" + mood), 20f, "faces: the host asks for " + mood);
                if (failed) yield break;
                me.TestMood = mood;
            }
            yield return Until(() => Marked("host", "faces_real"), 20f, "faces: the host has seen them all");
            if (failed) yield break;
            me.TestMood = null;
            yield return Until(() => Marked("host", "faces_won"), 30f, "faces: time to win");
            GameEvents.RaiseLuckTurned(Self.position + Vector3.right, true);
            yield return Until(() => Marked("host", "faces_lost"), 30f, "faces: time to lose");
            GameEvents.RaiseLuckTurned(Self.position + Vector3.right, false);
            yield return Until(() => Marked("host", "faces_thrown"), 30f, "faces: time to fall");
            GameServices.LocalBody.Tumble(Vector3.up * 3.5f + Vector3.forward * 2f);
            yield return Until(() => Marked("host", "faces_done"), 60f, "faces: the host is done");
            connection.Leave();
            yield return Wait(1f);
        }
    }
}
