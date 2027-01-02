using UnityEngine;

namespace MineYourBusiness.Core
{
    // Implementuje Player: mała ruda i duży kryształ.
    public interface ICargo
    {
        int OreTypeId { get; }
        float WeightKg { get; }
        int Value { get; }            // w dolarach, już po uszkodzeniach
        bool IsCarried { get; }
        ulong LastCarrierId { get; }
        void ServerTeleport(Vector3 position);
        void ServerConsume();         // Economy woła po oddaniu; obiekt znika
    }

    // Cargo that something of the world holds still (the ore cart of a cave, the moving train or lift) and that can still be picked up there.
    // Set on the host only. Picking it up or moving it clears it.
    public interface IResting
    {
        bool Resting { set; }
    }

    // The big crystal two people carry. Implemented by Player (HeavyCrystal), placed in the caves by Core (CaveOres).
    // Its prefab is an ICargo as well.
    public interface ICrystal
    {
        void ServerSetup(float kg);   // host only, between Instantiate and Spawn
        void ServerBury();            // host only, before Spawn as well: it is stuck in rock until somebody digs it out
        bool Buried { get; }
        bool Paired { get; }          // two players hold it
    }
}
