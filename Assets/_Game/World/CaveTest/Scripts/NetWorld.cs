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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Body = null; }

        public bool Ready { get { return game && game.lobby; } }

        public void GetLobbySpawn(int slot, out Vector3 position, out float yaw)
        {
            position = Lobby.Spawn + new Vector3(0, 0, Side[Mathf.Clamp(slot, 0, Side.Length - 1)]);
            yaw = Yaw;
        }

        // ---------- stage 2: the train, the lift and places for other systems ----------

        public bool CaveReady { get { return game && game.world && !game.busy; } }

        public float TrainSeconds(TrainStage stage) { return game && game.train ? game.train.Seconds(stage) : 0; }

        public float LiftLevel { get { return game && game.lobby && game.lobby.lift ? game.lobby.lift.Y : 0; } }

        static readonly float[] Stops = { 0, BossRoom.Floor };

        public IReadOnlyList<float> LiftStops { get { return Stops; } }

        public bool OnLift(Vector3 position) { return game && game.lobby && game.lobby.lift && game.lobby.lift.On(position); }

        public bool InTrain(Vector3 position) { return game && game.train && game.train.Inside(position); }

        public bool GetLobbyPlace(string name, out Vector3 position, out float yaw)
        {
            Vector3 size; float front;
            return Lobby.Place(name, out position, out yaw, out size, out front);
        }

        static readonly List<CaveSpot> None = new List<CaveSpot>();

        public IReadOnlyList<CaveSpot> CaveSpots { get { return CaveReady ? game.world.Spots : None; } }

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
            var root = new GameObject("Szyb 09 (network)");
            Body = body;
            try { game = root.AddComponent<Game>(); }
            finally { Body = null; }
            Physics.SyncTransforms();
        }

        void Stop()
        {
            if (!game) return;
            var g = game;
            game = null;
            // Switched off first: no world script runs again this frame and touches a player that is going away.
            g.gameObject.SetActive(false);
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
