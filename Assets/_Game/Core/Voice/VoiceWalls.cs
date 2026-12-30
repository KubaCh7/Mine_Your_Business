using UnityEngine;

namespace MineYourBusiness.Core
{
    // What stands between a mouth and an ear: walls, floors and rock. Players, monsters, loose things, the train and
    // small props (they lie on layers of their own) do not count.
    public static class VoiceWalls
    {
        private const int Large = 1;            // the Default layer: rock, halls, floors
        private const float Thinnest = .1f, Around = .8f;
        private static readonly RaycastHit[] hits = new RaycastHit[32];

        // Metres from the first wall one side sees to the first wall the other side sees. 0 = the way is free.
        // Three lines, to the head and to both sides of it, so a pillar or a door frame does not cut anybody off.
        public static float Between(Vector3 ear, Vector3 mouth)
        {
            var way = mouth - ear;
            var side = Vector3.Cross(Vector3.up, way);
            side = (side.sqrMagnitude < .01f ? Vector3.right : side.normalized) * Around;
            float least = Line(ear, mouth);
            if (least > 0f) least = Mathf.Min(least, Line(ear, mouth + side));
            if (least > 0f) least = Mathf.Min(least, Line(ear, mouth - side));
            return least;
        }

        private static float Line(Vector3 from, Vector3 to)
        {
            var way = to - from;
            float length = way.magnitude;
            if (length < .2f) return 0f;
            way /= length;
            // Both ways, because a mesh is only hit from its front.
            float near = First(from, way, length), far = First(to, -way, length);
            if (near < 0f && far < 0f) return 0f;
            return near < 0f || far < 0f ? Thinnest : Mathf.Max(Thinnest, length - near - far);
        }

        private static float First(Vector3 from, Vector3 way, float length)
        {
            float first = -1f;
            int count = Physics.RaycastNonAlloc(from, way, hits, length, Large, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var thing = hits[i].collider;
                if (thing is CharacterController || thing.attachedRigidbody) continue;
                if (first < 0f || hits[i].distance < first) first = hits[i].distance;
            }
            return first;
        }
    }
}
