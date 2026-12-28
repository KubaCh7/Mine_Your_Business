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

        private readonly Transform space;
        private readonly Transform[] hands = new Transform[2], sleeves = new Transform[2];
        private readonly float upperLength, lowerLength;
        private readonly Miner miner;
        private readonly FirstPersonRig rig;
        private readonly Vector3[] upperScale = new Vector3[2];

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

        public void Follow()
        {
            float scale = space.lossyScale.x;
            var pose = miner.pose;
            for (int i = 0; i < 2; i++)
            {
                // An empty hand hangs at the side, and there it belongs to the own body (PlayerMiner).
                bool down = i == 0 ? rig.RightDown : rig.LeftDown;
                pose.ua[i].localScale = down ? Vector3.zero : upperScale[i];
                if (down) continue;
                var hand = hands[i].rotation;
                var wrist = hands[i].TransformPoint(Grip) - hand * MinerReach.Palm * scale;
                var forearm = sleeves[i].forward;
                var elbow = wrist - forearm * (lowerLength * scale);
                var shoulder = space.TransformPoint(new Vector3(i == 0 ? .21f : -.21f, -.42f, -.12f));
                var upperArm = (elbow - shoulder).normalized;
                var rolled = Quaternion.LookRotation(forearm, hand * Vector3.up);
                var straight = Quaternion.LookRotation(forearm, space.up);
                pose.ua[i].SetPositionAndRotation(elbow - upperArm * (upperLength * scale),
                    Quaternion.LookRotation(upperArm, space.up) * pose.arm[i, 0]);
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
