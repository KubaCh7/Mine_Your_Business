using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Monsters
{
    public sealed partial class Skinwalker
    {
        private const int Chunk = 800, MaxClip = 48001;
        private sealed class Transfer
        {
            public byte[] bytes;
            public int offset;
            public float start;
            public byte[] Accept(byte[] data, int index, int size, float time)
            {
                if (size < 3200 || size > MaxClip || index < 0 || index >= size ||
                    data == null || data.Length != Math.Min(Chunk, size - index)) return null;
                if (index == 0)
                {
                    if (bytes != null && time - start < 1) return null;
                    start = time;
                    offset = 0;
                    bytes = new byte[size];
                }
                if (bytes == null || bytes.Length != size || offset != index || time - start > 4) return null;
                Array.Copy(data, 0, bytes, offset, data.Length);
                offset += data.Length;
                if (offset != size) return null;
                var ready = bytes;
                bytes = null;
                return ready;
            }
        }

        internal static Skinwalker Active { get; private set; }
        private readonly Dictionary<ulong, Transfer> uploads = new();
        private Transfer received = new();
        private PolishCallReader reader;
        private AudioSource speaker;
        private byte[] upload, playback;
        private int sent, streamed;
        private ulong? listener;
        private float endAt;
        private float nextPacket, nextEcho;
        private void OpenVoice()
        {
            Active = this;
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 1;
            speaker.dopplerLevel = 0;
            speaker.minDistance = 3;
            speaker.maxDistance = rules.voiceRange;
            speaker.rolloffMode = AudioRolloffMode.Linear;
            speaker.priority = 48;
        }

        private void CloseVoice()
        {
            if (Active == this) Active = null;
            reader?.Dispose();
            reader = null;
            uploads.Clear();
            playback = upload = null;
            StopEcho();
            if (speaker) Destroy(speaker);
        }

        internal void MicrophoneFrame(float[] samples, int channels, bool loud)
            => reader?.Push(samples, channels, loud);

        internal void Withdraw()
        {
            if (reader == null) return;
            reader.Dispose();
            reader = null;
            upload = null;
            if (IsSpawned && NetworkManager.IsListening) ForgetRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ForgetRpc(RpcParams rpc = default)
        {
            var id = rpc.Receive.SenderClientId;
            uploads.Remove(id);
            var t = Find(id);
            if (t != null) t.calls.Clear();
            if (model != null && model.Id == id) Silence();
        }

        private static byte[] Packet(byte[] data, int i)
        {
            var chunk = new byte[Math.Min(Chunk, data.Length - i)];
            Array.Copy(data, i, chunk, 0, chunk.Length);
            return chunk;
        }

        internal void EnableImitation()
        {
            reader ??= new PolishCallReader();
        }

        internal bool CanReadVoice => reader != null && reader.Available;
        internal int ReceivedCalls { get; private set; }

        private void UpdateVoice()
        {
            var keyboard = Keyboard.current;
            if (IsClient && keyboard != null && keyboard.f8Key.wasPressedThisFrame)
            {
                if (reader != null) Withdraw();
                else EnableImitation();
            }
            if (reader != null && upload == null) { upload = reader.Poll(); sent = 0; }
            // Pace by time, with a bounded catch-up budget at low frame rates.
            float now = Time.unscaledTime;
            for (int i=0; i<3 && upload != null && now>=nextPacket; i++)
            {
                nextPacket = Mathf.Max(nextPacket,now-.04f)+.02f;
                UploadRpc(Packet(upload, sent), sent, upload.Length);
                sent += Chunk;
                if (sent >= upload.Length) upload = null;
            }
            if (IsServer && listener.HasValue)
            {
                if (Time.time >= endAt) Silence();
                else for (int i=0; i<3 && playback != null && now>=nextEcho; i++)
                {
                    nextEcho = Mathf.Max(nextEcho,now-.04f)+.02f;
                    EchoRpc(Packet(playback, streamed), streamed, playback.Length,
                        RpcTarget.Single(listener.Value, RpcTargetUse.Temp));
                    streamed += Chunk;
                    if (streamed >= playback.Length) playback = null;
                }
            }
            if (speaker && speaker.clip && !speaker.isPlaying) StopEcho();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void UploadRpc(byte[] data, int index, int length, RpcParams rpc = default)
        {
            ulong id = rpc.Receive.SenderClientId;
            var t = Find(id);
            if (t == null || !t.player.IsAlive || Time.time - t.recorded < rules.sampleGap) return;
            if (index == 0)
            {
                // Both the voice activity and audibility must have been observed on the host.
                if (Time.time - t.lastVoice > 3 || D(t.Head, Eyes) > rules.hearing) return;
                if (!uploads.ContainsKey(id)) uploads.Add(id, new Transfer());
            }
            if (!uploads.TryGetValue(id, out var transfer)) return;
            var complete = transfer.Accept(data, index, length, Time.time);
            if (complete == null) return;
            var meaning = (SkinwalkerTrust.Meaning)complete[0];
            if (complete[0] > (byte)SkinwalkerTrust.Meaning.Discovery) { uploads.Remove(id); return; }
            var audio = new byte[complete.Length - 1];
            Array.Copy(complete,1,audio,0,audio.Length);
            if (t.calls.Count==6) t.calls.RemoveAt(UnityEngine.Random.Range(0,t.calls.Count));
            t.calls.Add(new Sample {clip=audio,meaning=meaning,at=Time.time});
            // Compare start times so slower uploads do not extend the sample gap.
            t.recorded = transfer.start;
            uploads.Remove(id);
        }

        private struct Sample
        {
            public float at;
            public byte[] clip;
            public SkinwalkerTrust.Meaning meaning;
        }

        private int PickCall(Trace source,Trace victim,float now)
        {
            int pick=-1, options=0;
            for (int i=0;i<source.calls.Count;i++)
            {
                var call=source.calls[i];
                if (now-call.at<rules.callAge || !SkinwalkerTrust.Fits(call.meaning,
                    now-victim.lastVoice<rules.questionWindow,
                    now-impactAt<rules.impactWindow && D(impactSite,Position)<rules.witnessRange,
                    now-miningAt<rules.memorySeconds && D(miningSite,Position)<rules.witnessRange)) continue;
                if (UnityEngine.Random.Range(0,++options)==0) pick=i;
            }
            return pick;
        }

        private void SendEcho(ulong to, byte[] bytes)
        {
            listener = to;
            playback = bytes;
            streamed = 0;
            endAt = Time.time + 4 + bytes.Length / 16000f;
        }

        private void Silence()
        {
            if (listener.HasValue && NetworkManager.ConnectedClients.ContainsKey(listener.Value))
                StopRpc(RpcTarget.Single(listener.Value, RpcTargetUse.Temp));
            listener = null;
            playback = null;
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void StopRpc(RpcParams rpc = default) => StopEcho();

        private void StopEcho()
        {
            received = new Transfer();
            if (!speaker || !speaker.clip) return;
            speaker.Stop();
            Destroy(speaker.clip);
            speaker.clip = null;
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void EchoRpc(byte[] data, int index, int length, RpcParams rpc = default)
        {
            var clip = received.Accept(data, index, length, Time.time);
            if (clip == null || !speaker) return;
            StopEcho();
            var decoded = new float[clip.Length];
            for (int i = 0; i < decoded.Length; i++)
            {
                float v = (clip[i] - 128) / 127f;
                decoded[i] = v * Mathf.Abs(v) * Mathf.Min(1, Mathf.Min(i, clip.Length-1-i) / 160f);
            }
            ReceivedCalls++;
            speaker.clip = AudioClip.Create("Echo", decoded.Length, 1, 16000, false);
            speaker.clip.SetData(decoded, 0);
            speaker.Play();
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsClient) return;
            string line = reader == null ? "F8 + microphone M  -  Allow it to repeat short calls in this session" :
                reader.Loading ? "Starting the Polish speech model..." : reader.Available ?
                "F8  -  Stop the voice repeating and delete the samples" : "No Polish model  -  The Skinwalker uses gestures";
            GUI.Label(new Rect(18, Screen.height - 132, 570, 25), line);
        }
    }
}
