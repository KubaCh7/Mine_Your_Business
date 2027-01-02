using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // -lessons: one window, -netsmoke host -tutorial -lessons -nomonster -shift 380. The tutorial from the backpack on.
    // The steps before it count as heard. Then one quota is played the way the lines ask for it: ore into the backpack
    // on the platform until it is full, out of it in the train, something in the left hand, back at the train four minutes before
    // it leaves, the trolley, the lift, the bed, a new day, and on the evening
    // of the third day the payment. Every step has to come at its moment, and after the last one it stays
    // on for the next game.
    public sealed partial class NetSmoke
    {
        private bool lessonsRun;
        private static CaveTest.Tutorial Tut => CaveTest.Tutorial.Now;

        private IEnumerator Comes(CaveTest.Lesson l, float within)
        {
            string name = "step " + ((int)l + 1) + " " + l;
            yield return Until(() => Tut.At == (int)l, within, name + " is on the screen");
            if (failed)
            {
                Step("  on the screen is step " + (Tut.At + 1) + ", heard are " + CaveTest.Options.Lessons + "," + DayText);
                yield break;
            }
            var clip = Tut.Clip((int)l);
            float plan = CaveTest.TutorialPlan.Steps[(int)l].length;
            Check(clip && Mathf.Abs(clip.length - plan) < .2f, name + ": its recording lasts " + (clip ? clip.length.ToString("0.0", Plain) : "no") + " s, the plan says " + plan.ToString("0.0", Plain));
            yield return Wait(1f);
            yield return Snap("lesson_" + ((int)l + 1).ToString("00"));
        }

        private IEnumerator Goes(CaveTest.Lesson l, float within) =>
            Until(() => Tut.At != (int)l, within, "step " + ((int)l + 1) + " " + l + " is over");

        private IEnumerator LessonCave(int trip)
        {
            Line.Order(Settings.openCaves[0]);
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 180f, "trip " + trip + ": in the cave");
        }

        private IEnumerator LessonsHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return Until(() => hosting.IsCompleted && Tut && Tut.Of != null, 60f, "the game runs and has a tutorial");
            if (failed) yield break;
            CaveTest.Options.Lessons = (1 << (int)CaveTest.Lesson.Load) - 1;
            yield return Until(() => InLobby() && Players == 1 && Day != null && Line != null && Bill != null, 60f, "the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(4f);
            Check(CaveTest.Options.Tutorial && Tut.At < 0 && Tut.Heard == 0, "the steps before the backpack do not come back in the lobby, on the screen is step " + (Tut.At + 1));

            // ---------- 9: the ore goes into the backpack ----------
            // Noise may come as soon as the cave is open. Here it waits until the ore is in the backpack.
            CaveTest.Options.Lessons |= 1 << (int)CaveTest.Lesson.Noise;
            yield return LessonCave(1);
            if (failed) yield break;
            yield return Wait(1f);
            Seat(HostSeat);
            yield return Wait(.5f);
            Backpacks.Mine.TakeBackpack();
            yield return Until(() => Hands(Self).Pack, 3f, "the host has a backpack");
            Check(Platform(out var floor), "found free floor on the platform");
            if (failed) yield break;
            // Along the train, so nothing falls off the platform.
            GameServices.LocalBody.Teleport(floor, TrainFloor.eulerAngles.y - 90f);
            yield return Wait(1f);
            var ore = PutOre(GoldType, 3f, Self.position + Self.forward * 1.1f + Vector3.up * .4f);
            yield return Wait(1f);
            LookTo(ore.transform.position);
            yield return Wait(.5f);
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            HandDoes(new HandInput { Grab = true, Grip = true });
            yield return Until(() => HasInHand(ore), 3f, "the host holds an ore");
            if (failed) yield break;
            yield return Comes(CaveTest.Lesson.Load, 20f);
            if (failed) yield break;
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            HandDoes(default);
            yield return Until(() => !Hands(Self).Holding, 3f, "the host let go of the ore");
            Hands(Self).ServerSwapPack(null);
            yield return Wait(.5f);
            var pack = Hands(Self).HeldPack;
            Check(pack, "the backpack is in the hands");
            if (!pack) yield break;
            Hands(Self).ServerSetPackDown();
            yield return Wait(10f);
            Check(Tut.At == (int)CaveTest.Lesson.Load && !pack.IsCarried, "the step stays while the empty backpack stands on the floor, on the screen is step " + (Tut.At + 1));
            Check(pack.ServerLoad(ore.GetComponent<OreItem>()), "the ore is in the backpack");
            yield return Goes(CaveTest.Lesson.Load, 4f);
            Hands(Self).ServerSwapPack(pack);

            // ---------- the backpack is full, and out of it in the train ----------
            while (pack.Count < pack.Room)
            {
                int had = pack.Count;
                pack.ServerLoad(PutOre(GoldType, 1f, Self.position + Self.forward * 1.1f + Vector3.up * .4f).GetComponent<OreItem>());
                if (pack.Count == had) break;
            }
            Check(pack.Count == pack.Room, "the backpack is full, " + pack.Count + "/" + pack.Room);
            yield return Comes(CaveTest.Lesson.Full, 6f);
            if (failed) yield break;
            Seat(HostSeat);
            yield return Wait(7f);
            Check(Tut.At == (int)CaveTest.Lesson.Full, "the step stays until the ore is out, on the screen is step " + (Tut.At + 1));
            pack.ServerPour(true);
            yield return Until(() => pack.Count == 0, 8f, "the ore is on the floor of the train");
            yield return Goes(CaveTest.Lesson.Full, 6f);
            // On the back again.
            Hands(Self).ServerSwapPack(null);
            if (failed) yield break;

            // ---------- something in the left hand ----------
            CaveTest.Options.Lessons &= ~(1 << (int)CaveTest.Lesson.Left);
            var left = PutOre(GoldType, 2f, Self.position + Self.forward * .9f + Vector3.up * .5f);
            yield return Wait(.6f);
            LookTo(left.transform.position);
            yield return Wait(.5f);
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            HandDoes(new HandInput { Grab = true, Grip = true });
            yield return Until(() => Hands(Self).Holding, 3f, "the host holds an ore again");
            if (failed) yield break;
            Hands(Self).ServerPass(Hands(Self).Held.NetworkObjectId);
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            HandDoes(default);
            yield return Comes(CaveTest.Lesson.Left, 6f);
            if (failed) yield break;
            Hands(Self).ServerReleaseCargo();
            yield return Goes(CaveTest.Lesson.Left, 9f);
            CaveTest.Options.Lessons &= ~(1 << (int)CaveTest.Lesson.Noise);

            // ---------- noise, and back in time ----------
            yield return Comes(CaveTest.Lesson.Noise, 6f);
            yield return Goes(CaveTest.Lesson.Noise, 20f);
            if (failed) yield break;
            Check(Day.SecondsLeft > CaveTest.Tutorial.Late, "the step was over before the way back began, " + Day.SecondsLeft.ToString("0", Plain) + " s left");
            yield return Comes(CaveTest.Lesson.Back, Mathf.Max(0f, Day.SecondsLeft - CaveTest.Tutorial.Late) + 5f);
            if (failed) yield break;
            Check(Day.SecondsLeft <= CaveTest.Tutorial.Late, "the step came " + Day.SecondsLeft.ToString("0", Plain) + " s before the train leaves");
            Seat(LeverSeat);
            yield return Goes(CaveTest.Lesson.Back, 12f);
            Line.PullLever();
            yield return Until(() => AtHome && SelfAlive, 120f, "home with the lever");
            if (failed) yield break;

            // ---------- the trolley, the lift and the bed ----------
            yield return Comes(CaveTest.Lesson.Trolley, 8f);
            if (failed) yield break;
            Check(Trolley, "the old trolley is there");
            if (!Trolley) yield break;
            yield return Wait(8f);
            Check(Tut.At == (int)CaveTest.Lesson.Trolley, "the step stays until there is ore in the trolley");
            Check(Trolley.ServerLoad(PutOre(GoldType, 2f, Trolley.transform.position + Vector3.up * 1.6f).GetComponent<OreItem>()), "an ore is in the trolley");
            yield return Goes(CaveTest.Lesson.Trolley, 5f);
            yield return Comes(CaveTest.Lesson.Lift, 6f);
            if (failed) yield break;
            yield return Wait(6f);
            Check(Tut.At == (int)CaveTest.Lesson.Lift, "the step stays until the trolley is empty");
            Trolley.ServerTeleport(new Vector3(0f, GameServices.World.LiftLevel + .2f, 0f));
            yield return Wait(.5f);
            Trolley.ServerTip(true);
            yield return Until(() => Trolley.Count == 0, 4f, "the trolley is tipped out on the lift");
            Trolley.ServerTip(false);
            yield return Goes(CaveTest.Lesson.Lift, 6f);
            yield return Comes(CaveTest.Lesson.Sleep, 6f);
            if (failed) yield break;
            yield return Wait(8f);
            Check(Tut.At == (int)CaveTest.Lesson.Sleep, "the step stays until the player lies down");
            yield return GoToBed(0, "night 1");
            yield return Morning(2, 0);
            if (failed) yield break;

            // ---------- the morning, with the train of yesterday still at the platform ----------
            Check(Stage(TrainStage.Waiting, false), "day 2: the train stands at the platform over night:" + DayText);
            yield return Comes(CaveTest.Lesson.Morning, 8f);
            yield return Goes(CaveTest.Lesson.Morning, 14f);
            if (failed) yield break;

            // ---------- two more trips, then the boss gets his money ----------
            for (int trip = 2; trip <= 3; trip++)
            {
                yield return LessonCave(trip);
                if (failed) yield break;
                yield return Wait(1.5f);
                PlayerRegistry.All[0].ServerKill(DeathCause.Other);
                yield return Until(() => AtHome && SelfAlive, 120f, "trip " + trip + ": home");
                if (failed) yield break;
                yield return Wait(1f);
                if (trip == 3) break;
                Check(Tut.At < 0, "day 2: nothing new in the evening, on the screen is step " + (Tut.At + 1));
                yield return GoToBed(0, "night 2");
                yield return Morning(3, 0);
                if (failed) yield break;
            }
            Check(Bill.Open, "day 3: the quota is due");
            yield return Comes(CaveTest.Lesson.Pay, 8f);
            if (failed) yield break;
            Below(new Vector3(-2.6f, 0f, 24.6f), new Vector3(0f, .8f, 28.5f));
            yield return Wait(1f);
            for (int i = 0; i < 20 && Bill.Earned < Bill.Target; i++)
            {
                PutOre(GoldType, 15f, GameServices.World.Intake + Vector3.up * 1.6f);
                yield return Wait(1.2f);
            }
            Check(Bill.Earned >= Bill.Target, "day 3: enough ore is in the intake, $" + Bill.Earned + " of $" + Bill.Target);
            Check(Tut.At == (int)CaveTest.Lesson.Pay, "the step stays until the quota is paid");
            yield return AtIntake();
            yield return Until(() => GameServices.LocalBody.UseTaken, 3f, "the intake offers E");
            yield return Tap(Key.E);
            yield return Until(() => Bill.Paid, 4f, "day 3: paid");
            if (failed) yield break;
            yield return Goes(CaveTest.Lesson.Pay, 10f);
            yield return Comes(CaveTest.Lesson.End, 6f);
            yield return Goes(CaveTest.Lesson.End, 14f);
            Check(Tut.Heard == 11 && Tut.Mute == 0 && CaveTest.Options.Lessons == CaveTest.TutorialPlan.All, "eleven steps were shown (" + Tut.Heard + "), no recording is missing (" + Tut.Mute + ")");
            yield return Wait(3f);
            Check(Tut.At < 0 && CaveTest.Options.Tutorial, "nothing comes after it, and the tutorial stays on for the next game");
        }
    }
}
