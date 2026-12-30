using System;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using Unity.Netcode;
using UnityEngine;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;

namespace MineYourBusiness.Player.Fakes
{
    // Opt-in regression using two localhost players and actual replicated movement.
    internal sealed class FakeSkinwalkerTrial : MonoBehaviour
    {
        private FakeNetworkManager fake;
        private NetworkManager manager;
        private bool host, connected, moved, split, sawDouble, done;
        private float time, since;
        private Phase phase;
        private int errors;
        private ulong victim;
        private Vector3 origin;
        private float beckonAt, finishAfter;
        private bool rescue, returning, sawGrab, sawRupture;
        private bool flee, fled, lifted, landed, scare, staged, capture, remote;
        private float fledAt;
        private bool savedLift, savedImpact;

        private static void Snapshot(PlayerHealth owner, string name)
        {
            // Batch players have no visible back buffer. Render the actual owner's lens.
            var lens = owner.GetComponentInChildren<Camera>();
            var oldTarget = lens.targetTexture;
            var old = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(800, 600, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(800, 600, TextureFormat.RGB24, false);
            try
            {
                lens.targetTexture = rt;
                lens.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,800,600), 0, 0);
                image.Apply();
                var directory = System.IO.Directory.CreateDirectory("Logs");
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory.FullName, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                lens.targetTexture = oldTarget;
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(image);
            }
        }
        private bool voice, sentVoice, learned;
        private byte[] sample;
        private int frame, callNumber;
        private float nextContact, nextPhrase=1;
        private int samples, calls;

