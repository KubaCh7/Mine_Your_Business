namespace CaveTest
{
    /// The steps of the tutorial in their order. Lessons keeps one bit for each of them, so after 0.14 new ones go to the end.
    public enum Lesson { Welcome, Pickaxe, Quota, Train, Board, Pack, Dig, Carry, Left, Load, Full, Noise, Back, Trolley, Lift, Sleep, Morning, Pay, End }

    /// The script of the tutorial: recordings, subtitles and times. Only data. When a step comes and when it is done stands in Tutorial.
    /// The voice never names a key, because players change them. The keys are in the line below the subtitle (Tutorial.Goal).
    public static class TutorialPlan
    {
        /// length = the recording in seconds, from = second at which each line of text begins, wait = how long the step stays
        /// after the last word when the player does not do what it asks for (0 = it asks for nothing)
        public struct Step { public string clip; public float length, wait; public string[] text; public float[] from; }

        public const string Folder = "CaveTest/Tutorial/";

        public static readonly Step[] Steps =
        {
            Say("01_welcome", 5.33f, 20, new[] { "Welcome to work. You can walk. Good.", "That puts you ahead of the last one." }, 0, 3.45f),
            Say("02_pickaxe", 6.19f, 90, new[] { "First, a pickaxe.", "They hang on the rack in front of the lift.", "Take one, and put it on your belt." }, 0, 2.02f, 4.28f),
            Say("03_quota", 6.69f, 6, new[] { "The big screen shows what you owe the boss.", "You have three trips to earn it.", "After that, he sends people." }, 0, 2.5f, 4.52f),
            Say("04_train", 5.64f, 90, new[] { "The computer on the platform calls the train.", "Pick a cave. They are all terrible." }, 0, 2.75f),
            Say("05_board", 5.96f, 60, new[] { "Stand back from the tracks.", "When the doors open, get in.", "They do not stay open long." }, 0, 1.95f, 4.18f),
            Say("06_pack", 8.05f, 25, new[] { "Before you go: a backpack.", "They hang by the front door of the train. One each.", "Your spine is not covered." }, 0, 2.55f, 5.95f),
            Say("07_dig", 6.69f, 120, new[] { "The ore sits in the walls.", "Hit the stone around it until it falls out.", "That is the whole job." }, 0, 2.27f, 4.93f),
            Say("08_carry", 5.8f, 60, new[] { "Pick it up. Gently.", "Every hard fall makes it cheaper.", "The same goes for you." }, 0, 2.1f, 4.51f),
            Say("18_left", 7.39f, 30, new[] { "There is something in your left hand.", "You cannot use a backpack like that.", "Throw it away. Not at a colleague." }, 0, 2.54f, 4.83f),
            Say("09_load", 7, 90, new[] { "Put the backpack on the floor and drop the ore inside.", "It holds ten.", "Then carry it all back to the train." }, 0, 3.4f, 4.8f),
            Say("17_full", 6.27f, 120, new[] { "Your backpack is full.", "Take it back to the train.", "Pour the ore out on the floor, and go get more." }, 0, 1.8f, 3.48f),
            Say("10_noise", 7.81f, 6, new[] { "One more thing.", "You are not alone down here, and it can hear you.", "Digging. Running. Talking." }, 0, 1.45f, 5.23f),
            Say("11_back", 7.89f, 60, new[] { "The train leaves when the clock runs out.", "Whatever is not on it stays here.", "Ore. Tools. You." }, 0, 2.56f, 5.12f),
            Say("19_trolley", 7.16f, 120, new[] { "You came back. Nobody had money on that.", "There is an old trolley by the platform.", "Pour all your ore into it." }, 0, 3.32f, 5.5f),
            Say("20_lift", 5.15f, 120, new[] { "Now push the trolley onto the lift.", "Tip everything out.", "The boss likes it delivered." }, 0, 2.36f, 3.66f),
            Say("13_sleep", 7.31f, 60, new[] { "One trip a day.", "Your bed is in the crew quarters, above the bar.", "The day ends when everybody sleeps." }, 0, 1.68f, 5),
            Say("14_morning", 8.28f, 0, new[] { "New day, same hole.", "There is a shop, a workshop, a bar and a casino.", "All of them want your money." }, 0, 2.4f, 6.6f),
            Say("15_pay", 6.92f, 240, new[] { "Payday. His, not yours.", "Take the ore down in the lift,", "drop it into the boss's intake, and pay." }, 0, 2.65f, 4.25f),
            Say("16_end", 6.53f, 0, new[] { "Paid in full. The next quota is bigger.", "You know everything I know now.", "Try to stay alive." }, 0, 3.24f, 5.32f)
        };
        public static int Count { get { return Steps.Length; } }
        /// Every step is heard
        public static int All { get { return (1 << Count) - 1; } }

        /// What is on the screen in second t of that recording. The last line stays.
        public static string Line(Step s, float t)
        {
            int i = 0; while (i + 1 < s.text.Length && t >= s.from[i + 1]) i++; return s.text[i];
        }

        static Step Say(string clip, float length, float wait, string[] text, params float[] from) { return new Step { clip = clip, length = length, wait = wait, text = text, from = from }; }
    }
}
