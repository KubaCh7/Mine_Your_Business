namespace MineYourBusiness.Core
{
    // The helmet lamp of a player, on the same object as IPlayer. The world draws the lamps. The owner's world writes
    // whether its lamp is on, everybody else reads it.
    public interface ILamp
    {
        bool LampOn { get; set; }
    }
}
