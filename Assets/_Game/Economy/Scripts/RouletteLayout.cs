using UnityEngine;

namespace MineYourBusiness.Economy
{
    // The felt of the roulette table: which field lies where, which numbers it covers and what it pays.
    // Metres from the middle of the table, x to the right and z away from the players. The numbers follow the model
    // (World/Models/Casino/Roulette.fbx), which is made larger along x and z so that four players fit around it.
    public static class RouletteLayout
    {
        // 0-36 are the numbers. The three buttons lie on the free felt in front of the players.
        public const int Nothing = -1, Column = 37, Dozen = 40, Low = 43, Even = 44, Red = 45, Black = 46, Odd = 47, High = 48,
            Fields = 49, Chip = 49, Back = 50, Spin = 51,
            Ore = 52;   // the table for ore beside the wheel, not on the felt
        public const float Scale = 1.6f;   // the size of the table against its model, the height stays
        public const float Felt = .866f;
        public static readonly Vector2 Wheel = new(-.78f * Scale, 0f);

        private const float X = -.13f * Scale, Z = .33f * Scale, W = .098f * Scale, H = .135f * Scale;
        private const float ButtonLow = -.51f * Scale, ButtonHigh = -.32f * Scale, ButtonLeft = X - W, ButtonWide = .455f * Scale;

        // The pockets in the order of the wheel. The first one is at the front, the others follow counterclockwise.
        private static readonly int[] Pockets =
        {
            0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26
        };

        public static float PocketAngle(int number) => -90f + System.Array.IndexOf(Pockets, number) * 360f / Pockets.Length;

        public static bool IsRed(int n) => n > 0 && (n < 11 || n > 18 && n < 29 ? n % 2 == 1 : n % 2 == 0);

        public static bool Covers(int field, int n)
        {
            if (field < Column) return field == n;
            if (n == 0) return false;
            if (field < Dozen) return (n - 1) % 3 == field - Column;
            if (field < Low) return (n - 1) / 12 == field - Dozen;
            return field switch
            {
                Low => n < 19, Even => n % 2 == 0, Red => IsRed(n), Black => !IsRed(n), Odd => n % 2 == 1, High => n > 18, _ => false
            };
        }

        // How many times the bet comes back, the bet itself included.
        public static int Pays(int field) => field < Column ? 36 : field < Low ? 3 : 2;

        public static string Name(int field)
        {
            if (field < Column) return field == 0 ? "0" : field + (IsRed(field) ? " red" : " black");
            return field switch
            {
                Column => "column 1", Column + 1 => "column 2", Column + 2 => "column 3",
                Dozen => "1 to 12", Dozen + 1 => "13 to 24", Dozen + 2 => "25 to 36",
                Low => "1 to 18", Even => "even", Red => "red", Black => "black", Odd => "odd", _ => "19 to 36"
            };
        }

        // Left, bottom, width and depth of a field or a button.
        public static Rect Place(int field)
        {
            if (field == 0) return new Rect(X - W, Z - 3 * H, W, 3 * H);
            if (field < Column) return new Rect(X + (field - 1) / 3 * W, Z - (3 - (field - 1) % 3) * H, W, H);
            if (field < Dozen) return new Rect(X + 12 * W, Z - (3 - (field - Column)) * H, W * .85f, H);
            if (field < Low) return new Rect(X + (field - Dozen) * 4 * W, Z - 3.8f * H, 4 * W, .8f * H);
            if (field < Fields) return new Rect(X + (field - Low) * 2 * W, Z - 4.6f * H, 2 * W, .8f * H);
            return new Rect(ButtonLeft + (field - Chip) * ButtonWide, ButtonLow, ButtonWide - .02f, ButtonHigh - ButtonLow);
        }

        public static int At(float x, float z)
        {
            for (int i = 0; i <= Spin; i++)
                if (Place(i).Contains(new Vector2(x, z))) return i;
            return Nothing;
        }
    }
}
