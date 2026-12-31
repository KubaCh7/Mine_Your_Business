using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// The menu of scene Main: the same MainMenu as in the solo game, but it stands before there is a player or a lobby,
    /// on its own stage (MenuStage), and its buttons start and join network games.
    [DefaultExecutionOrder(-210)]
    public class NetMenu : MonoBehaviour
    {
        [SerializeField] ConnectionManager connection;
        // Renders the menu. Off while a local player exists, together with its audio listener.
        [SerializeField] Camera menuCamera;

        /// For films and screenshots: shown instead of the real address of this computer.
        public string SampleAddress { get; set; }
        /// The menu itself. Tests drive it with Find and Do or aim a pointer with PointerAt.
        public MainMenu Front { get; private set; }
        public ConnectionManager Connection { get { if (!connection) connection = GameServices.Connection as ConnectionManager; return connection; } }
        public MenuStage Stage { get { return stage; } }
        /// The address or code a player of this game types in: the own one for a host, for the others the one they called
        public string Address { get { return !Connection || !connection.Hosting ? Joined : string.IsNullOrEmpty(SampleAddress) ? connection.JoinCode : SampleAddress; } }
        public string Joined { get; private set; } = "";

        MenuStage stage; Game old;

        void Awake() { Front = MainMenu.Create(this); }
        void OnEnable() { NetWorld.Opening += Clear; NetWorld.Opened += Enter; GameServices.LocalBodyChanged += Watch; Hud.EscMenu = true; Watch(); }
        void OnDisable() { NetWorld.Opening -= Clear; NetWorld.Opened -= Enter; GameServices.LocalBodyChanged -= Watch; Hud.EscMenu = Hud.Hidden = false; Clear(); }

        void Watch() { bool alone = GameServices.LocalBody == null; if (menuCamera && menuCamera.gameObject.activeSelf != alone) menuCamera.gameObject.SetActive(alone); }

        /// The lobby is about to be built: the stage goes at once, because both use the same settings of the picture
        void Clear() { if (!stage) return; Front.Strike(); DestroyImmediate(stage.gameObject); stage = null; }
        void Enter(Game g) { old = g; Front.Enter(g); }

        void Update()
        {
            Watch(); if (stage || GameServices.LocalBody != null || !Connection || connection.State == ConnectionManager.Phase.Playing || connection.Busy) return;
            // the last game gives the picture settings back when Unity really removes it, at the end of its last frame
            if (old) return; stage = MenuStage.Create(menuCamera); Front.Title();
        }

        /// Starts a game on this computer. wait = the crew gathers in the waiting room first. False: it did not work, the connection says why
        /// save = the saved game that goes on, or an empty one for a new game
        public bool Host(bool wait, SaveGame save = null) { Joined = ""; connection.WaitForCrew = wait; connection.Save = save; connection.HostAsync(); return connection.Hosting; }
        public void Join(string address) { Joined = address; connection.JoinAsync(address); }
        public void Leave() { if (Connection) connection.Leave(); }
        /// The player read the red line and went on
        public void Forget() { Joined = ""; if (Connection) connection.Dismiss(); }

        /// How long a call can take before the transport gives up, in seconds
        public float CallTime() { var t = connection.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>(); return t ? Mathf.Max(1, t.MaxConnectAttempts * t.ConnectTimeoutMS / 1000f) : 10; }
    }
}
