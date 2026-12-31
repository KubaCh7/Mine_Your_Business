using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The waiting room, part of -netsmoke host|client -menu. HOST GAME opens it and nothing plays yet. The client joins,
    // types a name, leaves and comes back. START GAME plays the intro for both from its beginning. At the end the host
    // opens a second room and quits it while the client waits there.
    // With -whole (PLAY, no room) the client joins during the intro, sees it from the start, and joins again after it.
    public sealed partial class NetSmoke
    {
        private const string TestName = "ANTEK";

        private static ICrewRoom Crew => GameServices.Room;
        private static string NameAt(int place) => Crew != null && Crew.Seat(place, out _, out string name) ? name : "";

        private IEnumerator InRoom(CaveTest.MainMenu front, int players, string what)
        {
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Room && Crew is { Waiting: true } && Crew.Count == players, 30f, what);
            if (failed) yield break;
            Check(!CaveTest.IntroFilm.Now && GameServices.LocalBody.InputLocked, "in the waiting room no intro plays and nobody walks");
            Check(Cursor.lockState != CursorLockMode.Locked, "the mouse is free in the waiting room");
        }

        private IEnumerator RoomHost(CaveTest.MainMenu front)
        {
            caption = "Host: the waiting room";
            yield return InRoom(front, 1, "HOST GAME opens the waiting room with one player");
            if (failed) yield break;
            Check(front.Picked == "START GAME", "the waiting room of the host starts on START GAME, it is on " + front.Picked);
            Check(NameAt(0) != "", "the host has a name on the list: \"" + NameAt(0) + "\"");
            yield return Snap("menu_13_room_alone");
            yield return Until(() => Crew.Count == 2 && NameAt(1) == TestName, 60f, "the host sees 2 players and the name " + TestName);
            if (failed) yield break;
            Check(Crew.Waiting && !CaveTest.IntroFilm.Now, "the game still waits after a friend joined");
            yield return Snap("menu_14_room_host");
            yield return Until(() => Crew.Count == 1, 30f, "the client left the room and the host sees 1 player");
            yield return Until(() => Crew.Count == 2 && Marked("client", "room_ready"), 60f, "the client is back in the room");
            if (failed) yield break;
            caption = "Host: a click on START GAME";
            yield return PointAt("START GAME", .5f);
            yield return Wait(.6f);
            yield return Click();
            Check(Crew is { Waiting: false }, "START GAME closed the waiting room");
        }

        private IEnumerator RoomClient(CaveTest.MainMenu front)
        {
            string before = PlayerPrefs.GetString("CaveTest.name", "");
            caption = "Client: the waiting room";
            yield return InRoom(front, 2, "the client sees the waiting room with 2 players");
            if (failed) yield break;
            Check(front.Picked == "NAME" && System.Array.IndexOf(front.Names, "START GAME") < 0, "the client can type a name and has no START GAME, it is on " + front.Picked);
            for (int i = front.Nick.Text.Length; i > 0; i--) yield return Tap(Key.Backspace, 2);
            // A sign that names do not take, then the name.
            foreach (char ch in "$" + TestName)
            {
                Pressed(ch.ToString());
                InputSystem.QueueTextEvent(keys, ch);
                yield return Wait(.13f);
            }
            yield return Until(() => NameAt(1) == TestName, 5f, "the host put the typed name on the list");
            yield return Wait(1f);
            yield return Snap("menu_15_room_client");

            caption = "Client: Esc, Esc leaves the room";
            yield return Tap(Key.Escape);
            Check(front.page == CaveTest.MainMenu.Page.Room && front.Picked == "BACK", "the first Esc only chooses LEAVE, page " + front.page + ", on " + front.Picked);
            yield return Wait(.4f);
            yield return Tap(Key.Escape);
            yield return Until(() => InMenu() && front.Live, 15f, "the second Esc brought the client back to the menu");
            if (failed) yield break;
            Check(front.Error == null, "leaving the room on purpose shows no error, it shows \"" + front.Error + "\"");
            yield return Wait(1f);
            yield return Tap(Key.S);
            yield return Tap(Key.S);
            yield return Tap(Key.Enter);
            Check(front.page == CaveTest.MainMenu.Page.Join && front.Address.Text == Address, "JOIN GAME still knows the address, page " + front.page);
            yield return Tap(Key.Enter);
            yield return Until(() => InLobby() && NameAt(1) == TestName, 30f, "the client is back in the room under its name");
            yield return InRoom(front, 2, "the room has 2 players again");
            if (failed) yield break;
            Mark("room_ready");

            caption = "The host starts: the intro for both";
            yield return Until(() => CaveTest.IntroFilm.Now, 60f, "the intro plays for the client too");
            front.Nick.Text = before;
            PlayerPrefs.SetString("CaveTest.name", before);
            if (failed) yield break;
            FromTheStart();
            Check(!front.On && GameServices.LocalBody.InputLocked, "the waiting room is closed and the client cannot walk during the intro");
            yield return Wait(4f);
            yield return Snap("menu_16_intro_client");
            yield return SkipIntro();
        }

        private void FromTheStart()
        {
            var film = CaveTest.IntroFilm.Now;
            Check(film && film.shot == CaveTest.Shot.Home && film.t < 1f, "the client sees the intro from its start (" + (film ? film.shot + " " + film.t.ToString("0.0", Plain) : "none") + " s), the host began " + (Crew != null ? Crew.FilmAge.ToString("0.0", Plain) : "?") + " s ago");
        }

        private IEnumerator SkipIntro()
        {
            Pressed("SPACE");
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
            yield return Wait(1.5f);
            Check(CaveTest.IntroFilm.Now, "holding space does not skip an intro the client has not seen yet");
            CaveTest.Cutscenes.Done(CaveTest.Cutscenes.Intro);
            yield return Until(() => !CaveTest.IntroFilm.Now, 6f, "holding space skips the intro of the client");
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.InputLocked, "the client can walk after the intro");
        }

        // -whole: the host is in the middle of the intro.
        private IEnumerator LateClient()
        {
            caption = "Joined during the intro";
            yield return Until(() => CaveTest.IntroFilm.Now, 5f, "who joins during the intro sees it too");
            if (failed) yield break;
            FromTheStart();
            yield return Until(() => !CaveTest.IntroFilm.Now, 110f, "the intro of the client ends by itself");
            yield return Wait(1f);
            connection.Leave();
            yield return Until(() => InMenu() && !connection.Busy, 15f, "the client left after the intro");
            yield return Wait(1f);
            var joining = connection.JoinAsync(Address);
            yield return Until(() => joining.IsCompleted && InLobby() && Players == 2, 30f, "the client joined again after the intro");
            yield return Wait(1f);
            if (failed) yield break;
            Check(!CaveTest.IntroFilm.Now && !GameServices.LocalBody.InputLocked && !menu.Front.On, "who joins after the intro goes straight to the lobby");
            Mark("late_done");
        }

        private IEnumerator RoomQuitHost(CaveTest.MainMenu front)
        {
            caption = "Host quits the waiting room";
            yield return PointAt("HOST GAME", .5f);
            yield return Click();
            yield return InRoom(front, 1, "a second HOST GAME opens a new waiting room");
            if (failed) yield break;
            Mark("room2");
            yield return Until(() => Crew.Count == 2, 60f, "the client is in the second room");
            yield return Wait(1f);
            yield return PointAt("BACK", .5f);
            yield return Click();
            yield return Until(() => InMenu() && front.Live, 15f, "LEAVE brought the host back to the menu");
            yield return Until(() => Marked("client", "room2_done"), 60f, "the client was told");
        }

        private IEnumerator RoomQuitClient(CaveTest.MainMenu front)
        {
            yield return Until(() => Marked("host", "room2"), 60f, "the host opened a second room");
            if (failed) yield break;
            yield return Tap(Key.Enter);
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Room, 30f, "the client is in the second room");
            if (failed) yield break;
            yield return Until(() => InMenu() && front.Live, 60f, "the host quit the room and the client is back in the menu");
            Check((front.Error ?? "").Contains("DISCONNECTED"), "the page says why, it shows \"" + front.Error + "\"");
            Mark("room2_done");
        }
    }
}
