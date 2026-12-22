# Zadania: gabuloza

Rola: wygląd i układ świata.
Folder: `Assets/_Game/World`, scena `Test_Gabuloza`.
Prefaby do sceny `Main` wstawia Kuba, ty oddajesz gotowe prefaby.

- [ ] **1. Szara kopalnia z klocków, przejście w 2 minuty**
  - Branch: `gabuloza/mine-blockout`
  - Cel: cała kopalnia z prostych brył, bez modeli i kolorów. Liczy się układ: rozwidlenia, pętle do ucieczki, miejsca na złoża.
  - Pliki: `World/Prefabs/Mine_01.prefab`, `World/Materials/`
  - Gotowe, gdy: przejście od pociągu do końca zajmuje około 2 minut, nie ma dziur ani miejsc, w których można utknąć, a w prefabie są wszystkie punkty `Mine_01` z `docs/CONTRACTS.md`.
  - Sprawdź w Unity: w `Test_Gabuloza` wstaw `Mine_01` i przejdź ją ze stoperem jako gracz Antka. Jeśli jeszcze go nie ma, użyj prostej kapsuły z ruchem w `World/Fakes`.

- [ ] **2. Lobby i peron**
  - Branch: `gabuloza/lobby`
  - Cel: małe lobby z peronem, prostym pociągiem i miejscem na oddawanie urobku.
  - Pliki: `World/Prefabs/Lobby.prefab`, `World/Prefabs/Train.prefab`
  - Gotowe, gdy: mieszczą się 4 osoby i duży kryształ, od razu widać, gdzie jest pociąg, a w prefabie są wszystkie punkty `Lobby` z `docs/CONTRACTS.md`.
  - Sprawdź w Unity: w `Test_Gabuloza` przejdź od `LobbySpawn_1` do pociągu i do `DeliveryPoint`. Nic nie blokuje drogi.

- [ ] **3. Złoża i światło**
  - Branch: `gabuloza/deposits-lighting`
  - Cel: rozstawione złoża obu rud i dużego kryształu oraz klimat: ciemno, ale czytelnie.
  - Pliki: `World/Prefabs/Mine_01.prefab`, warianty złóż w `World/Prefabs/Deposits`, `World/Lighting/`, `World/Lighting/SETTINGS.md` (kolor i gęstość mgły oraz światło otoczenia dla Kuby, bo prefab ich nie przenosi)
  - Gotowe, gdy: droższa ruda leży głębiej, rudy da się odróżnić na oko, a drogę do pociągu da się znaleźć.
  - Sprawdź w Unity: w `Test_Gabuloza` wciśnij Play i dojdź do każdego złoża. W Game kliknij Stats i zapisz FPS. Bez prefabów Antka użyj kolorowych klocków z opisanym `OreTypeId`.

- [ ] **4. Modele low poly**
  - Branch: `gabuloza/low-poly-models`
  - Cel: zamiana szarych brył na modele, bez zmiany układu kopalni. Rób po kawałku, osobny commit na każdy zestaw.
  - Pliki: `World/Models/`, `World/Materials/`, `World/Prefabs/`
  - Gotowe, gdy: modele mają właściwą skalę (gracz ma około 1,8 m), kolizje dalej działają, a pliki `.fbx` i `.png` są w Git LFS.
  - Sprawdź w Unity: przejdź całą kopalnię i lobby w Play, nie zahaczając o niewidzialne ściany. AI sprawdza `git lfs ls-files`.
