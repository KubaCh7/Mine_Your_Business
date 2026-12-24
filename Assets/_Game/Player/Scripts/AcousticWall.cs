using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Finite reflecting panels. Local Z is the thickness of the wall.
    [RequireComponent(typeof(BoxCollider))]
    public sealed class AcousticWall : MonoBehaviour
    {
        private static readonly List<AcousticWall> walls = new();
        private static readonly AudioSource[] echoes = new AudioSource[20];
        private BoxCollider panel;
        [Range(0, 1)] public float reflectivity = .65f;

        private void OnEnable()
        {
            panel = GetComponent<BoxCollider>();
            walls.Add(this);
        }

        private void OnDisable() => walls.Remove(this);

        internal struct Reflection
        {
            public Vector3 point;
            public float distance, gain;
        }

        private static bool Clear(Vector3 a, Vector3 b, AcousticWall ignore = null)
        {
            var delta = b - a;
            float length = delta.magnitude;
            if (length < .04f) return true;
            var dir = delta / length;
            var ray = new Ray(a + dir * .015f, dir);
            foreach (var wall in walls)
                if (wall != ignore && wall.panel.Raycast(ray, out _, length - .03f)) return false;
            return true;
        }

        internal static bool Trace(Vector3 source, Vector3 listener, float range,
            out Reflection first, out Reflection second)
        {
            first = second = default;
            bool direct = Clear(source, listener);
            foreach (var wall in walls)
            {
                var t = wall.transform;
                var size = wall.panel.size;
                var center = t.TransformPoint(wall.panel.center);
                var normal = t.forward;
                if (Vector3.Dot(source - center, normal) < 0) normal = -normal;
                var face = center + normal * (Mathf.Abs(t.lossyScale.z) * size.z * .5f);
                float a = Vector3.Dot(source - face, normal);
                float b = Vector3.Dot(listener - face, normal);
                if (a < .03f || b < .03f || a + b > range) continue;
                // Intersection of the mirror-source line and the actual wall plane.
                Vector3 mirror = source - 2 * a * normal;
                Vector3 point = Vector3.Lerp(mirror, listener, a / (a + b));
                var local = t.InverseTransformPoint(point) - wall.panel.center;
                if (Mathf.Abs(local.x) > size.x * .5f || Mathf.Abs(local.y) > size.y * .5f) continue;
                float length = Vector3.Distance(mirror, listener);
                if (length > range || !Clear(source, point, wall) || !Clear(point, listener, wall)) continue;
                var path = new Reflection { point = point, distance = length,
                    gain = wall.reflectivity * (1 - length / range) / (1 + .055f * length) };
                if (path.gain > first.gain) { second = first; first = path; }
                else if (path.gain > second.gain) second = path;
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
                bool direct = Trace(point, listener, 36, out var first, out var second);
                float distance = Vector3.Distance(point, listener);
                Echo(source, first, distance);
                Echo(source, second, distance);
                if (!direct) source.volume *= .26f;
            }
            source.Play();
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
                    voice.maxDistance = 36;
                    voice.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 3900;
                }
                if (voice.isPlaying) continue;
                voice.transform.position = path.point;
                voice.clip = source.clip;
                voice.pitch = source.pitch;
                voice.volume = source.volume * path.gain * .78f;
                voice.PlayDelayed((path.distance - directDistance) / 343f);
                return;
            }
        }
    }
}
