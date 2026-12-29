# Skinwalker w Test_Antek

W scenie Test_Antek włącz Play. Host wybiera F6, drugi gracz C w drugiej instancji na tym samym komputerze. H nadal uruchamia zwykły test. Do poruszania się Skinwalker wymaga NavMesh. Nie ma go w losowaniu w CaveTest ani w Main.

## Jak go sprowokować

- Zostańcie w zasięgu wzroku potwora kilka sekund. Spójrz w jego stronę, by go spłoszyć. Obserwacja daje mu wiedzę o stroju, kroki i głos zdradzają miejsce.
- Rozejdźcie się. Jeden gracz powinien odejść ponad 13 m od potwora i zniknąć z pola widzenia drugiego. Drugi niech odwróci się na kilka sekund. Potwór potrzebuje osłony przed wzrokiem, zapamiętanego wyglądu i czasu na przemianę. Jeśli ktoś widział oryginał zbyt niedawno, kopia musi poczekać.
- Gdy zobaczysz górnika, który przywołuje ręką, podejdź na wyciągnięcie ramion. Cofnij się, kiedy rośnie, albo poproś kolegę o powrót. Ocalenie jest możliwe do ostatniej kontroli chwytu przez hosta.
- W solo nie ma cudzej tożsamości. Potwór zachodzi od tyłu w bladej postaci. Obejrzenie się przed atakiem może go spłoszyć.

Wypowiedź musi pasować do sytuacji. Po „tu jestem” Skinwalker sięga tylko, jeśli ostatnio słyszał ofiarę. „Pomóż mi” wymaga niedawnego głośnego upadku przedmiotu w pobliżu. „Chodź zobacz” pasuje do miejsca kopania. Gdy ofiara już idzie w jego stronę, nie woła jej ponownie.

## Powtarzanie głosu

Opcjonalnie na Windows x64 uruchom w PowerShell plik [InstallSpeech.ps1](InstallSpeech.ps1). Pobiera Vosk 0.3.45 i model vosk-model-small-pl-0.22 do lokalnego katalogu użytkownika poza repo. Zatrzymaj grę przed instalacją.

M włącza pomiar poziomu mikrofonu. F8 włącza osobną zgodę na zapamiętanie i powtórzenie zawołania w tej sesji. Po kalibracji podejdź w zasięg słuchu potwora. Powiedz wyraźnie np. „chodź tu”, „pomóż mi” lub „tutaj jestem” i zrób przerwę. Nie używaj prywatnych informacji. Zamknięcie mikrofonu lub ponowne F8 wycofuje zgodę i usuwa dostępną próbkę. Wyłączenie mikrofonu po utracie fokusu też wycofuje zgodę.

Rozpoznawanie przebiega lokalnie. Odrzucamy niepewne słowa i wypowiedzi spoza listy w SkinwalkerTrust.Invitation. Rozpoznawanie może się mylić. Fragment zaakceptowanego dźwięku trafia do pamięci hosta, a przy przynęcie do wybranego klienta. Gra nie zapisuje próbek na dysk. To odtworzenie głosu. Nie ma generowania nowych wypowiedzi ani integracji z kanałem rozmów Vivox. Test jest przeznaczony dla zaufanych instancji lokalnych. Bez modelu lub zgody nadal dostępny jest gest.

## Sprawdzenie

W Unity wybierz Mine Your Business → Skinwalker → Sprawdź decyzje. Testy izolacji i reakcji są w SkinwalkerSetup.Verify. W trybie wsadowym SkinwalkerSetup.Play włącza scenę i sprawdza ruch. SkinwalkerSetup.Windows buduje wersję testową do Builds/Skinwalker. Uruchom ją w dwóch procesach z argumentami -skinHost i -skinClient do automatycznego testu localhost. Dopisz -skinRescue do obu procesów, by sprawdzić powrót świadka podczas chwytu. Skrypt testowy używa portu 17846, zwykła rozgrywka portu 7777. Wyniku szukaj w logach po SKINWALKER PAIR. Progi i czasy ustawiaj w SkinwalkerSettings.asset.

Opcjonalny test mowy na Windows wymaga zainstalowanego głosu systemowego Paulina. Uruchom [PrepareSpeechTest.ps1](PrepareSpeechTest.ps1) z katalogu repo. Przygotowuje sześć syntetycznych próbek testowych w Logs. Metoda SkinwalkerSetup.Local sprawdza klasyfikację i scenę. W teście dwóch procesów uruchom oba z katalogu repo i dodaj -skinSpeechTest do obu argumentów, żeby sprawdzić transmisję pierwszej próbki w grze bez mikrofonu.

Widoczność jest przybliżona na podstawie kierunku ciała i przeszkód. Oświetlenie szacujemy z lamp oraz promieni. Brak pełnego modelu akustycznego i wypalonego światła. Animacja i sylwetka są proceduralne. W poligonie gracze mają podobne stroje.
