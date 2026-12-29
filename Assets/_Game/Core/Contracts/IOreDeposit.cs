namespace MineYourBusiness.Core
{
    // Stone with an ore in it, part of a cave wall (or a rock on the floor). Implemented by Player (OreDeposit), placed by Core (CaveOres).
    public interface IOreDeposit
    {
        // Host only, between Instantiate and Spawn. Local +Y of the object points away from the wall or floor. On a
        // floor the ore is on the local +Z side.
        void ServerSetup(int typeId, float kg, int shapeSeed);

        int OreTypeId { get; }
        float WeightKg { get; }
        int Value { get; }        // of the ore inside, in dollars, undamaged
        bool Released { get; }    // the ore has fallen out already
    }
}
