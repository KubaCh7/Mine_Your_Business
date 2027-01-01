# Bank wiedzy · Mine Your Business

Po krokach startowych z [AGENTS.md](../../../../AGENTS.md) wybierz jeden temat. Ścieżki w wynikach są względem repo. Python 3.9+ i Git wystarczą. Na macOS użyj `python3`. Bez Pythona korzystaj z tabeli i `git ls-files "Assets/_Game/*MonsterHearing.cs"`.

```sh
python Assets/_Game/Player/Bank~/bank.py
python Assets/_Game/Player/Bank~/bank.py halas
python Assets/_Game/Player/Bank~/bank.py NoiseMade
python Assets/_Game/Player/Bank~/bank.py --refs PlayerHealth.cs
```

Pierwsze wywołanie pokazuje lokalny stan, zadanie gałęzi i tematy. Drugie wskazuje pliki. Trzecie znajduje deklarację, subskrypcje i wywołania, również `RaiseNoiseMade`. Czwarte szuka bezpośrednich odwołań po GUID w tekstowych scenach, prefabach i plikach `.asset` w `Assets`. Powtórz z nazwą znalezionego prefabu, by przejść o poziom wyżej. Ładowanie w kodzie i zasoby binarne mogą nie zostawić takiego śladu.

## Mapa

| Temat | Pliki w Assets/_Game | Od czego zacząć |
|---|---|---|
| ruch | PlayerMovement.cs PlayerLook.cs CameraMotion.cs PlayerControls.inputactions PlayerSettings.asset Player.prefab | Własny gracz i kamera. Ruch górnika w prototypie sprawdzaj w temacie szyb. |
| kopanie | Pickaxe.cs OreDeposit.cs OreItem.cs MiningSettings.asset | StrikeRpc weryfikuje trafienie na hoście. Potem sprawdź złoże i powstałą rudę. |
| noszenie | PlayerInteractor.cs PlayerCarry.cs OreItem.cs IInteractable.cs ICargo.cs | Od wyboru celu przez InteractRpc do podniesienia i upuszczenia. |
| krysztal | HeavyCrystal.cs PlayerCarry.cs CrystalSettings.asset HeavyCrystal.prefab | Sprawdź jedną i dwie osoby oraz rozłączenie podczas niesienia. |
| halas | EventData.cs GameEvents.cs MonsterHearing.cs PlayerVoice.cs NoiseLure.cs | Szukaj NoiseMade. Podniesienie rudy trafia też przez LocalSounds.Requested. |
| potwor | MonsterAI.cs MonsterGround.cs MonsterHearing.cs CrawlRoute.cs MonsterMotion.cs MonsterSettings.asset Monster.prefab | MonsterAI to klasa częściowa. Ruch po ziemi jest w MonsterGround. Decyzje podejmuje host. |
| skinwalker | Skinwalker.cs SkinwalkerMind.cs SkinwalkerCover.cs SkinwalkerHide.cs SkinwalkerBody.cs SkinwalkerAnatomy.cs Gaunt.fbx GauntSkin.mat SkinwalkerVoice.cs PolishCallReader.cs SkinwalkerSettings.asset Skinwalker.prefab SkinwalkerSetup.cs FakeSkinwalkerTrial.cs | [Próba w Test_Antek](Skinwalker.md). F6 host, C klient. Zgoda na echo głosu osobno przez F8. |
| pule | CaveEncounter.cs CaveEncounterSettings.cs CaveEncounterSettings.asset CaveLair.cs CaveEncounterTest.cs | W CaveTest host losuje jeden prefab na wyprawę. Wszystkie mapy mają Vespera, kolonię pająków, skrzaty i skamieniałych górników. W Main `CaveMonster` z Core wpuszcza całą tę pulę na każdej wyprawie. |
| skrzaty | BriarRing.prefab BriarSettings.asset BriarSettings.cs BriarRing.cs BriarCarver.cs BriarRig.cs BriarMotion.cs Briar.shader BriarSetup.cs | Wszystkie jaskinie. W Test_Antek wciśnij G, klient dołącza przez C. W Main stawia je `CaveMonster` (test: `-encounter briars`). |
| pajaki | SpiderColony.prefab SpiderColony.cs PitSites.cs SpiderVenom.cs Brood.fbx BroodSetup.cs BroodArt.cs BroodView.cs Brood.shader CaveEncounterSettings.asset BroodNetworkCheck.cs | Jedna kolonia to 3–4 nory. Host wybiera okolice złóż i wejścia do tuneli. Test_Antek → P uruchamia hosta z pająkami, C dołącza. Spójrz w dół na kieł lub na rannego i trzymaj X. W Main: `docs/CONTRACTS.md`, sekcja „Wszystkie potwory na każdej wyprawie”. |
| smierc | IPlayer.cs PlayerHealth.cs PlayerRegistry.cs SpectatorCamera.cs PlayerSurvival.cs | Sprawdź ServerKill, PlayerDied, zwolnienie ładunku i obserwację. |
| siec | IConnectionService.cs GameServices.cs FakeNetworkManager.cs FakeNetworkManager.prefab | FakeNetworkManager to atrapa do testów. Właściwe połączenie sprawdź w Core i tasks/kuba.md. |
| dni | IDayState.cs GameEvents.cs GameServices.cs IPlayer.cs ICargo.cs | Szukaj DayStarted i DayEnded. Docelowy pociąg należy do Kuby. Train.cs jest częścią prototypu. |
| norma | ICargo.cs IQuotaState.cs GameEvents.cs GameServices.cs | Szukaj OreDelivered, QuotaMet i RunFailed. Plan Economy i HUD jest w tasks/maks.md. |
| dzwiek | LocalSounds.cs SoundId.cs MonsterFoley.cs SoundVariation.cs | Odtwarzanie lokalne i bodziec dla potwora mają osobne ścieżki. Głos jako bodziec znajdziesz w temacie halas. |
| szyb | CaveTest.unity Game.cs Player.cs Train.cs CaveLayout.cs AutoTest.cs | Prototyp solo w World/CaveTest. Świat powstaje w kodzie. Zacznij od Game i dokumentacji Szybu 09. |
| garderoba | Wardrobe.cs WardrobePage.cs Miner.cs MinerModel.cs CharacterCustomizer.cs | Garderoba Szybu 09 używa Miner. Osobny CharacterCustomizer jest w World/Scripts. Sprawdź, który model ma zmienić zadanie. |
| testy | Test_Antek.unity SmokeTest.cs FakeNetworkManager.cs | Unity → Mine Your Business → Smoke test → Test_Antek (host). W Logs/SmokeTest/result.txt sprawdź świeży wynik END errors 0. Klienta sprawdź osobno. |

