# Jedna gra: branch kuba/polaczona-gra

Tu jest wszystko, co zrobiliśmy do tej pory, w jednej grze. Ten branch jest do oglądania i testowania. Na `main` jeszcze tego nie ma.

## Co tu jest

- Lobby, pociąg, winda i jaskinia Rusty Vein dla 2 do 4 graczy.
- Dzień pracy: zamówienie pociągu, zmiana 10 minut, powrót do lobby.
- Menu główne z Januszem w jadącym pociągu, ustawienia, pauza i intro (mieszkanie, list, umowa, winda).
- Nowe lobby Gabulozy: pociąg z nowymi wagonami, pociąg towarowy, bilard, pianino, garderoba, lustra, pył.
- Postać z garderoby. Kto nic nie wybrał, jest Januszem. Inni widzą Twoje ubranie, a Ty swoje rękawy i dłonie. W lustrze widać całą postać z kilofem.
- Ragdoll po dużym upadku i po śmierci. Widzą go wszyscy.
- Jeden potwór w jaskini. Słyszy kroki i kopanie, poluje i skacze.
- Sklep z kasjerem i regał na rzeczy ekipy w lobby.
- Rudy w jaskini. Stoją w głazach, na Rusty Vein razem za około $10 000, droższe raczej głębiej. Kilka uderzeń i ruda wypada, a nad nią widać nazwę, wagę i cenę.
- Nowy zamach kilofem.

## Jak to pobrać

W folderze repo:

```
git fetch origin
git switch kuba/polaczona-gra
git lfs pull
```

Masz niezapisane zmiany? Najpierw zapisz je na swoim branchu.

Potem otwórz projekt w Unity **6000.3.31f1**. Pierwsze otwarcie trwa kilka minut.

## Jak zagrać

Otwórz scenę `Assets/_Game/Scenes/Main` i wciśnij Play.

- **Sam:** PLAY. Najpierw jest intro, potem lobby. Przytrzymaj spację, żeby pominąć film.
- **Host:** HOST GAME. To samo co PLAY, ale gra pokazuje adres dla znajomych. Adres jest też w menu pod Esc.
- **Drugi gracz:** JOIN GAME, wpisz adres hosta i wciśnij Enter. Trafiasz prosto do lobby, bez intro. Obaj musicie być w tej samej sieci.
- **Dwóch graczy na jednym komputerze:** w Unity kliknij menu Mine Your Business > Build test player (Windows). Gra trafi do folderu `MYB_builds/test` obok repo. Uruchom tam dwa razy `start-okno.cmd`. W jednym oknie wybierz HOST GAME, w drugim JOIN GAME z adresem `127.0.0.1`.
- **Krótka zmiana:** `start-okno-krotka-zmiana.cmd` daje hostowi zmianę 3 minut zamiast 10.

Ważne klawisze: E użyj, podnieś albo upuść, lewy przycisk myszy kopie, pije i rzuca, B bandaże, F lampa, M mapa w jaskini, Ctrl kucanie, Esc menu. Klawisze i czułość myszy zmienisz w SETTINGS.

## Sklep

1. Weź coś z półki (E) i połóż na ladzie (E).
2. Z pustymi rękami zapłać kasjerowi (E) i zabierz swoje.
3. Bez płacenia nie da się tego użyć. Gdy odejdziesz za daleko, towar wraca na półkę.
4. Po powrocie z jaskini i po śmierci kupione rzeczy leżą na regale.

Kasa jest wspólna, na start $60.

## Rudy

1. W jaskini szukaj głazów z wystającą rudą i kop (lewy przycisk myszy), aż ruda wypadnie.
2. Podnieś ją (E) i zanieś do pociągu. Możesz ją trzymać albo położyć na podłodze wagonu.
3. Nie rzucaj z wysoka: mocny upadek obniża cenę, a bardzo mocny niszczy rudę.
4. Co zostanie w jaskini, przepada. Co przyjedzie pociągiem, leży w lobby także następnego dnia.

## Czego jeszcze nie ma

- Sprzedaży rudy i normy. Rudę można przywieźć do lobby i ona tam zostaje, ale nikt jej jeszcze nie kupuje, więc kasa nie rośnie.
- Dużego kryształu na 2 osoby w jaskini. Jest tylko na scenie `Test_Antek`.
- Dwóch pozostałych jaskiń w grze sieciowej.
- Rozmowy głosowej.
- Pływania i lin w grze sieciowej.
- Gry przez internet bez wspólnej sieci (kodów dołączania).

## Zasada

Nie rób tu swojej pracy. Swoje zadanie rób dalej na swoim branchu, tak jak w `AGENTS.md`. Znalazłeś błąd? Napisz do Kuby, co zrobiłeś i co się stało.
