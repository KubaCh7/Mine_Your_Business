# Skinwalker w Test_Antek

W scenie Test_Antek włącz Play. Host wybiera F6, drugi gracz C w drugiej instancji na tym samym komputerze. H nadal uruchamia zwykły test. Do poruszania się Skinwalker wymaga NavMesh. Nie ma go w losowaniu w CaveTest ani w Main.

## Jak go sprowokować

- Zostańcie w zasięgu wzroku potwora kilka sekund. Spójrz w jego stronę, by go spłoszyć. Obserwacja daje mu wiedzę o stroju, kroki i głos zdradzają miejsce.
- Rozejdźcie się. Zachowajcie odstęp ponad 12 m między graczami i ponad 13 m między potworem a resztą drużyny. Schowajcie się przed sobą i ucichnijcie. Kontakt wzrokowy lub słyszalny hałas zrywa izolację. Host liczy 3 sekundy od uzyskania izolacji. Drugi niech odwróci się na kilka sekund. Potwór potrzebuje osłony przed wzrokiem, zapamiętanego wyglądu i czasu na przemianę. Jeśli ktoś widział oryginał zbyt niedawno, kopia musi poczekać.
- Sobowtór sam podchodzi. Zwróć uwagę na kolor hełmu i pasa. Jeśli spojrzysz na niego przez 0,7 s na wyciągnięcie ręki, przebranie pęknie na dwie części. Cofnij się lub poproś o pomoc, zanim wyrwie ci serce. Ocalenie jest możliwe do ostatniej kontroli chwytu przez hosta.
- W solo nie ma cudzej tożsamości. Potwór zachodzi od tyłu w bladej postaci. Obejrzenie się przed atakiem może go spłoszyć.

Potwór sprawdza widoczność i oświetlenie wzdłuż drogi. Wybiera też osłony przy krawędziach ścian i punkty pod sufitem. Wyszukiwanie tych kryjówek wykorzystuje pionowe ściany z BoxCollider w poligonie. Patrzenie prosto na niego płoszy go lub powoduje wycofanie za osłonę.

Wypowiedź musi pasować do sytuacji. Po „tu jestem” Skinwalker sięga tylko, jeśli ostatnio słyszał ofiarę. „Pomóż mi” wymaga niedawnego głośnego upadku przedmiotu w pobliżu. „Chodź zobacz” pasuje do miejsca kopania. Gdy ofiara już idzie w jego stronę, nie woła jej ponownie.

## Powtarzanie głosu

Opcjonalnie na Windows x64 uruchom w PowerShell plik [InstallSpeech.ps1](InstallSpeech.ps1). Pobiera Vosk 0.3.45 i model vosk-model-small-pl-0.22 do lokalnego katalogu użytkownika poza repo. Zatrzymaj grę przed instalacją.

M włącza pomiar poziomu mikrofonu. F8 włącza osobną zgodę na zapamiętanie i powtórzenie zawołania w tej sesji. Po kalibracji podejdź w zasięg słuchu potwora. Powiedz wyraźnie np. „chodź tu”, „pomóż mi” lub „tutaj jestem” i zrób przerwę. Nie używaj prywatnych informacji. Zamknięcie mikrofonu lub ponowne F8 wycofuje zgodę i usuwa zapamiętane próbki. Wyłączenie mikrofonu po utracie fokusu też wycofuje zgodę.

Rozpoznawanie przebiega lokalnie. Odrzucamy niepewne słowa i wypowiedzi spoza listy w SkinwalkerTrust.Invitation. Rozpoznawanie może się mylić. Host przechowuje do sześciu zawołań na osobę przez maksymalnie 85 s. Skinwalker losuje do trzech pasujących nagrań wyłącznie od osoby, której wygląd przyjął. Każde odtworzone nagranie usuwa z puli. Fragment zaakceptowanego dźwięku trafia do pamięci hosta, a przy przynęcie do wybranego klienta. Gra nie zapisuje próbek na dysk. To odtworzenie głosu. Nie ma generowania nowych wypowiedzi ani integracji z kanałem rozmów Vivox. Test jest przeznaczony dla zaufanych instancji lokalnych. Bez modelu lub zgody nadal dostępny jest gest.

## Sprawdzenie

W Unity wybierz Mine Your Business → Skinwalker → Sprawdź decyzje. Testy izolacji i reakcji są w SkinwalkerSetup.Verify. W trybie wsadowym SkinwalkerSetup.Play włącza scenę i sprawdza ruch. SkinwalkerSetup.Windows buduje wersję testową do Builds/Skinwalker. Uruchom ją w dwóch procesach z argumentami -skinHost i -skinClient do automatycznego testu localhost. Dopisz -skinRescue do obu procesów, by sprawdzić powrót świadka podczas chwytu. Skrypt testowy używa portu 17846, zwykła rozgrywka portu 7777. Wyniku szukaj w logach po SKINWALKER PAIR. Progi i czasy ustawiaj w SkinwalkerSettings.asset.

Opcjonalny test mowy na Windows wymaga zainstalowanego głosu systemowego Paulina. Uruchom [PrepareSpeechTest.ps1](PrepareSpeechTest.ps1) z katalogu repo. Przygotowuje sześć syntetycznych próbek testowych w Logs. Metoda SkinwalkerSetup.Local sprawdza klasyfikację i scenę. W teście dwóch procesów uruchom oba z katalogu repo i dodaj -skinSpeechTest do obu argumentów, żeby sprawdzić transmisję dwóch próbek w grze bez mikrofonu.

Dodaj -cover do SkinwalkerSetup.Play, aby sprawdzić wychylenie, wspinaczkę i zejście. Opcja -study zapisuje pięć ujęć w Logs. Pliki profile.png i details.png pokazują model w poligonie, a portrait.png na ciemnym tle z dodatkowym oświetleniem. Ujęcie face.png pokazuje twarz z przodu, a jaw.png pozwala sprawdzić rozciąganie skóry przy otwartej szczęce.

Widoczność jest przybliżona na podstawie kierunku ciała, pochylenia kamery i przeszkód. Oświetlenie szacujemy z lamp oraz promieni. Brak pełnego modelu akustycznego i wypalonego światła. Model w Resources/Gaunt.fbx pochodzi z Blendera 5.3. Skrypt Sculpt~/skinwalker.py odtwarza go razem z uproszczonymi siatkami do wyświetlania z daleka. SkinwalkerAnatomy łączy je w Unity i przypisuje materiał GauntSkin ze wspólnym shaderem Vesper. GauntImporter przy imporcie przypisuje dolną część twarzy do żuchwy w obu poziomach szczegółowości. SkinwalkerBody animuje stawy, żuchwę oraz płuco. Poligon rozróżnia górników kolorem hełmu i pasa.
