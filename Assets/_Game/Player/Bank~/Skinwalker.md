# Skinwalker w Test_Antek

W scenie Test_Antek włącz Play. Host wybiera F6, drugi gracz C w drugiej instancji na tym samym komputerze. H nadal uruchamia zwykły test. Do poruszania się Skinwalker wymaga NavMesh. Nie ma go w losowaniu w CaveTest ani w Main.

## Próba w dwóch oknach

Otwórz dwa razy Builds/Skinwalker/Skinwalker.exe. W pierwszym oknie wybierz F6, w drugim C. Po połączeniu wciśnij F7 u hosta. Próba ustawia górników obok siebie i od nowa tworzy potwora. Po 9 s oddala drugiego górnika. Zostań na miejscu. Gdy na dole pojawi się „Teraz obejrzyj się za siebie”, odwróć się, żeby zobaczyć sobowtóra. Bez obracania też doczekasz się chwytu, jeśli pozostaniesz sam. F7 można ponownie użyć po śmierci, gdy oba okna nadal są połączone. Zwykła rozgrywka nie rozstawia graczy automatycznie.

Poligon pozostaje aktywny w tle. Zgoda na mikrofon nadal wygasa po utracie fokusu. Do próby głosu włącz M i F8 w drugim oknie po uruchomieniu próby, wypowiedz „chodź tu” i zostaw to okno aktywne. Bez zaakceptowanych próbek sobowtór porusza się i atakuje w ciszy.

## Jak go sprowokować

- Zostańcie w zasięgu wzroku potwora kilka sekund. Spójrz w jego stronę, by go spłoszyć. Po 1,15 s łącznej obserwacji zapamiętuje wygląd gracza do śmierci lub rozłączenia. Ostatnie znane miejsce zapomina po 28 s. Może zmienić wygląd również za pełną osłoną.
- Rozejdźcie się. Zachowajcie odstęp ponad 12 m między graczami i ponad 13 m między potworem a resztą drużyny. Schowajcie się przed sobą i ucichnijcie. Kontakt wzrokowy lub słyszalny hałas zrywa izolację. Host liczy 3 sekundy od uzyskania izolacji. Drugi niech odwróci się na kilka sekund. Potwór potrzebuje osłony przed wzrokiem, zapamiętanego wyglądu i czasu na przemianę. Jeśli ktoś widział oryginał zbyt niedawno, kopia musi poczekać.
- Sobowtór sam podchodzi. Zwróć uwagę na kolor hełmu i pasa. Gdy jest blisko, 0,7 s patrzenia na niego po podejściu lub 5 s czekania w zasięgu rąk może uruchomić atak. Przy próbie odejścia potwór przyspiesza. Za ścianą i poza zasięgiem nie złapie gracza.
- Przebranie rozrywa się przy chwycie za głowę. Skinwalker unosi ofiarę, rzuca na ziemię i doskakuje twarzą do kamery. Host po 2,45 s zadaje śmiertelny cios. Powrót kolegi aż do ostatniej kontroli chwytu przerywa atak.
- W solo nie ma cudzej tożsamości. Potwór zachodzi od tyłu w bladej postaci. Obejrzenie się przed atakiem może go spłoszyć.

W bladej postaci podczas obserwacji Skinwalker odrzuca trasy przecinające pole widzenia któregokolwiek gracza i sprawdza kolejny krok po obrocie kamery. Gdy już go zauważysz, może uciekać przez otwartą przestrzeń. Przebrany sobowtór celowo wychodzi do ofiary.

Zza bocznej krawędzi wystawia samą głowę. Przy wysokiej ścianie oblicza, jak wysoko trzeba unieść oczy nad jej górną krawędź. Wymaga wolnego miejsca nad głową i dojścia za przeszkodę po NavMesh. Maksymalne uniesienie wynosi 2,3 m (maxRise). Ściany sięgające sufitu pozostają osłoną boczną lub miejscem wspinaczki pod sufit. Poszukiwanie kryjówek wykorzystuje pionowe BoxCollider. Spojrzenie wprost na potwora powoduje cofnięcie głowy. Na skraju widoku podgląda jeszcze przez krótką chwilę (glimpse).

Wypowiedź musi pasować do sytuacji. Po „tu jestem” Skinwalker sięga tylko, jeśli ostatnio słyszał ofiarę. „Pomóż mi” wymaga niedawnego głośnego upadku przedmiotu w pobliżu. „Chodź zobacz” pasuje do miejsca kopania. Gdy ofiara już idzie w jego stronę, nie woła jej ponownie.

## Powtarzanie głosu

Opcjonalnie na Windows x64 uruchom w PowerShell plik [InstallSpeech.ps1](InstallSpeech.ps1). Pobiera Vosk 0.3.45 i model vosk-model-small-pl-0.22 do lokalnego katalogu użytkownika poza repo. Zatrzymaj grę przed instalacją.

