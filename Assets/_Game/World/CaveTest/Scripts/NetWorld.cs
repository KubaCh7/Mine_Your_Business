using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Network mode entry point, placed in scene Main. When the local player's body appears, it builds the same lobby
    /// as the solo scene around that body. When the body goes away (leaving, lost connection), it removes the lobby again.
    /// The solo scene CaveTest.unity does not use this class.
    public class NetWorld : MonoBehaviour, IWorldService
    {
        /// The body the next Game is built for. Set only while Game.Awake runs.
        public static ILocalBody Body { get; private set; }

        /// Lobby places for up to four players: side by side on the square, facing the platform like the solo start.
        static readonly float[] Side = { 0, 1.6f, -1.6f, 3.2f };
        const float Yaw = -90;

        Game game;

        /// Just before the lobby is built around a new body, and right after. The menu clears its stage and lets the player in.
        public static event System.Action Opening;
        public static event System.Action<Game> Opened;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Body = null; }

        public bool Ready { get { return game && game.lobby; } }

        public void GetLobbySpawn(int slot, out Vector3 position, out float yaw)
        {
            position = Lobby.Spawn + new Vector3(0, 0, Side[Mathf.Clamp(slot, 0, Side.Length - 1)]);
            yaw = Yaw;
        }

        public void GetQuarters(int room, out Vector3 position, out float yaw) { Quarters.Middle(room, out position, out yaw); }
        public void GetBed(int room, out Vector3 position, out float yaw) { Quarters.Bed(room, out position, out yaw); }

        /// Between the lift and the first stands of the boss's room, looking at the lift
        public void GetRoomSpawn(int slot, out Vector3 position, out float yaw)
        {
            position = new Vector3(Side[Mathf.Clamp(slot, 0, Side.Length - 1)], BossRoom.Floor + .1f, 9.6f);
            yaw = 180;
        }

        // ---------- stage 2: the train, the lift and places for other systems ----------

        /// The cave that stands right now, null in the lobby. For monsters that need its map (SpiderColony)
        public World Cave { get { return CaveReady ? game.world : null; } }

        public bool CaveReady { get { return game && game.world && !game.busy; } }

        public float TrainSeconds(TrainStage stage) { return game && game.train ? game.train.Seconds(stage) : 0; }

        public float WaterLevel { get { return game ? game.WaterY : -999; } }
        public float WaterAt(Vector3 point) { return game ? game.WaterAt(point) : -999; }
        public float LiftLevel { get { return game && game.lobby && game.lobby.lift ? game.lobby.lift.Y : 0; } }

        static readonly float[] Stops = { 0, BossRoom.Floor };

        public IReadOnlyList<float> LiftStops { get { return Stops; } }

        public bool OnLift(Vector3 position) { return game && game.lobby && game.lobby.lift && game.lobby.lift.On(position); }

        public bool UnderLift(Vector3 position) { return game && game.lobby && game.lobby.lift && game.lobby.lift.Under(position); }

        public bool InTrain(Vector3 position) { return game && game.train && game.train.Inside(position); }

        public bool InTrainDoor(Vector3 position, out Vector3 inside) { inside = position; return game && game.train && game.train.OnStep(position, out inside); }

        public bool GetLobbyPlace(string name, out Vector3 position, out float yaw)
        {
            Vector3 size; float front;
            return Lobby.Place(name, out position, out yaw, out size, out front);
        }

        /// The ore intake and the cash pipe: numbers of the boss's room (BossPlan), lifted into the lobby
        static readonly Vector3 Below = new Vector3(0, BossRoom.Floor, 0);
        public Vector3 Intake { get { return Below + BossPlan.Tray; } }
        public bool InIntake(Vector3 position) { return Ready && !game.world && BossPlan.Takes(position - Below); }
        public void GetCashPipe(out Vector3 mouth, out Vector3 velocity) { mouth = Below + BossPlan.Mouth; velocity = BossPlan.Blow; }

        static readonly RaycastHit[] rays = new RaycastHit[64];

        public float RockBetween(Vector3 from, Vector3 to)
        {
            if (!CaveReady) return 0; var d = to - from; float l = d.magnitude; if (l < .2f) return 0; d /= l;
            // a rock face is only seen from the open side: an end that sees none while the other does stands on the rock or in it (a pickaxe hit on a wall)
            float a = Solid(from, d, l), b = Solid(to, -d, l); return a < 0 && b < 0 ? 0 : Mathf.Max(0, l - Mathf.Max(0, a) - Mathf.Max(0, b));
        }

        /// Metres to the first thing on a ray that stands still (no player, no loose thing, no rock with ore, no train), -1 for none
        static float Solid(Vector3 from, Vector3 dir, float length)
        {
            int n = Physics.RaycastNonAlloc(from, dir, rays, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore); float near = -1;
            for (int i = 0; i < n; i++) { var c = rays[i].collider; if (c is CharacterController || c.attachedRigidbody || c.GetComponentInParent<IOreDeposit>() != null) continue; if (near < 0 || rays[i].distance < near) near = rays[i].distance; }
            return near;
        }

        static readonly List<CaveSpot> None = new List<CaveSpot>();

        public float CaveMultiplier { get { return CaveReady ? game.world.cave.spec.pay : 0; } }

        public IReadOnlyList<CaveSpot> CaveSpots { get { return CaveReady ? game.world.Spots : None; } }

        public IReadOnlyList<CaveSpot> RopeSpots { get { return CaveReady ? game.world.RopeSpots : None; } }

        public IReadOnlyList<CaveSpot> WallSpots { get { return CaveReady ? game.world.WallSpots : None; } }

        public bool WallLook(Vector3 point, out Material material, out Color32 look)
        {
            material = null; look = default; if (!CaveReady) return false;
            game.world.Stone(point, out material, out look); return true;
        }

        public int WallDents { get { return CaveReady ? game.world.Dented : 0; } }

        public bool CanDent(Vector3 point, Vector3 normal) { return CaveReady && game.world.CanDent(point, normal); }

        public void DentWall(WallDent dent) { if (CaveReady) game.world.Dent(dent); }

        public Vector3 WallFace(Vector3 point, Vector3 normal) { return CaveReady ? game.world.Front(point, normal) : point; }

        public int PickCaveSpots(float nearest, float farthest, int count, float spacing, List<CaveSpot> into)
        {
            return CaveReady ? game.world.Pick(nearest, farthest, count, spacing, into) : 0;
        }

        void OnEnable()
        {
            GameServices.World = this;
            GameServices.LocalBodyChanged += Changed;
            Changed();
        }

        void OnDisable()
        {
            GameServices.LocalBodyChanged -= Changed;
            Stop();
            if (ReferenceEquals(GameServices.World, this)) GameServices.World = null;
        }

        /// Runs inside the player's spawn, so the floor exists before the body moves for the first time.
        void Changed()
        {
            Stop();
            var body = GameServices.LocalBody;
            if (body == null || !body.Root) return;
            Inp.down = Inp.test = false;
            Opening?.Invoke();
            var root = new GameObject("Szyb 09 (network)");
            Body = body;
            try { game = root.AddComponent<Game>(); }
            finally { Body = null; }
            Physics.SyncTransforms();
            Opened?.Invoke(game);
        }

        void Stop()
        {
            if (!game) return;
            var g = game;
            game = null;
            // The cave is an object of its own. Left standing, it looked for the player that is gone in every frame of the menu.
            g.Clear();
            // Switched off first: no world script runs again this frame and touches a player that is going away.
            g.gameObject.SetActive(false);
            // The cave is an object of its own. Left behind (the host quits during a shift) it would look for its player for ever.
            if (g.world) { g.world.gameObject.SetActive(false); Destroy(g.world.gameObject); }
            if (g.player) g.player.Detach();
            Destroy(g.gameObject);
            Game.Lock(false);
        }

        /// For the editor smoke test of scene Main, which reaches it through SendMessage: plays the self-test named by "what" (see NetTest).
        public void SelfTest(string what)
        {
            if (game && GameServices.LocalBody != null) NetTest.Run(game, GameServices.LocalBody, what);
            else Debug.LogError("CaveTest net test: there is no world to test");
        }

        /// Safety net for a body that disappeared without saying so.
        void Update()
        {
            if (game && (GameServices.LocalBody == null || !game.player)) Stop();
        }
    }
}