## Grzybowe skrzaty

- W `CaveTest` grupa 4–7 skrzatów może się pojawić w każdej jaskini, po odejściu od stacji na ponad 14 m. W prototypie solo nadepnij na skrzata. W `Test_Antek` możesz też trafić go kilofem lub upuścić obok niego rudę albo kryształ. Host używa punktu uderzenia i ID ostatniego niosącego z `ItemDrop`.
- Sprowokowany skrzat zapamiętuje sprawcę. Po 3–9 s próbuje zajść go od tyłu. Potrzebuje miejsca na wyprostowanie się i co najmniej 0,45 s za plecami gracza. Kiedy pierwszy zaczyna rosnąć, cała wataha przemienia się na tym samym takcie serwera. Wilki zachodzą sprawcę z różnych stron i uderzają kolejno. Podczas zamachu odskocz w bok lub wyjdź poza 2,35 m. Cios zabiera 38 HP. Po 16 s polowania wilki wracają do małych postaci.
- Przy pierwszej przemianie host losuje raz dla całej grupy, czy jeden z towarzyszy zostanie mały (20%). Kiedy wilk zbliży się do sprawcy na 3,4 m, pomocnik odciąga watahę na 3,6 s i ginie. Wilki zatrzymują się przy nim na kolejne 1,8 s. Martwy pomocnik nie uczestniczy w kolejnych przemianach i nie wraca do końca spotkania.
- `BriarRing` synchronizuje pozycje, kierunki, ziarna wyglądu, cel i czas rozpoczęcia fazy. `BriarRig` buduje obie postacie na jednym szkielecie. `BriarMotion` steruje krokami, szczęką i zamachem w rytmie czasu serwera. Dźwięki pochodzą z ustawień Vespera. Parametry zachowania są w `Monsters/Data/BriarSettings.asset`.
- Test solo uruchom w Unity przez `-batchmode -executeMethod MineYourBusiness.Monsters.EditorTools.BriarSetup.Check -briarQuick` bez `-quit`. Opcjonalne `-briarPreview` zapisuje dwa zdjęcia w Logs. Test sieciowy korzysta z kompilacji BroodSetup.BuildCheck opisanej niżej. Uruchom hosta z `-briarCoop -broodHost` i klienta z `-briarCoop`, każdy z osobnym logiem. Test symuluje zdarzenie upadku przedmiotu na hoście i wymusza brak pomocnika. Dodaj obu procesom flagę `-briarHelper`, żeby wymusić wariant z poświęceniem. Sprawdź `BRIAR COOP` i `pass=True` po obu stronach.

## Pajęcze nory

