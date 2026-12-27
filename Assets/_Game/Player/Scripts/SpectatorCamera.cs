using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player
{
    // Reuse the owner's camera and listener. Remote cameras always stay disabled.
    internal sealed class SpectatorCamera
    {
        private readonly Transform eyes;
        private readonly Vector3 home;
        private IPlayer target;
        private int survivors;
        private string caption;

        public SpectatorCamera(Transform eyes)
        {
            this.eyes = eyes;
            home = eyes.localPosition;
        }

        public void Follow()
        {
            var keyboard = Keyboard.current;
            int step = keyboard == null ? 0 :
                keyboard.rightArrowKey.wasPressedThisFrame ? 1 :
                keyboard.leftArrowKey.wasPressedThisFrame ? -1 : 0;
            var players = PlayerRegistry.All;
            int current = -1;
            survivors = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (!players[i].IsAlive || !players[i].Body) continue;
                survivors++;
                if (players[i] == target) current = i;
            }

            if (survivors == 0)
            {
                target = null;
                eyes.SetLocalPositionAndRotation(home, Quaternion.identity);
                return;
            }

            // Revalidate every frame, including after a disconnect or a teammate's death.
            if (current < 0 || step != 0)
            {
                if (current < 0) step = 1;
                do
                {
                    current = (current + step + players.Count) % players.Count;
                    target = players[current];
                } while (!target.IsAlive || !target.Body);
                caption = "OBSERWUJESZ   /   GÓRNIK " + (target.ClientId + 1);
            }

            Transform body = target.Body;
            float height = target is PlayerHealth player ? player.ChestHeight : 1f;
            Vector3 pivot = body.position + Vector3.up * (height + .34f);
            Vector3 back = Quaternion.AngleAxis(16f, body.right) * -body.forward;
            float distance = 2.8f;
            if (Physics.SphereCast(pivot, .14f, back, out var hit, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(0, hit.distance - .03f);
            eyes.SetPositionAndRotation(pivot + back * distance, Quaternion.LookRotation(-back));
        }

        public void Draw()
        {
            float width = Mathf.Min(350, Screen.width - 16);
            float x = (Screen.width - width) * .5f;
            float y = Screen.height - 82;
            GUI.Box(new Rect(x, y, width, 58), target == null ? "BRAK ŻYWYCH GRACZY" : caption);
            var style = GUI.skin.box;
            GUI.Box(new Rect(x + 5, y + 26, width - 10, 26),
                survivors > 1 ? "Strzałki w lewo i w prawo  •  Zmień gracza" :
                target == null ? "Oczekiwanie na odrodzenie" : "Ostatni żywy górnik", style);
        }
    }
}
