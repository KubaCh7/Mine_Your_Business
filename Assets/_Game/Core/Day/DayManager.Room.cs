using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The waiting room (ICrewRoom). The players already stand in the lobby behind the menu page, nobody can walk yet.
    public sealed partial class DayManager
    {
        public const int NameLength = 12;
        public const string NameSigns = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -_";

        private struct Room : INetworkSerializeByMemcpy
        {
            public bool Open;
            public double Film;                    // server time at which the intro began, 0 = no intro
            public ulong Id0, Id1, Id2, Id3;       // client id + 1 at each lobby place, 0 = empty
            public FixedString32Bytes Name0, Name1, Name2, Name3;

            public ulong Id(int place) => place switch { 0 => Id0, 1 => Id1, 2 => Id2, _ => Id3 };
            public FixedString32Bytes Name(int place) => place switch { 0 => Name0, 1 => Name1, 2 => Name2, _ => Name3 };

            public void Set(int place, ulong id, FixedString32Bytes name)
            {
                if (place == 0) { Id0 = id; Name0 = name; }
                else if (place == 1) { Id1 = id; Name1 = name; }
                else if (place == 2) { Id2 = id; Name2 = name; }
                else { Id3 = id; Name3 = name; }
            }
        }

        private readonly NetworkVariable<Room> room = new();
        private readonly Dictionary<ulong, string> names = new();   // host only

        // ---------- ICrewRoom ----------
        public bool Waiting => IsSpawned && room.Value.Open;
        public float FilmAge => IsSpawned && room.Value.Film > 0d ? Mathf.Max(0f, (float)(Now - room.Value.Film)) : -1f;

        public int Count
        {
            get
            {
                int count = 0;
                for (int i = 0; i < ConnectionManager.MaxPlayers; i++)
                    if (room.Value.Id(i) != 0) count++;
                return count;
            }
        }

        public bool Seat(int place, out ulong clientId, out string name)
        {
            var now = room.Value;
            ulong id = now.Id(place);
            clientId = id == 0 ? 0 : id - 1;
            name = id == 0 ? "" : now.Name(place).ToString();
            return id != 0;
        }

        public void SetName(string name)
        {
            if (IsSpawned) NameRpc(new FixedString32Bytes(Clean(name)));
        }

        public void StartGame()
        {
            if (!IsSpawned || !IsServer || room.Value.Film > 0d) return;
            var now = room.Value;
            now.Open = false;
            // Never 0, also in the first moment of a game: 0 means that there was no intro. A saved game goes on without it.
            if (!resumed) now.Film = System.Math.Max(Now, .001d);
            room.Value = now;
            Debug.Log("DayManager: the game starts with " + NetworkManager.ConnectedClientsIds.Count + " player(s)");
        }

        // ---------- the host ----------

        [Rpc(SendTo.Server)]
        private void NameRpc(FixedString32Bytes name, RpcParams rpc = default) =>
            names[rpc.Receive.SenderClientId] = Clean(name.ToString());

        private void OpenRoom()
        {
            names.Clear();
            if (GameServices.Connection is not ConnectionManager { WaitForCrew: true }) return;
            room.Value = new Room { Open = true };
            TickRoom();
        }

        private void TickRoom()
        {
            if (!room.Value.Open || GameServices.Connection is not ConnectionManager connection) return;
            var before = room.Value;
            var now = new Room { Open = true };
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
            {
                int place = connection.SlotOf(id);
                if (now.Id(place) != 0) continue;
                names.TryGetValue(id, out string name);
                now.Set(place, id + 1, new FixedString32Bytes(string.IsNullOrEmpty(name) ? "MINER " + (place + 1) : name));
            }
            for (int i = 0; i < ConnectionManager.MaxPlayers; i++)
            {
                if (before.Id(i) == now.Id(i) && before.Name(i).Equals(now.Name(i))) continue;
                room.Value = now;
                return;
            }
        }

        // What came over the network is shown to everybody, so only plain signs stay, and not too many.
        private static string Clean(string name)
        {
            var clean = new StringBuilder();
            foreach (char ch in (name ?? "").ToUpperInvariant())
                if (NameSigns.IndexOf(ch) >= 0 && clean.Length < NameLength) clean.Append(ch);
            return clean.ToString().Trim();
        }
    }
}
