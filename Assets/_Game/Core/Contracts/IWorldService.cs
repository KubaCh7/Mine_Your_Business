using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // A free place on the cave floor, for ore and other things the host puts into a cave.
    public struct CaveSpot
    {
        public Vector3 Position;      // on the floor
        public Vector3 Normal;        // of the floor there
        public int Room;              // number of the cave room it lies in
        public float Distance;        // metres of walking from the train stop
    }

    // One blow of a pickaxe that pressed a cave wall in. Point lies on the wall, Normal looks out of it.
    public struct WallDent : INetworkSerializeByMemcpy, IEquatable<WallDent>
    {
        public Vector3 Point, Normal;
        public float Radius, Depth;

        public bool Equals(WallDent other) => Point == other.Point && Normal == other.Normal && Radius == other.Radius && Depth == other.Depth;
    }

    // Names of the places in the lobby kept free for things from other systems.
    public static class LobbyPlaces
    {
        public const string Shop = "Shop";                  // 6.3 x 1.9 m, 2.9 m high, free floor in front of its local -Z side
        public const string StorageRack = "StorageRack";    // 3.46 x 0.45 m, 2.29 m high
        public const string Upgrades = "Upgrades";          // 4.5 x 1.08 m, 2.45 m high, at the back of the workshop (the house with the UPGRADES sign)
        public const string LostOre = "LostOre";            // 6 x 3 m of free floor by the way from the train to the square: what fell out of the lobby lands there
        public const string PickaxeRack = "PickaxeRack";    // the world's own rack, 3.1 x 0.45 m, 2.1 m high, in front of the lift: the crew's pickaxes hang there
        public const string Trolley = "Trolley";            // 0.8 x 1.45 m, 1.35 m high, by the way from the train to the square: the old shopping trolley
        public const string QuotaBoard = "QuotaBoard";      // the world's own screen, no floor place: the middle of its lower edge, 13.8 m wide, 5.8 m high
        public const string Bar = "Bar";                    // 17 x 7.6 m with the guests' tables, 2.9 m high, fills the hall next to the casino
        public const string Casino = "Casino";              // 12 x 5.3 m with the tables beside it, 2.7 m high, in the hall on the far side of the square
    }

    // The world as Core sees it. Implemented by World, present in scene Main from scene start.
    public interface IWorldService
    {
        bool Ready { get; }   // lobby is built on this machine
        void GetLobbySpawn(int slot, out Vector3 position, out float yaw);   // slot 0-3, valid before the world is built

        // Free floor in the middle of a crew quarter, looking at its way out. room 0-3: as many are open as there are
        // players, the first ones first. Valid before the world is built.
        void GetQuarters(int room, out Vector3 position, out float yaw);

        // The bed of a quarter: the middle of its mattress and the way from the pillow to the feet. room 0-3, valid before
        // the world is built.
        void GetBed(int room, out Vector3 position, out float yaw);

        // Floor of the boss's room beside the lift, for who died down there. slot 0-3, valid before the world is built.
        void GetRoomSpawn(int slot, out Vector3 position, out float yaw);

        // True while the cave stands on this machine and its players can walk in it. False in the lobby and while loading.
        bool CaveReady { get; }

        // Seconds the train needs for Closing, Leaving or Arriving on the rail it stands on, 0 for the other stages.
        float TrainSeconds(TrainStage stage);

        // Level of this machine's lift platform right now: 0 = the square, negative = below.
        float LiftLevel { get; }

        // The levels the lift platform stops at, the square (0) first. Valid before the world is built.
        IReadOnlyList<float> LiftStops { get; }

        // Height of the water in the cave, far below everything when there is none. It breaks a fall.
        float WaterLevel { get; }

        // Height of the water above or below that point, waves included. A cave can hold several waters of its own.
        float WaterAt(Vector3 point);

        // Is that point on this machine's lift platform (where a rider or a thing travels along).
        bool OnLift(Vector3 position);

        // Is that point in the shaft below this machine's lift platform, where nobody can get to.
        bool UnderLift(Vector3 position);

        // Is that point inside the cars of this machine's train (where a rider or a thing travels along).
        bool InTrain(Vector3 position);

        // Is that point on the step of a train door that opens here, between the leaves or just outside them. inside = the
        // place in the car next to it, about a metre above the floor.
        bool InTrainDoor(Vector3 position, out Vector3 inside);

        // A named place in the lobby (LobbyPlaces): the middle of the thing's footprint on the floor and the way it faces.
        // False for a name the lobby does not know. Valid before the world is built.
        bool GetLobbyPlace(string name, out Vector3 position, out float yaw);

        // The ore intake in the boss's room: the point above its opening, and whether something lies in its reach.
        // Both work while the lobby stands on this machine.
        Vector3 Intake { get; }
        bool InIntake(Vector3 position);

        // The mouth of the pipe that gives out cash, and the velocity with which a stack leaves it so that it lands
        // on the lift platform when that stands at the bottom (LiftStops[1]).
        void GetCashPipe(out Vector3 mouth, out Vector3 velocity);

        // How much the cave on this machine pays (1.5 = Rusty Vein), 0 outside a cave. Decides how much ore it holds
        // (OreCatalog.PoolFor). Never multiply the value of an ore by it.
        float CaveMultiplier { get; }

        // Every free floor spot of the cave on this machine, nearest to the train stop first. The same cave type and
        // seed give the same list. Empty while CaveReady is false.
        IReadOnlyList<CaveSpot> CaveSpots { get; }

        // Free floor spots at the bottom of rope shafts. For ore only: a player climbs down and back up, a monster that
        // starts there never gets out. Same rules as CaveSpots.
        IReadOnlyList<CaveSpot> RopeSpots { get; }

        // Places for ore in the bare stone walls of the cave, nearest to the train stop first, also at the bottom of rope
        // shafts. Position lies on the wall at the height of the hands, Normal points out of it, and there is free,
        // level floor in front. Never on moss or grass. Same rules as CaveSpots.
        IReadOnlyList<CaveSpot> WallSpots { get; }

        // The material of the cave's rock and the vertex colour it has at that point, for splinters that fly out of the
        // wall. False outside a cave.
        bool WallLook(Vector3 point, out Material material, out Color32 look);

        // Dents pickaxes made in the walls of this machine's cave. Every wall gives way a little (about 40 cm), the way
        // stays closed: nothing changes for collisions. The host asks CanDent and spreads the dents (CaveOres), every
        // machine shows them with DentWall, always in the same order. WallDents counts those shown in this cave.
        int WallDents { get; }
        bool CanDent(Vector3 point, Vector3 normal);
        void DentWall(WallDent dent);

        // The rock a player sees at a point of a wall, dents included. It stands out of the wall that stops a player by
        // up to 30 cm. Returns the point when there is no rock.
        Vector3 WallFace(Vector3 point, Vector3 normal);

        // Metres of solid rock on the straight line between two points of the cave on this machine: from the first
        // solid thing seen from one end to the first seen from the other (or to the other end, when that one stands
        // on the rock). 0 when the way is free, and outside a cave. Players, loose things, rocks with ore
        // (IOreDeposit) and the train do not count.
        // For hearing: rock is no wall built from sound panels.
        float RockBetween(Vector3 from, Vector3 to);

        // Picks up to count spots whose Distance lies between nearest and farthest and that keep at least spacing
        // metres from each other, spread over that band. The same cave and the same arguments give the same spots.
        // Adds them to into and returns how many it found.
        int PickCaveSpots(float nearest, float farthest, int count, float spacing, List<CaveSpot> into);
    }
}
