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
        internal const float Swallowed = 1.8f;

        private static readonly MethodInfo Next = typeof(MonsterAI).GetMethod("Change", Inside);

        private readonly MonsterAI beast;
        private readonly PlayerHealth victim;
        private readonly MonsterFoley sounds;
        private readonly object grip, fall;
        private readonly Vector3 mouth, across;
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

        internal TrailerMeal(MonsterAI beast, PlayerHealth victim)
        {
            this.beast = beast;
            this.victim = victim;
            sounds = (MonsterFoley)typeof(MonsterMotion).GetField("sounds", Inside).GetValue(beast.GetComponentInChildren<MonsterMotion>());
            grip = typeof(PlayerHealth).GetField("grip", Inside).GetValue(victim);
            fall = typeof(PlayerHealth).GetField("fall", Inside).GetValue(victim);
            Vector3 feet = victim.transform.position, stands = beast.transform.position;
            var way = Vector3.ProjectOnPlane(feet - stands, Vector3.up).normalized;
            across = new Vector3(way.z, 0f, -way.x);
            Facing = Quaternion.LookRotation(-way).eulerAngles.y;
            beast.transform.rotation = Quaternion.LookRotation(way);
            var from = feet + Vector3.up * .38f;
            var high = stands + way * .48f + Vector3.up * 1.46f;
            float top = Mathf.Min(from.y + 3.7f, Mathf.Min(Roof(from), Mathf.Min(Roof(high), Roof(Vector3.Lerp(from, high, .5f)))) - .38f);
            Toss = top > high.y + 1.1f;
            Peak = Toss ? top - feet.y : 0f;
            mouth = Toss ? high : stands + way * .84f + Vector3.up * .46f;
            ulong id = beast.NetworkObjectId;
            victim.KnockDown(id, stands);
            victim.ServerGrab(id, mouth, Reach, Bite - Reach, Toss ? PlayerHealth.Finish.Toss : PlayerHealth.Finish.Drag, top);
            Clock();
        }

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

        // After the pose of the body is known. The head is in the maw. With every gulp more of the body goes after it, and
        // what is behind the teeth folds up into nothing, so it never sticks out of the neck.
        internal void Shape(CaveTest.Miner figure)
        {
            if (Chewing < .06f) return;
            float gone = 0f;
            foreach (float gulp in Gulps) gone += Mathf.SmoothStep(0f, 1f, (Chewing - gulp + .02f) / .24f);
            var pose = figure.pose;
            var none = Vector3.one * .001f;
            pose.head.localScale = none;
            if (gone > .35f) pose.ua[0].localScale = pose.ua[1].localScale = none;
            if (gone > 1.1f) pose.chest.localScale = none;
            if (gone > 2f) pose.spine.localScale = none;
            var body = figure.transform;
            float slim = Mathf.Lerp(1f, .7f, gone / 3f);
            body.localScale = gone > 2.95f ? none : new Vector3(slim, 1f, slim);
            body.position += body.up * (.46f * gone);
        }
    }
}
