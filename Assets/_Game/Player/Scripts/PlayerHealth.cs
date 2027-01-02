using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(PlayerMovement))]
    public sealed partial class PlayerHealth : NetworkBehaviour, IPlayer, IVaultReceiver
    {
        [SerializeField] private PlayerSettings settings;
        // Keep thirds of a normal HP so changing the maximum never rounds away stored health.
        private const int NormalUnit = 3, MysteryUnit = 4;
        private readonly NetworkVariable<int> hp = new();
        private readonly NetworkVariable<double> mysterySip = new(-1d), mysteryStart = new(-1d);
        private readonly NetworkVariable<int> sipMix = new(), activeMix = new();
        private const float MysteryDuration = 24f;
        private MysteryVision vision;
        private float MysteryAge => !IsSpawned || !IsAlive || mysteryStart.Value < 0
            ? float.PositiveInfinity : Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - mysteryStart.Value));
        private float MysterySipAge => !IsSpawned || !IsAlive || mysterySip.Value < 0
            ? float.PositiveInfinity : Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - mysterySip.Value));
        internal int SipMix => MysterySipAge < SipDuration ? sipMix.Value : 0;
        internal float MysteryStrength => Mathf.SmoothStep(0f, 1f, (MysteryDuration - MysteryAge) / 1.5f);
        private int HealthUnit => MysteryAge < MysteryDuration ? MysteryUnit : NormalUnit;
        private int DisplayHealth(int units) => Mathf.Max(1, (units + HealthUnit / 2) / HealthUnit);
        internal int MaxHealth => DisplayHealth(FullUnits);
        // Full health with what the crew bought in the workshop.
        private int FullUnits => (settings.maxHealth + Mathf.RoundToInt(CrewUpgrades.Of(Upgrade.Health))) * NormalUnit;
        private int fullSeen;   // host

        // A new level is there at once, and it is no wound: what the maximum gains or loses, the player does too.
        private void FollowUpgrades()
        {
            int full = FullUnits, change = full - fullSeen;
            if (change == 0) return;
            fullSeen = full;
            hp.Value = Mathf.Clamp(hp.Value + change, 1, full);
        }

        private readonly NetworkVariable<double> beerStart = new(-1d);
        private readonly NetworkVariable<float> previousDose = new();
        private readonly NetworkVariable<double> shotStart = new(-1d);
        private readonly NetworkVariable<double> shotEffectStart = new(-1d);
        private readonly NetworkVariable<float> initialRoll = new();
        private readonly NetworkVariable<double> whiskySip = new(-1d), whiskyStart = new(-1d);
        private float Since(double start) => !IsSpawned || !IsAlive || start < 0
            ? float.PositiveInfinity : Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - start));
        private float WhiskySipAge => Since(whiskySip.Value);
        internal bool WhiskyActive => Since(whiskyStart.Value) < settings.whiskySeconds;
        internal NoiseLure.Kind SipKind => DrinkingShot ? NoiseLure.Kind.Vodka :
            WhiskySipAge < SipDuration ? NoiseLure.Kind.Whisky :
            SipMix != 0 ? NoiseLure.Kind.Mystery : NoiseLure.Kind.Beer;

        // A short push in, a moment at full speed, then a slower return to normal.
        internal float WhiskyPulse
        {
            get
            {
                float age = Since(whiskyStart.Value);
                if (age >= settings.whiskySeconds) return 0f;
                float phase = Mathf.Repeat(age / settings.whiskyPulseSeconds, 1f);
                return Mathf.SmoothStep(0f, 1f, phase / .1f)
                    * Mathf.SmoothStep(1f, 0f, (phase - .26f) / .2f)
                    * Mathf.SmoothStep(0f, 1f, (settings.whiskySeconds - age) / .5f);
            }
        }

        private const float SipDuration = 1.85f, ShotSipDuration = 1.25f;
        private const float RollDuration = 4f, ShotDuration = 12f;
        private PlayerMovement movement;

        private float BeerAge => !IsSpawned || !IsAlive || beerStart.Value < 0
            ? float.PositiveInfinity : Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - beerStart.Value));
        private float ShotAge => !IsSpawned || !IsAlive || shotStart.Value < 0
            ? float.PositiveInfinity : Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - shotStart.Value));
        internal bool DrinkingShot => ShotAge < ShotSipDuration;
        internal float SipProgress => Mathf.Clamp01(DrinkingShot ? ShotAge / ShotSipDuration :
            Mathf.Min(WhiskySipAge, Mathf.Min(BeerAge, MysterySipAge)) / SipDuration);
        internal bool Drinking => DrinkingShot || WhiskySipAge < SipDuration || BeerAge < SipDuration || MysterySipAge < SipDuration;
        private float ShotEffectAge => !IsSpawned || !IsAlive || shotEffectStart.Value < 0
            ? float.PositiveInfinity : Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - shotEffectStart.Value));
        internal float ShotStrength => Mathf.SmoothStep(0f, 1f, (ShotDuration - ShotEffectAge) / 1.5f);
        internal float ShotRoll => RollAt(ShotEffectAge);

        private float RollAt(float age)
        {
            if (age >= ShotDuration) return 0f;
            // Keep turning through each revolution. On refresh, blend the old angle out by the end.
            float offset = Mathf.SmoothStep(initialRoll.Value, 0f, age / ShotDuration);
            return Mathf.Repeat(360f * age / RollDuration + offset, 360f);
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || !IsAlive) return;
            FollowUpgrades();
            SurvivalTick();
            if (!IsAlive) return;
            double whiskyReady = whiskySip.Value + SipDuration;
            if (whiskySip.Value >= 0 && whiskyReady > whiskyStart.Value && NetworkManager.ServerTime.Time >= whiskyReady)
                whiskyStart.Value = whiskyReady;
            double ready = mysterySip.Value + SipDuration;
            if (mysterySip.Value >= 0 && ready > mysteryStart.Value && NetworkManager.ServerTime.Time >= ready)
            {
                activeMix.Value = sipMix.Value;
                mysteryStart.Value = ready;
            }
            if (shotStart.Value < 0) return;
            double finished = shotStart.Value + ShotSipDuration;
            if (finished <= shotEffectStart.Value || NetworkManager.ServerTime.Time < finished) return;
            float priorAge = shotEffectStart.Value < 0 ? float.PositiveInfinity : (float)(finished - shotEffectStart.Value);
            initialRoll.Value = Mathf.DeltaAngle(0f, RollAt(priorAge));
            shotEffectStart.Value = finished;
        }

        internal float BeerStrength
        {
            get
            {
                float age = BeerAge;
                float left = settings.beerSeconds + SipDuration - age;
                if (left <= 0) return 0;
                // Keep the existing effect while sipping. Diminishing returns keep steering usable.
                float prior = previousDose.Value;
                float strength = Mathf.SmoothStep(prior, 1f + .55f * prior, (age - 1.1f) / (SipDuration - 1.1f));
                return strength * Mathf.SmoothStep(0, 1, left / 4f);
            }
        }
        internal float NoiseMultiplier => 1f + .5f * (BeerStrength + ShotStrength) + MysteryStrength
            + (WhiskyActive ? settings.whiskyNoiseBonus : 0f);

        internal bool ServerDrink(NoiseLure item)
        {
            if (!IsServer || !IsAlive || Busy || Drinking || !item || !item.IsDrink || item.Empty || item.Spilled ||
                GetComponent<PlayerCarry>().Lure != item) return false;
            double now = NetworkManager.ServerTime.Time;
            if (item.ItemKind == NoiseLure.Kind.Whisky)
            {
                whiskySip.Value = now;
            }
            else if (item.Mix != 0)
            {
                sipMix.Value = item.Mix;
                mysterySip.Value = now;
            }
            else if (item.IsShot)
            {
                hp.Value = Mathf.Min(FullUnits, hp.Value + 10 * HealthUnit);
                shotStart.Value = now;
            }
            else
            {
                previousDose.Value = BeerStrength;
                beerStart.Value = now;
            }
            return true;
        }

        // A single host-authored snapshot drives the owner's position and every viewer's claws.
        private struct Grip : INetworkSerializeByMemcpy
        {
            public ulong Monster;
            public double Began;
            public Vector3 From, Mouth;
            public float Reach, Lift, Apex;
            public Finish Kind;
            public Monsters.PitTiming Pit;
        }

        private readonly NetworkVariable<Grip> grip = new();
        // Owner: the grip the host has already put this player out of. The message with the new place comes before the
        // end of the grip does, and until then the old grip would carry the player away from that place.
        private double leftGrip = -1;
        internal bool Grabbed => IsSpawned && IsAlive && grip.Value.Reach > 0 && grip.Value.Began != leftGrip;
        internal bool HeldBy(ulong monster) => Grabbed && grip.Value.Monster == monster;
        internal float GripAge => Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - grip.Value.Began));
        internal float ArmReach => Mathf.SmoothStep(0, 1, GripAge / grip.Value.Reach);
        internal const float LaunchAt = 1.15f, ApexAt = 1.86f, TossBite = 2.56f, DragBite = 1.94f;
        internal float BiteAt => grip.Value.Reach + grip.Value.Lift;
        internal Vector3 BitePoint => grip.Value.Mouth;
        internal static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        internal float DragPull => Ease(.46f, .71f, GripAge) * .32f - Ease(.71f, .94f, GripAge) * .06f +
            Ease(.97f, 1.44f, GripAge) * .29f + Ease(1.66f, DragBite, GripAge) * .45f;
        internal Monsters.PitMotion SwarmMotion
        {
            get
            {
                var g = grip.Value;
                return new Monsters.PitMotion(g.From,g.Mouth,GripAge,g.Reach,g.Lift,g.Apex,g.Pit);
            }
        }
        internal Vector3 GripPosition
        {
            get
            {
                var g = grip.Value;
                float age = GripAge;
                if (g.Kind == Finish.Pit)
                    return SwarmMotion.Feet;
                if (g.Kind == Finish.Ceiling)
                    return Vector3.Lerp(g.From, g.Mouth - Vector3.up * 2.21f, Ease(g.Reach, BiteAt, age));
                // Ground grips use the head as the contact point, 38 cm above the player root.
                Vector3 end = g.Mouth - Vector3.up * .38f;
                if (g.Kind == Finish.Drag)
                {
                    float lift = Ease(1.22f, 1.86f, age);
                    var slide = Vector3.Lerp(g.From, end, DragPull);
                    slide.y = Mathf.Lerp(g.From.y, end.y, lift) + .11f * Mathf.Sin(Mathf.PI * Ease(.46f, .85f, age));
                    return slide;
                }
                // One short tug, a loaded backswing, then release with upward velocity.
                var release = Vector3.Lerp(g.From, end, .3f);
                release.y = g.From.y + 1.02f;
                if (age < LaunchAt)
                {
                    var heave = Mathf.InverseLerp(.93f, LaunchAt, age);
                    float pull = .34f * Ease(.42f, .64f, age) - .22f * Ease(.68f, .92f, age) + .88f * heave * heave;
                    return Vector3.Lerp(g.From, release, pull);
                }
                float time = Mathf.InverseLerp(LaunchAt, TossBite, age);
                var arc = Vector3.Lerp(release, end, time * (.46f + .54f * time));
                float u = age < ApexAt ? Mathf.InverseLerp(ApexAt, LaunchAt, age) : Mathf.InverseLerp(ApexAt, TossBite, age);
                arc.y = Mathf.Lerp(g.Apex, age < ApexAt ? release.y : end.y, u * u);
                return arc;
            }
        }

        internal void ServerGrab(ulong monster, Vector3 mouth, float reach, float lift, Finish kind = Finish.Ceiling, float apex = 0,
            Monsters.PitTiming pit = default)
        {
            if (!IsServer || !IsAlive || Watching || Grabbed) return;
            wrapping.Value = -1;
            thrown.Value = default;
            grip.Value = new Grip { Kind = kind, Pit = pit, Apex = apex, Monster = monster, Began = NetworkManager.ServerTime.Time,
                From = transform.position, Mouth = mouth, Reach = reach, Lift = lift };
            GetComponent<PlayerCarry>().ServerReleaseCargo();
            GetComponent<Pickaxe>().Stow();
        }

        internal void RescueFromPit(ulong monster, Monsters.PitTiming timing)
        {
            if (!IsServer || !HeldBy(monster) || Ending != Finish.Pit) return;
            var state = grip.Value;
            state.Pit = timing;
            grip.Value = state;
        }

        internal void ReleaseGrip(ulong monster)
        {
            if (IsServer && HeldBy(monster)) grip.Value = default;
        }

        // It throws the player out alive. The owner's machine has carried the body back over the ground by now, so the
        // ragdoll goes on from there and nobody is moved.
        internal void ServerSpit(ulong monster, Vector3 velocity)
        {
            if (!IsServer || !HeldBy(monster)) return;
            grip.Value = default;
            ServerThrow(Vector3.ClampMagnitude(velocity, HardestThrow), ThrowKind.Fall);
        }

        internal void ServerDevour(ulong monster)
        {
            if (!IsServer || !HeldBy(monster)) return;
            // The monster lets go of what is left, and the body drops out of its mouth.
            var out_ = Vector3.ProjectOnPlane(grip.Value.From - grip.Value.Mouth, Vector3.up).normalized;
            ServerKill(DeathCause.Monster);
            if (IsAlive) return;   // spared
            ServerThrow(out_ * 2.2f + Vector3.up * .8f, ThrowKind.Death);
        }

        internal void MoveInGrip(PlayerLook look)
        {
            transform.position = GripPosition;
            if (Ending == Finish.Pit)
            {
                look.LookIntoPit(SwarmMotion);
                return;
            }
            if (Ending != Finish.Ceiling)
            {
                look.Execution(this);
                return;
            }
            look.LookUp(grip.Value.Mouth, Mathf.SmoothStep(0, 1, GripAge / (grip.Value.Reach * .65f)));
        }

        private void GripChanged(Grip oldGrip, Grip newGrip)
        {
            if (!IsOwner) return;
            // A rescue updates the current grip without starting a second camera capture.
            if (oldGrip.Reach > 0 && newGrip.Reach > 0 && oldGrip.Began == newGrip.Began) return;
            bool held = newGrip.Reach > 0;
            GetComponent<CharacterController>().enabled = !held && IsAlive;
            GetComponent<PlayerLook>().SetHeld(held, IsAlive, newGrip.Kind != Finish.Ceiling);
            GetComponent<PlayerInteractor>().TickOwner(false, default);
            GetComponent<Pickaxe>().Stow();
        }

        private float hurtUntil;
        private StatPage healthPage;
        private TermScreen healthBox;
        public ulong ClientId => OwnerClientId;
        public Transform Body => transform;
        public bool IsAlive => hp.Value > 0;
        public int Health => IsAlive ? DisplayHealth(hp.Value) : 0;
        internal float TestRespawnSeconds => settings.testRespawnSeconds;
        internal int TestMiningSeconds => settings.testMiningSeconds;
        internal Vector3 Velocity => movement.ServerVelocity;
        internal float ChestHeight => Down ? .36f : movement.Crouching ? .66f : 1.04f;

        private void ResetDrinks()
        {
            beerStart.Value = shotStart.Value = shotEffectStart.Value = -1d;
            mysterySip.Value = mysteryStart.Value = whiskySip.Value = whiskyStart.Value = -1d;
        }

        public override void OnNetworkSpawn()
        {
            movement = GetComponent<PlayerMovement>();
            figure = GetComponent<PlayerMiner>();
            if (IsServer)
            {
                thrown.Value = default;
                ResetDrinks();
                ResetSurvival();
                grip.Value = default;
                hp.Value = fullSeen = FullUnits;
                GameEvents.DayEnded += Rested;
            }
            grip.OnValueChanged += GripChanged;
            hp.OnValueChanged += Changed;
            PlayerRegistry.Register(this);
            Changed(hp.Value, hp.Value);
            if (Grabbed) GripChanged(default, grip.Value);
        }

        public override void OnNetworkDespawn()
        {
            // One player leaves while the game goes on: whoever keeps the crew's things can still empty the pockets.
            if (IsServer && !NetworkManager.ShutdownInProgress) GameEvents.RaisePlayerLeaving(this);
            if (IsOwner) CaveTest.Inp.watching = false;
            handsPlate?.Free();
            handsPlate = null;
            if (stainRoot) Destroy(stainRoot);
            if (bloodInk) Destroy(bloodInk);
            CloseChart();
            chart?.Dispose();
            chart = null;
            vision?.Dispose();
            vision = null;
            healthBox?.Free();
            healthBox = null;
            GameEvents.DayEnded -= Rested;
            grip.OnValueChanged -= GripChanged;
            hp.OnValueChanged -= Changed;
            PlayerRegistry.Unregister(this);
        }

        private void Changed(int oldValue, int value)
        {
            if (oldValue > value)
            {
                hurtUntil = Time.time + .32f;
                if (value == 0) CloseChart();
            }
            if (IsOwner)
            {
                GetComponent<CharacterController>().enabled = value > 0 && !Grabbed && !Tumbling;
                if (value == 0) GetComponent<Pickaxe>().Stow();
                if (value > 0 && !Watching) GetComponent<PlayerLook>().SetSpectating(false);
            }
            else transform.Find("Miner").gameObject.SetActive(value > 0);
        }

        void IVaultReceiver.ServerPush(Vector3 push, float seconds, float pitch)
        {
            if (IsServer && IsAlive && !Watching) VaultPushRpc(push, seconds, pitch);
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void VaultPushRpc(Vector3 push, float seconds, float pitch)
        {
            if (IsAlive && !Down && !Grabbed) movement.ApplyVaultPush(push, seconds, pitch);
        }

        public void ServerTakeDamage(int amount, DeathCause cause)
        {
            if (!IsServer || !IsAlive || amount <= 0 || Immortal) return;
            if (amount >= Health) ServerKill(cause);
            else hp.Value -= amount * HealthUnit;
        }

        public void ServerKill(DeathCause cause)
        {
            if (!IsServer || !IsAlive) return;
            // Nobody may stay alive in a cave the train has left.
            if (Immortal && cause != DeathCause.LeftBehind)
            {
                Spare();
                return;
            }
            ResetDrinks();
            hp.Value = 0;
            ResetSurvival();
            grip.Value = default;
            GetComponent<PlayerCarry>().ServerReleaseCargo(true);
            ServerThrow(movement.ServerVelocity, ThrowKind.Death);
            DeathRpc(transform.position);
            GameEvents.RaisePlayerDied(new PlayerDiedInfo { ClientId = ClientId, Position = transform.position, Cause = cause });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void DeathRpc(Vector3 point) => LocalSounds.Play(SoundId.PlayerDeath, point);

        // ---------- the team menu, host only ----------
        private bool Immortal => TeamPerks.Has(OwnerClientId, TeamPerk.God) || Watching;
        // The admin page: this player looks at somebody else just now.
        internal bool Watching => TeamPerks.Watching(OwnerClientId);

        // What would have killed lets go. Who was held stands where it was caught.
        private void Spare()
        {
            bool held = Grabbed;
            var from = held ? grip.Value.From : transform.position;
            safeUntil = Time.time + 3.8f;
            if (held) ServerTeleport(from, transform.rotation);
        }

        // The night, behind closed eyes: everybody wakes up healthy, also who was put to bed by the clock.
        private void Rested(DayInfo day) => ServerHeal();

        internal void ServerHeal()
        {
            if (!IsServer || !IsAlive) return;
            wrapping.Value = -1;
            wounds.Value = 0;
            hp.Value = FullUnits;
        }

        public void ServerRevive(Vector3 position)
        {
            if (!IsServer) return;
            hp.Value = fullSeen = FullUnits;
            ServerTeleport(position, Quaternion.identity);
        }

        public void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            if (!IsServer) return;
            grip.Value = default;
            fall.Value = default;
            thrown.Value = default;
            wrapping.Value = -1;
            movement.ResetMotion(position);
            PlaceRpc(position, rotation);
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void PlaceRpc(Vector3 position, Quaternion rotation)
        {
            var controller = GetComponent<CharacterController>();
            if (grip.Value.Reach > 0) leftGrip = grip.Value.Began;
            if (figure) figure.Drop();
            controller.enabled = false;
            movement.ResetMotion(position);
            GetComponent<NetworkTransform>().Teleport(position, rotation, transform.localScale);
            controller.enabled = IsAlive;
        }

        // The health box: the bar and the number in the bottom left corner. Only the owner has one.
        // It is away while the world has locked the input, so it does not hang over a screen of the world.
        private void ShowHealth()
        {
            bool show = IsSpawned && IsOwner && IsAlive && !Grabbed && !Down && !Tumbling && !Examining && !movement.InputLocked;
            if (healthBox == null)
            {
                if (!show) return;
                healthPage = new StatPage("Health box", true) { BarTone = TermTone.Bad };
                healthBox = new TermScreen(healthPage, TextAnchor.LowerLeft);
            }
            healthPage.Settle(healthBox);
            healthPage.Text = (Core.Hud.Thin ? "" : "HEALTH ") + Health + "/" + MaxHealth;
            healthPage.Level = Health / (float)Mathf.Max(1, MaxHealth);
            healthPage.Hurt = Injured;
            healthBox.Open = show;
            healthBox.Tick();
        }

        private void LateUpdate()
        {
            ShowHealth();
            if (IsSpawned) ShowSpectator();
            if (!IsSpawned || !IsOwner || MysteryStrength <= 0) return;
            vision ??= new MysteryVision();
            vision.Tick(activeMix.Value, MysteryAge, WhiskyActive);
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || !IsAlive || Event.current.type != EventType.Repaint) return;
            if (MysteryStrength > 0) vision?.Draw(MysteryAge, MysteryStrength);
            if (Grabbed)
            {
                if (Ending == Finish.Pit) return;
                float close = Ending == Finish.Ceiling ? Mathf.SmoothStep(0, 1, (GripAge - BiteAt + .08f) / .42f)
                    : Ease(BiteAt - .095f, BiteAt + .055f, GripAge);
                var saved = GUI.color;
                GUI.color = new Color(.036f, .006f, .012f, close);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = saved;
                return;
            }
            if (Down || Tumbling) return;
            if (Core.Hud.Hidden) return;
            chart ??= new TraumaView();
            var under = healthBox?.Area ?? default;
            chart.Draw(this, under.x, under.y);
            if (Examining) return;
            if (Time.time - handsHint < 2f && HandsTaken)
                (handsPlate ??= new PromptPlate()).Draw("!", "EMPTY YOUR HANDS TO TREAT A WOUND", Screen.height * .7f);
            var color = GUI.color;
            if (Time.time < hurtUntil)
            {
                float opacity = (hurtUntil - Time.time) * .78f;
                GUI.color = WhiskyActive ? new Color(.16f, .16f, .16f, opacity) : new Color(.52f, .01f, .012f, opacity);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = color;
            healthBox?.Draw();
        }
    }
}
