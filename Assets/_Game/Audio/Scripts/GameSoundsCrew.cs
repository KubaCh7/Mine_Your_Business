using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // The players: pickaxe, wounds, drinks, lamp, water, ropes, and the carts they push.
    public sealed partial class GameSounds
    {
        // What a player did in the last frame, so that a change can be heard.
        private sealed class Member
        {
            public PlayerHealth Health;
            public Pickaxe Pickaxe;
            public IHolder Holder;
            public ILamp Lamp;
            public PlayerMovement Legs;
            public int Jumps, Bed = -1;
            public bool Seen, Alive, Lamped, Drank, Wet, Swung;
            public int Points;
            public HoldKind Hold;
            public Vector3 At;
            public float Waded, Climbed, HurtAt, WrapAt, CreakAt, Swing;
        }

        private readonly Dictionary<IPlayer, Member> crew = new Dictionary<IPlayer, Member>();
        private readonly List<IPlayer> gone = new List<IPlayer>();
        private readonly Dictionary<Cart, Vector3> carts = new Dictionary<Cart, Vector3>();
        private readonly Dictionary<Cart, float> cartSpeed = new Dictionary<Cart, float>();
        private readonly List<Cart> cartList = new List<Cart>();
        private readonly HashSet<OreCart> railCarts = new HashSet<OreCart>();
        private float cartsAt, beatAt, underSince;
        private bool wasUnder;

        private void ForgetCrew()
        {
            crew.Clear();
            carts.Clear();
            cartSpeed.Clear();
            railCarts.Clear();
            sacks.Clear();
            packs = System.Array.Empty<Backpack>();
            packsAt = 0;
            startedAt = Time.time;
            wasUnder = false;
        }

        private void Struck(Pickaxe.ContactKind kind, Vector3 point)
        {
            if (!game) return;
            switch (kind)
            {
                case Pickaxe.ContactKind.Ore: At("hit_ore", point, .75f, 48, 1, .05f, 2.5f); break;
                case Pickaxe.ContactKind.Stone: At("hit_wall", point, .75f, 48, 1, .05f, 2.5f); break;
                case Pickaxe.ContactKind.Blocked: At("hit_blocked", point, .6f, 40, 1, .04f, 2.5f); break;
                case Pickaxe.ContactKind.Break:
                    At("hit_ore", point, .7f, 48, .92f, .03f, 2.5f);
                    At("ore_loose", point, .8f, 55, 1, .05f, 3);
                    break;
            }
        }

        // The own pickaxe goes in with a dull knock, the hit itself is heard when the stone comes out.
        private void Stuck(Vector3 point)
        {
            if (game) At("hit_wall", point, .4f, 20, .9f, .05f, 2.5f);
        }

        private void TickCrew(float dt)
        {
            var all = PlayerRegistry.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i] is Component player && player && all[i].Body) TickMember(all[i], player, dt);
            foreach (var pair in crew) if (!(pair.Key is Component player) || !player) gone.Add(pair.Key);
            foreach (var player in gone) crew.Remove(player);
            gone.Clear();

            if (Under != wasUnder)
            {
                wasUnder = Under;
                if (wasUnder) underSince = Time.time;
                else if (Time.time - underSince > 7 && game.Alive) Own("gasp", .45f);
            }
        }

        private void TickMember(IPlayer player, Component body, float dt)
        {
            if (!crew.TryGetValue(player, out var m))
            {
                m = crew[player] = new Member
                {
                    Health = body.GetComponent<PlayerHealth>(), Pickaxe = body.GetComponent<Pickaxe>(),
                    Holder = body.GetComponent<IHolder>(), Lamp = body.GetComponent<ILamp>(), Legs = body.GetComponent<PlayerMovement>()
                };
            }
            var at = player.Body.position;
            bool own = m.Health && m.Health.IsOwner, alive = player.IsAlive, lamped = m.Lamp != null && m.Lamp.LampOn;
            int points = m.Health ? m.Health.Health : 0;
            var hold = m.Holder != null ? m.Holder.Holding : default;
            if (!m.Seen || (at - m.At).sqrMagnitude > 9)   // just arrived, or carried by the game to another place
            {
                m.Seen = true;
                m.At = at;
                m.Wet = Depth(at) > .15f;
                m.Waded = m.Climbed = 0;
            }
            else
            {
                if (m.Alive && !alive) Utter("death", at, own, .75f, 60);
                else if (alive && m.Alive && points <= m.Points - 4 && Time.time > m.HurtAt)
                {
                    m.HurtAt = Time.time + .5f;
                    Utter("hurt", at, own, Mathf.Lerp(.35f, .6f, (m.Points - points) / 40f), 30);
                }
                if (alive && lamped != m.Lamped) At("lamp", at + Vector3.up * 1.7f, own ? .22f : .3f, 9);
                if (alive) { TickWater(m, at, dt); TickHold(m, hold, at, dt); }
            }
            if (m.Health) TickCare(m, at, own, alive, points);
            if (own && m.Pickaxe) TickSwing(m);
            if (own && m.Legs) TickLegs(m, at, alive);
            TickBed(player, m, at);
            m.At = at;
            m.Alive = alive;
            m.Lamped = lamped;
            m.Points = points;
            m.Hold = hold.Kind;
        }

        private void Utter(string sound, Vector3 feet, bool own, float volume, float far)
        {
            if (own) Own(sound, volume); else At(sound, feet + Vector3.up * 1.6f, volume, far, 1, .08f, 2);
        }

        private void TickCare(Member m, Vector3 at, bool own, bool alive, int points)
        {
            bool drinking = alive && m.Health.Drinking, wrapping = alive && m.Health.Wrapping;
            if (drinking && !m.Drank) After(.35f, () => { if (m.Health && m.Health.Drinking) Utter("gulp", m.At, own, .4f, 10); });
            if (wrapping && Time.time > m.WrapAt) { m.WrapAt = Time.time + 1.55f; Utter("bandage", at, own, .35f, 12); }
            m.Drank = drinking;
            if (!own || !alive || Time.time < beatAt) return;
            float left = points / (float)Mathf.Max(1, m.Health.MaxHealth);
            if (left > .35f) return;
            beatAt = Time.time + Mathf.Lerp(.62f, 1.05f, left / .35f);
            Own("heartbeat", Mathf.Lerp(.55f, .25f, left / .35f), 1, .01f);
        }

        // The camera leans back while the pickaxe goes up. When it starts to come forward, the tool comes down.
        private void TickSwing(Member m)
        {
            float lean = m.Pickaxe.CameraSwing.magnitude;
            if (lean < m.Swing && m.Swing > .8f && !m.Swung) { m.Swung = true; Own("swing", .52f, 1, .06f); }
            if (lean <= 0) m.Swung = false;
            m.Swing = lean;
        }

        // The own jump, and the breath of somebody who ran until nothing was left.
        private void TickLegs(Member m, Vector3 at, bool alive)
        {
            if (m.Legs.Jumps != m.Jumps) { m.Jumps = m.Legs.Jumps; At("jump", at, .3f, 10, 1, .05f, 3); }
            if (alive && m.Legs.Winded && !Under) KeepAround("tired", "tired", .3f);
        }

        private void TickBed(IPlayer player, Member m, Vector3 at)
        {
            var night = GameServices.Night;
            if (night == null) return;
            int bed = night.BedOf(player.ClientId);
            if (bed != m.Bed && Time.time > startedAt + 3) At("bed", at + Vector3.up * .5f, .5f, 14, 1, .05f, 2);
            m.Bed = bed;
        }

        // ---------- backpacks ----------

        private sealed class Sack { public bool Carried, Worn, Pouring; public int Count; public AudioSource Pour; public AudioClip Poured; public float Loud; }
        private readonly Dictionary<Backpack, Sack> sacks = new Dictionary<Backpack, Sack>();
        private Backpack[] packs = System.Array.Empty<Backpack>();
        private float packsAt, startedAt;

        private void TickPacks()
        {
            if (Time.time > packsAt)
            {
                packsAt = Time.time + 1;
                packs = FindObjectsByType<Backpack>(FindObjectsSortMode.None);
            }
            foreach (var pack in packs)
            {
                if (!pack || !pack.IsSpawned) continue;
                bool carried = pack.IsCarried, worn = pack.Worn, pouring = pack.Pouring;
                int count = pack.Count;
                if (!sacks.TryGetValue(pack, out var was)) sacks[pack] = was = new Sack { Carried = carried, Worn = worn, Pouring = pouring, Count = count };
                var at = pack.transform.position;
                if (worn && !was.Worn || carried && !was.Carried) At("pack_on", at, .5f, 14, 1, .05f, 2);
                else if (was.Carried && !carried) At("pack_off", at, .5f, 16, 1, .05f, 2);
                else if (was.Worn && !worn) At("pack_on", at, .35f, 12, .94f, .05f, 2);
                if (pouring && !was.Pouring)
                {
                    was.Pour = At("pack_pour", at, .6f, 24, 1, .04f, 2.5f);
                    if (was.Pour) { was.Poured = was.Pour.clip; was.Loud = was.Pour.volume; }
                }
                // The rustle makes room for the ores that land. The voice may already belong to another sound.
                if (was.Pour && (!was.Pour.isPlaying || was.Pour.clip != was.Poured)) was.Pour = null;
                if (was.Pour) was.Pour.volume = Mathf.MoveTowards(was.Pour.volume,
                    was.Loud * Mathf.Lerp(1, .5f, MineYourBusiness.Player.OreImpact.Crowd("drop_ore", at) * 2), Time.deltaTime * 6);
                if (count > was.Count) At("drop_soft", at, .35f, 14, 1, .06f, 2);
                was.Carried = carried;
                was.Worn = worn;
                was.Pouring = pouring;
                was.Count = count;
            }
        }

        // ---------- water and ropes ----------

        private static float Depth(Vector3 feet)
        {
            var world = GameServices.World;
            return world == null ? -1 : world.WaterAt(feet + Vector3.up * .5f) - feet.y;
        }

        private void TickWater(Member m, Vector3 at, float dt)
        {
            float depth = Depth(at);
            bool wet = depth > .15f;
            var top = new Vector3(at.x, at.y + Mathf.Max(0, depth), at.z);
            var move = at - m.At;
            float fall = dt > 0 ? -move.y / dt : 0;
            if (wet && !m.Wet && fall > 3) At("splash", top, Mathf.Clamp01(.25f + fall * .05f), 38, 1, .06f, 3);
            m.Wet = wet;
            if (!wet || depth > 3.2f) return;   // deep below nothing splashes any more
            move.y = 0;
            m.Waded += move.magnitude;
            bool swims = depth > 1.2f;
            if (m.Waded < (swims ? 1.9f : 1.05f)) return;
            m.Waded = 0;
            At("wade", top, swims ? .32f : .26f, 20, swims ? .82f : 1, .08f, 2);
        }

        private void TickHold(Member m, Hold hold, Vector3 at, float dt)
        {
            var hands = at + Vector3.up * 1.9f;
            bool rope = hold.Kind == HoldKind.Rope, line = hold.Kind == HoldKind.Descent;
            if (hold.Kind != m.Hold)
            {
                m.Climbed = 0;
                m.CreakAt = Time.time + 1.2f;
                if (rope || line) At("rope", hands, .4f, 18);
                if (hold.Kind == HoldKind.Fly && hold.Soft) At("bounce", at, .5f, 28, 1, .06f, 3);
            }
            if (rope && Time.time > m.CreakAt) { m.CreakAt = Time.time + Random.Range(1.3f, 2); At("rope", hands, .3f, 16, .9f, .08f); }
            if (!line) return;
            m.Climbed += Mathf.Abs(at.y - m.At.y);
            if (m.Climbed > 1.3f) { m.Climbed = 0; At("rope", hands, .3f, 16, 1.1f, .08f); }
        }

        // ---------- carts ----------

        private void TickCarts(float dt)
        {
            if (Time.time >= cartsAt)
            {
                cartsAt = Time.time + 1;
                foreach (var cart in FindObjectsByType<Cart>(FindObjectsSortMode.None))
                    if (!carts.ContainsKey(cart)) { carts[cart] = cart.transform.position; cartSpeed[cart] = 0; }
                railCarts.RemoveWhere(c => !c);
            }
            cartList.Clear();
            cartList.AddRange(carts.Keys);
            foreach (var cart in cartList)
            {
                if (!cart) { carts.Remove(cart); cartSpeed.Remove(cart); continue; }
                var at = cart.transform.position;
                var move = at - carts[cart];
                move.y = 0;
                carts[cart] = at;
                // carried by the train or the lift it stands still on the floor
                float speed = dt > 0 && cart.IsCarried && move.sqrMagnitude < 1 ? move.magnitude / dt : 0;
                speed = cartSpeed[cart] = Mathf.Lerp(cartSpeed[cart], speed, 1 - Mathf.Exp(-dt * 8));
                if (speed > .15f) Keep(cart, "cart_roll", at + Vector3.up * .3f, .42f * Mathf.Clamp01(speed / 2.2f), 24, (cart.Old ? 1.25f : .8f) + .12f * Mathf.Min(speed, 3), 2);
            }

            var rig = CaveRig.On;
            if (!rig) return;
            foreach (var cart in rig.carts)
            {
                if (!cart || cart.Sim == null) continue;
                if (railCarts.Add(cart))
                {
                    var one = cart;
                    one.Crashed += blow => { if (one) At("cart_bang", one.transform.position, Mathf.Clamp01(.2f + Mathf.Abs(blow) * .11f), 60, 1, .05f, 4); };
                }
                float speed = Mathf.Abs(cart.Sim.V);
                if (cart.Moving) Keep(cart, "railcart_roll", cart.transform.position, Mathf.Clamp(.12f + speed * .1f, 0, .8f), 55, .7f + .07f * Mathf.Min(speed, 9), 4);
            }
        }
    }
}
