using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using CaveTest;
using MineYourBusiness.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MineYourBusiness.Core
{
    // Where the camera of the trailer is, where it looks and how wide.
    internal readonly struct TrailerView
    {
        public readonly Vector3 Eye, At;
        public readonly float Fov, Roll;

        public TrailerView(Vector3 eye, Vector3 at, float fov, float roll = 0f)
        {
            Eye = eye;
            At = at;
            Fov = fov;
            Roll = roll;
        }
    }

    // The camera, the clock and the recorder of the trailer (NetSmokeTrailer.cs).
    // Every picture is exactly 1/60 s of the game: Unity counts it so with captureFramerate, the network clock is turned
    // to match (NGO counts real seconds, and the train, the monsters and the roulette follow it), and the sound is
    // recorded in step with the pictures. No picture is ever left out: when the disk is slow, the game waits.
    [DefaultExecutionOrder(100)]   // LateUpdate after the bodies are posed
    internal sealed class TrailerStage : MonoBehaviour, INetworkUpdateSystem
    {
        public const int Fps = 60;
        private const int Ahead = 16, Quality = 95;

        public TrailerCast Cast { get; private set; }

        private Game game;
        private string folder;
        private Action<string> write;
        private Camera real, cam;
        private AudioListener ownEar, ear;
        private Lamp key;
        private Look lit;
        public float Reach = 7f;
        public float Light = 2.6f;          // how bright the lamp beside the camera is, for the next Eye
        private Func<TrailerView> view;
        private bool rigid, fresh, lampWas, spillWas, quietWas, open;
        private float musicWas;
        private Vector3 eye, at;
        private float reach = 1f;
        private readonly List<Renderer> veiled = new List<Renderer>(), all = new List<Renderer>();

        public static TrailerStage Open(Game game, string folder, Action<string> write)
        {
            var stage = new GameObject("Trailer").AddComponent<TrailerStage>();
            DontDestroyOnLoad(stage.gameObject);
            stage.game = game;
            stage.folder = folder;
            stage.write = write;
            stage.Cast = stage.gameObject.AddComponent<TrailerCast>();
            stage.Begin();
            return stage;
        }

        private void Begin()
        {
            open = true;
            QualitySettings.vSyncCount = 0;
            Time.captureFramerate = Fps;
            Time.fixedDeltaTime = 1f / Fps;
            Time.maximumDeltaTime = .2f;
            second = typeof(NetworkTimeSystem).GetField("m_TimeSec", BindingFlags.Instance | BindingFlags.NonPublic);
            if (second == null) write("ERROR trailer: NGO has no m_TimeSec any more, the train will not run in step");
            NetworkUpdateLoop.RegisterNetworkUpdate(this, NetworkUpdateStage.Initialization);
            // From here on the sound goes into the file, the speakers stay silent.
            channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            if (AudioSettings.speakerMode != AudioSpeakerMode.Mono && AudioSettings.speakerMode != AudioSpeakerMode.Stereo)
                write("ERROR trailer: the sound is " + AudioSettings.speakerMode + ", only stereo can be saved");
            TrailerEar.Begin(AudioSettings.outputSampleRate, channels);
            TermScreen.Hidden = true;
            quietWas = Options.Quiet;
            musicWas = Options.Music;
            Options.Quiet = Options.Silent = false;
            Options.Hear();
            Options.Music = 0f;                       // the trailer gets music of its own
            game.cut = true;
            packers = new Thread[Mathf.Clamp(SystemInfo.processorCount / 2, 2, 6)];
            for (int i = 0; i < packers.Length; i++)
            {
                packers[i] = new Thread(() => { foreach (var job in jobs.GetConsumingEnumerable()) Pack(job); }) { IsBackground = true };
                packers[i].Start();
            }
            RenderPipelineManager.beginCameraRendering += Veil;
            RenderPipelineManager.endCameraRendering += Unveil;
            StartCoroutine(Record());
        }

        public void Close()
        {
            if (!open) return;
            Eye(null);
            open = false;
            AsyncGPUReadback.WaitAllRequests();
            jobs.CompleteAdding();
            foreach (var packer in packers) packer.Join();
            RenderPipelineManager.beginCameraRendering -= Veil;
            RenderPipelineManager.endCameraRendering -= Unveil;
            NetworkUpdateLoop.UnregisterNetworkUpdate(this, NetworkUpdateStage.Initialization);
            TermScreen.Hidden = false;
            Options.Silent = true;
            Options.Quiet = quietWas;
            Options.Music = musicWas;
            AudioListener.volume = 0f;
            TrailerEar.End();
            Time.captureFramerate = 0;
        }

        private void OnDestroy() => Close();

        // ---------- the network clock ----------

        private FieldInfo second;
        private NetworkTimeSystem clock;
        private double goal;

        // NGO adds the real seconds of this frame a little later. They are taken off here, so what comes out is 1/60 s.
        public void NetworkUpdate(NetworkUpdateStage stage)
        {
            var manager = NetworkManager.Singleton;
            if (second == null || !manager || !manager.IsListening || manager.NetworkTimeSystem == null) return;
            if (clock != manager.NetworkTimeSystem)
            {
                clock = manager.NetworkTimeSystem;
                goal = (double)second.GetValue(clock);
            }
            goal += 1.0 / Fps;
            second.SetValue(clock, goal - Time.unscaledDeltaTime);
        }

        // ---------- the camera ----------

        // From now on the film sees this. null: it looks through the eyes of the player.
        public void Eye(Func<TrailerView> wanted, bool stiff = false)
        {
            view = wanted;
            rigid = stiff;
            fresh = true;
            reach = 1f;
            if (wanted == null) Leave();
            else Enter();
        }

        private void Enter()
        {
            if (cam) return;
            var player = game.player;
            real = player.cam;
            lampWas = player.lamp.enabled;
            spillWas = player.spill.enabled;
            player.lamp.enabled = player.spill.enabled = false;
            cam = new GameObject("Trailer camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.CopyFrom(real);
            cam.layerCullDistances = real.layerCullDistances;
            cam.nearClipPlane = .05f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;
            real.enabled = false;
            player.cam = cam;
            Gfx.Watch(cam);
            ownEar = real.GetComponent<AudioListener>();
            if (!ownEar) ownEar = FindAnyObjectByType<AudioListener>();
            if (ownEar) ownEar.enabled = false;
            ear = cam.gameObject.AddComponent<AudioListener>();
            // One warm lamp beside the camera, so the faces are not black.
            var lamp = new GameObject("Trailer lamp").AddComponent<Light>();
            lamp.transform.SetParent(cam.transform, false);
            lamp.type = LightType.Point;
            lamp.range = Reach;
            lamp.color = new Color(1f, .84f, .66f);
            lamp.shadows = LightShadows.None;
            key = new Lamp { l = lamp, i = Light, glow = 0f, power = false, on = true };
            lit = game.world ? game.world.look : game.lobby.look;
            lit.lamps.Add(key);
        }

        private Lamp torch;
        private Look torchIn;

        // A lamp for a shot through the eyes of the player. 0 takes it away.
        public void Torch(float power)
        {
            if (torch != null)
            {
                if (torchIn != null) torchIn.lamps.Remove(torch);
                if (torch.l) Destroy(torch.l.gameObject);
                torch = null;
            }
            if (power <= 0f) return;
            var lamp = new GameObject("Trailer torch").AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 9f;
            lamp.color = new Color(1f, .87f, .72f);
            lamp.shadows = LightShadows.None;
            torch = new Lamp { l = lamp, i = power, glow = 0f, power = false, on = true };
            torchIn = game.world ? game.world.look : game.lobby.look;
            torchIn.lamps.Add(torch);
        }

        // A light that goes with something dark, so that it can be seen.
        public void Shine(Transform on, Vector3 where, float power, float range)
        {
            var into = game.world ? game.world.look : game.lobby.look;
            into.lamps.RemoveAll(old => !old.l);
            var lamp = new GameObject("Trailer shine").AddComponent<Light>();
            lamp.transform.SetParent(on, false);
            lamp.transform.localPosition = where;
            lamp.type = LightType.Point;
            lamp.range = range;
            lamp.color = new Color(.72f, .84f, 1f);
            lamp.shadows = LightShadows.None;
            // Look puts out what is too far from the eye. It gets the place of the lamp, high enough to throw no shadows.
            into.lamps.Add(new Lamp { l = lamp, i = power, glow = 0f, power = false, on = true, p = lamp.transform.position + Vector3.up * 24f, room = -24f });
        }

        private void Leave()
        {
            if (!cam) return;
            if (lit != null) lit.lamps.Remove(key);
            lit = null;
            key = null;
            var player = game.player;
            if (ear) ear.enabled = false;
            if (ownEar) ownEar.enabled = true;
            if (real)
            {
                real.enabled = true;
                player.cam = real;
                Gfx.Watch(real);
            }
            player.lamp.enabled = lampWas;
            player.spill.enabled = spillWas;
            Destroy(cam.gameObject);
            cam = null;
        }

        private void LateUpdate()
        {
            if (torch != null)
            {
                var head = game.player.cam.transform;
                torch.p = torch.l.transform.position = head.position + head.rotation * new Vector3(-.55f, .5f, .1f);
            }
            if (!cam || view == null) return;
            var want = view();
            float dt = Time.deltaTime;
            if (fresh || rigid)
            {
                eye = want.Eye;
                at = want.At;
            }
            else
            {
                eye = Vector3.Lerp(eye, want.Eye, 1f - Mathf.Exp(-9f * dt));
                at = Vector3.Lerp(at, want.At, 1f - Mathf.Exp(-11f * dt));
            }
            var place = eye;
            var way = eye - at;
            float far = way.magnitude;
            // Rock between the camera and what it films: the camera comes closer, and goes back slowly.
            if (!rigid && far > .5f && far < 6f)
            {
                float free = 1f;
                foreach (var hit in Physics.SphereCastAll(at, .16f, way / far, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (hit.distance > 0f && !hit.rigidbody && !hit.collider.GetComponentInParent<PlayerMovement>())
                        free = Mathf.Min(free, hit.distance / far);
                free = Mathf.Max(free, Mathf.Min(1f, .9f / far));
                reach = fresh ? free : Mathf.Lerp(reach, free, 1f - Mathf.Exp(-(free < reach ? 14f : 2.5f) * dt));
                place = at + way * reach;
            }
            fresh = false;
            var look = Quaternion.LookRotation(at - place);
            // Somebody holds this camera.
            float t = Time.time * .55f, hand = rigid ? .35f : 1f;
            float Noise(float row) => (Mathf.PerlinNoise(t, row) - .5f) * 2f * hand;
            place += look * new Vector3(Noise(1.3f), Noise(4.7f), 0f) * .018f;
            look *= Quaternion.Euler(Noise(9.1f) * .7f, Noise(13.9f) * .7f, want.Roll + Noise(21.7f) * .6f);
            cam.transform.SetPositionAndRotation(place, look);
            cam.fieldOfView = want.Fov;
            if (key == null) return;
            key.l.transform.position = place + look * new Vector3(.7f, .7f, -.1f);
            key.p = key.l.transform.position;
        }

        // The player who runs this film stands somewhere too. Only this camera does not see it.
        private void Veil(ScriptableRenderContext context, Camera camera)
        {
            var own = GameServices.LocalBody?.Root;
            if (!cam || camera != cam || !own) return;
            own.GetComponentsInChildren(true, all);
            foreach (var piece in all)
                if (!piece.forceRenderingOff)
                {
                    piece.forceRenderingOff = true;
                    veiled.Add(piece);
                }
        }

        private void Unveil(ScriptableRenderContext context, Camera camera)
        {
            foreach (var piece in veiled)
                if (piece) piece.forceRenderingOff = false;
            veiled.Clear();
        }

        // ---------- the recorder ----------

        private struct Job
        {
            public string File;
            public byte[] Raw;
            public int Width, Height;
        }

        private readonly BlockingCollection<Job> jobs = new BlockingCollection<Job>();
        private Thread[] packers;
        private RenderTexture screen;
        private string shot;
        private int count, waiting, bad, channels = 2;
        private AudioListener heard;
        private double due, from, latest;

        public void Roll(string name)
        {
            shot = Path.Combine(folder, name);
            string frames = Path.Combine(shot, "host");
            if (Directory.Exists(frames)) Directory.Delete(frames, true);
            Directory.CreateDirectory(frames);
            count = 0;
            latest = 0;
            from = due;
        }

        // How many pictures the shot has.
        public int Cut()
        {
            if (shot == null) return 0;
            AsyncGPUReadback.WaitAllRequests();
            SaveSound(Path.Combine(shot, "sound.wav"));
            if (bad > 0) write("ERROR trailer: " + bad + " pictures could not be read back");
            shot = null;
            return count;
        }

        private IEnumerator Record()
        {
            var end = new WaitForEndOfFrame();
            bool flip = SystemInfo.graphicsUVStartsAtTop;
            while (open)
            {
                yield return end;
                if (!open) yield break;
                Listen();
                if (shot == null) continue;
                if (!screen || screen.width != Screen.width || screen.height != Screen.height)
                {
                    AsyncGPUReadback.WaitAllRequests();
                    if (screen) Destroy(screen);
                    screen = new RenderTexture(Screen.width, Screen.height, 0);
                }
                // The disk is behind: the game stands still for a moment. Nobody sees that in the film.
                if (waiting >= Ahead) AsyncGPUReadback.WaitAllRequests();
                while (jobs.Count >= Ahead) Thread.Sleep(2);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
                int width = screen.width, height = screen.height;
                string file = Path.Combine(shot, "host", "f_" + count++ + ".jpg");
                waiting++;
                AsyncGPUReadback.Request(screen, 0, TextureFormat.RGBA32, done =>
                {
                    waiting--;
                    if (done.hasError)
                    {
                        bad++;
                        return;
                    }
                    var data = done.GetData<byte>();
                    var raw = new byte[data.Length];
                    int row = width * 4;
                    if (flip)
                        for (int y = 0; y < height; y++) NativeArray<byte>.Copy(data, y * row, raw, (height - 1 - y) * row, row);
                    else data.CopyTo(raw);
                    jobs.Add(new Job { File = file, Raw = raw, Width = width, Height = height });
                });
            }
        }

        private static void Pack(Job job)
        {
            try
            {
                var jpg = ImageConversion.EncodeArrayToJPG(job.Raw, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB,
                    (uint)job.Width, (uint)job.Height, 0, Quality);
                File.WriteAllBytes(job.File, jpg);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        // Unity plays the sound in real time and its AudioRenderer stands still in a built game. So the pictures keep to
        // real time too: a fast one waits, a slow one is made up for by the next ones. The film stays 1/60 s a picture.
        private void Listen()
        {
            if (!heard || !heard.isActiveAndEnabled || !heard.GetComponent<TrailerEar>())
            {
                heard = null;
                foreach (var one in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                    if (one.isActiveAndEnabled)
                    {
                        heard = one;
                        if (!one.GetComponent<TrailerEar>()) one.gameObject.AddComponent<TrailerEar>();
                    }
            }
            due += 1.0 / Fps;
            double late = TrailerEar.Now - due;
            // Something was loaded between two shots.
            if (shot == null && late > .1) due = TrailerEar.Now;
            else if (late > latest) latest = late;
            while (TrailerEar.Now < due)
                if (due - TrailerEar.Now > .003) Thread.Sleep(1);
        }

        private void SaveSound(string file)
        {
            var sound = TrailerEar.Take(from, count / (double)Fps);
            int rate = AudioSettings.outputSampleRate, bytes = sound.Length * 2;
            write("trailer: the pictures were at most " + (latest * 1000).ToString("0") + " ms behind the sound");
            using var to = new BinaryWriter(File.Create(file));
            void Word(string word) => to.Write(System.Text.Encoding.ASCII.GetBytes(word));
            Word("RIFF");
            to.Write(36 + bytes);
            Word("WAVE");
            Word("fmt ");
            to.Write(16);
            to.Write((short)1);
            to.Write((short)channels);
            to.Write(rate);
            to.Write(rate * channels * 2);
            to.Write((short)(channels * 2));
            to.Write((short)16);
            Word("data");
            to.Write(bytes);
            foreach (short sample in sound) to.Write(sample);
        }
    }

    // Sits beside the listener, writes down what it hears and lets nothing out to the speakers.
    internal sealed class TrailerEar : MonoBehaviour
    {
        private static readonly object gate = new object();
        private static readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private static readonly List<short> heard = new List<short>();
        private static int rate = 48000, channels = 2;
        private static bool on;

        public static double Now => watch.Elapsed.TotalSeconds;

        public static void Begin(int samples, int wide)
        {
            lock (gate)
            {
                rate = samples;
                channels = wide;
                heard.Clear();
                on = true;
                watch.Restart();
            }
        }

        public static void End() { lock (gate) { on = false; heard.Clear(); } }

        // The sound thread calls this.
        private void OnAudioFilterRead(float[] data, int count)
        {
            lock (gate)
            {
                if (!on || count != channels) return;
                // While no listener was there nothing was heard. Silence takes that place.
                long due = (long)(Now * rate) * channels - data.Length;
                if (due - heard.Count > rate / 10 * channels) while (heard.Count < due) heard.Add(0);
                foreach (float x in data) heard.Add((short)(Mathf.Clamp(x, -1f, 1f) * short.MaxValue));
            }
            Array.Clear(data, 0, data.Length);
        }

        public static short[] Take(double from, double seconds)
        {
            var part = new short[(long)Math.Round(seconds * rate) * channels];
            // The end of the shot may still be on its way.
            for (int i = 0; i < 200 && (long)((from + seconds) * rate) * channels > Heard; i++) Thread.Sleep(1);
            lock (gate)
            {
                long at = (long)(from * rate) * channels;
                for (long i = 0; i < part.Length && at + i < heard.Count; i++) part[i] = heard[(int)(at + i)];
            }
            return part;
        }

        private static long Heard { get { lock (gate) return heard.Count; } }
    }
}
