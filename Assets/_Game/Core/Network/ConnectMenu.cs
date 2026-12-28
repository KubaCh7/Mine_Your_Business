using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The crew terminal: the menu for hosting and joining, drawn in the style of the lift computer.
    // In the menu it is a full page (ConnectPage). In the game it is a small panel in a corner (PausePage): Esc frees
    // the mouse and shows it, a click on the game or RETURN TO GAME takes the mouse back and hides it.
    // Keys and mouse come from the Input System through TermScreen; nothing here reads IMGUI events.
    public sealed class ConnectMenu : MonoBehaviour
    {
        [SerializeField] private ConnectionManager connection;
        // Renders the menu background. Off while a local player exists, together with its audio listener.
        [SerializeField] private Camera menuCamera;

        // For films and screenshots: shown in the panel instead of the real address of this computer.
        public string SampleAddress { get; set; }

        // For automated tests: the two screens, so a simulated pointer can be aimed at their parts.
        public TermScreen Main { get; private set; }
        public TermScreen Panel { get; private set; }
        public ConnectPage Page { get; private set; }
        public PausePage Pause { get; private set; }

        private UnityTransport transport;
        private float callStart;
        private bool calling, paused;
        private string joined = "";

        private void Awake()
        {
            Page = new ConnectPage();
            Page.Host = () => connection.HostAsync();
            Page.Join = () =>
            {
                joined = Page.Address.Text;
                connection.JoinAsync(joined);
            };
            Page.Cancel = () => connection.Leave();
            Page.Quit = Application.Quit;
            Main = new TermScreen(Page);

            Pause = new PausePage();
            Pause.Resume = Resume;
            Pause.LeaveGame = () => connection.Leave();
            Pause.Exit = Resume;
            Panel = new TermScreen(Pause, TextAnchor.UpperRight);
        }

        private void OnEnable()
        {
            GameServices.LocalBodyChanged += ShowCamera;
            ShowCamera();
        }

        private void OnDisable() => GameServices.LocalBodyChanged -= ShowCamera;

        private void OnDestroy()
        {
            Main?.Free();
            Panel?.Free();
        }

        // Back from another window the player finds the mouse free, and the panel says how to go on.
        private void OnApplicationFocus(bool focused)
        {
            if (!focused && GameServices.LocalBody != null) paused = true;
        }

        private void ShowCamera()
        {
            bool inMenu = GameServices.LocalBody == null;
            if (menuCamera && menuCamera.gameObject.activeSelf != inMenu) menuCamera.gameObject.SetActive(inMenu);
        }

        // After every Update: the player's own scripts have already had their turn with Esc and the mouse button.
        private void LateUpdate()
        {
            if (!connection) connection = GameServices.Connection as ConnectionManager;
            ShowCamera();
            if (!connection) return;
            var body = GameServices.LocalBody;

            bool wasCalling = calling;
            calling = connection.State == ConnectionManager.Phase.Connecting;
            if (calling && !wasCalling) callStart = Time.unscaledTime;
            Page.State = calling ? ConnectPage.Link.Calling : connection.Busy ? ConnectPage.Link.Closing : ConnectPage.Link.Offline;
            Page.Error = connection.Message;
            Page.Progress = calling ? (Time.unscaledTime - callStart) / CallTime() : 0f;
            Page.Crew = "CREW 0/" + ConnectionManager.MaxPlayers;
            Main.Open = body == null;
            // The menu needs the mouse, whatever state the game left it in.
            if (body == null && Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            Main.Tick();

            // The panel takes its input before it is told to close: the click that presses LEAVE TO MENU also gives
            // the mouse back to the game in the same frame, and must still count.
            Pause.Hosting = connection.Hosting;
            Pause.Address = connection.Hosting ? (string.IsNullOrEmpty(SampleAddress) ? connection.JoinCode : SampleAddress) : joined;
            Pause.Crew = PlayerRegistry.All.Count;
            Pause.Places = ConnectionManager.MaxPlayers;
            Panel.Tick();
            // The panel belongs to Esc. Something else may free the mouse too (a screen of the world, the player's own
            // health chart): then it stays away. It also stays away while a screen of the world has locked the input.
            var keys = Keyboard.current;
            if (body == null || Cursor.lockState == CursorLockMode.Locked) paused = false;
            else if (keys != null && keys.escapeKey.wasPressedThisFrame && !body.InputLocked) paused = true;
            bool show = paused && !body.InputLocked;
            if (show && !Panel.Open) Pause.Select(PausePage.ReturnRow);
            Panel.Open = show;
        }

        private void OnGUI()
        {
            GUI.depth = -100;
            Main.Draw();
            Panel.Draw();
        }

        // Takes the mouse back for the game. The player's look script follows the real state of the cursor.
        private static void Resume()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // How long a call can take before the transport gives up, in seconds. The bar on the button fills in that time.
        private float CallTime()
        {
            if (!transport) transport = connection.GetComponent<UnityTransport>();
            return transport ? Mathf.Max(1f, transport.MaxConnectAttempts * transport.ConnectTimeoutMS / 1000f) : 10f;
        }
    }
}
