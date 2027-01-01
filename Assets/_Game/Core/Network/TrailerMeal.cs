using System.Reflection;
using MineYourBusiness.Monsters;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // A monster eats one of the crew, from the grip on the leg to the last gulp. The grip, the throw and the maw are the
    // ones of the game (MonsterGround, MonsterMotion.OpenMaw). After the bite the game lets the body fall out of the
    // mouth. Here it chews and swallows it instead. The brain of the monster must be switched off.
    internal sealed class TrailerMeal
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float Reach = .46f, Shut = .15f;
        private static readonly float[] Gulps = { .55f, 1f, 1.45f };
        internal const float Swallowed = 1.95f;

        private static readonly MethodInfo Next = typeof(MonsterAI).GetMethod("Change", Inside);

        private readonly MonsterAI beast;
        private readonly PlayerHealth victim;
        private readonly MonsterFoley sounds;
        private readonly object grip, fall;
        private readonly Vector3 mouth, across, ahead;
        private readonly bool cup;
        private Renderer[] ring, palate;
        private float age;
        private int gulped;

        internal readonly bool Toss;
        internal readonly float Peak;        // how high it throws, over the floor
        internal readonly float Facing;
        internal float Bite => Toss ? PlayerHealth.TossBite : PlayerHealth.DragBite;
        internal float Chewing => age - Bite;
        internal bool Over => Chewing > Swallowed;

        internal static void Do(MonsterAI beast, MonsterAI.Activity what)
        {
            if (beast.State != what) Next.Invoke(beast, new object[] { what });
        }

        internal TrailerMeal(MonsterAI beast, PlayerHealth victim, bool cup)
        {
            this.cup = cup;
            this.beast = beast;
            this.victim = victim;
            sounds = (MonsterFoley)typeof(MonsterMotion).GetField("sounds", Inside).GetValue(beast.GetComponentInChildren<MonsterMotion>());
            grip = typeof(PlayerHealth).GetField("grip", Inside).GetValue(victim);
            fall = typeof(PlayerHealth).GetField("fall", Inside).GetValue(victim);
            Vector3 feet = victim.transform.position, stands = beast.transform.position;
            var way = Vector3.ProjectOnPlane(feet - stands, Vector3.up).normalized;
            ahead = way;
            across = new Vector3(way.z, 0f, -way.x);
            Facing = Quaternion.LookRotation(-way).eulerAngles.y;
            beast.transform.rotation = Quaternion.LookRotation(way);
            var from = feet + Vector3.up * .38f;
            var high = stands + way * .48f + Vector3.up * 1.46f;
            float top = Mathf.Min(from.y + 2.9f, Mathf.Min(Roof(from), Mathf.Min(Roof(high), Roof(Vector3.Lerp(from, high, .5f)))) - .38f);
            Toss = top > high.y + 1.1f;
            Peak = Toss ? top - feet.y : 0f;
            mouth = Toss ? high : stands + way * .84f + Vector3.up * .46f;
            ulong id = beast.NetworkObjectId;
            victim.KnockDown(id, stands);
            victim.ServerGrab(id, mouth, Reach, Bite - Reach, Toss ? PlayerHealth.Finish.Toss : PlayerHealth.Finish.Drag, top);
            Clock();
        }

        internal Vector3 Mouth => mouth;
        internal bool Holds => victim.HeldBy(beast.NetworkObjectId);

        private static float Roof(Vector3 from) =>
            Physics.SphereCast(from, .3f, Vector3.up, out var hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : from.y + 8f;

        internal void Tick(float dt)
        {
            float before = age;
            age += dt;
            if (before < .05f && age >= .05f) beast.GetComponentInChildren<MonsterMotion>().Roar();
            for (; gulped < Gulps.Length && Chewing > Gulps[gulped]; gulped++) sounds.Bite(mouth);
            TrailerMeal.Do(beast, Over ? MonsterAI.Activity.Listen : Chewing >= 0f ? MonsterAI.Activity.Maw : Toss ? MonsterAI.Activity.Toss : MonsterAI.Activity.Drag);
            Clock();
        }

        // The game reads the moment of the grip from its clock. While it chews, the maw opens a little for every gulp.
        private void Clock()
        {
            float open = 0f;
            foreach (float gulp in Gulps) open = Mathf.Max(open, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(Chewing - gulp + .06f) / .15f));
            float at = Mathf.Min(age, Bite + Shut);
            if (Chewing > Shut) at -= .115f * open;
            double now = victim.NetworkManager.ServerTime.Time;
            var held = Read(grip);
            var type = held.GetType();
            type.GetField("Began").SetValue(held, now - at);
            float chew = Mathf.Clamp01(Chewing / .15f) * (Over ? 0f : 1f);
            type.GetField("Mouth").SetValue(held, mouth + chew * (across * (.09f * Mathf.Sin(Chewing * 15f)) + Vector3.up * (.12f * open)));
            TrailerActor.Store(grip, held);
            var lies = Read(fall);
            lies.GetType().GetField("Start").SetValue(lies, now - Mathf.Min(age, .5f));
            TrailerActor.Store(fall, lies);
        }

        private static object Read(object variable) => variable.GetType().GetProperty("Value").GetValue(variable);

        internal Vector3 Place => Chewing < 0f ? victim.GripPosition : victim.BitePoint - Vector3.up * .38f;

        // After the pose of the body is known. The head is in the maw. With every gulp the part behind the teeth shrinks
        // into nothing and the next one is pulled into its place: first the chest, then the belly, then the legs.
        internal void Shape(CaveTest.Miner figure)
        {
            Maw();
            if (Chewing < .06f) return;
            float Gulp(int i, float takes) => Mathf.SmoothStep(0f, 1f, (Chewing - Gulps[i] + .04f) / takes);
            float chest = Gulp(0, .24f), belly = Gulp(1, .2f), legs = Gulp(2, .42f);
            var pose = figure.pose;
            pose.head.localScale = Vector3.one * .001f;
            pose.chest.localScale = Vector3.one * Mathf.Max(.001f, 1f - chest);
            // The belt and the shirt end at the hips: they go in deeper than the rest, so no cut edge is left on the teeth.
            pose.spine.localScale = Vector3.one * Mathf.Max(.001f, 1f - belly);
            var body = figure.transform;
            float slim = 1f - .28f * chest - .12f * belly;
            body.localScale = legs > .98f ? Vector3.one * .001f : new Vector3(slim * (1f - .6f * legs), 1f - legs, slim * (1f - .6f * legs));
            var inside = victim.BitePoint - ahead * .1f - Vector3.up * .06f;
            var chestIn = inside - pose.chest.position;
            var hipsIn = inside - ahead * .08f - Vector3.up * .16f - pose.hips.position;
            body.position += Vector3.Lerp(chestIn * chest, hipsIn, belly);
        }

        // The game builds a throat for the eyes of the one who is eaten. From outside it is a violet cup over the muzzle, so
        // here the monster keeps its own jaws.
        private void Maw()
        {
            if (cup) return;
            if (ring == null || ring.Length == 0)
            {
                Renderer[] Named(string name)
                {
                    foreach (var part in beast.GetComponentsInChildren<Transform>(true)) if (part.name == name) return part.GetComponentsInChildren<Renderer>(true);
                    return System.Array.Empty<Renderer>();
                }
                ring = Named("Gardziel");
                palate = Named("Gullet");
            }
            foreach (var part in ring) part.enabled = false;
            foreach (var part in palate) part.enabled = true;
        }
    }
}
