# Jedna gra: branch kuba/polaczona-gra

Tu jest wszystko, co zrobiliśmy do tej pory, w jednej grze. Ten branch jest do oglądania i testowania. Na `main` jeszcze tego nie ma.

## Co tu jest

- Lobby, pociąg, winda i trzy jaskinie (Rusty Vein, Fungal Hollow, Flooded Shaft) dla 2 do 4 graczy.
- Dzień pracy: zamówienie pociągu, zmiana 15 minut, powrót do lobby, sen w kwaterach.
- Menu główne z Januszem w jadącym pociągu, ustawienia, pauza i intro (mieszkanie, list, umowa, winda).
- Nowe lobby Gabulozy: pociąg z nowymi wagonami, pociąg towarowy, bilard, pianino, garderoba, lustra, pył.
- Postać z garderoby. Kto nic nie wybrał, jest Januszem. Inni widzą Twoje ubranie, a Ty swoje rękawy i dłonie. W lustrze widać całą postać z kilofem.
- Ragdoll po dużym upadku i po śmierci. Widzą go wszyscy.
- Na każdej wyprawie przychodzą wszystkie potwory: Vesper, pająki, skrzaty i skamieniali górnicy, po kolei i za każdym razem w innej kolejności. Vesper słyszy kroki i kopanie, poluje i skacze.
- Pająki siedzą w norach, najczęściej przy rudach. Nora wciąga gracza, wypluwa go i zostawia kły z jadem.
- Sklep z kasjerem i regał na rzeczy ekipy w lobby.
- Rudy w jaskini. Siedzą w ścianach, razem za najwyżej $1650 w Rusty Vein, $1800 w Fungal Hollow i $2000 we Flooded Shaft, droższe raczej głębiej. Kilka uderzeń i ruda wypada, a nad nią widać nazwę, wagę i cenę. Póki siedzi w skale, widać tylko nazwę i rzadkość.
- Nowy zamach kilofem.
- Trzymanie rzeczy prawym przyciskiem, rzut na Q i trzy sloty na narzędzia.
- Kłota: ekran na placu, szuflada u szefa i gotówka z rury nad windą.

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
- **Krótka zmiana:** `start-okno-krotka-zmiana.cmd` daje hostowi zmianę 3 minut zamiast 15.

Ważne klawisze: prawy przycisk myszy (trzymaj) trzyma rzecz w ręce, puszczenie ją upuszcza, lewy przycisk kopie i pije, Q (przytrzymaj) rzuca, także kilofem, 1/2/3 sloty na narzędzia, F przekłada rzecz do lewej ręki, F + Q rzuca z lewej, E dźwignie, lada i kasjer, B bandaże, X wyjmowanie kłów, T lampa, M mapa w jaskini, Ctrl kucanie, Esc menu. Klawisze i czułość myszy zmienisz w SETTINGS.

## Sklep

Sklep jest w środku budynku z szyldem Zed's Gear, a regał w budynku z szyldem STORAGE.

1. Weź coś z półki prawym przyciskiem myszy (trzymaj) i puść nad ladą.
2. Puść stos gotówki nad ladą. Kasjer bierze go i kładzie resztę obok. Zabierz towar i resztę.
3. Bez płacenia nie da się tego użyć. Gdy odejdziesz za daleko, towar wraca na półkę.
4. Po powrocie z jaskini i po śmierci kupione rzeczy leżą na regale.

Na start na ladzie leży $200. Za mało pieniędzy: E u kasjera oddaje wpłatę. Cztery kilofy leżą na windzie, każdy następny kosztuje $150.

Wózek ($1370) zamawiasz małym wózkiem na dolnej półce (E), po zapłacie stoi przed sklepem. Trzymaj prawy przycisk na uchwycie, żeby go pchać, i puść rudę nad wózkiem, żeby ją włożyć (mieści 6). Zostawiony w jaskini przepada. Przed oddaniem rud szefowi wyjmij je z wózka.

## Rudy

1. W jaskini szukaj głazów z wystającą rudą i kop (lewy przycisk myszy), aż ruda wypadnie.
2. Złap ją prawym przyciskiem myszy (trzymaj) i zanieś do pociągu. Możesz ją trzymać albo położyć na podłodze wagonu.
3. Nie rzucaj z wysoka: mocny upadek obniża cenę, a bardzo mocny niszczy rudę.
4. Co zostanie w jaskini, przepada. Co przyjedzie pociągiem, leży w lobby także następnego dnia.

## Stary wózek na rudy

Przy drodze z pociągu na plac stoi stary wózek sklepowy na 25 rud. Wysyp do niego plecak (stań przed wózkiem i przytrzymaj lewy przycisk), zawieź rudy na windę i do szefa. Nic z niego nie ginie i wszystko czeka po powrocie.

## Pająki

1. Omijaj dziury w ziemi. Kto podejdzie za blisko, tego łapy wciągną do środka.
2. Po chwili wracasz na to samo miejsce, ale w ciele zostają kły. Każdy zabiera zdrowie co 4 sekundy.
3. Spójrz w dół na lewą rękę, wyceluj w kieł i przytrzymaj X.
4. Kolega wyjmie Ci kieł szybciej: niech podejdzie, wyceluje w niego i przytrzyma X.
5. Jad kończy się, gdy pociąg odjedzie z jaskini.

## Kłota

1. Duży ekran na placu pokazuje, ile dni zostało, ile warte są rudy w lobby i jaki to procent kłoty.
2. Po trzecim wyjeździe zjedź windą do szefa i upuść rudy do szuflady przy ladzie.
3. Gdy starczy, naciśnij E przy szufladzie. Reszta wypada z rury na windę jako gotówka.
4. Stosami gotówki płacisz w sklepie.
5. Sen bez spłaty kończy grę. Po cutscence nowa zaczyna się sama od zera.

## Czego jeszcze nie ma

- Dwóch pozostałych jaskiń w grze sieciowej.
- Rozmowy głosowej.
- Pływania i lin w grze sieciowej.
- Gry przez internet bez wspólnej sieci (kodów dołączania).

## Zasada

Nie rób tu swojej pracy. Swoje zadanie rób dalej na swoim branchu, tak jak w `AGENTS.md`. Znalazłeś błąd? Napisz do Kuby, co zrobiłeś i co się stało.