- Modele w [Brood.blend](../../Monsters/Sculpt~/Brood.blend) tworzy [brood.py](../../Monsters/Sculpt~/brood.py) w Blenderze. Skrypt nadpisuje oba pliki modelu, więc przed ponownym uruchomieniem zachowaj ręczne poprawki. Do Unity trafia `Brood.fbx` ze wspólnym początkiem układu dla wszystkich siatek. `Weaver0–5` to fazy kroku, `WeaverFar` jest uproszczony, a `WidowHollow` to nora. Rój wybiega po ziemi, przewraca gracza i ciągnie go nogami do nory. Za tory pająków odpowiada `BroodView.Hunt`.
- Wykrycie gracza w promieniu 2,85 m uruchamia pościg. Gracz nadal steruje postacią. Po 0,28 s rój biegnie 5,3 m/s, więc sprint pozwala uciec. Po przekroczeniu 6,5 m od nory, po 2,4 s od wykrycia lub po utracie drogi do gracza pająki wracają bez ukąszeń. Nora zostaje na miejscu.
- Host w `SpiderColony.Pursue` sprawdza aktualne położenie stóp i rozsyła pozycję czoła roju. `Pit.Alert` oznacza początek pościgu, `Retreat` powrót, a `Began` rzeczywisty chwyt w promieniu 0,36 m. Dopiero wtedy gracz traci sterowanie na czas ataku. Solo od chwytu do zanurzenia mija 2,55 s. Przy żywym towarzyszu `PitTiming` dodaje 1,65 s do ciągnięcia po ziemi. `PitMotion` w `SpiderColony.cs` oblicza pozycję butów, obrót ciała i ruch kamery według czasu serwera. `FirstPersonRig.FightSwarm` animuje kończyny ofiary, `Pickaxe.LateUpdate` i `MinerStride.Struggle` pokazują upadek innym graczom.

- Ratunek w kooperacji jest możliwy od upadku na plecy do początku zanurzenia (ok. 2,78 s). Podejdź do 2,3 m, patrz na tułów i trzymaj X przez 0,55 s. Puszczenie klawisza, utrata celu lub odejście przerywają próbę. Host sprawdza widoczność, bieżący chwyt i pozycję tułowia w `SpiderVenom.cs`. Rój wraca do tej samej nory. Gracz wstaje bez nowych kłów, a obaj mają 3 s ochrony przed ponownym pościgiem. Starsze rany zostają. Test współpracy sprawdza też przerwanie, udany ratunek i spóźnioną próbę.
- Cała kolonia zajmuje jedno miejsce w losowaniu. W `CaveEncounterSettings.asset` zmienisz liczbę nor, zasięg wykrycia, prędkość, dystans pościgu, promień chwytu i czasy. `PitSites` najpierw sprawdza czynne `OreDeposit`. Na tej gałęzi w samym `CaveTest` są przejścia, złoża sprawdzaj w `Test_Antek`.
- Po wyrzuceniu zostają 2–5 kłów. Co 4 s każdy zadaje 1 pkt obrażeń. Samemu spójrz w dół na przedramię, wyceluj w kieł i przytrzymaj X przez 2,25 s. Pomocnik celuje w ranę z odległości do 2,2 m i trzyma T przez 0,8 s. Oderwanie celownika przerywa próbę.
- Test Unity `MineYourBusiness.Player.EditorTools.CaveEncounterTest.Run` wymaga grafiki i opcji `-batchmode` bez `-quit`. Opcja `-broodQuick` sprawdza tylko kolonię na jednej mapie. Test sieciowy buduje `MineYourBusiness.Monsters.EditorTools.BroodSetup.BuildCheck`. Uruchom dwie instancje `Logs/BroodCheck/Check.exe`, pierwszą z `-broodHost`, drugą bez tej flagi. Każdej podaj inny `-logFile`. Szukaj `BROOD COOP PASS` w obu logach. Uruchomione z katalogu projektu z flagą `-broodPreview` obie instancje zapisują w `Logs` klatki z kamer ofiary (`rush-victim`) i świadka (`rush-witness`).

## Jak przekazać pracę

- [Zadania](../../../../tasks) opisują plan i potwierdzenia. Istnienie pliku nie oznacza ukończenia zadania. [Kontrakty](../../../../docs/CONTRACTS.md) opisują współpracę modułów, w razie różnic rozstrzyga [kod](../../Core/Contracts). [Szyb 09](../../World/CaveTest/Dokumentacja~/README.md) ma osobne testy.
- Wyszukiwanie symboli jest tekstowe. Dostajesz jeden wiersz na plik. Zapis `:22 +28` oznacza linie 22 i 28. Po sześciu dodatkowych numerach bank pokazuje łączną liczbę trafień. Domyślnie dostaniesz do 12 plików. Zmień limit przez `--limit 20`. Nazwy tematów przyjmują polskie znaki.
- Na koniec zostaw w rozmowie krótki wpis do przekazania dalej — **cel · gałąź i commit · decyzja i powód · test i wynik · co zostało**. Kolejny agent sprawdzi stan lokalny pierwszą komendą. Nie wklejaj pełnych logów ani sekretów.
- Bank odczytuje bieżące pliki, w tym nowe nieignorowane. Nie pobiera zmian z sieci. Po zmianie nazw zaktualizuj tabelę i uruchom `python Assets/_Game/Player/Bank~/bank.py --check`. Używaj dokładnych nazw z rozszerzeniem, przy duplikatach ścieżki względem `Assets/_Game`. Folder z końcowym `~` pozostaje poza importem Unity.
