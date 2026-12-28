using CaveTest;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Puts a hand of the wardrobe miner on a thing. The arm is solved from the shoulder: upper arm, forearm, fist.
    // A hand is described by one rotation: forward = towards the fingers, up = the back of the hand.
    internal static class MinerReach
    {
        // The middle of a closed fist seen from the wrist: this far along the fingers and this far under the back of
        // the hand. It is the place of the bone Item in MinerCharacter.fbx.
        private const float Along = .117f, Under = .047f;

        // A wrist does not bend further than this against the forearm, in degrees. Then the rod lies askew in the fist.
        private const float Bend = 62f;

        // The palm in the space of the hand.
        public static readonly Vector3 Palm = new(0f, -Under, Along);

        // A fist around a rod. The rod points along across.
        public static Quaternion Fist(Vector3 forearm, Vector3 across)
        {
            var fingers = Vector3.ProjectOnPlane(forearm, across);
            var hand = Quaternion.LookRotation(fingers, Vector3.Cross(fingers, across));
            float over = Vector3.Angle(forearm, fingers) - Bend;
            return over <= 0f ? hand :
                Quaternion.FromToRotation(fingers, Vector3.RotateTowards(fingers, forearm, over * Mathf.Deg2Rad, 0f)) * hand;
        }

        // An open side of the hand against a thing. The back of the hand points along back, away from the thing.
        public static Quaternion Flat(Vector3 forearm, Vector3 back) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(forearm, back), back);

        // Right arm: side 0, left arm: side 1. Returns where the palm really got to, because the arms are short.
        public static Vector3 Reach(MinerPose pose, int side, Vector3 palm, Vector3 axis, bool fist, Vector3 pole, float weight)
        {
            Transform upper = pose.ua[side], lower = pose.la[side], wrist = pose.ha[side];
            Quaternion upperWas = upper.rotation, lowerWas = lower.rotation, wristWas = wrist.rotation;
            var shoulder = upper.position;
            float a = Vector3.Distance(shoulder, lower.position), b = Vector3.Distance(lower.position, wrist.position);
            var forearm = palm - shoulder;
            var elbow = lower.position;
            var hand = Quaternion.identity;
            // The hand follows the forearm and the wrist follows the hand. Each round goes only a part of the way:
            // whole steps can jump between two bent poses for ever.
            var guess = forearm.normalized;
            for (int i = 0; i < 12; i++)
            {
                hand = fist ? Fist(guess, axis) : Flat(guess, axis);
                var line = palm - hand * Palm - shoulder;
                float length = Mathf.Clamp(line.magnitude, .12f, (a + b) * .995f);
                line.Normalize();
                float along = (a * a - b * b + length * length) / (2f * length);
                float off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
                elbow = shoulder + line * along + Vector3.ProjectOnPlane(pole, line).normalized * off;
                forearm = shoulder + line * length - elbow;
                guess = Vector3.Slerp(guess, forearm.normalized, .3f);
            }
            // The last round moved the forearm once more. The bend of the wrist is measured against where it is now;
            // what the hand then misses the palm by goes back to the caller, which moves the thing into the hand.
            hand = fist ? Fist(forearm, axis) : Flat(forearm, axis);

            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            var natural = Quaternion.FromToRotation(wrist.position - lower.position, forearm) * lower.rotation;
            var turned = Quaternion.LookRotation(forearm, hand * Vector3.up) * pose.arm[side, 1];
            // Half of the twist goes into the forearm, so neither the wrist nor the elbow is wrung.
            lower.rotation = Quaternion.Slerp(natural, turned, .5f);
            lower.rotation = Quaternion.FromToRotation(wrist.position - lower.position, forearm) * lower.rotation;
            wrist.rotation = hand * pose.arm[side, 2];
            if (weight < 1f)
            {
                Quaternion u = upper.rotation, l = lower.rotation, w = wrist.rotation;
                upper.rotation = Quaternion.Slerp(upperWas, u, weight);
                lower.rotation = Quaternion.Slerp(lowerWas, l, weight);
                wrist.rotation = Quaternion.Slerp(wristWas, w, weight);
            }
            return wrist.position + wrist.rotation * Quaternion.Inverse(pose.arm[side, 2]) * Palm;
        }
    }
}
