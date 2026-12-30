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
        private readonly PromptPlate name = new(), hint = new();

        public SpectatorCamera(Transform eyes)
        {
            this.eyes = eyes;
            home = eyes.localPosition;
        }

        public void Free()
        {
            name.Free();
            hint.Free();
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
                caption = "MINER " + (target.ClientId + 1);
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
            if (Hud.Hidden) return;
            if (target == null)
            {
                name.Draw("!", "NOBODY IS LEFT ALIVE. WAIT FOR THE NEXT SHIFT", Screen.height * .86f);
                return;
            }
            name.Draw("WATCHING", caption, Screen.height * .8f);
            hint.Draw(survivors > 1 ? "< >" : "!", survivors > 1 ? "NEXT MINER" : "THE LAST MINER ALIVE", Screen.height * .87f);
        }
    }
}
