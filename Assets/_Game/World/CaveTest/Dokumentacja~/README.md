# Szyb 09: dokumentacja prototypu

Grywalny prototyp dla jednego gracza: lobby pod ziemią, pociąg, trzy generowane jaskinie, własna postać górnika i winda do pokoju pracodawcy.

Kod jest w `Assets/_Game/World/CaveTest`, model postaci w `Assets/_Game/World/Models/Characters`. Nazwa tego folderu kończy się na `~`, więc Unity go pomija i nie tworzy dla niego plików `.meta`.

**Stan na 27.12.2026.** Co jest sprawdzone, a co nie, opisuje sekcja [Testy i znane problemy](#testy-i-znane-problemy).

![Plac w lobby](zdjecia/0_lobby_plac.jpg)

## Spis treści

1. [Uruchomienie](#uruchomienie)
2. [Sterowanie](#sterowanie)
3. [Menu główne i ustawienia](#menu-główne-i-ustawienia)
4. [Przebieg gry](#przebieg-gry)
5. [Lobby i pociąg](#lobby-i-pociąg)
6. [Jaskinie](#jaskinie)
7. [Postać gracza](#postać-gracza)
8. [Bilard i pianino](#bilard-i-pianino)
9. [Winda i pokój pracodawcy](#winda-i-pokój-pracodawcy)
10. [Intro](#intro)
11. [Jak zbudowany jest kod](#jak-zbudowany-jest-kod)
12. [Dane i modele](#dane-i-modele)
13. [Jak coś zmienić](#jak-coś-zmienić)
14. [Testy i znane problemy](#testy-i-znane-problemy)
15. [Czego brakuje do wersji 1](#czego-brakuje-do-wersji-1)

## Uruchomienie

1. Pobierz branch razem z plikami LFS: `git lfs install`, potem `git lfs pull`. Bez nich pliki `.bytes` i `.ttf` są puste i gra się nie zbuduje.
2. Otwórz projekt w Unity i poczekaj na koniec importu.
3. Z górnego menu wybierz **Szyb 09 > Cave test (open scene)**. Możesz też otworzyć scenę `CaveTest.unity` z tego folderu.
4. Wciśnij Play. Scena jest prawie pusta, bo wszystko powstaje w kodzie po starcie.
5. Pokaże się menu główne. **Play** zaczyna grę i łapie mysz, a Esc w trakcie gry otwiera pauzę.

Repo używa Unity **6000.3.31f1**. Prototyp powstał i był testowany w **6000.4.9f1**. Różnice opisuje sekcja [Testy i znane problemy](#testy-i-znane-problemy).

## Sterowanie

| Klawisz | Działanie | Gdzie |
|---|---|---|
| WASD, mysz | chodzenie, rozglądanie się | wszędzie |
| Shift | bieg | wszędzie |
| Spacja | skok, puszczenie liny | wszędzie |
| E | użycie, podniesienie i odłożenie rzeczy | wszędzie |
| Lewy przycisk myszy | rzut trzymaną rzeczą | wszędzie |
| F | lampa na kasku | wszędzie |
| V | latanie (do testów) | wszędzie |
| Esc | zamknięcie ekranu, a gdy żaden nie jest otwarty, menu pauzy | wszędzie |
| M | mapa | jaskinia |
| Q | zmiana piętra na mapie | jaskinia, otwarta mapa |
| G | podłożenie dynamitu | jaskinia |
| 1, 2, 3 | wywołanie wydarzenia (do testów) | jaskinia |
| R | nowa jaskinia tego samego typu (do testów) | jaskinia |
| H | natychmiastowy powrót do lobby (do testów) | jaskinia |

Klawisze ruchu, biegu, skoku, E, F, G, M i Q można zmienić w **Settings > Controls**. Przyciski w podpowiedziach zmieniają się razem z nimi.

Przy stole do bilarda i przy pianinie klawisze działają inaczej, opisuje to sekcja [Bilard i pianino](#bilard-i-pianino).

Na ekranach komputerów: W/S wybiera pozycję, E zatwierdza, Esc wychodzi, działa też mysz. W garderobie A/D zmienia część stroju, a R losuje wygląd.

## Menu główne i ustawienia

Menu ma Play, Host game, Join game, Settings i Exit. Host game i Join game to na razie same przyciski (gra na 4 osoby nie jest zrobiona). Podpina się je w `MainMenu.Fill`, zamiast `Soon`.

- `MainMenu.cs` rysuje menu, ustawienia i pauzę. Pauza nie zatrzymuje świata.
- `MenuScene.cs` to scenka w tle: Janusz z kilofem siedzi w jadącym wagonie, buja się i co jakiś czas przysypia. Pociąg stoi, a tunel ucieka do tyłu. Scenka leży 600 m pod lobby, więc kamera nie rysuje wtedy lobby, i znika po Play.
- `Options.cs` trzyma ustawienia i klawisze (`Binds`) w `PlayerPrefs`. Nowy dźwięk mnóż przez `Options.Effects` albo `Options.Music`. Jakość, VSync, limit i licznik klatek trzyma `Gfx`.
- Po Play menu woła `Game.Intro(game, done)`. Gdy nic się nie podpięło, gra rusza od razu. Przez ten czas `Game.cut` jest włączone, a `done` oddaje sterowanie.
- Testy z menu „Szyb 09" omijają menu główne.

## Przebieg gry

1. Gracz zaczyna w lobby.
2. Przy komputerze na peronie wybiera jaskinię i zamawia pociąg. Pociąg przyjeżdża po 15 sekundach.
3. Gracz wsiada, pociąg rusza do tunelu. Pod ekranem wczytywania świat zmienia się z lobby na jaskinię.
4. W jaskini zbiera łup, omija przeszkody i otwiera ukryte komory dynamitem. Na wyprawę ma 3 laski, więcej leży w skrzynkach.
5. Dźwignia w wagonie zabiera go z powrotem do lobby.

Wartość łupu jest mnożona przez mnożnik jaskini. Gdy zdrowie spadnie do zera, gracz mdleje i budzi się w lobby. Pieniądze widać w rogu ekranu, ale nie ma ich jeszcze na co wydać, a po wyłączeniu gry przepadają.

## Lobby i pociąg

Plac z barem, kasynem, ulepszeniami, magazynem, kwaterami i peronem. Większość miejsc to na razie scenografia. Działają:

- komputer na peronie (zamawianie pociągu),
- cztery puste budynki: magazyn, Zed's Gear, bar i kasyno. Bilard i pianino czekają w kodzie (`Parlor.Placed`),
- kwatery nad barem: otwartych jest tyle, ilu graczy na serwerze (1-4), w każdej komputer z garderobą i lustro. Pozostałe są zamknięte (`Quarters.cs`),
- komputer na windzie pośrodku placu,
- czworo schodów na galerię: dwoje przy ścianach od strony peronu i dwoje po obu stronach baru, na skróty do łóżek (`LobbyNew.Beds`),
- kolejka pod sufitem: wózki jadą z tunelu do tunelu, zawsze w jedną stronę,
- 638 przedmiotów z fizyką. Leżą uśpione i ruszają się dopiero po dotknięciu.

![Wybór jaskini na komputerze](zdjecia/0_menu_1.jpg)

Etapy pociągu (`Train.Stage`): `Away`, `Ordered`, `Coming`, `Open`, `Closing`, `Leaving`, `Loading`, `Arriving`.

## Jaskinie

| Typ | Mnożnik | Trudność | Wydarzenia | Własne przeszkody |
|---|---|---|---|---|
| Rusty Vein | 1,5 | 2 | zawał, brak prądu, rozpędzony wózek | zerwana kładka z liną, próg z drabiną, przejście do rozbicia wózkiem, para z rury |
| Fungal Hollow | 1,8 | 3 | chmura zarodników, superskok, zgaśnięcie grzybów | uginające się kapelusze, wyskok z grzyba, purchawki, żywe wrota |
| Flooded Shaft | 2,2 | 4 | fala wody, zawalenie ściany, zwarcie | tratwa na linie, nurkowanie, brama na zawór |

| Rusty Vein | Fungal Hollow | Flooded Shaft |
|---|---|---|
| ![Rusty Vein](zdjecia/1_b_komora2.jpg) | ![Fungal Hollow](zdjecia/2_b_komora2.jpg) | ![Flooded Shaft](zdjecia/3_b_komora0.jpg) |

**Generowanie.** `Cave.Make(typ, seed)` układa komory i przejścia, a potem sprawdza, czy da się dojść wszędzie i wrócić. Jeśli nie, próbuje jeszcze raz, najwyżej 14 razy. Ten sam typ i seed zawsze dają tę samą jaskinię, co przyda się w multiplayerze. Liczenie idzie w tle.

**Przeszkody** stoją na skrótach, więc główna droga do pociągu jest otwarta. **Wydarzenia** odpalają się same co jakiś czas, a ich skutki zostają do końca wyprawy.

**Ukryte komory** są zamknięte w skale. Otwiera je dynamit podłożony przy pękniętej ścianie.

![Mapa jaskini](zdjecia/1_mapa0.jpg)

### Pył na ziemi

Skalną ziemię w lobby i jaskiniach przykrywa pył, trochę ciemniejszy od skał danej jaskini. Nie ma go na deskach, w kałużach, przy wodzie i na stromych skałach. Gracz zostawia ślady butów: 40 sekund są wyraźne, przez następne 20 znikają (`Dust.Clear` i `Dust.Fade`).

- `Dust.cs` pilnuje śladów, ziarenek i obłoczków. Ślad innego gracza dodaje `Dust.Print(miejsce, kierunek, siła)`.
- `CaveDust.hlsl` rysuje pył na skale, `Track.shader` odciska ślady w teksturze wokół gracza, `Dust.shader` rysuje wystające ziarenka z `dustgrains.txt` (modele z Blendera).
- Jakość bierze z `Gfx.Level`: na niskiej wygląd zostaje, tylko grudki sięgają 3 m zamiast 5, jest ich mniej, a obłoczki są mniejsze.
- Test: menu **Szyb 09 > Test dust**. Mierzy klatkę z pyłem i bez, wynik w `Logs/CaveTest/dust.txt`. Jeszcze nie był uruchomiony w Unity.

## Postać gracza

Model to `MinerCharacter.fbx` z paczki modeli, a strój składa `CharacterCustomizer` z `Assets/_Game/World/Scripts`.

![Garderoba](zdjecia/M_2_garderoba.jpg)

- **Garderoba:** części stroju, kolory, budowa ciała, gotowe zestawy i losowanie.
- **Domyślny wygląd:** Janusz, czyli zestaw `Presets[0]` (podkoszulek, dresy, sandały ze skarpetami, wąsy, złoty łańcuch). Kto miał stary domyślny strój, też dostaje Janusza, a własne stroje zostają.
- **Chodzenie:** `MinerWalk` stawia stopy na ziemi i trzyma je w miejscu, a krok idzie w stronę ruchu, także bokiem i tyłem. Ręce i głowa zostają z animacji. But przetacza się po pięcie i czubku, bo w modelu jest sztywny.
- **Zapis:** wygląd trafia do `PlayerPrefs` pod kluczem `CaveTest.miner2` jako tekst `kod|Część=RRGGBB,...|wielkaGłowa`. Taki sam tekst można kiedyś wysyłać innym graczom.
- **Skok:** wybicie, lot i lądowanie są liczone w `MinerPose`. Ten sam plik pilnuje, żeby ręce i nogi nie wchodziły w ciało.
- **Ragdoll:** włącza się po upadku z ponad 5 m (`Player.Far`) i jest widziany z oczu postaci. Po chwili WASD i spacja rzucają leżącym ciałem, a potem wraca siła mięśni (`Ragdoll.Drive`) i ciało samo wstaje, bez animacji. Czasy są w `MinerBody`: `Limp`, `Flop`, `Rise`.
- **Śmierć:** `MinerBody.Struck(prędkość, tekst)` to śmiertelne potrącenie, np. przez pociąg. Powieki (`Eyelids`) się zamykają, a `Game.Respawn` budzi gracza w lobby.
- **Lustra:** obraz odświeża tylko najbliższe, żeby nie obciążać gry.

## Bilard i pianino

Na razie nie stoją w lobby, bo bar jest pusty. Wracają na swoje miejsca po ustawieniu `Parlor.Placed` na `true`. Podejdź, spójrz na stół albo pianino i wciśnij E. Esc kończy grę.

**Bilard** to uproszczona ósemka: jedna drużyna gra pełnymi, druga połówkami, na końcu czarna. Nie trzeba zapowiadać łuz. Po faulu przeciwnik stawia białą bilę, gdzie chce. Jedna osoba gra na zmianę za obie strony.

| Klawisz | Działanie |
|---|---|
| Mysz | celowanie i kąt kamery, z Shift dokładniej |
| Lewy przycisk | przytrzymanie ustawia siłę, puszczenie uderza |
| W/S | rotacja: bila biegnie dalej albo się cofa |
| Spacja | widok z góry |
| R | nowa partia |

**Pianino** ma 44 klawisze. Rzędy od Z i od Q grają dwie oktawy, Shift przesuwa o oktawę w górę, a spacja to pedał.

- `Pool.cs` liczy bile i zasady, nie zna sceny. Zderzenia nie używają fizyki Unity i działają tylko wtedy, gdy coś się toczy.
- `PoolTable.cs` to stół w scenie, `Piano.cs` pianino, a `Parlor.cs` wspólna kamera, podpowiedzi i dźwięki liczone w kodzie.
- **Multiplayer:** sieci jeszcze nie ma. Klient ma wysyłać hostowi `Pool.Shot`, a host odsyłać stan stołu (`Pool.Pack`, 85 bajtów). Przy pianinie wystarczy wysłać numer klawisza do `Piano.Press` i `Piano.Release`.
- **Modele** powstały w Blenderze: `Bilard_i_pianino.blend` i `parlor_models.py` (poza repo, u Gabulozy). Skrypt eksportuje je do `parlor.bytes`. Wymiary stołu w skrypcie i w `Pool.cs` muszą być takie same.
- Stary stół zostaje w `lobby.bytes`, ale `Lobby` go pomija.

## Winda i pokój pracodawcy

Stań przy komputerze na windzie pośrodku placu i wciśnij E. Działają piętra MAIN SQUARE i MANAGEMENT. Trzy środkowe są celowo zapieczętowane. Zjazd na głębokość 52 m trwa około 13 sekund.

| Winda na placu | Ekran windy | Pokój pracodawcy |
|---|---|---|
| ![Winda](zdjecia/W_1_winda.jpg) | ![Ekran windy](zdjecia/W_2_ekran_dol.jpg) | ![Pokój pracodawcy](zdjecia/W_5_przed_szefem.jpg) |

Sprzedaży jeszcze nie ma, taca przy ladzie jest zamknięta. Miejsca pod nią są przygotowane: `BossPlan.Mark` (gdzie staje gracz) i `BossPlan.Tray` (gdzie kładzie towar).

Gracz na platformie jest jej dzieckiem w hierarchii. Trzeba to zachować, inaczej `CharacterController` nie pojedzie razem z windą.

## Intro

Po Play w menu rusza film: Janusz siedzi w mieszkaniu w podziemnym mieście, dostaje list o zaległym czynszu, podpisuje umowę u pracodawcy i jedzie windą na górę. Na placu kamera wchodzi w jego oczy i zaczyna się gra. Całość trwa około 70 sekund. **E** przewija list i umowę, przytrzymana **spacja** pomija film.

- **Start:** `IntroFilm` podpina się pod `Game.Intro`. Menu woła je po kliknięciu Play, a film na końcu raz woła `done()`.
- **Czasy, kamery, pozy i dialogi** są w `IntroPlan.cs`, treść listu i umowy w `IntroPaper.cs`.
- **Mieszkanie** (`IntroSet`) istnieje tylko podczas filmu, 800 m pod lobby. Potem jest usuwane razem z lampami.
- **Modele** są w `intro.bytes`. Tworzy je w Blenderze skrypt `intro_modele.py` (poza repo, razem z `intro.blend`). Miejsca krzesła, drzwi i stołu w skrypcie i w `IntroPlan.cs` muszą być takie same.

## Jak zbudowany jest kod

Namespace to `CaveTest`. Komentarze są po polsku bez polskich znaków, teksty w grze po angielsku.

```
Game ── Player ── Miner (model, pozy, ragdoll)
 ├── Lobby ── LobbyLife, Screens (pociąg, garderoba), Lift ── BossRoom
 ├── Train
 └── World ◄── Cave.Make(typ, seed)
```

`Game` tworzy wszystko na starcie, pilnuje przejść między lobby i jaskinią, rysuje HUD i rozdziela klawisz E.

| Pliki w `Scripts/` | Za co odpowiadają |
|---|---|
| `Game`, `Inp`, `Player` | start, klawisze, ruch gracza |
| `MainMenu`, `MenuScene`, `Options`, `MenuTest` | menu główne i pauza, scenka w tle, ustawienia, ich test |
| `Lobby`, `LobbyNew`, `Life`, `Loose` | lobby i jego poprawki, ruchome rzeczy, przedmioty z fizyką |
| `Screens`, `Board`, `Train` | monitory, menu pociągu, pociąg |
| `CaveCore`, `CaveLayout` | opis jaskini, układ komór, przejść i przeszkód |
| `CaveField`, `CaveFacets` | siatka skały i jej ścianki |
| `World`, `Scenery`, `Decor`, `Flora`, `Boards`, `Bridges`, `Junk` | stawianie jaskini w scenie, wystrój, rośliny, belki, mosty, graty |
| `Machines`, `Obstacles`, `Trials`, `Shatter` | rzeczy do użycia, przeszkody, rozbijane blokady |
| `Events`, `Dynamite`, `Fun` | wydarzenia, dynamit i ukryte komory, żarty (kaczki) |
| `MapView`, `Look`, `Props` | mapa, światło i mgła, wczytywanie modeli i materiałów |
| `Miner`, `MinerModel`, `MinerPose`, `MinerWalk`, `Ragdoll`, `Eyelids`, `Mirrors` | postać, jej ruch, upadek, powieki, lustra |
| `Wardrobe`, `WardrobePage` | ekran garderoby |
| `Parlor`, `Pool`, `PoolTable`, `Piano` | bilard i pianino w barze |
| `Lift`, `LiftPage` | jazda windy i jej ekran (640 x 360) |
| `BossRoom`, `BossMesh`, `BossArt` | pokój pracodawcy: materiały i postacie, geometria, napisy na panelach |
| `IntroFilm`, `IntroPlan`, `IntroPaper`, `IntroSet` | intro po Play: przebieg, scenariusz, kartki, mieszkanie |
| `AutoTest`, `MinerTest`, `LiftTest`, `ParlorTest`, `IntroTest` | testy |
| `Sfx` | puste miejsce na dźwięki |

W `Editor/` są menu „Szyb 09" (`CaveTestSetup`, `MinerSetup`, `LiftSetup`) i `Watch/CaveWatch`, który zapisuje wynik kompilacji do `Logs/CaveTest/compile.txt`.

## Dane i modele

Wszystko leży w `Resources/CaveTest`. Pliki `.bytes` i `.ttf` idą przez Git LFS (reguła w `.gitattributes` prototypu).

| Plik | Zawartość |
|---|---|
| `props.bytes` | modele przedmiotów z Blendera |
| `lobby.bytes`, `lobbyrock.bytes` | lobby i skała wokół niego |
| `lobbynew.bytes` | poprawki lobby: schody, donica, wentylator, wloty kolejki. Stawia je `LobbyNew`, które też pomija stare modele z `lobby.bytes` |
| `water.bytes`, `icons.bytes`, `cookie.bytes` | tekstury |
| `shot00` do `shot22` | zdjęcia jaskiń na ekran wyboru |
| `Miner.prefab` | postać złożona z FBX |
| `*.shader`, `*.hlsl` | shadery |
| `parlor.bytes` | stół do bilarda, bile, kij i klawisze pianina |
| `intro.bytes` | mieszkanie Janusza, miasto za oknem, list i umowa |
| `MapFont.ttf`, `MapTitle.ttf` | czcionki, licencja w `fonts-license.txt` |

**Plików źródłowych z Blendera i skryptów eksportu nie ma w repo.** Ma je Gabuloza na swoim komputerze: `Zrodla.zip` w kopii gry z 26.12.2026. `props.bytes` tworzy skrypt `cave/models.py`. `lobby.bytes` najpewniej tworzy `train/export_lobby.py`, ale tego nie sprawdzono. Bez tych plików nie da się zmienić modeli lobby.

Drabiny, rusztowania, stemple, mosty, liny, większość roślin i cały pokój pracodawcy powstają w kodzie.

## Jak coś zmienić

| Chcę zmienić | Gdzie |
|---|---|
| mnożnik, trudność, kolory i mgłę jaskini | `CaveSpec.Get` w `CaveCore.cs` |
| czas oczekiwania na pociąg | `Train.Wait` |
| przeszkody na przejściach | `CaveLayout.cs` (gdzie stoją), `Obstacles.cs` i `Trials.cs` (jak działają) |
| wydarzenia | `Events.cs` |
| wysokość, od której działa ragdoll | `Player.Far` |
| ruch windy, ekran, wygląd pokoju | `Lift.cs`, `LiftPage.cs`, `BossMesh.cs` (klasa `BossPlan`) |

Żeby postawić jaskinię z własnego kodu:

```csharp
var cave = Cave.Make(CaveType.RustyVein, 1234);
var world = World.Create(game, cave);
```

Po podmianie FBX postaci uruchom **Szyb 09 > Build miner prefab**.

## Testy i znane problemy

Testy same grają w grę. Uruchamia się je z menu „Szyb 09", a wyniki i zdjęcia trafiają do `Logs/CaveTest`.

| Menu | Wynik | Ostatni przebieg (Unity 6000.4.9f1) |
|---|---|---|
| Run automatic test | `run.txt` | wersja v9, 0 błędów |
| Test menu | `menu.txt` | jeszcze nie uruchomiony w Unity |
| Test wardrobe | `miner.txt` | wersja m2, 0 błędów; m4 (nowe chodzenie) bez wyjątków; m6 bez nowych błędów; m7 (postać stoi na ziemi, nowy pomiar podeszwy) jeszcze nieuruchomiona |
| Test lift | `lift.txt` | wersja w1, 0 błędów. Wersja w2 (ciemniejsza tablica przy windzie i nowe kroki testu) jest w repo, ale jeszcze się nie uruchomiła |
| Test intro | `intro.txt` | jeszcze nie uruchomiony w Unity |
| Test pool and piano | `parlor.txt` | jeszcze nie uruchomiony w Unity |

Po zmianie numeru `Version` testy ruszają same, ale tylko na komputerze, na którym test jaskiń był już wcześniej uruchomiony.

Klatka w teście trwała około 4,1 ms w lobby i od 2,2 do 2,9 ms w jaskiniach, w 1280 x 720 na RTX 5070. Na słabszych komputerach nikt nie mierzył.

**Niesprawdzone**

- Uruchomienie w Unity 6000.3.31f1. Na branchu jest pod nią poprawiony `Game.cs` (`FindObjectsByType` z dwoma argumentami), a `CaveTestSetup.cs` sam znajduje scenę i nie odpala testów u reszty ekipy.
- Klikanie myszą na ekranie windy.
- Bujanie się na linie w obecnej wersji map. W poprzedniej wersji test tego nie przeszedł.
- Dynamit w Rusty Vein: test pominął ten krok.

**Znane błędy**

- Przy zgaszonej lampie (F) na jednym zdjęciu zniknęły ściany i podłoga pokoju pracodawcy.
- Test nie dochodzi do koła w kasynie, zatrzymuje się 2,6 m przed celem.
- W Rusty Vein ozdobna drabina może stanąć przed pękniętą ścianą ukrytej komory.
- Dwa nieszkodliwe ostrzeżenia o nieużywanych zmiennych (`AutoTest.cs`, `Obstacles.cs`).

## Czego brakuje do wersji 1

Prototyp nie jest podpięty do reszty gry. W porównaniu z `AGENTS.md` i `docs/CONTRACTS.md`:

- nie ma sieci ani głosu, gra jest dla jednej osoby,
- nie używa `GameEvents`, `GameServices` ani innych typów z `Core/Contracts`,
- nie ma potwora, kopania rud, normy na 3 dni ani 10-minutowego limitu,
- ceny i czasy są w kodzie, a mają być w ScriptableObject,
- teksty w grze są po angielsku, a mają być po polsku,
- ma własnego gracza i HUD, choć te części należą do Antka i Maksa,
- bar, kasyno i ulepszenia są w lobby jako scenografia, a w `AGENTS.md` są na liście „na później".

Do ustalenia z Kubą: co z prototypu wchodzi do gry i w jakiej kolejności.
