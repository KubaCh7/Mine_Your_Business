using UnityEngine;

namespace MineYourBusiness.Core
{
    // Temporary menu for hosting and joining, until the real menu from UI replaces it.
    // In the menu: host, or type the host's address and join. In the game: Esc frees the mouse and shows "Leave to menu".
    public sealed class TempMenu : MonoBehaviour
    {
        [SerializeField] private ConnectionManager connection;
        // Renders the menu background. Off while a local player exists, together with its audio listener.
        [SerializeField] private Camera menuCamera;

        private string address = "127.0.0.1";
        private GUIStyle title, text, hint, button, field, error;
        private Texture2D panel;

        private void OnEnable()
        {
            GameServices.LocalBodyChanged += ShowCamera;
            ShowCamera();
        }

        private void OnDisable() => GameServices.LocalBodyChanged -= ShowCamera;

        private void OnDestroy()
        {
            if (panel) Destroy(panel);
        }

        private void ShowCamera()
        {
            bool inMenu = GameServices.LocalBody == null;
            if (menuCamera && menuCamera.gameObject.activeSelf != inMenu) menuCamera.gameObject.SetActive(inMenu);
        }

        private void Update()
        {
            if (!connection) connection = GameServices.Connection as ConnectionManager;
            ShowCamera();
        }

        private void OnGUI()
        {
            if (!connection) return;
            Styles();
            // Layout in a 720 pixel high space, so the menu has the same size in every window.
            float scale = Screen.height / 720f;
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            if (GameServices.LocalBody != null) InGame(width);
            else if (connection.State == ConnectionManager.Phase.Menu) MainPanel(width);
            else WaitPanel(width);
            GUI.matrix = saved;
        }

        private void MainPanel(float width)
        {
            var area = new Rect(width / 2f - 230f, 150f, 460f, 400f);
            GUI.DrawTexture(area, panel);
            GUI.Label(new Rect(area.x, area.y + 22f, area.width, 44f), "MINE YOUR BUSINESS", title);
            GUI.Label(new Rect(area.x, area.y + 66f, area.width, 26f), "Shaft 09  •  lobby for 1-4 players", hint);

            GUI.enabled = !connection.Busy;
            if (GUI.Button(new Rect(area.x + 40f, area.y + 112f, area.width - 80f, 48f), "Host game", button))
                connection.HostAsync();

            GUI.Label(new Rect(area.x + 40f, area.y + 184f, area.width - 80f, 26f), "Host address", text);
            address = GUI.TextField(new Rect(area.x + 40f, area.y + 212f, area.width - 80f, 38f), address, 45, field);
            if (GUI.Button(new Rect(area.x + 40f, area.y + 262f, area.width - 80f, 48f), "Join", button))
                connection.JoinAsync(address);
            GUI.enabled = true;

            GUI.Label(new Rect(area.x + 20f, area.y + 326f, area.width - 40f, 26f), connection.Message, error);
            GUI.Label(new Rect(area.x + 20f, area.y + 358f, area.width - 40f, 24f),
                "On the same computer keep the address 127.0.0.1", hint);
        }

        private void WaitPanel(float width)
        {
            var area = new Rect(width / 2f - 230f, 240f, 460f, 180f);
            GUI.DrawTexture(area, panel);
            string status = string.IsNullOrEmpty(connection.Message) ? "Connecting..." : connection.Message;
            GUI.Label(new Rect(area.x, area.y + 34f, area.width, 40f), status, title);
            if (GUI.Button(new Rect(area.x + 130f, area.y + 104f, area.width - 260f, 44f), "Cancel", button))
                connection.Leave();
        }

        // Shown only while the player has freed the mouse with Esc, so it never covers the game
        // or one of the world's own screens (those lock the player's input and free the mouse too).
        private void InGame(float width)
        {
            if (Cursor.lockState == CursorLockMode.Locked || GameServices.LocalBody.InputLocked) return;
            bool host = connection.Hosting;
            var area = new Rect(width - 356f, 16f, 340f, host ? 150f : 112f);
            GUI.DrawTexture(area, panel);
            var leave = new Rect(area.x + 20f, area.y + 16f, area.width - 40f, 44f);
            GUI.Box(leave, "Leave to menu", button);
            // The same click also gives the mouse back to the game, so the button reacts on press, not on release.
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && leave.Contains(e.mousePosition))
            {
                e.Use();
                connection.Leave();
                return;
            }
            GUI.Label(new Rect(area.x + 10f, area.y + 68f, area.width - 20f, 26f), "Click the game to return", hint);
            if (host)
                GUI.Label(new Rect(area.x + 10f, area.y + 100f, area.width - 20f, 40f),
                    "Your LAN address:\n" + connection.JoinCode, text);
        }

        private void Styles()
        {
            if (title != null && panel) return;
            panel = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            panel.SetPixel(0, 0, new Color(.05f, .045f, .04f, .9f));
            panel.Apply();
            var cream = new Color(.96f, .9f, .78f);
            title = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = cream;
            text = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleCenter };
            text.normal.textColor = cream;
            hint = new GUIStyle(text) { fontSize = 14 };
            hint.normal.textColor = new Color(.96f, .9f, .78f, .65f);
            error = new GUIStyle(text) { fontStyle = FontStyle.Bold };
            error.normal.textColor = new Color(1f, .62f, .35f);
            button = new GUIStyle(GUI.skin.button) { fontSize = 19, fontStyle = FontStyle.Bold };
            field = new GUIStyle(GUI.skin.textField) { fontSize = 19, alignment = TextAnchor.MiddleCenter };
        }
    }
}
