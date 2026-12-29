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
            public uint Pattern;
            public float Offset(int slot) => (((Pattern >> (slot*6)) & 63)/63f-.5f)*.31f;
            public int At(int slot) => (int)((Slots >> (8 * slot)) & 255);
            public int Count => At(0) + At(1) + At(2) + At(3) + At(4);
            public bool Equals(Bites other) => Owner == other.Owner && Slots == other.Slots && Pattern == other.Pattern;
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
            var b = index < 0 ? new Bites { Owner = id, Pattern = (uint)Random.Range(0,1<<30) } : injuries[index];
            int count = Random.Range(2, 6);
#if UNITY_EDITOR || MYB_BROOD_TEST
            if (Application.isBatchMode && System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-allFangs")) count = 5;
#endif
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

        // The same five regions are used on both versions of the miner.
        public static Vector3 FangPoint(IPlayer player, int slot, float offset)
        {
            float side = slot%2 == 0 ? -1 : 1;
            var model = player.Body.Find("Miner");
            if (!model) model = player.Body;
            if (slot < 2)
            {
                var joint = model.TransformPoint(side*.335f,1.31f,0);
                var palm = slot == 0 ? model.Find("Glove") : model.Find("Shoulder_R/Glove");
                var end = palm ? palm.position : model.TransformPoint(side*.335f,.71f,0);
                return Vector3.Lerp(joint,end,.72f+offset)+player.Body.forward*.105f;
            }
            if (slot < 4) return model.TransformPoint(side*.145f,.57f+offset,.145f);
            return model.TransformPoint(offset*.78f,1.14f,.195f);
        }

        // Owner sends the inspection ray in body space. The animated clothing is
        // client-side, so the host validates the body region and the hold time.
        private static bool AimedAtBody(int slot, Vector3 ray)
        {
            if (ray.y > -.42f) return false;
            if (slot == 4) return Mathf.Abs(ray.x) < .33f && ray.z < .46f;
            float lateral = slot%2 == 0 ? -ray.x : ray.x;
            return slot < 2 ? lateral > .16f && ray.z > -.12f : lateral > .015f && lateral < .42f && ray.z < .61f;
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

            var point = FangPoint(patient,slot,injuries[index].Offset(slot));
            if (self ? !AimedAtBody(slot,aim) :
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
        private Vector2 cursor;
        private float scan, previousYaw;
        private bool inspecting, wasPressed;
#if UNITY_EDITOR
        public Vector2 InspectionError(int slot)
        {
            var b = Wounds(NetworkManager.LocalClientId);
            var point = wounds[b.Owner].Position(slot,b.Offset(slot));
            return ((Vector2)Camera.main.WorldToScreenPoint(point)-cursor)/Screen.height;
        }
#endif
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
            Vector3 aim = cam ? cam.transform.forward : Vector3.zero;
            bool scanning = false;
            cursor = new Vector2(Screen.width*.5f,Screen.height*.5f);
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
                        wounds[b.Owner] = view = new FangView(art,transform,p,self);
                    bool show = Available(p) && (!self || down > 36);
                    if (self && p is CaveEncounter solo) show &= solo.InCave && !solo.Miner.locked;
                    view.Show(show,p.Body);
                    if (!show) continue;
                    if (self)
                    {
                        // Body turns with the camera. Horizontal mouse movement scans
                        // across it, independently of whether a tooth is nearby.
                        scanning = true;
                        float yaw = p.Body.eulerAngles.y;
                        scan = inspecting ? Mathf.Clamp(scan+Mathf.DeltaAngle(previousYaw,yaw)/82f,-.48f,.48f) : 0;
                        previousYaw = yaw;
                        cursor += new Vector2(scan,Mathf.Lerp(.18f,-.235f,Mathf.InverseLerp(36,85,down)))*Screen.height;
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        float offset = b.Offset(i);
                        var point = self ? view.Position(i,offset) : FangPoint(p,i,offset);
                        view.Mark(i,point,b.At(i)>0,self);
                        if (b.At(i) == 0) continue;
                        if (!self && (Vector3.Distance(local.Body.position, p.Body.position) > 2.2f ||
                            !PitSites.Clear(eye.position, point, p.Body, local.Body))) continue;
                        var ray = self ? cam.ScreenPointToRay(cursor).direction : eye.forward;
                        float delta = Vector3.Angle(ray,point-eye.position);
                        // A venom tick shakes the camera. Keep a grasp already made
                        // on the correct tooth, without widening the initial search.
                        bool grasped = holding && focus == b.Owner && selected == i;
                        float tolerance = self ? (grasped ? 8f : 2.9f) : 7f;
                        if (delta > tolerance || (!grasped && delta >= error)) continue;
                        error = grasped ? 0 : delta;
                        aim = self ? p.Body.InverseTransformDirection(ray) : ray;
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
                    aim = eye.forward;
                }
            }
            else foreach (var view in wounds.Values) view.Hide();
            inspecting = scanning;
            bool pressed = Keyboard.current != null && Keyboard.current.tKey.ReadValue() > .5f;
            // Do not let holding T and sweeping across the body reveal a hidden tooth.
            bool searching = local != null && best >= 0 && target == local.ClientId;
            bool pressing = best >= 0 && pressed && (!searching || !wasPressed ||
                (holding && best == selected && focus == target));
            wasPressed = pressed;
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
                CareRpc(focus,selected,focusedAttack,aim);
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
                float x = Screen.width * .5f, y = Screen.height * .87f;
                bool self = focus == id;
                bool treatingSelf = self && selected >= 0 && holding;
                string msg = selected == Rescue ? "[T]  Przytrzymaj, żeby wyrwać gracza z roju" :
                    selected >= 0 && !self ? "[T]  Przytrzymaj, żeby pomóc" :
                    treatingSelf ? "Wyciąganie kła" : "Ukąszenia   •   Obejrzyj ciało i przytrzymaj [T] na kle";
                float width = label.CalcSize(new GUIContent(msg)).x + 38;
                GUI.color = new Color(.055f, .025f, .027f, .94f);
                GUI.DrawTexture(new Rect(x - width / 2, y, width, 42), Texture2D.whiteTexture);
                GUI.color = new Color(1, .83f, .6f);
                GUI.Label(new Rect(x - width / 2, y, width, 40), msg, label);
                if (inspecting && (selected < 0 || self))
                {
                    GUI.color = Color.black;
                    GUI.DrawTexture(new Rect(cursor.x-3,Screen.height-cursor.y-3,6,6),Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(cursor.x-2,Screen.height-cursor.y-2,4,4),Texture2D.whiteTexture);
                }
                if (holding && selected >= 0)
                {
                    float duration = selected == Rescue ? rules.rescueSeconds : self ? rules.selfSeconds : rules.helpSeconds;
                    float progress = holding ? Mathf.Clamp01((float)(Now-began)/duration) : 0;
                    GUI.color = new Color(.42f, 1, .81f);
                    GUI.DrawTexture(new Rect(x - width / 2, y + 39, width * progress, 3), Texture2D.whiteTexture);
                }
            }
            GUI.color = saved;
            GUI.depth = depth;
        }
    }
}
