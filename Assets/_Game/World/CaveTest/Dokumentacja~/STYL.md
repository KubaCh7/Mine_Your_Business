# Styl graficzny: malowane low poly

Proste, kanciaste bryły zostają. Klimat robi powierzchnia, światło i powietrze, nie liczba trójkątów.

## Skąd to się wzięło
| Gra / źródło | Co działa | Jak to mamy u siebie |
|---|---|---|
| [Deep Rock Galactic](https://www.unrealengine.com/en-US/developer-interviews/guns-gold-and-glory-in-the-caverns-of-deep-rock-galactic) | ostry kontrast światła i ciemności, celowo proste bryły zamiast szczegółów | ciemno poza lampami, bryły bez zmian |
| [Valheim](https://screenrant.com/valheim-good-graphics-lighting-low-resolution-textures/) | kompozycja i światło ważniejsze niż tekstury i liczba trójkątów | jedna mała tekstura na całą grę, reszta to światło |
| [Lethal Company](https://80.lv/articles/how-to-achieve-lethal-company-s-graphics-with-unity-hdrp) | posteryzacja i światło w powietrzu | światło układa się miękkimi stopniami na ziarnie (delikatnie, bez pikseli) |
| [Poradnik low poly](https://gamedeveloper.com/design/how-to-make-low-poly-look-good) | matowe skały, mgła w głębi, ciepłe światła i chłodne cienie, spokojne nasycenie | patrz niżej |

## Zasady
1. **Sucha rzecz nie błyszczy.** Połysk mają tylko metal, woda i mokra skała.
2. **Żadnej gładkiej plamy koloru.** Każda powierzchnia ma plamy farby, ziarno i rysy z `Grain.cs`, ale słabsze niż różnice między ściankami.
3. **Ciepłe lampy, chłodne cienie.** Mocne światło blednie, zamiast robić wszystko pomarańczowe.
4. **Głębia.** To, co dalej, jest trochę jaśniejsze i w kolorze cieni.
5. **Świeci tylko to, co ważne:** lampy, kryształy, grzyby, ekrany.

## Gdzie co ustawić
- `Resources/CaveTest/CaveGrain.hlsl`: siła plam (`CaveStone`), starte krawędzie (`CaveChip`), stopnie światła (`CaveChalk`), blednięcie (`CaveFilm`).
- `CaveCommon.hlsl`: `CaveShadeOn` (gloss, tooth, chalk) i mgła `CaveAir`.
- `Game.Post`: kolory całego obrazu. `Gfx.Occlusion`: cień w kątach.
- Nowy materiał: użyj shaderów `CaveTest/Prop` albo `CaveTest/Rock`. Zwykły URP/Lit wygląda obok nich jak plastik.
