using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player
{
    // Reuse the owner's camera and listener. Remote cameras always stay disabled.
    // For the dead, and for an admin who watches somebody (TeamPerks.Watching). Only the admin can also look through the
    // other one's eyes, and can stop.
    internal sealed class SpectatorCamera
    {
        private readonly Transform eyes;
        private readonly Vector3 home;
        private readonly IPlayer self;
        private IPlayer target;
        private int survivors;
        private string caption;
        private bool admin, begun;
        private float gaze;
        private PlayerMiner head;
        private readonly PromptPlate name = new(), hint = new(), mode = new(), stop = new();

        public SpectatorCamera(Transform eyes, IPlayer self = null)
        {
            this.eyes = eyes;
            this.self = self;
            home = eyes.localPosition;
        }

        public void Free()
        {
            Behind(null);
            name.Free();
            hint.Free();
            mode.Free();
            stop.Free();
        }

        // The head the camera sits in is not drawn.
        private void Behind(PlayerMiner next)
        {
            if (head == next) return;
            if (head) head.LookedThrough = false;
            head = next;
            if (head) head.LookedThrough = true;
        }

        private bool Here(IPlayer player) => player != self && player.IsAlive && player.Body;

        public void Follow()
        {
            var keyboard = Keyboard.current;
            int step = keyboard == null ? 0 :
                keyboard.rightArrowKey.wasPressedThisFrame ? 1 :
                keyboard.leftArrowKey.wasPressedThisFrame ? -1 : 0;
            admin = self != null && TeamPerks.Watching(self.ClientId);
            if (admin && keyboard != null)
            {
                if (keyboard.spaceKey.wasPressedThisFrame) TeamPerks.WatchAsThem = !TeamPerks.WatchAsThem;
                if (keyboard.escapeKey.wasPressedThisFrame && GameServices.Day is DayManager day) day.AdminAsk(AdminAct.Watch);
            }
            var players = PlayerRegistry.All;
            if (admin && !begun)
                foreach (var player in players)
                    if (player.ClientId == TeamPerks.WatchFirst && Here(player)) Choose(player);
            begun = admin;
            int current = -1;
            survivors = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (!Here(players[i])) continue;
                survivors++;
                if (players[i] == target) current = i;
            }

            if (survivors == 0)
            {
                target = null;
                Behind(null);
                eyes.SetLocalPositionAndRotation(home, Quaternion.identity);
                return;
            }

            // Revalidate every frame, including after a disconnect or a teammate's death.
            if (current < 0 || step != 0)
            {
                if (current < 0) step = 1;
                do current = (current + step + players.Count) % players.Count;
                while (!Here(players[current]));
                Choose(players[current]);
            }

            Transform body = target.Body;
            float height = target is PlayerHealth player_ ? player_.ChestHeight : 1f;
            bool inside = admin && TeamPerks.WatchAsThem;
            Behind(inside ? body.GetComponent<PlayerMiner>() : null);
            if (inside)
            {
                float down = body.TryGetComponent<PlayerMovement>(out var movement) ? movement.Gaze : 0f;
                gaze = Mathf.Lerp(gaze, down, 1f - Mathf.Exp(-14f * Time.deltaTime));
                eyes.SetPositionAndRotation(body.position + Vector3.up * (height + .58f) + body.forward * .1f,
                    Quaternion.Euler(gaze, body.eulerAngles.y, 0f));
                return;
            }
            Vector3 pivot = body.position + Vector3.up * (height + .34f);
            Vector3 back = Quaternion.AngleAxis(16f, body.right) * -body.forward;
            float distance = 2.8f;
            if (Physics.SphereCast(pivot, .14f, back, out var hit, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(0, hit.distance - .03f);
            eyes.SetPositionAndRotation(pivot + back * distance, Quaternion.LookRotation(-back));
        }

        private void Choose(IPlayer player)
        {
            target = player;
            caption = admin ? TeamMenu.NameOf(player.ClientId) : "MINER " + (player.ClientId + 1);
        }

        public void Draw()
        {
            if (Hud.Hidden) return;
            if (admin)
            {
                name.Draw("WATCHING", target == null ? "NOBODY ELSE IS ALIVE" : caption, Screen.height * .69f);
                if (survivors > 1) hint.Draw("< >", "NEXT MINER", Screen.height * .76f);
                if (target != null) mode.Draw("SPACE", TeamPerks.WatchAsThem ? "FROM BEHIND" : "THROUGH THEIR EYES", Screen.height * .83f);
                stop.Draw("ESC", "STOP WATCHING", Screen.height * .9f);
                return;
            }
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
