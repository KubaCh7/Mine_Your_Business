namespace MineYourBusiness.Core
{
    // The lift platform as every machine sees it. Implemented by DayManager (Core): only the host changes it.
    // Levels are metres from the square: 0 = the square, negative = below. The world on each machine moves its own
    // platform from From to Goal, starting at Start, so everybody sees it at the same height.
    public interface ILift
    {
        float From { get; }
        float Goal { get; }
        double Start { get; }         // server time at which the platform left From
        double Now { get; }           // server time on this machine
        void Send(float goal);        // a player asks for a ride, from any machine; ignored while the platform moves
        void Force(float goal);       // host only: the world's own rules, also turns a moving platform around
    }
}
