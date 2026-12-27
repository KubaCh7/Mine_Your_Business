using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    public sealed partial class MonsterAI
    {
        private float chaseBegan, lastStain, sniffAt, scuffAt, nextScuffPlan;
        private Vector3 scuffPoint;
        private bool tossNext;
        private bool OnGroundHunt => State == Activity.ListenDown || State == Activity.Stab ||
            State == Activity.Toss || State == Activity.Drag || State == Activity.Maw;

        private bool Sweep(PlayerHealth player)
        {
            if (transform.up.y < .68f || Mathf.Abs(player.Body.position.y - transform.position.y) > 1.05f ||
                !player.KnockDown(NetworkObjectId, transform.position)) return false;
            victim = player;
            scuffPoint = player.Body.position;
            scuffAt = Time.time;
            nextScuffPlan = Time.time + .49f;
            pendingCrash = heardDuringStrike = false;
            huntUntil = 0;
            Stop(Activity.ListenDown);
            return true;
        }

        private void ReleaseDown()
        {
            if (victim && victim.IsSpawned)
            {
                victim.ReleaseGrip(NetworkObjectId);
                victim.Stand(NetworkObjectId);
            }
            victim = null;
        }

        private void BackOff()
        {
            ReleaseDown();
            huntUntil = 0;
            heardDuringStrike = false;
            nextPounce = Mathf.Max(nextPounce, Time.time + 6);
            Stop(Activity.Recover);
        }

        private void GroundHunt(float dt)
        {
            if (!victim || !victim.IsSpawned || !victim.FallenBy(NetworkObjectId))
            {
                BackOff();
                return;
            }
            if (State == Activity.Toss || State == Activity.Drag || State == Activity.Maw)
            {
                if (!victim.HeldBy(NetworkObjectId)) { BackOff(); return; }
                float biteAt = victim.BiteAt;
                if (victim.GripAge >= biteAt + .39f)
                {
                    var meal = victim;
                    victim = null;
                    Stop(Activity.Idle);
                    meal.ServerDevour(NetworkObjectId);
                }
                else if (victim.GripAge >= biteAt && State != Activity.Maw) Change(Activity.Maw);
                return;
            }
            facing = scuffPoint - transform.position;
            Turn(dt);
            if (State == Activity.Stab)
            {
                if (Age < .36f) return;
                if (CanCatch()) victim.Stand(NetworkObjectId, true);
                BackOff();
                return;
            }

            // Only a rustle supplies a new bearing. Recheck real contact when the claw lands.
            if (victim.DownAge < PlayerHealth.EscapeWindow)
            {
                float gap = Vector3.ProjectOnPlane(facing, Vector3.up).magnitude;
                if (Time.time - scuffAt > 1.45f || gap < 1.38f || Time.time < nextScuffPlan && route.Done)
                    return;
                if (Time.time >= nextScuffPlan)
                {
                    nextScuffPlan = Time.time + .26f;
                    route.Plan(transform.position, scuffPoint);
                }
                if (!route.Done && route.Current.Normal.y > .72f)
                {
                    float creep = Mathf.SmoothStep(.32f, 1.42f, Mathf.InverseLerp(1.38f, 3.28f, gap));
                    Follow(dt, creep);
                }
                return;
            }
            if (!CanCatch()) { BackOff(); return; }
            route.Clear();
            if (victim.Taps >= 6)
            {
                Change(Activity.Stab);
                return;
            }
            var from = victim.Body.position + Vector3.up * .38f;
            var direction = Vector3.ProjectOnPlane(from - transform.position, Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) direction = transform.forward;
            transform.rotation = Quaternion.LookRotation(direction);
            var mouth = transform.position + direction * .84f + Vector3.up * .46f;
            var delta = mouth - from;
            if (FreeSpace(from, delta, .22f) < delta.magnitude - .02f) { BackOff(); return; }
            var catchPoint = transform.position + direction * .48f + Vector3.up * 1.46f;
            float peak = TossHeight(from, catchPoint);
            bool toss = tossNext && peak > catchPoint.y + 1.45f;
            tossNext = !toss;
            float duration = toss ? PlayerHealth.TossBite : PlayerHealth.DragBite;
            victim.ServerGrab(NetworkObjectId, toss ? catchPoint : mouth, .46f, duration - .46f,
                toss ? PlayerHealth.Finish.Toss : PlayerHealth.Finish.Drag, peak);
            Change(toss ? Activity.Toss : Activity.Drag);
            RoarRpc();
        }

        private bool CanCatch()
        {
            var gap = victim.Body.position - transform.position;
            return gap.magnitude < settings.tentacleReach + .42f && Mathf.Abs(gap.y) < 1.2f &&
                Reachable(victim);
        }

        // A nearby scrape updates the remembered point even if a louder step just masked it.
        internal bool LocateScrape(NoiseInfo sound, bool clear, float distance)
        {
            if (State != Activity.ListenDown || !victim || sound.Kind != NoiseKind.Footstep ||
                sound.SourceClientId != victim.ClientId || sound.Radius >= 1) return false;
            if (clear && distance < 4.65f)
            {
                scuffPoint = sound.Position;
                scuffAt = Time.time;
                SignalEars(scuffPoint - transform.position, .34f, false);
            }
            return true;
        }

        private float TossHeight(Vector3 from, Vector3 mouth)
        {
            // Reserve room above the camera and test the full width of the throw under roof beams.
            float top = from.y + 4.52f;
            for (int i = 0; i <= 6; i++)
            {
                var origin = Vector3.Lerp(from, mouth, i / 6f);
                top = Mathf.Min(top, origin.y + FreeSpace(origin, Vector3.up * 5, .31f));
            }
            if (top < mouth.y + 1.85f) return 0;
            var across = Vector3.ProjectOnPlane(mouth - from, Vector3.up);
            if (FreeSpace(new Vector3(from.x, top, from.z), across, .31f) < across.magnitude - .01f) return 0;
            return top - .38f;
        }

        private bool Sniff()
        {
            if (Time.time < sniffAt || transform.up.y < .82f || Time.time < distractedUntil) return false;
            sniffAt = Time.time + .44f;
            foreach (var item in PlayerRegistry.All)
            {
                if (item is not PlayerHealth player || !player.IsAlive ||
                    !player.NextStain(transform.position, lastStain, out var point, out var stamp)) continue;
                lastStain = stamp;
                if ((transform.position - point).sqrMagnitude < .58f) continue;
                if (!route.Plan(transform.position, point)) continue;
                target = point;
                facing = point - transform.position;
                Change(Activity.Trail);
                return true;
            }
            return false;
        }

        private void TrackBlood(float dt)
        {
            if (Age > 4 || route.Done || !Follow(dt, 1.58f))
            {
                if (!Sniff()) Stop(Activity.Idle);
                return;
            }
            Turn(dt);
        }
    }
}
