using UnityEngine;

namespace MineYourBusiness.Player
{
    // Animate the remote placeholder from interpolated motion without additional network state.
    internal sealed class MinerStride
    {
        private readonly Transform model;
        private readonly Transform[] legs = new Transform[2], boots = new Transform[2];
        private Vector3 previous, velocity;
        private float phase, air, fall, compression;

        internal MinerStride(Transform model, Vector3 position)
        {
            this.model = model;
            previous = position;
            foreach (Transform part in model)
            {
                int index = part.localPosition.x < 0 ? 0 : 1;
                if (part.name == "Leg") legs[index] = part;
                if (part.name == "Boot") boots[index] = part;
            }
        }

        internal void Struggle(Monsters.PitMotion motion)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!legs[i] || !boots[i]) continue;
                float side = i == 0 ? -1 : 1;
                float kick = motion.Strain * (.5f+.5f*side*Mathf.Sin(motion.Beat*54));
                var hip = new Vector3(.145f*side,.775f,0);
                var foot = new Vector3((.145f+.058f*kick)*side,.11f+.045f*kick,.16f*kick);
                boots[i].localPosition = foot + Vector3.forward*.039f;
                boots[i].localRotation = Quaternion.Euler(-27*kick,9*side*kick,0);
                var ankle = foot - Vector3.up*.025f;
                legs[i].localPosition = (hip+ankle)*.5f;
                legs[i].localRotation = Quaternion.FromToRotation(Vector3.down,ankle-hip);
                legs[i].localScale = new Vector3(.23f,(ankle-hip).magnitude,.29f);
            }
        }

        internal float Step(Transform player, float dt)
        {
            var delta = player.position - previous;
            previous = player.position;
            if (dt <= 0) return 0;
            if (delta.sqrMagnitude > 1f) { delta = velocity = Vector3.zero; fall = air = 0; }
            velocity = Vector3.Lerp(velocity, delta / dt, 1 - Mathf.Exp(-17 * dt));
            var local = player.InverseTransformDirection(velocity);
            float vertical = local.y;
            local.y = 0;
            float speed = local.magnitude;
            var direction = local.normalized;
            air = Mathf.MoveTowards(air, Mathf.Abs(vertical) > 1.15f ? 1 : 0, dt * 9);
            compression *= Mathf.Exp(-13 * dt);
            fall = Mathf.Max(fall, -vertical);
            if (vertical > -1f)
            {
                compression = Mathf.Max(compression, Mathf.InverseLerp(3, 8, fall));
                fall = 0;
            }
            phase = Mathf.Repeat(phase + Mathf.Min(14, speed * 2.45f) * dt * (1-air), 2 * Mathf.PI);
            float amount = Mathf.Clamp01(speed / 4.2f) * (1-air);
            float swing = Mathf.Sin(phase) * amount;
            float bob = .025f * amount * Mathf.Cos(2 * phase) - .065f * compression;
            model.localPosition = Vector3.up * bob;
            for (int i = 0; i < 2; i++)
            {
                if (!legs[i] || !boots[i]) continue;
                float sign = i == 0 ? -1 : 1;
                float lift = Mathf.Max(0, sign * Mathf.Cos(phase)) * amount;
                var hip = new Vector3(.145f * sign, .775f, 0);
                var step = direction * (sign * swing * Mathf.Min(.38f, .22f + speed * .025f));
                step.x = sign * Mathf.Max(-.015f, sign * step.x * .58f);
                var foot = new Vector3(hip.x, .11f + lift * .13f - bob, sign * air * .13f) + step;
                foot.y += air * (.105f + .045f * sign);
                boots[i].localPosition = foot + Vector3.forward * .039f;
                boots[i].localRotation = Quaternion.Euler(12 * lift + 9 * air, 0, 0);
                var ankle = foot - Vector3.up * .025f;
                legs[i].localPosition = (hip + ankle) * .5f;
                legs[i].localRotation = Quaternion.FromToRotation(Vector3.down, ankle - hip);
                legs[i].localScale = new Vector3(.23f, (ankle - hip).magnitude, .29f);
            }
            return swing;
        }
    }
}