M włącza pomiar poziomu mikrofonu. F8 włącza osobną zgodę na zapamiętanie i powtórzenie zawołania w tej sesji. Po kalibracji podejdź w zasięg słuchu potwora. Powiedz wyraźnie np. „chodź tu”, „pomóż mi” lub „tutaj jestem” i zrób przerwę. Nie używaj prywatnych informacji. Zamknięcie mikrofonu lub ponowne F8 wycofuje zgodę i usuwa zapamiętane próbki. Wyłączenie mikrofonu po utracie fokusu też wycofuje zgodę.

Rozpoznawanie przebiega lokalnie. Odrzucamy niepewne słowa i wypowiedzi spoza listy w SkinwalkerTrust.Invitation. Rozpoznawanie może się mylić. Host przechowuje do sześciu zawołań na osobę przez maksymalnie 85 s. Skinwalker losuje do trzech pasujących nagrań wyłącznie od osoby, której wygląd przyjął. Każde odtworzone nagranie usuwa z puli. Fragment zaakceptowanego dźwięku trafia do pamięci hosta, a przy przynęcie do wybranego klienta. Gra nie zapisuje próbek na dysk. To odtworzenie głosu. Nie ma generowania nowych wypowiedzi ani integracji z kanałem rozmów Vivox. Test jest przeznaczony dla zaufanych instancji lokalnych. Bez modelu lub zgody nadal dostępny jest gest.

## Sprawdzenie

W Unity wybierz Mine Your Business → Skinwalker → Sprawdź decyzje. Testy izolacji i reakcji są w SkinwalkerSetup.Verify. W trybie wsadowym SkinwalkerSetup.Play włącza scenę i sprawdza ruch. SkinwalkerSetup.Windows buduje wersję testową do Builds/Skinwalker. Uruchom ją w dwóch procesach z argumentami -skinHost i -skinClient do automatycznego testu localhost. Dopisz -skinStage do obu procesów dla próby F7, -skinRescue dla powrotu świadka podczas unoszenia albo -skinFlee dla próby ucieczki. Dodaj -skinRemote, aby ofiarą był klient zamiast hosta w teście bez F7 i bez głosu. Przy aktywnej grafice -skinCapture zapisuje ujęcia z kamery ofiary w Logs/slamLift.png, Logs/slamImpact.png i Logs/slamScare.png. Skrypt testowy używa portu 17846, zwykła rozgrywka portu 7777. Wyniku szukaj w logach po SKINWALKER PAIR. Progi i czasy ustawiaj w SkinwalkerSettings.asset.

Opcjonalny test mowy na Windows wymaga zainstalowanego głosu systemowego Paulina. Uruchom [PrepareSpeechTest.ps1](PrepareSpeechTest.ps1) z katalogu repo. Przygotowuje sześć syntetycznych próbek testowych w Logs. Metoda SkinwalkerSetup.Local sprawdza klasyfikację i scenę. W teście dwóch procesów uruchom oba z katalogu repo i dodaj -skinSpeechTest do obu argumentów, żeby sprawdzić transmisję dwóch próbek w grze bez mikrofonu.

Dodaj -cover do SkinwalkerSetup.Play, aby sprawdzić wychylenie, wspinaczkę i zejście. Opcja -study zapisuje siedem ujęć w Logs. Pliki edge.png i over.png pokazują zbliżenia z pozycji kamery górnika, odpowiednio przy bocznej i górnej krawędzi. Pliki profile.png i details.png pokazują model w poligonie, a portrait.png na ciemnym tle z dodatkowym oświetleniem. Ujęcie face.png pokazuje twarz z przodu, a jaw.png pozwala sprawdzić rozciąganie skóry przy otwartej szczęce.

Host wylicza prostokąt widoku z pozycji i obrotu kamery względem gracza, jej pola widzenia i proporcji obrazu. Sprawdza przeszkody między graczem a głową i 17 punktami sylwetki. To przybliżenie zależne od colliderów, opóźnienia sieci i częstotliwości próbkowania. Oświetlenie szacujemy z lamp oraz promieni. Brak pełnego modelu akustycznego i wypalonego światła. Model w Resources/Gaunt.fbx pochodzi z Blendera 5.3. Skrypt Sculpt~/skinwalker.py odtwarza go razem z uproszczonymi siatkami do wyświetlania z daleka. SkinwalkerAnatomy łączy je w Unity i przypisuje materiał GauntSkin ze wspólnym shaderem Vesper. GauntImporter przy imporcie przypisuje dolną część twarzy do żuchwy i górną część karku do ruchomej szyi w obu poziomach szczegółowości. SkinwalkerBody animuje stawy, żuchwę oraz płuco. Poligon rozróżnia górników kolorem hełmu i pasa.
