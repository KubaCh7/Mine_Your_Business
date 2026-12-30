using UnityEngine;
using UnityEngine.AI;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;

namespace MineYourBusiness.Monsters
{
    public sealed partial class Skinwalker
    {
        // Relative exposure, not a GPU readback. A wall also blocks a lamp with shadows disabled.
        private float Brightness(Vector3 head)
        {
            float sum = 0;
            foreach (var light in lamps)
            {
                if (!light || !light.isActiveAndEnabled || light.intensity <= 0) continue;
                if (light.type == LightType.Directional)
                {
                    if (Clear(head, head - light.transform.forward * 25)) sum += .16f;
                    continue;
                }
                var delta = head - light.transform.position;
                float d = delta.magnitude;
                if (d >= light.range) continue;
                float alignment = 1;
                if (light.type == LightType.Spot)
                {
                    float angle = Vector3.Angle(light.transform.forward, delta);
                    alignment = Mathf.InverseLerp(light.spotAngle * .5f, light.innerSpotAngle * .5f, angle);
                }
                if (alignment <= 0 || !Clear(head, light.transform.position)) continue;
                sum += alignment * Mathf.Clamp01(light.intensity / (1 + d * d)) * (1 - d / light.range);
            }
            return Mathf.Clamp01(sum);
        }

        private readonly Vector3[] corners = new Vector3[32];
        // A low crate may leave both faces visible but block a grab. Walk round it
        // to the nearest reachable side, keeping the original distance check.
        private bool StepAround(Vector3 centre)
        {
            Vector3 radial=Vector3.ProjectOnPlane(Position-centre,Vector3.up).normalized;
            float best=float.PositiveInfinity;
            Vector3 point=Position;
            for (int i=1;i<=12;i++)
            {
                float angle=((i+1)/2)*30*(i%2==0 ? 1 : -1);
                var p=centre+Quaternion.Euler(0,angle,0)*radial*1.14f;
                if (!NavMesh.SamplePosition(p,out var hit,.38f,agent.areaMask)) continue;
                p=hit.position;
                if (D(p,centre)>rules.touch-.13f || D(p,centre)<.83f ||
                    !Clear(p+Vector3.up,centre+Vector3.up) ||
                    !Clear(p+Vector3.up*1.56f,centre+Vector3.up*1.5f)) continue;
                float score=Cost(p,false);
                if (score>=best) continue;
                best=score;
                point=p;
            }
            if (!float.IsFinite(best) || !agent.CalculatePath(point,path)) return false;
            agent.stoppingDistance=.09f;
            return agent.SetPath(path);
        }

        private bool TryObservation(Vector3 focus,float now)
        {
            if (now<nextHide) return false;
            var aim=focus+Vector3.up*1.6f;
            if (target!=null && target.visible) aim=target.viewpoint;
            for (int j=0;j<3;j++)
                if (SeekHide(aim,(Peek)((nextStyle+j)%3))) return true;
            nextHide=now+rules.hideRest*.5f;
            return false;
        }

