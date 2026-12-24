using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Animate locally from the replicated root and activity, including on late join.
    public sealed class MonsterMotion : MonoBehaviour
    {
        [SerializeField] private Transform spine, head, jaw;
        [SerializeField] private Transform[] hips, knees, arms, ears;
        private MonsterAI brain;
        private Vector3 previous, rest;
        private float phase, pace, alert, focus;

        private void Awake()
        {
            brain = GetComponent<MonsterAI>();
            rest = spine.localPosition;
            previous = transform.position;
        }

        private void LateUpdate()
        {
            if (!brain.IsSpawned || Time.deltaTime <= 0) return;
            float distance = Vector3.Distance(previous, transform.position);
            previous = transform.position;
            float dt = Time.deltaTime;
            float blend = 1 - Mathf.Exp(-13 * dt);
            if (distance > 1) distance = 0;
            pace = Mathf.Lerp(pace, Mathf.Clamp01(distance / dt / 2.8f), blend);
            phase = Mathf.Repeat(phase + distance * 4.1f, 2 * Mathf.PI);
            bool listening = brain.State == MonsterAI.Activity.Listen;
            bool search = brain.State == MonsterAI.Activity.Search;
            alert = Mathf.Lerp(alert, brain.State == MonsterAI.Activity.Patrol ? 0 : 1, blend);
            focus = Mathf.Lerp(focus, listening || search ? 1 : 0, blend);
            float breath = Mathf.Sin(Time.time * 2.6f);
            float swing = Mathf.Sin(phase) * pace;
            spine.localPosition = rest + new Vector3(.048f * swing,
                breath * .021f + .047f * Mathf.Cos(2 * phase) * pace + focus * .095f, 0);
            spine.localRotation = Quaternion.Euler(8 * pace - 10 * focus, -10 * swing, 4 * swing);
            head.localRotation = Quaternion.Euler(5 * breath - 8 * alert, 9 * swing + 13 * focus * Mathf.Sin(Time.time * 3),
                16 * focus + 3 * breath);
            jaw.localRotation = Quaternion.Euler(4 + 3 * breath + 19 * alert, 0, 0);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1;
                float lift = Mathf.Max(0, side * Mathf.Cos(phase)) * pace;
                hips[i].localRotation = Quaternion.Euler(-side * swing * 32 - 19 * lift, 0, 0);
                knees[i].localRotation = Quaternion.Euler(36 * lift, 0, 0);
                arms[i].localRotation = Quaternion.Euler(side * swing * 27 - 9 * alert, 0,
                    side * (4 + 10 * focus + 2 * breath));
                ears[i].localRotation = Quaternion.Euler(-22 + 35 * alert, side * 12,
                    side * (-26 + 20 * focus + 4 * breath));
            }
        }
    }
}
