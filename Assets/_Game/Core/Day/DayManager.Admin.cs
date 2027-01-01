using System.Text;
using MineYourBusiness.Economy;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // What the admin can ask for. The number and the player that go with it are written behind.
    public enum AdminAct : byte
    {
        Cash,       // dollars, the player
        Ore,        // OreTypeId, 0 = a random one, the player
        Monster,    // CaveMonster.Encounter
        CaveIn,     // 0 = with the usual warning, 1 = at once
        Day,        // number of the day
        MonsterHere,   // CaveMonster.Encounter, in front of the one who asks
        Rights      // 1 = that player becomes an admin too, 0 = no longer. Only the one with the key
    }

    // The ADMIN page of the team menu (TeamMenu): one person, who has the private key (AdminKey), and whoever that person
    // lends the rights to. They are lent for this game only, and end when the one with the key takes them back or leaves.
    //
    // It works in every game, also when the host has neither the key nor the team code. The host does everything, and only
    // after that player has signed its question. Nobody else gets the page, and the host refuses their wishes.
    public sealed partial class DayManager
    {
        public const int MostDay = 30;
        public const int LongestMessage = 60;   // signs. A sign takes two bytes at most, so they always fit
        private const float MessageSeconds = 12f;

        private struct Admin : INetworkSerializeByMemcpy
        {
            public ulong Question;
            public ulong Id;       // client id + 1, 0 = the admin is not here
            public ulong A, B, C;  // client id + 1 of those the admin has lent the rights to, 0 = nobody

            public readonly bool Lent(ulong id) => id != 0 && (A == id || B == id || C == id);
            public readonly bool Has(ulong id) => id != 0 && (Id == id || Lent(id));

            public bool Lend(ulong id)
            {
                if (Lent(id)) return true;
                if (A == 0) A = id;
                else if (B == 0) B = id;
                else if (C == 0) C = id;
                else return false;
                return true;
            }

            public void Take(ulong id)
            {
                if (A == id) A = 0;
                if (B == id) B = 0;
                if (C == id) C = 0;
            }
        }

        private readonly NetworkVariable<Admin> admin = new();
        private float adminAt;

        public bool IsAdmin => IsSpawned && admin.Value.Has(NetworkManager.LocalClientId + 1);
        // The one with the key. Only that one lends the rights.
        public bool IsKeyAdmin => IsSpawned && admin.Value.Id == NetworkManager.LocalClientId + 1;
        public bool AdminLent(ulong client) => IsSpawned && admin.Value.Lent(client + 1);

        // An internet game has its code, which the host and the guests know. In a local network there is none.
        private static string GameName => GameServices.Connection is ConnectionManager { Online: true } line ? line.JoinCode.ToUpperInvariant() : "LAN";

        // ---------- who is the admin ----------

        // Every frame, on every machine.
        private void TickAdmin()
        {
            var now = admin.Value;
            if (IsServer)
            {
                var before = now;
                if (now.Question == 0) now.Question = TeamKey.NewQuestion();
                if (now.Id != 0 && !NetworkManager.ConnectedClients.ContainsKey(now.Id - 1)) now.Id = 0;
                if (now.Id == 0 && AdminKey.Have) now.Id = NetworkManager.LocalClientId + 1;
                if (now.Id != before.Id) now.A = now.B = now.C = 0;
                now.A = Here(now.A);
                now.B = Here(now.B);
                now.C = Here(now.C);
                if (now.Question != before.Question || now.Id != before.Id || now.A != before.A || now.B != before.B || now.C != before.C) admin.Value = now;
                return;
            }
            if (now.Question == 0 || now.Id != 0 || Time.unscaledTime < adminAt || !AdminKey.Have) return;
            adminAt = Time.unscaledTime + AskEvery;
            JoinAdminRpc(new FixedString512Bytes(AdminKey.Sign(now.Question, NetworkManager.LocalClientId, GameName)));
        }

        private ulong Here(ulong id) => id != 0 && NetworkManager.ConnectedClients.ContainsKey(id - 1) ? id : 0;

        [Rpc(SendTo.Server)]
        private void JoinAdminRpc(FixedString512Bytes answer, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            var now = admin.Value;
            if (now.Id != 0 || !AdminKey.Check(answer.ToString(), now.Question, client, GameName)) return;
            now.Id = client + 1;
            admin.Value = now;
            Debug.Log("Admin: player " + client + " has shown the key");
        }

        // ---------- the wishes ----------

        public void AdminAsk(AdminAct act, int number = 0, ulong player = 0)
        {
            if (IsAdmin) AdminRpc(act, number, player);
        }

        public void AdminSay(string message)
        {
            message = Plain(message);
            if (IsAdmin && message.Length > 0) AdminSayRpc(new FixedString128Bytes(message));
        }

        [Rpc(SendTo.Server)]
        private void AdminRpc(AdminAct act, int number, ulong player, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            if (!admin.Value.Has(client + 1) || act == AdminAct.Rights && admin.Value.Id != client + 1) return;
            bool good = AdminDo(act, number, player, client, out string line);
            Debug.Log("Admin: " + act + " " + number + ": " + line);
            TeamLineRpc(new FixedString64Bytes(line), !good, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.Server)]
        private void AdminSayRpc(FixedString128Bytes message, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            string line = Plain(message.ToString());
            if (!admin.Value.Has(client + 1) || line.Length == 0) return;
            MessageRpc(new FixedString128Bytes(line), RpcTarget.ClientsAndHost);
            TeamLineRpc(new FixedString64Bytes("EVERYBODY CAN READ IT"), false, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void MessageRpc(FixedString128Bytes message, RpcParams target) => Say(message.ToString(), false, MessageSeconds);

        // line: what the admin reads, at most 61 signs.
        private bool AdminDo(AdminAct act, int number, ulong who, ulong client, out string line)
        {
            switch (act)
            {
                case AdminAct.Cash:
                case AdminAct.Ore:
                {
                    line = "THAT PLAYER IS NOT THERE";
                    var player = PlayerOf(who);
                    if (player == null || !player.Body) return false;
                    line = "THAT PLAYER IS DEAD";
                    if (!player.IsAlive) return false;
                    line = "THAT PLAYER IS IN BED";
                    if (BedOf(who) >= 0) return false;
                    if (!TeamDo(act == AdminAct.Cash ? TeamAct.Cash : TeamAct.Ore, number, 0, who, player, out line)) return false;
                    // It falls at their feet, so they are told to look.
                    if (who != client) MessageRpc(new FixedString128Bytes("A GIFT FROM THE ADMIN: " + line.Replace("HERE IS ", "")), RpcTarget.Single(who, RpcTargetUse.Temp));
                    return true;
                }
                case AdminAct.Monster: return TeamDo(TeamAct.Monster, number, 0, client, PlayerOf(client), out line);
                case AdminAct.MonsterHere:
                {
                    line = "MONSTERS COME ONLY IN THE CAVE";
                    if (!InShift || !TryGetComponent<CaveMonster>(out var cave)) return false;
                    var player = PlayerOf(client);
                    line = "YOU ARE DEAD";
                    if (player == null || !player.Body || !player.IsAlive) return false;
                    line = "STEP OUT OF THE TRAIN FIRST";
                    if (GameServices.World == null || GameServices.World.InTrain(player.Body.position)) return false;
                    return cave.ServerSummonBefore((CaveMonster.Encounter)number, player, out line);
                }
                case AdminAct.Rights: return SetRights(who, number != 0, out line);
                case AdminAct.CaveIn: return BringDown(number != 0, out line);
                case AdminAct.Day: return SetDay(number, out line);
            }
            line = "UNKNOWN WISH";
            return false;
        }

        private bool SetRights(ulong who, bool on, out string line)
        {
            line = "THAT PLAYER IS NOT THERE";
            if (!NetworkManager.ConnectedClients.ContainsKey(who)) return false;
            var now = admin.Value;
            line = "YOU ARE THE ADMIN ALREADY";
            if (now.Id == who + 1) return false;
            line = on ? "THAT PLAYER IS AN ADMIN NOW" : "THAT PLAYER IS NO LONGER AN ADMIN";
            if (now.Lent(who + 1) == on) return true;
            if (!on) now.Take(who + 1);
            else if (!now.Lend(who + 1))
            {
                line = "THERE ARE TOO MANY ADMINS";
                return false;
            }
            admin.Value = now;
            MessageRpc(new FixedString128Bytes(on ? "YOU ARE AN ADMIN NOW. PRESS F7" : "YOU ARE NO LONGER AN ADMIN"), RpcTarget.Single(who, RpcTargetUse.Temp));
            return true;
        }

        // The shift ends now, or after the usual warning. Everything else is the normal end of a shift: the train goes, and
        // who is not in it dies.
        private bool BringDown(bool now, out string line)
        {
            line = "THERE IS NO MINE HERE";
            if (!InShift) return false;
            line = "THE CAVE-IN IS SWITCHED OFF";
            if (CaveInWarning <= 0f) return false;
            var d = day.Value;
            line = "IT IS CAVING IN ALREADY";
            if (!now && d.ShiftEnd - Now <= CaveInWarning) return false;
            var tools = team.Value;
            if (tools.Frozen)
            {
                tools.Frozen = false;
                team.Value = tools;
            }
            leverEnd.Value = 0d;
            sentHome = false;
            // All warnings that still lie ahead are given (Shift).
            warned = 0;
            d.ShiftEnd = now ? Now : Now + CaveInWarning;
            day.Value = d;
            line = now ? "THE MINE COMES DOWN" : "THE MINE COMES DOWN IN " + Mathf.RoundToInt(CaveInWarning) + " S";
            return true;
        }

        // The morning of that day, with the quota that belongs to it and nothing paid of it. Things, cash and upgrades stay.
        private bool SetDay(int number, out string line)
        {
            line = "THE DAY CAN CHANGE ONLY AT HOME";
            if (!CrewInLobby || night.Value.Part != NightPart.None || day.Value.Phase == DayPhase.GameOver) return false;
            line = "THE TRAIN IS ON ITS WAY";
            if (rail.Value.Stage == TrainStage.Coming) return false;
            line = "THERE IS NO SUCH DAY";
            if (number < 1 || number > MostDay) return false;
            var d = day.Value;
            d.Phase = DayPhase.Lobby;
            d.Number = number;
            d.InQuota = (number - 1) % settings.daysPerQuota + 1;
            d.ShiftEnd = 0d;
            day.Value = d;
            if (TryGetComponent<QuotaManager>(out var quota)) quota.ServerSetRound((number - 1) / settings.daysPerQuota);
            line = "IT IS DAY " + number + " NOW";
            return true;
        }

        // One line of plain text: no control signs, and no marks the text of the screen could read as formatting.
        internal static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var clean = new StringBuilder(LongestMessage);
            foreach (char c in text)
            {
                if (clean.Length == LongestMessage) break;
                if (Fits(c)) clean.Append(char.ToUpperInvariant(c));
            }
            return clean.ToString().Trim();
        }

        // Up to U+024F: every Latin letter, also the Polish ones, in two bytes at most.
        internal static bool Fits(char c) => c < '\u0250' && !char.IsControl(c) && c != '<' && c != '>';
    }
}
