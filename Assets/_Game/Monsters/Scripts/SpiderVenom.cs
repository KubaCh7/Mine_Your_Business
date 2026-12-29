using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Monsters
{
    public sealed partial class SpiderColony
    {
        public struct Bites : INetworkSerializeByMemcpy, System.IEquatable<Bites>
        {
            public ulong Owner;
            // Each byte counts fangs in one small cluster. Further attacks add to existing injuries.
            public ulong Slots;
            public int At(int slot) => (int)((Slots >> (8 * slot)) & 255);
            public int Count => At(0) + At(1) + At(2) + At(3) + At(4);
            public bool Equals(Bites other) => Owner == other.Owner && Slots == other.Slots;
        }

        private struct Attempt
        {
            public ulong Owner;
            public int Slot;
            public double Start, Last, Attack;
        }

        private readonly Dictionary<ulong, Attempt> attempts = new();
        private readonly Dictionary<ulong, double> nextTick = new();
        private readonly Dictionary<ulong, FangView> wounds = new();
        private float healthCeiling;
        private int Injury(ulong id)
        {
            for (int i = 0; i < injuries.Count; i++)
                if (injuries[i].Owner == id) return i;
            return -1;
        }

        public Bites Wounds(ulong id)
        {
            int index = Injury(id);
            return index < 0 ? default : injuries[index];
        }

        private void Bite(IPlayer player)
        {
            ulong id = player.ClientId;
            int index = Injury(id);
            var b = index < 0 ? new Bites { Owner = id } : injuries[index];
            int count = Random.Range(2, 6);
            int[] slots = { 0, 1, 2, 3, 4 };
            for (int i = 0; i < count; i++)
            {
                int j = Random.Range(i, 5);
                (slots[i], slots[j]) = (slots[j], slots[i]);
                if (b.At(slots[i]) < 255) b.Slots += 1UL << (8 * slots[i]);
            }
            if (index < 0)
            {
                injuries.Add(b);
                nextTick[id] = Now + rules.venomInterval;
                if (player is CaveEncounter cave) healthCeiling = cave.Miner.health;
            }
            else injuries[index] = b;
        }

        private void TickVenom()
        {
            for (int i = injuries.Count - 1; i >= 0; i--)
            {
                var b = injuries[i];
                var player = Find(b.Owner);
                if (player == null || (player is PlayerHealth hp && !hp.IsAlive))
                {
                    injuries.RemoveAt(i);
                    nextTick.Remove(b.Owner);
                    attempts.Clear();
                    continue;
                }
                if (player is CaveEncounter cave && cave.InCave)
                {
                    // The sandbox otherwise restores 1.5 HP/s, more than the slow venom tick.
                    healthCeiling = Mathf.Min(healthCeiling, cave.Miner.health);
                    cave.Miner.health = healthCeiling;
                }
                if (!player.IsAlive || Now < nextTick[b.Owner]) continue;
                nextTick[b.Owner] = Now + rules.venomInterval;
                player.ServerTakeDamage(b.Count, DeathCause.Monster);
                if (player is CaveEncounter solo) healthCeiling = solo.Miner.health;
            }
        }

        private static bool Available(IPlayer p) => p != null && p.IsAlive &&
            (!(p is PlayerHealth hp) || (!hp.Busy && !hp.Drinking));

        private static Vector3 FangPoint(IPlayer player, int slot)
        {
            var height = player is PlayerHealth hp ? hp.ChestHeight : 1f;
            return player.Body.TransformPoint(new Vector3(slot % 2 == 0 ? -.14f : .14f,
                (.36f + slot * .205f) * height, .17f));
        }

        private const int Rescue = 5; // Slots 0–4 are embedded fangs.

        private bool InReach(Pit pit, IPlayer helper, Vector3 eye, Vector3 aim, out Vector3 chest)
        {
            chest = default;
            if (!pit.Active || pit.Done || pit.Timing.Saved || !Available(helper) ||
                helper.ClientId == pit.Victim || Find(pit.Victim) is not PlayerHealth patient ||
                !patient.HeldBy(NetworkObjectId) || patient.Ending != PlayerHealth.Finish.Pit) return false;
            var pose = new PitMotion(pit.From,pit.Point,(float)(Now-pit.Began),rules.pullSeconds,
                rules.darknessSeconds,rules.ejectSeconds,pit.Timing);
            if (pose.Beat < PitMotion.Grounded || pose.Beat >= PitMotion.Submerge) return false;
            // Aim at the visible torso, which moves independently of the replicated feet.
            chest = pose.At(0,1.08f,.16f);
            return Vector3.Distance(helper.Body.position,chest) <= rules.rescueRadius &&
                Vector3.Angle(aim,chest-eye) <= 24 && PitSites.Clear(eye,chest,patient.Body,helper.Body);
        }

        private void TryRescue(IPlayer helper, ulong victim, double attack, Vector3 eyes, Vector3 aim)
        {
            ulong sender = helper.ClientId;
            for (int i = 0; i < pits.Count; i++)
            {
                var pit = pits[i];
                if (pit.Victim != victim || pit.Began != attack || !InReach(pit,helper,eyes,aim,out _)) continue;
                if (!HeldLongEnough(sender,victim,Rescue,attack,rules.rescueSeconds)) return;
                pit.Timing.SavedAt = (float)(Now-pit.Began);
                pit.Timing.Rise = rules.riseSeconds;
                pits[i] = pit;
                ((PlayerHealth)Find(victim)).RescueFromPit(NetworkObjectId,pit.Timing);
                immune[victim] = immune[sender] = Now + rules.riseSeconds + rules.rescueGraceSeconds;
                return;
            }
            attempts.Remove(sender);
        }

        private bool HeldLongEnough(ulong sender, ulong owner, int slot, double attack, float duration)
        {
            if (!attempts.TryGetValue(sender,out var a) || a.Owner != owner || a.Slot != slot ||
                a.Attack != attack || Now-a.Last > .35)
                a = new Attempt { Owner = owner, Slot = slot, Attack = attack, Start = Now };
            a.Last = Now;
            attempts[sender] = a;
            if (Now-a.Start < duration) return false;
            attempts.Remove(sender);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void CareRpc(ulong owner, int slot, double attack, Vector3 aim, RpcParams rpc = default)
        {
            ulong sender = rpc.Receive.SenderClientId;
            var helper = Find(sender);
            if (slot < 0 || !Available(helper) || !(aim.sqrMagnitude > .98f && aim.sqrMagnitude < 1.02f))
            {
                attempts.Remove(sender);
                return;
            }
            var eyes = helper.Body.position + Vector3.up * (helper is PlayerHealth hp ? hp.ChestHeight * 1.52f : 1.62f);
            if (slot == Rescue)
            {
                TryRescue(helper,owner,attack,eyes,aim);
                return;
            }
            var patient = Find(owner);
            bool self = sender == owner;
            int index = Injury(owner);
            if (index < 0 || slot >= 5 || injuries[index].At(slot) == 0 || !Available(patient))
            {
                attempts.Remove(sender);
                return;
            }

            var point = FangPoint(patient, slot);
            if (self ? Mathf.Abs(-aim.y - Mathf.Sin(FangView.Angle(slot) * Mathf.Deg2Rad)) > .065f :
                (helper.Body.position - patient.Body.position).sqrMagnitude > 2.2f * 2.2f ||
                Vector3.Angle(aim, point - eyes) > 22 || !PitSites.Clear(eyes, point, patient.Body, helper.Body))
            {
                attempts.Remove(sender);
                return;
            }
            if (!HeldLongEnough(sender,owner,slot,0,self ? rules.selfSeconds : rules.helpSeconds)) return;
            var b = injuries[index];
            b.Slots -= 1UL << (8 * slot);
            if (b.Slots == 0)
            {
                injuries.RemoveAt(index);
                nextTick.Remove(owner);
            }
            else injuries[index] = b;
            RemovedRpc(owner, slot);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void RemovedRpc(ulong owner, int slot)
        {
            if (selected == slot && focus == owner) selected = -1;
        }

        private int selected = -1;
        public int Focused => selected;
        public bool Pulling => holding;
        private ulong focus;
        private double began, pulse, focusedAttack;
        private bool holding;
        private Vector3 pointer;
        private readonly List<ulong> stale = new();

        private void ClearCare()
        {
            foreach (var view in wounds.Values) view.Dispose();
            wounds.Clear();
        }

        private void CareInput()
        {
            var cam = Camera.main;
            var local = Find(NetworkManager.LocalClientId);
            int best = -1;
            ulong target = 0;
            double attack = 0;
            float error = float.MaxValue;
            stale.Clear();
            foreach (var pair in wounds)
                if (Injury(pair.Key) < 0 || Find(pair.Key) == null) stale.Add(pair.Key);
            foreach (var id in stale) { wounds[id].Dispose(); wounds.Remove(id); }

            if (cam && Available(local))
            {
                var eye = cam.transform;
                float down = Mathf.Asin(-eye.forward.y) * Mathf.Rad2Deg;
                foreach (var b in injuries)
                {
                    var p = Find(b.Owner);
                    if (p == null) continue;
                    bool self = local.ClientId == b.Owner;
                    if (!wounds.TryGetValue(b.Owner, out var view))
                        wounds[b.Owner] = view = new FangView(art, transform, self);
                    bool show = Available(p) && (!self || down > 32);
                    view.Show(show, eye, p.Body);
                    if (!show) continue;
                    for (int i = 0; i < 5; i++)
                    {
                        var point = self ? view.Position(i) : FangPoint(p, i);
                        view.Mark(i, point, b.At(i) > 0);
                        if (b.At(i) == 0) continue;
                        if (!self && (Vector3.Distance(local.Body.position, p.Body.position) > 2.2f ||
                            !PitSites.Clear(eye.position, point, p.Body, local.Body))) continue;
                        float delta = Vector3.Angle(eye.forward, point - eye.position);
                        if (delta > (self ? 3.2f : 7f) || delta >= error) continue;
                        error = delta;
                        pointer = cam.WorldToScreenPoint(point);
                        best = i;
                        target = b.Owner;
                    }
                }

                // Saving a falling teammate takes priority over removing a fang.
                float nearest = float.MaxValue;
                foreach (var pit in pits)
                {
                    if (!InReach(pit,local,eye.position,eye.forward,out var chest)) continue;
                    float angle = Vector3.Angle(eye.forward,chest-eye.position);
                    if (angle >= nearest) continue;
                    nearest = angle;
                    best = Rescue;
                    target = pit.Victim;
                    attack = pit.Began;
                    pointer = cam.WorldToScreenPoint(chest);
                }
            }
            else foreach (var view in wounds.Values) view.Hide();
            bool pressing = best >= 0 && Keyboard.current != null && Keyboard.current.tKey.ReadValue() > .5f;
            if (best != selected || focus != target || attack != focusedAttack || !pressing || !holding)
            {
                if (holding) CareRpc(focus,-1,0,Vector3.zero);
                began = pulse = Now;
            }
            selected = best;
            focus = target;
            focusedAttack = attack;
            holding = pressing;
            if (pressing && Now >= pulse)
            {
                pulse = Now + .08;
                CareRpc(focus,selected,focusedAttack,cam.transform.forward);
            }
        }

        private GUIStyle label;
        private void OnGUI()
        {
            if (!IsSpawned || !IsClient || Event.current.type != EventType.Repaint) return;
            ulong id = NetworkManager.LocalClientId;
            var saved = GUI.color;
            int depth = GUI.depth;
            GUI.depth = -200;
            foreach (var pit in pits)
            {
                if (!pit.Active || pit.Done || pit.Victim != id) continue;
                float age = pit.Timing.AnimationAge((float)(Now-pit.Began),rules.pullSeconds);
                if (pit.Timing.Saved)
                {
                    GUI.color = new Color(.42f,1,.81f);
                    GUI.Box(new Rect(Screen.width*.5f-115,Screen.height*.75f,230,34),"Uratowano cię!");
                    GUI.color = saved;
                    GUI.depth = depth;
                    return;
                }
                float close = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.73f, .92f, age / rules.pullSeconds));
                close *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, .83f,
                    (age - rules.pullSeconds - rules.darknessSeconds) / rules.ejectSeconds));
                GUI.color = new Color(0, 0, 0, close);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = saved;
                GUI.depth = depth;
                return;
            }
            int left = Wounds(id).Count;
            if ((left > 0 || selected >= 0) && Available(Find(id)))
            {
                label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                label.fontSize = Mathf.Clamp(Screen.height / 55, 13, 22);
                float x = Screen.width * .5f, y = Screen.height * .77f;
                bool self = focus == id;
                string msg = selected < 0 ? $"Kły w ciele  × {left}    •    Spójrz w dół i wyceluj w kieł" :
                    selected == Rescue ? "[T]  Przytrzymaj, żeby wyrwać gracza z roju" :
                    self ? $"[T]  Przytrzymaj, żeby wyjąć kieł    × {left}" : "[T]  Przytrzymaj, żeby pomóc";
                float width = label.CalcSize(new GUIContent(msg)).x + 38;
                GUI.color = new Color(.055f, .025f, .027f, .94f);
                GUI.DrawTexture(new Rect(x - width / 2, y, width, 42), Texture2D.whiteTexture);
                GUI.color = new Color(1, .83f, .6f);
                GUI.Label(new Rect(x - width / 2, y, width, 40), msg, label);
                GUI.DrawTexture(new Rect(x - 2, Screen.height / 2 - 2, 4, 4), Texture2D.whiteTexture);
                if (selected >= 0)
                {
                    float duration = selected == Rescue ? rules.rescueSeconds : self ? rules.selfSeconds : rules.helpSeconds;
                    float progress = holding ? Mathf.Clamp01((float)(Now-began)/duration) : 0;
                    GUI.color = new Color(.42f, 1, .81f);
                    GUI.DrawTexture(new Rect(x - width / 2, y + 39, width * progress, 3), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(pointer.x - 9, Screen.height - pointer.y + 13, 18, 3), Texture2D.whiteTexture);
                }
            }
            GUI.color = saved;
            GUI.depth = depth;
        }
    }
}
