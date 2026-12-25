# Modele: jak tego użyć w Unity

Wszystko jest w metrach, postać ma 1,8 m. Przód modelu to +Z, góra to +Y. Kolory są w materiałach, nie ma tekstur.

## Postać: `Characters/MinerCharacter.fbx`

1. Skopiuj foldery do projektu, kliknij w okno Unity i poczekaj na import.
2. Zaznacz `MinerCharacter` > Inspector > Rig > Animation Type: **Generic** > Apply. Humanoid też powinien dać się ustawić, bo szkielet stoi w T-pose.
3. Zakładka Animation: zaznacz **Loop Time** przy Idle, Walk, Run, Mine, Carry i Cheer. Drink i Death grają raz.
4. Przeciągnij postać do swojej sceny `Test_`, dodaj na nią `CharacterCustomizer` i wciśnij Play. W jednym pliku są wszystkie ubrania naraz, więc przed Play widać je jedno na drugim. To normalne.

Wygląd z podglądu 3D (przycisk „Kopiuj kod") wczytuje `ApplyCode("...")`. Ten sam tekst nadaje się do wysłania innym graczom. Kod nie zapisuje kolorów pojedynczych ubrań ani wielkiej głowy.

Blend shapes: `Fat`, `Thin`, `BigHead`. Działają na ciało i wszystkie ubrania.

## Narzędzia i rzeczy do ręki

Punkt zaczepienia jest w miejscu chwytu. Zrób obiekt dzieckiem kości `Item.R` (albo `Item.L`), pozycja i rotacja 0. Lampa wymaga rotacji X = -90.

## Rudy

`Ore_1` i `Deposit_1` to OreTypeId 1, `Ore_2` i `Deposit_2` to 2, `HeavyCrystal` to 3. `Deposit_Empty` to złoże po wykopaniu.

## Ruletka

Trzy osobne części: `RouletteTable`, `RouletteWheel` (kręć wokół Y) i `RouletteBall`. Kolejność pól, od 0:

`0,32,15,19,4,21,2,25,17,34,6,27,13,36,11,30,8,23,10,5,24,16,33,1,20,14,31,9,22,18,29,7,28,12,35,3,26`

Pole o indeksie `i` leży na kole w miejscu `Quaternion.Euler(0, -i * 360f / 37f, 0) * Vector3.forward * 0.236f`, wysokość 0,0145. Wynik losuje host, animacja tylko do niego dojeżdża.

## Automat

`SlotMachine_Reel_1..3` i `SlotMachine_Lever` kręcą się wokół X. Bęben ma 8 pól co 45 stopni: 7, piwo, szmaragd, moneta, 7, kilof, piwo, moneta.