        internal static void Attach(FakeNetworkManager network)
        {
            var args = Environment.GetCommandLineArgs();
            bool host = Array.IndexOf(args,"-skinHost") >= 0;
            if (!host && Array.IndexOf(args,"-skinClient") < 0) return;
            var test = network.gameObject.AddComponent<FakeSkinwalkerTrial>();
            test.host = host;
            test.rescue = Array.IndexOf(args,"-skinRescue") >= 0;
            test.voice = Array.IndexOf(args,"-skinSpeechTest") >= 0;
            test.flee = Array.IndexOf(args,"-skinFlee") >= 0;
            test.staged = Array.IndexOf(args,"-skinStage") >= 0;
            test.capture = Array.IndexOf(args,"-skinCapture") >= 0;
            test.remote = Array.IndexOf(args,"-skinRemote") >= 0;
            test.fake = network;
            test.manager = network.GetComponent<NetworkManager>();
            Application.runInBackground = true;
            Application.targetFrameRate = 45;
            Application.logMessageReceived += test.Count;
            GameEvents.PlayerDied += test.Death;
        }
        private void Count(string text,string stack,LogType type)
        {
            if (type is LogType.Exception or LogType.Error or LogType.Assert) errors++;
        }
        private void Death(PlayerDiedInfo death)
        {
            if (death.ClientId == victim && death.Cause == DeathCause.Monster) split = true;
        }
        private void OnDestroy()
        {
            Application.logMessageReceived -= Count;
            GameEvents.PlayerDied -= Death;
        }
        private void Finish(bool pass, string reason)
        {
            if (done) return;
            done = true;
            bool ok = pass && errors == 0;
            Debug.Log("SKINWALKER PAIR " + (ok ? "PASS " : "FAIL ") + reason + " errors " + errors);
            // Shutdown immediately after a host kill would drop the last NetworkVariable delta.
            if (ok && host) finishAfter = time + 1.5f;
            else Application.Quit(ok ? 0 : 1);
        }
        private void Update()
        {
            time += Time.unscaledDeltaTime;
            if (done)
            {
                if (time >= finishAfter) Application.Quit(errors > 0 ? 1 : 0);
                return;
            }
            if (time > 68) { Finish(false,"timeout "+phase); return; }
            if (!connected && time >= (host ? .6f : 2))
            {
                if (host) fake.BeginHunt(); else fake.Begin(false);
                connected = true;
            }
            var m = Skinwalker.Active;
            if (!m || !m.IsSpawned || PlayerRegistry.All.Count != 2) return;
            var a = PlayerRegistry.All[0];
            var b = PlayerRegistry.All[1];
            if (a.ClientId != 0) (a,b) = (b,a);
            if (remote) (a,b) = (b,a);
            if (since == 0)
            {
                since = time;
                origin = m.transform.position;
                if (host && staged) { fake.StagePair(); return; }
                if (host)
                {
                    a.ServerTeleport(new Vector3(3,.05f,-3),Quaternion.Euler(0,180,0));
                    b.ServerTeleport(new Vector3(4,.05f,-3),Quaternion.Euler(0,180,0));
                }
            }
            float elapsed = time - since;
            if (voice && !host && !sentVoice)
            {
                m.EnableImitation();
                if (m.CanReadVoice && elapsed > nextPhrase)
                {
                    if (sample == null)
                    {
                        sample = System.IO.File.ReadAllBytes(callNumber==0 ? "Logs/polski0.wav" : "Logs/polski5.wav");
                        frame = System.Text.Encoding.ASCII.GetString(sample).IndexOf("data", StringComparison.Ordinal) + 8;
                    }
                    if (frame < sample.Length + 16000)
                    {
                        var audio = new float[800];
                        bool loud = false;
                        for (int j=0; j<800 && frame+2*j+1<sample.Length; ++j)
                        {
                            audio[j] = BitConverter.ToInt16(sample, frame+2*j) / 32768f;
                            loud |= Mathf.Abs(audio[j]) > .02f;
                        }
                        m.MicrophoneFrame(audio,1,loud);
                        if (loud) b.Body.GetComponent<PlayerVoice>().Report(255);
                        frame += 1600;
                    }
                    else
                    {
                        sample=null;
                        nextPhrase=elapsed+3.3f;
                        Debug.Log($"TRIAL fixture {callNumber+1} sent at {elapsed:F1}");
                        sentVoice=++callNumber==2;
                    }
                }
            }
            if (host && voice && !moved && m.InvitationCount(b.ClientId)!=samples)
            {
                samples=m.InvitationCount(b.ClientId);
                learned=samples>=2;
                Debug.Log($"TRIAL stored {samples} at {elapsed:F1}");
            }
            if (host && voice && m.ReceivedCalls!=calls)
            {
                calls=m.ReceivedCalls;
                Debug.Log($"TRIAL received {calls} at {elapsed:F1}");
            }
            if (host && voice && !learned && elapsed>20)
            { Finish(false,"expected two stored invitations, got "+samples); return; }
            if (phase != m.CurrentPhase)
            {
                phase = m.CurrentPhase;
                Debug.Log($"TRIAL {elapsed:F1} {phase} hunter {m.transform.position} party {a.Body.position} {b.Body.position}");
            }
            if (elapsed < 9 && (phase == Phase.Change || phase == Phase.Beckon || phase == Phase.Seize))
            { Finish(false,"pair together"); return; }
            if (host && !moved && elapsed >= 9 && (!voice || learned))
            {
                moved = true;
                if (!staged) b.ServerTeleport(new Vector3(-13,.05f,-12), Quaternion.Euler(0,225,0));
                Debug.Log("TRIAL separated");
            }
            if (host && rescue && moved && elapsed<16)
            {
                if (phase==Phase.Change || phase==Phase.Beckon) { Finish(false,"still audible"); return; }
                if (elapsed>=nextContact)
                {
                    nextContact=elapsed+.8f;
                    GameEvents.RaiseNoiseMade(new NoiseInfo {SourceClientId=b.ClientId,Kind=NoiseKind.Voice,
                        Position=b.Body.position+Vector3.up*1.5f,Radius=42});
                }
            }
            if (phase == Phase.Beckon && !sawDouble)
            {
                var coat = m.transform.Find("Borrowed coat");
                if (!coat || !coat.gameObject.activeSelf || coat.GetComponentsInChildren<MeshRenderer>().Length < 10)
                    return;
                if (m.CopiedId!=b.ClientId) { Finish(false,"wrong identity"); return; }
                var band=coat.Find("Torso/Stripe");
                if (!band || !band.GetComponent<MeshRenderer>().HasPropertyBlock())
                { Finish(false,"missing identity colour"); return; }
                if (beckonAt == 0) beckonAt = time;
                if (host && voice)
                {
                    if (!learned) { Finish(false,"no phrase captured"); return; }
                    if (m.ReceivedCalls<2) return;
                    if (time - beckonAt < 3.5f) return;
                    Debug.Log("TRIAL host received two calls");
                }
                sawDouble = true;
                var chosen = m.CopiedId == a.ClientId ? b : a;
                victim = chosen.ClientId;
            }
            if (host && flee && sawDouble && !fled && phase == Phase.Beckon &&
                Vector3.Distance(m.transform.position,a.Body.position) < 1.53f)
            {
                var away = Vector3.ProjectOnPlane(a.Body.position - m.transform.position, Vector3.up).normalized;
                a.ServerTeleport(a.Body.position + away*.85f + Vector3.up*.03f, Quaternion.LookRotation(away));
                fled = true;
                fledAt = time;
                Debug.Log($"TRIAL backing off at {elapsed:F1}");
            }
            if (phase==Phase.Seize && GameObject.Find("Torn jacket") && GameObject.Find("Torn boots"))
                sawRupture = true;
            if (phase == Phase.Seize && a is PlayerHealth held && held.HeldBy(m.NetworkObjectId))
            {
                if (host && flee && !sawGrab && (!fled || time-fledAt > 2.5f)) { Finish(false,"no early pursuit"); return; }
                sawGrab = true;
                if (held.Ending != PlayerHealth.Finish.HeadSlam) { Finish(false,"wrong grip"); return; }
                float height = held.GripPosition.y - held.SlamOrigin.y;
                if (host && flee && Vector3.Distance(m.transform.position, held.SlamOrigin) < .7f)
                { Finish(false, "coasted through victim"); return; }
                if (height > .82f && a.Body.position.y > held.SlamOrigin.y + .68f) lifted = true;
                if (lifted && held.SlamTime >= .62f && height < .05f && a.Body.position.y < held.SlamOrigin.y + .14f)
                    landed = true;
                if (!held.IsOwner && held.SlamTime > .72f &&
                    Vector3.Dot(a.Body.Find("Miner").up, Vector3.up) > .12f)
                { Finish(false, "remote miner still upright"); return; }
                if (capture && held.IsOwner)
                {
                    if (lifted && !savedLift) { savedLift = true; Snapshot(held, "slamLift"); }
                    if (landed && !savedImpact) { savedImpact = true; Snapshot(held, "slamImpact"); }
                }
                if (!scare && landed && held.SlamTime > .83f)
                {
                    var head = m.transform.Find("Pale/Spine/Head");
                    var eye = a.Body.Find("Eyes");
                    if (head && Vector3.Distance(head.position,held.SlamHead)<.57f &&
                        (!held.IsOwner || (eye && eye.position.y < held.SlamOrigin.y+.53f &&
                        Vector3.Dot(eye.forward,(head.position-eye.position).normalized)>.9f)))
                    {
                        scare = true;
                        if (capture && held.IsOwner) Snapshot(held, "slamScare");
                    }
                }
                if (host && rescue && lifted && !returning)
                {
                    returning = true;
                    var friend = a.ClientId == victim ? b : a;
                    friend.ServerTeleport(m.transform.position + Vector3.right * 2f, Quaternion.identity);
                    Debug.Log("TRIAL friend returned");
                }
            }
            if (rescue && sawGrab && phase == Phase.Retreat)
            {
                var player = (a.ClientId == victim ? a : b) as PlayerHealth;
                if (player && player.IsAlive && !player.Grabbed)
                    Finish(!split, "friend interrupted grab");
            }
            if (rescue && phase == Phase.Tear) { Finish(false,"ignored witness"); return; }
            if (phase == Phase.Tear && sawDouble && (!host || split))
            {
                bool dead = a.ClientId == victim ? !a.IsAlive : !b.IsAlive;
                if (dead)
                    Finish(sawRupture && lifted && landed && scare && Vector3.Distance(origin,m.transform.position) > .1f,
                        $"rupture {sawRupture} lift {lifted} landed {landed} scare {scare} death {dead}");
            }
        }
    }
}
