# Jedna gra: branch kuba/one-game

Tu jest wszystko, co zrobiliśmy do tej pory, w jednej grze. Ten branch jest do oglądania i testowania. Na `main` jeszcze tego nie ma.

## Co tu jest

- Lobby, pociąg, winda i jaskinia Rusty Vein dla 2 do 4 graczy.
- Dzień pracy: zamówienie pociągu, zmiana 10 minut, powrót do lobby.
- Potwór w jaskini. Słyszy kroki i kopanie.
- Sklep z kasjerem i regał na rzeczy ekipy w lobby.
- Nowe rudy, bryły i napisy nad rudą oraz nowy zamach kilofem. W jaskini stoją głazy z rudami za razem około 10 000 $.

## Jak to pobrać

W folderze repo:

```
git fetch origin
git switch kuba/one-game
git lfs pull
```

Masz niezapisane zmiany? Najpierw zapisz je na swoim branchu.

Potem otwórz projekt w Unity **6000.3.31f1**. Pierwsze otwarcie trwa kilka minut.

## Jak zagrać

Otwórz scenę `Assets/_Game/Scenes/Main` i wciśnij Play.

- **Host:** wybierz HOST GAME i kliknij OPEN THE SHAFT. Gra pokaże adres, który podajesz drugiej osobie.
- **Drugi gracz:** wybierz JOIN GAME, wpisz adres hosta i kliknij CALL THE HOST. Obaj musicie być w tej samej sieci.
- **Dwóch graczy na jednym komputerze:** w Unity kliknij menu Mine Your Business > Build test player (Windows). Gra trafi do folderu `MYB_builds/test` obok repo. Uruchom tam dwa razy `start-okno.cmd`. Jedno okno jest hostem, w drugim zostaw adres pusty.
- **Krótka zmiana:** `start-okno-krotka-zmiana.cmd` daje hostowi zmianę 1 minuty zamiast 10.

Ważne klawisze: prawy przycisk myszy (trzymaj) trzyma rzecz w ręce, puszczenie ją upuszcza, lewy przycisk kopie i pije, Q (przytrzymaj) rzuca, 1/2/3 sloty na narzędzia, E dźwignie, lada i kasjer, B bandaże, F lampa, M mapa w jaskini, Esc menu.

## Sklep

1. Weź coś z półki (E) i połóż na ladzie (E).
2. Z pustymi rękami zapłać kasjerowi (E) i zabierz swoje.
3. Bez płacenia nie da się tego użyć. Gdy odejdziesz za daleko, towar wraca na półkę.
4. Po powrocie z jaskini i po śmierci kupione rzeczy leżą na regale.

Kasa jest wspólna, na start $60.

## Czego jeszcze nie ma

- Oddawania rudy i normy, więc kasa sama nie rośnie.
- Dwóch pozostałych jaskiń w grze sieciowej.
- Rozmowy głosowej.
- Pływania i lin w grze sieciowej.
- Gry przez internet bez wspólnej sieci (kodów dołączania).

## Zasada

Nie rób tu swojej pracy. Swoje zadanie rób dalej na swoim branchu, tak jak w `AGENTS.md`. Znalazłeś błąd? Napisz do Kuby, co zrobiłeś i co się stało.
