using System;
using CaveTest;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player
{
    // The arms the player sees in front of the camera: sleeves, gloves and skin of the wardrobe miner.
    // FirstPersonRig still moves the hands. This only puts the bones of a second miner on its pivots, right after it.
    internal sealed class MinerArms
    {
        private static readonly string[] Seen = { "Body_Arms", "Body_Hands", "Top_", "Gloves_" };

        // The grip of FirstPersonRig in the space of its hands. The tool and the glass sit there.
        internal static readonly Vector3 Grip = new(0f, -.012f, .056f);

        // The left forearm held up to be looked at (spider fangs), seen from the eyes, in the direction of the body and
        // in the size of the hands. The eyes look down along its back.
        private static readonly Vector3 HeldWrist = new(.015f, -.365f, .31f), HeldElbow = new(-.035f, -.375f, .03f),
            HeldShoulder = new(-.2f, -.5f, -.14f);
        private const float RaiseSeconds = .22f;

        private readonly Transform space;
        private readonly Transform[] hands = new Transform[2], sleeves = new Transform[2];
        private readonly float upperLength, lowerLength;
        private readonly Miner miner;
        private readonly FirstPersonRig rig;
        private readonly Vector3[] upperScale = new Vector3[2];
        private float raise;

        internal Miner Miner => miner;
        // The hands are a small model close to the eyes: how small.
        internal float Scale => space.lossyScale.x;
        // The forearm lies still in front of the eyes.
        internal bool Raised => raise >= 1f;
        // It is on its way up or down, or lies there: an empty left arm belongs to these arms then, not to the own body.
        internal bool Raising => raise > 0f;

        public static MinerArms Create(FirstPersonRig rig)
        {
            var space = rig.transform.Find("Hands");
            Transform right = space ? space.Find("Hand_R") : null, left = space ? space.Find("Hand_L") : null;
            Transform rightSleeve = space ? space.Find("Sleeve_R") : null, leftSleeve = space ? space.Find("Sleeve_L") : null;
            if (!right || !left || !rightSleeve || !leftSleeve)
            {
                Debug.LogError("PlayerMiner: FirstPersonRig has no Hands with Hand_R, Hand_L, Sleeve_R and Sleeve_L.");
                return null;
            }
            // Its own materials, not the ones of the cave: the helmet lamp a hand away would burn those out.
            var miner = Miner.Create("Miner arms", space, false);
            return miner ? new MinerArms(miner, rig, space, right, left, rightSleeve, leftSleeve) : null;
        }

        private MinerArms(Miner miner, FirstPersonRig rig, Transform space, Transform right, Transform left, Transform rightSleeve, Transform leftSleeve)
        {
            this.miner = miner;
            this.rig = rig;
            this.space = space;
            hands[0] = right;
            hands[1] = left;
            sleeves[0] = rightSleeve;
            sleeves[1] = leftSleeve;
            // No animation here, the bones are placed by hand.
            miner.enabled = false;
            miner.GetComponent<Animator>().enabled = false;
            var pose = miner.pose;
            float scale = space.lossyScale.x;
            upperLength = Vector3.Distance(pose.ua[0].position, pose.la[0].position) / scale;
            lowerLength = Vector3.Distance(pose.la[0].position, pose.ha[0].position) / scale;
            foreach (var part in miner.parts)
            {
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.updateWhenOffscreen = true;
                part.gameObject.layer = space.gameObject.layer;
                part.forceRenderingOff = !Array.Exists(Seen, name => part.name.StartsWith(name, StringComparison.Ordinal));
            }
            // A shirt is one mesh with its sleeves. The arms leave the skeleton and the rest shrinks to a point behind the eyes.
            foreach (var arm in pose.ua) arm.SetParent(miner.transform, true);
            for (int i = 0; i < 2; i++) upperScale[i] = pose.ua[i].localScale;
            pose.hips.position = space.TransformPoint(0f, -.7f, -.5f);
            pose.hips.localScale = Vector3.zero;
        }

        public void Wear(string code) => miner.Apply(code);

        // held: the left forearm comes up in front of the eyes, lying along the way the body looks.
        public void Follow(bool held, Quaternion body, float dt)
        {
            raise = Mathf.MoveTowards(raise, held ? 1f : 0f, dt / RaiseSeconds);
            float lift = Mathf.SmoothStep(0f, 1f, raise);
            float scale = space.lossyScale.x;
            var pose = miner.pose;
            for (int i = 0; i < 2; i++)
            {
                // An empty hand hangs at the side, and there it belongs to the own body (PlayerMiner).
                bool down = i == 0 ? rig.RightDown : rig.LeftDown && raise <= 0f;
                pose.ua[i].localScale = down ? Vector3.zero : upperScale[i];
                if (down) continue;
                var hand = hands[i].rotation;
                var wrist = hands[i].TransformPoint(Grip) - hand * MinerReach.Palm * scale;
                var forearm = sleeves[i].forward;
                var shoulder = space.TransformPoint(new Vector3(i == 0 ? .21f : -.21f, -.42f, -.12f));
                var above = space.up;
                if (i == 1 && lift > 0f)
                {
                    var along = body * (HeldWrist - HeldElbow).normalized;
                    wrist = Vector3.Lerp(wrist, space.position + body * HeldWrist * scale, lift);
                    forearm = Vector3.Slerp(forearm, along, lift);
                    hand = Quaternion.Slerp(hand, Quaternion.LookRotation(along, body * Vector3.up), lift);
                    shoulder = Vector3.Lerp(shoulder, space.position + body * HeldShoulder * scale, lift);
                    above = Vector3.Slerp(above, body * Vector3.up, lift);
                }
                var elbow = wrist - forearm * (lowerLength * scale);
                var upperArm = (elbow - shoulder).normalized;
                var rolled = Quaternion.LookRotation(forearm, hand * Vector3.up);
                var straight = Quaternion.LookRotation(forearm, above);
                pose.ua[i].SetPositionAndRotation(elbow - upperArm * (upperLength * scale),
                    Quaternion.LookRotation(upperArm, above) * pose.arm[i, 0]);
                pose.la[i].SetPositionAndRotation(elbow, Quaternion.Slerp(rolled, straight, .4f) * pose.arm[i, 1]);
                pose.ha[i].SetPositionAndRotation(wrist, hand * pose.arm[i, 2]);
            }
        }

        public void Dispose()
        {
            if (miner) Object.Destroy(miner.gameObject);
        }
    }
}
