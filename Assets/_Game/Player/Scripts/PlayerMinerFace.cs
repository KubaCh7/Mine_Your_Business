using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The face of a player: what it feels and when it talks.
    // The owner's machine knows best what happens to its player, so it picks the expression and sends its number.
    // The mouth needs no message: every machine hears the voices by itself.
    public sealed partial class PlayerMiner
    {
        private const float MonsterSeen = 13f, MonsterFelt = 4.5f, HuntFelt = 14f, LuckNear = 4.5f, FriendNear = 22f;

        private readonly NetworkVariable<FaceMood> mood = new(default, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);
        private MinerFace face, mirrored;
        private float nextVoice, voice, nextFeel, moodUntil, nextFear, luckUntil, painUntil;
        private bool afraid, luck, quotaPaid, gameOver, watching;
        private float lastHealth;
        private MonsterAI beast;
        private SpiderColony spiders;
        private BriarRing gnomes;
        private readonly HashSet<ulong> living = new();

        internal FaceMood Mood => health.IsAlive ? mood.Value : FaceMood.Dead;
        internal MinerFace ShownFace => face;
        // Tests only: an expression or a voice that is not there.
        internal FaceMood? TestMood { get; set; }
        internal float? TestVoice { get; set; }

        private void ForgetFace()
        {
            face = mirrored = null;
            if (watching) GameEvents.LuckTurned -= LuckTurned;
            watching = false;
        }

        private void Face(float dt)
        {
            if (IsOwner) Feel();
            face ??= new MinerFace(miner);
            if (Time.time >= nextVoice)
            {
                nextVoice = Time.time + .08f;
                var chat = VoiceChat.Instance;
                voice = TestVoice ?? (!chat || !health.IsAlive ? 0f : IsOwner ? chat.Level : chat.LoudnessOf(OwnerClientId));
            }
            face.Tick(Mood, voice, dt);
            if (reflection == null) return;
            mirrored ??= new MinerFace(reflection.Miner);
            mirrored.Tick(Mood, voice, dt);
        }

        // ---------- the owner ----------

        private void Feel()
        {
            if (!watching)
            {
                watching = true;
                GameEvents.LuckTurned += LuckTurned;
                lastHealth = Strength;
                quotaPaid = GameServices.Quota is { Paid: true };
            }
            if (Time.time < nextFeel) return;
            nextFeel = Time.time + .1f;
            // A wound bleeds a little all the time. That is no new blow.
            if (lastHealth - Strength > .045f) painUntil = Time.time + .5f;
            lastHealth = Strength;
            News();
            var now = TestMood ?? Reason();
            if (now == mood.Value) moodUntil = Time.time + FaceMoods.Hold(now);
            // Something stronger shows at once, something weaker waits until the last face has had its time.
            else if (Rank(now) > Rank(mood.Value) || Time.time >= moodUntil || TestMood.HasValue)
            {
                mood.Value = now;
                moodUntil = Time.time + FaceMoods.Hold(now);
            }
        }

        // A drink can change how many points a full health has, so only the share counts.
        private float Strength => (float)health.Health / health.MaxHealth;

        private static int Rank(FaceMood mood) => mood switch
        {
            FaceMood.Dead => 12, FaceMood.Terror => 11, FaceMood.Pain => 10, FaceMood.Dazed => 9, FaceMood.Drinking => 8,
            FaceMood.Scared => 7, FaceMood.Happy => 6, FaceMood.Sad => 5, FaceMood.Strain => 4, FaceMood.Tired => 3,
            FaceMood.Weak => 2, FaceMood.Drunk => 1, _ => 0
        };

        private FaceMood Reason()
        {
            if (!health.IsAlive) return FaceMood.Dead;
            if (health.Grabbed || health.Down) return FaceMood.Terror;
            if (health.Tumbling) return health.ThrownAge < 1.1f ? FaceMood.Terror : FaceMood.Dazed;
            if (airborne && fallSpeed > 6.5f || movement.Air < .3f) return FaceMood.Terror;
            if (Time.time < painUntil || health.Wrapping) return FaceMood.Pain;
            if (health.Drinking) return FaceMood.Drinking;
            if (Afraid()) return FaceMood.Scared;
            if (Time.time < luckUntil) return luck ? FaceMood.Happy : FaceMood.Sad;
            if (carry.PickaxeOut && pickaxe.Swinging || carry.Heavy) return FaceMood.Strain;
            if (movement.Stamina < .22f) return FaceMood.Tired;
            if (health.Injured || Strength < .35f) return FaceMood.Weak;
            return health.BeerStrength > .15f || health.ShotStrength > .15f || health.MysteryStrength > .15f || health.WhiskyActive
                ? FaceMood.Drunk : FaceMood.Calm;
        }

        private void LuckTurned(Vector3 place, bool good)
        {
            if ((place - transform.position).sqrMagnitude < LuckNear * LuckNear) Lucky(good);
        }

        private void Lucky(bool good)
        {
            luck = good;
            luckUntil = Time.time + .5f;     // the face itself stays up longer, see FaceMoods.Hold
        }

        // The quota, the end of the game and the death of a friend, all read from what every machine knows.
        private void News()
        {
            bool paid = GameServices.Quota is { Paid: true };
            if (paid && !quotaPaid) Lucky(true);
            quotaPaid = paid;
            bool over = GameServices.Day is { Phase: DayPhase.GameOver };
            if (over && !gameOver) Lucky(false);
            gameOver = over;
            foreach (var player in PlayerRegistry.All)
            {
                if (player.ClientId == OwnerClientId) continue;
                if (player.IsAlive) living.Add(player.ClientId);
                else if (living.Remove(player.ClientId) && player.Body &&
                         (player.Body.position - transform.position).sqrMagnitude < FriendNear * FriendNear) Lucky(false);
            }
        }

        // ---------- fear ----------

        private bool Afraid()
        {
            if (Time.time < nextFear) return afraid;
            nextFear = Time.time + .3f;
            if (!beast) beast = FindAnyObjectByType<MonsterAI>();
            if (!spiders) spiders = FindAnyObjectByType<SpiderColony>();
            if (!gnomes) gnomes = FindAnyObjectByType<BriarRing>();
            return afraid = beast && beast.IsSpawned && Sees(beast.transform) || Hunted();
        }

        private bool Sees(Transform monster)
        {
            var eyes = transform.position + Vector3.up * 1.6f;
            var body = monster.position + Vector3.up;
            float away = Vector3.Distance(eyes, body);
            if (away < MonsterFelt) return true;
            if (away > MonsterSeen) return false;
            return !Physics.Linecast(eyes, body, out var wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                wall.transform.IsChildOf(monster) || wall.transform.IsChildOf(transform);
        }

        private bool Hunted()
        {
            if (spiders && spiders.IsSpawned)
                for (int i = 0; i < spiders.Count; i++)
                {
                    var pit = spiders.At(i);
                    if (pit.Chasing && pit.Victim == OwnerClientId) return true;
                }
            if (gnomes && gnomes.IsSpawned)
                for (int i = 0; i < gnomes.Count; i++)
                {
                    // Small gnomes only tease. The grown ones hunt.
                    var gnome = gnomes.At(i);
                    if (gnome.phase >= BriarRing.Phase.Rise && gnome.phase < BriarRing.Phase.Shrink &&
                        (gnome.feet - transform.position).sqrMagnitude < HuntFelt * HuntFelt) return true;
                }
            return false;
        }
    }
}
