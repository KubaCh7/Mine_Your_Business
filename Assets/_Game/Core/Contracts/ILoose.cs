namespace MineYourBusiness.Core
{
    // A loose thing of the world on the network: a pickaxe, a mug, a crate. Implemented by Player, read by Core.
    // It is no cargo (nobody pays for it) and no goods of the shop.
    public interface ILoose
    {
        bool IsCarried { get; }
    }
}
