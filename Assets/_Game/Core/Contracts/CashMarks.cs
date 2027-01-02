using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Something with money in it that lies in the world: a stack of cash or a cart with cash. The map shows it as a yellow dot.
    public interface ICashMark
    {
        int Dollars { get; }
        Vector3 Point { get; }
        bool Shown { get; }           // it lies here right now: nobody holds it, and it is not left in the other place (lobby or cave)
    }

    // Every such thing on this machine, whether shown or not.
    public static class CashMarks
    {
        private static readonly List<ICashMark> Marks = new List<ICashMark>();

        public static IReadOnlyList<ICashMark> All => Marks;

        public static void Add(ICashMark mark)
        {
            if (mark != null && !Marks.Contains(mark)) Marks.Add(mark);
        }

        public static void Remove(ICashMark mark) => Marks.Remove(mark);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Marks.Clear();
    }
}
