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
| skinwalker | Skinwalker.cs SkinwalkerMind.cs SkinwalkerCover.cs SkinwalkerHide.cs SkinwalkerSight.cs SkinwalkerBody.cs SkinwalkerAnatomy.cs Gaunt.fbx GauntSkin.mat SkinwalkerVoice.cs PolishCallReader.cs SkinwalkerSettings.asset Skinwalker.prefab SkinwalkerSetup.cs FakeSkinwalkerTrial.cs | [Próba w Test_Antek](Skinwalker.md). F6 host, C klient. Zgoda na echo głosu osobno przez F8. |
| pule | CaveEncounter.cs CaveEncounterSettings.cs CaveEncounterSettings.asset CaveLair.cs CaveEncounterTest.cs | W CaveTest host losuje jeden prefab z puli danego typu mapy przy wejściu. Każda pula zawiera obecnie Vespera. Main wymaga integracji przez Kubę. |
| smierc | IPlayer.cs PlayerHealth.cs PlayerRegistry.cs SpectatorCamera.cs PlayerSurvival.cs | Sprawdź ServerKill, PlayerDied, zwolnienie ładunku i obserwację. |
| siec | IConnectionService.cs GameServices.cs FakeNetworkManager.cs FakeNetworkManager.prefab | FakeNetworkManager to atrapa do testów. Właściwe połączenie sprawdź w Core i tasks/kuba.md. |
| dni | IDayState.cs GameEvents.cs GameServices.cs IPlayer.cs ICargo.cs | Szukaj DayStarted i DayEnded. Docelowy pociąg należy do Kuby. Train.cs jest częścią prototypu. |
| norma | ICargo.cs IQuotaState.cs GameEvents.cs GameServices.cs | Szukaj OreDelivered, QuotaMet i RunFailed. Plan Economy i HUD jest w tasks/maks.md. |
| dzwiek | LocalSounds.cs SoundId.cs MonsterFoley.cs SoundVariation.cs | Odtwarzanie lokalne i bodziec dla potwora mają osobne ścieżki. Głos jako bodziec znajdziesz w temacie halas. |
| szyb | CaveTest.unity Game.cs Player.cs Train.cs CaveLayout.cs AutoTest.cs | Prototyp solo w World/CaveTest. Świat powstaje w kodzie. Zacznij od Game i dokumentacji Szybu 09. |
| garderoba | Wardrobe.cs WardrobePage.cs Miner.cs MinerModel.cs CharacterCustomizer.cs | Garderoba Szybu 09 używa Miner. Osobny CharacterCustomizer jest w World/Scripts. Sprawdź, który model ma zmienić zadanie. |
| testy | Test_Antek.unity SmokeTest.cs FakeNetworkManager.cs | Unity → Mine Your Business → Smoke test → Test_Antek (host). W Logs/SmokeTest/result.txt sprawdź świeży wynik END errors 0. Klienta sprawdź osobno. |

## Jak przekazać pracę

- [Zadania](../../../../tasks) opisują plan i potwierdzenia. Istnienie pliku nie oznacza ukończenia zadania. [Kontrakty](../../../../docs/CONTRACTS.md) opisują współpracę modułów, w razie różnic rozstrzyga [kod](../../Core/Contracts). [Szyb 09](../../World/CaveTest/Dokumentacja~/README.md) ma osobne testy.
- Wyszukiwanie symboli jest tekstowe. Dostajesz jeden wiersz na plik. Zapis `:22 +28` oznacza linie 22 i 28. Po sześciu dodatkowych numerach bank pokazuje łączną liczbę trafień. Domyślnie dostaniesz do 12 plików. Zmień limit przez `--limit 20`. Nazwy tematów przyjmują polskie znaki.
- Na koniec zostaw w rozmowie krótki wpis do przekazania dalej — **cel · gałąź i commit · decyzja i powód · test i wynik · co zostało**. Kolejny agent sprawdzi stan lokalny pierwszą komendą. Nie wklejaj pełnych logów ani sekretów.
- Bank odczytuje bieżące pliki, w tym nowe nieignorowane. Nie pobiera zmian z sieci. Po zmianie nazw zaktualizuj tabelę i uruchom `python Assets/_Game/Player/Bank~/bank.py --check`. Używaj dokładnych nazw z rozszerzeniem, przy duplikatach ścieżki względem `Assets/_Game`. Folder z końcowym `~` pozostaje poza importem Unity.