        private void Navigate(float now)
        {
            var state = mind.State;
            bool escape = state == Phase.Retreat || state == Phase.Tear;
            bool lure = state == Phase.Beckon;
            if (state == Phase.Change || state == Phase.Reveal || state == Phase.Seize)
            {
                agent.ResetPath();
                return;
            }
            if (people.Count == 0) { agent.ResetPath(); return; }
            if (lure)
            {
                if (target==null || model==null || !people.Contains(target) || !people.Contains(model))
                {
                    agent.ResetPath();
                    return;
                }
                // Follow the last observed position. Avoid walking through the real player's group.
                float range=D(Position,target.known);
                agent.speed=mind.Pursuing ? rules.pursuitSpeed : rules.approachSpeed;
                bool blocked=range<2.1f && target.visible && !Clear(Position+Vector3.up,target.known+Vector3.up);
                if (blocked && !agent.pathPending && (!agent.hasPath || agent.stoppingDistance>.1f) &&
                    StepAround(target.known)) return;
                if (blocked && agent.hasPath && agent.stoppingDistance<=.1f && agent.remainingDistance>.14f) return;
                if (!blocked && range<1.36f && target.visible)
                {
                    agent.ResetPath();
                    return;
                }
                agent.stoppingDistance=blocked ? .35f : 1.13f;
                var point=target.known;
                if (range>4.5f)
                {
                    var offset=Vector3.Cross(Vector3.up,(point-Position).normalized)*.6f;
                    if (NavMesh.SamplePosition(point+offset,out var near,.65f,agent.areaMask)) point=near.position;
                }
                if (!agent.pathPending && (!agent.hasPath || D(agent.destination,point)>.52f))
                {
                    if (agent.CalculatePath(point,path) && path.status==NavMeshPathStatus.PathComplete)
                    {
                        int n=path.GetCornersNonAlloc(corners);
                        for (int j=1;j<n;j++)
                            foreach (var t in people)
                                if (t!=target && D(corners[j],t.Feet)<rules.witnessRange)
                                {
                                    agent.ResetPath();
                                    return;
                                }
                        agent.SetPath(path);
                    }
                }
                return;
            }
            agent.stoppingDistance=.24f;
            bool stalk = solo && target != null && target.study >= rules.studySeconds && !escape;
            Vector3 focus = target?.known ?? Position;
            bool waitingForSplit = target != null && (solo || model == null || Witness(target) || Conflict(target,model));
            if (escape && !BodySeen() && !HeadSeen())
            {
                agent.ResetPath();
                return;
            }
            if (state==Phase.Watch && waitingForSplit && (!stalk || now<cooldown) &&
                (solo || target.study>=rules.studySeconds || !target.visible) && TryObservation(focus,now)) return;

            if (stalk && target.visible && now>=cooldown)
            {
                // Reach from behind. Never give the agent an unchecked straight
                // pursuit path or send its destination through the player.
                var away=Vector3.ProjectOnPlane(Position-focus,Vector3.up).normalized;
                var destinationBehind=focus+away*1.15f;
                if (NavMesh.SamplePosition(destinationBehind,out var stop,.43f,agent.areaMask) &&
                    float.IsFinite(Cost(stop.position,true)))
                {
                    agent.speed=rules.walk;
                    agent.SetPath(path);
                    return;
                }
                if (TryObservation(focus,now)) return;
            }

            // Escape towards the nearest screen. Once hidden, do not cross a
            // second opening just to maximise the distance from the party.
            float best = float.NegativeInfinity;
            Vector3 destination = Position;
            atCover = false;
            for (int i = 0; i < 29; i++)
            {
                float angle = i * 137.508f + 21 * Mathf.Floor(now / 5);
                float radius = i == 0 ? 0 : (escape ? 1.6f + i % 7*1.25f : 1.5f + i % 5 * 1.7f);
                Vector3 p = Position + Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;
                if (!NavMesh.SamplePosition(p, out var hit, 1.35f, agent.areaMask)) continue;
                p = hit.position;
                Vector3 head = p + Vector3.up * 2.53f;
                if (!Clear(p + Vector3.up * .25f, head + Vector3.up * .39f)) continue;
                float gap = D(p, focus);
                bool sight = target != null && Clear(head, focus + Vector3.up * 1.45f);
                bool seen = Crossing(p,Vector3.ProjectOnPlane(focus-p,Vector3.up).normalized);
                if (seen && !escape) continue;
                float closest = 40;
                foreach (var t in people)
                {
                    float d = D(t.Head, head);
                    closest = Mathf.Min(closest, d);
                }
                float score = -Brightness(head)*5;
                if (escape) score += Mathf.Min(16,closest)*.6f - (seen ? 30 : 0) - (sight ? 3 : 0);
                else if (target == null) score += Mathf.Min(5, radius);
                else
                {
                    score += (sight ? 5 : 0) - Mathf.Abs(gap - (stalk ? 1 : 7));
                    if (model != null && D(head, model.Head) <= rules.voiceRange + .4f) score -= 7;
                }
                if (score <= best) continue;
                float cost=Cost(p,!escape);
                score -= cost*(escape && !seen ? 1.24f : .28f);
                if (score <= best) continue;
                best = score;
                destination = p;
                atCover = !seen && gap > rules.touch + 1 && gap < rules.voiceRange && (sight || model != null);
            }
            agent.speed = escape ? rules.flee : rules.walk;
            if (D(destination, Position) < .45f) agent.ResetPath();
            else if (float.IsFinite(Cost(destination,!escape))) agent.SetPath(path);
            else agent.ResetPath();
        }
    }
}
