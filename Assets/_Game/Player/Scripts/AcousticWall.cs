using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Finite reflecting panels. Local Z is the thickness of the wall.
    [RequireComponent(typeof(BoxCollider))]
    public sealed class AcousticWall : MonoBehaviour
    {
        // Metres of cave rock on a straight line that stop a sound the way a wall of panels does.
        private const float RockLimit = 3f;
        private static readonly List<AcousticWall> walls = new();
        private static readonly AudioSource[] echoes = new AudioSource[20];
        private BoxCollider panel;
        private Vector3 center, normal;
        private float depth;
        [Range(0, 1)] public float reflectivity = .65f;

        private void OnEnable()
        {
            panel = GetComponent<BoxCollider>();
            center = transform.TransformPoint(panel.center);
            normal = transform.forward;
            depth = Mathf.Abs(transform.lossyScale.z) * panel.size.z * .5f;
            walls.Add(this);
        }

        private void OnDisable() => walls.Remove(this);

        internal struct Reflection
        {
            public Vector3 point;
            public float distance, gain;
        }

        private static bool Clear(Vector3 a, Vector3 b, AcousticWall ignore = null, AcousticWall other = null)
        {
            var delta = b - a;
            float length = delta.magnitude;
            if (length < .04f) return true;
            var dir = delta / length;
            var ray = new Ray(a + dir * .015f, dir);
            foreach (var wall in walls)
                if (wall != ignore && wall != other && wall.panel.Raycast(ray, out _, length - .03f)) return false;
            // The rock of a generated cave is not built from panels. The world knows how much of it lies on the line.
            var world = GameServices.World;
            return world == null || world.RockBetween(a, b) < RockLimit;
        }

        private bool Mirror(Vector3 from, Vector3 toward, out Vector3 image, out Vector3 bounce)
        {
            float d = Vector3.Dot(from - center, normal);
            Vector3 n = d < 0 ? -normal : normal;
            float a = Mathf.Abs(d) - depth;
            float b = Vector3.Dot(toward - center, n) - depth;
            image = from - 2 * a * n;
            bounce = default;
            if (a < .03f || b < .03f) return false;
            bounce = Vector3.Lerp(image, toward, a / (a + b));
            Vector3 local = transform.InverseTransformPoint(bounce) - panel.center;
            return Mathf.Abs(local.x) <= panel.size.x * .5f && Mathf.Abs(local.y) <= panel.size.y * .5f;
        }

        private static void Rank(Reflection path, ref Reflection first, ref Reflection second)
        {
            if (path.gain > first.gain) { second = first; first = path; }
            else if (path.gain > second.gain) second = path;
        }

        internal static bool Trace(Vector3 source, Vector3 listener, float range,
            out Reflection first, out Reflection second)
        {
            first = second = default;
            bool direct = Clear(source, listener);
            foreach (var wall in walls)
            {
                bool single = wall.Mirror(source, listener, out var mirror, out var point);
                float length = Vector3.Distance(mirror, listener);
                if (single && length < range && Clear(source, point, wall) && Clear(point, listener, wall))
                    Rank(new Reflection { point = point, distance = length,
                        gain = wall.reflectivity * (1 - length / range) / (1 + .04f * length) }, ref first, ref second);

                // Unfold two finite planes. All three legs must be clear, including around corners.
                if (length > range || range < 5f) continue;
                foreach (var other in walls)
                {
                    if (other == wall || !other.Mirror(mirror, listener, out var twice, out var last)) continue;
                    float total = (twice - listener).magnitude;
                    if (total >= range || !wall.Mirror(source, last, out _, out var initial)) continue;
                    float gain = wall.reflectivity * other.reflectivity * (1 - total / range) / (1 + .045f * total);
                    if (gain <= second.gain || !Clear(source, initial, wall) ||
                        !Clear(initial, last, wall, other) || !Clear(last, listener, other)) continue;
                    Rank(new Reflection { point = last, distance = total, gain = gain }, ref first, ref second);
                }
            }
            return direct;
        }

        internal static void Play(AudioSource source)
        {
            var camera = Camera.main;
            if (walls.Count != 0 && camera)
            {
                var listener = camera.transform.position;
                var point = source.transform.position;
                bool direct = Trace(point, listener, 48, out var first, out var second);
                float distance = Vector3.Distance(point, listener);
                Echo(source, first, distance);
                Echo(source, second, distance);
                ApplyOcclusion(source, direct, distance);
                if (!direct) source.volume *= .21f;
            }
            source.Play();
        }

        internal static void ApplyOcclusion(AudioSource source, bool direct, float distance)
        {
            if (!source.TryGetComponent<AudioLowPassFilter>(out var filter))
                filter = source.gameObject.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = direct ? Mathf.Lerp(20500, 6400, distance / 30f) : 1150;
        }

        private static void Echo(AudioSource source, Reflection path, float directDistance)
        {
            if (path.gain < .025f || path.distance - directDistance < .55f || source.loop) return;
            for (int i = 0; i < echoes.Length; i++)
            {
                var voice = echoes[i];
                if (!voice)
                {
                    voice = echoes[i] = new GameObject("Wall reflection").AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    voice.spatialBlend = 1;
                    voice.rolloffMode = AudioRolloffMode.Linear;
                    voice.dopplerLevel = 0;
                    voice.maxDistance = 45;
                    voice.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 4300;
                    var tail = voice.gameObject.AddComponent<AudioReverbFilter>();
                    tail.reverbPreset = AudioReverbPreset.Cave;
                }
                if (voice.isPlaying) continue;
                voice.transform.position = path.point;
                voice.clip = source.clip;
                voice.pitch = source.pitch;
                voice.volume = source.volume * path.gain * .87f;
                voice.PlayDelayed((path.distance - directDistance) / 343f);
                return;
            }
        }
    }
}
