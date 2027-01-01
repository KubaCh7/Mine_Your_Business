# UI style: every menu is a terminal

Every menu and panel of the game looks like the computer on the lift: a small screen of big pixels, drawn in code.
The kit for it is in `Assets/_Game/Core/Terminal` (namespace `MineYourBusiness.Core`). It needs no prefab, no font file and no material.

## The look

- A page of 640 x 360 pixels, shown as large as it fits in the window, with sharp pixels.
- Dark background with a grid of dots, scanlines over everything, a faint band of light that moves down.
- A screen opens like an old tube: a bright line that widens, then grows in height.
- Header bar: name of the terminal on the left, status in the middle, one short fact on the right.
- On the left a list of rows. The chosen row has a darker bar and a 3 pixel marker.
- On the right the chosen row: a big title that types itself, a framed picture with corner marks and a small animation, a few dry lines, one big blinking button with the letter of its key.
- Footer: the keys on the left, the way out on the right.
- Short capital letters, and a joke where it fits ("AIR ......... MOSTLY AIR").

## Colours

One theme for one terminal. `TermTheme.Ice` is the lift and the default for menus.

| Field | Ice | Mint (wardrobe) | Amber (train board) | Used for |
|---|---|---|---|---|
| `Back` | `07090B` | `050D0A` | `0B0704` | page background |
| `Grid` | `1A2229` | `15291F` | `22160A` | dots of the grid |
| `Deep` | `11161B` | `0B1F18` | `2A1708` | header bar, row under the pointer |
| `Dark` | `222B33` | `14382B` | `4A2A0C` | chosen row, thin lines, things that are off |
| `Mid` | `6C8090` | `3F9474` | `8A5520` | second-rank text, rules |
| `Ink` | `C4D6E6` | `6FE0AE` | `FFA83C` | normal text, buttons |
| `Pale` | `F6F8FA` | `F2EAD6` | `FFE2B0` | chosen text, titles |
| `Warn` | `FFA83C` | `FFA83C` | `FFE2B0` | busy, in progress |
| `Bad` | `FF5030` | `FF5030` | `FF5030` | errors, sealed things |
| `Rust` | `7A4A2C` | `2F7059` | `5A3A18` | decoration |

Pictures inside a frame may use warm colours of their own (lamps, rock, skin `D9A070`), like the lift page does.

## Font

One font: 5 x 7 pixels, built into `TermCanvas`. It has capital letters, digits and punctuation (space to `Z`). Small letters are drawn as capitals. Sizes are whole numbers: 1 for text, 2 for buttons and fields, 3 for titles.

## Layout of a full page

| Part | Place (x, y, width, height) |
|---|---|
| Header | 0, 0, 640, 21 |
| List rows | x 16, width 186, height 27, first row at y 45, one row every 37 |
| Free column for a diagram | x 214 to 298 |
| Pane: title, subtitle, rule | x 340, y 34, 62, 74, width 284 |
| Picture | 340, 84, 284, 114 |
| Lines | from y 210, one every 12 (at most 4 when the page also has a message) |
| Message | 340, 264, 284, 13 |
| Big button | 340, 282, 284, 38 |
| Footer | rule at y 334, text at y 342 |

## Parts

All of these are methods of `TermPage`, called from `Draw()`. The ones ending in `At` take a place; the others use the layout above.

| Call | Draws |
|---|---|
| `Background()` | dark page with the grid |
| `Header(left, middle, right, tone)` | the bar at the top |
| `ListRow(index, name, sub, tag, tone)`, `RowAt(...)` | one row; tone `Warn` makes the tag blink, `Bad` seals the row |
| `Title(title, sub, tone)` | the big typed title, a subtitle and the rule |
| `Picture(tone)`, `PictureAt(...)` | the frame with corner marks; returns the rectangle to draw in |
| `Lines(...)`, `LinesAt(...)` | short lines that appear one after another |
| `Message(text, tone)`, `MessageAt(...)` | one line above the button; `Bad` is the red error line |
| `Button(label, action, state, fill, note)`, `ButtonAt(...)` | the big button: `Ready`, `Busy` (a bar that fills), `Off`, `Sealed` |
| `Field(field, label, live)`, `FieldAt(...)` | a text field (`TermField`) with a caret |
| `BarAt(x, y, w, h, k, tone)` | a meter |
| `Footer(hints, exit)` | the line at the bottom; the exit label can be clicked |
| `Zone(x, y, w, h, action)` | makes any rectangle of your own drawing clickable |

For your own drawing use the canvas `C` (`Box`, `Frame`, `Disc`, `Line`, `Dot`, `Text`, `Center`, `Right`, `Clip`) and the theme `T`. `Now` is the clock, `Since` the seconds since the row changed, `Blink` the shared blink.

Keys work without any code in the page: W/S or the arrows move, E or Enter presses the big button, Esc calls `Exit`, a click chooses the row or presses the button under the pointer. The pointer alone only lights a row up, so it can cross other rows on its way to the big button. A `TermField` takes digits and dots by default; set `Allowed` for other characters. While a field takes letters, only the arrows and Enter move the page.

## A page in about 30 lines

```csharp
using MineYourBusiness.Core;
using UnityEngine;

public sealed class SnackPage : TermPage
{
    private static readonly string[] Snacks = { "BREAD", "PICKLES", "MYSTERY TIN" };
    private static readonly int[] Price = { 4, 6, 1 };
    public int Bought;

    public SnackPage() : base("Snack machine", TermTheme.Mint)
    {
        Rows = Snacks.Length;
    }

    protected override void Draw()
    {
        Background();
        Header("DEBT HOLE SNACKS", "OPEN", "BOUGHT: " + Bought);
        for (int i = 0; i < Rows; i++) ListRow(i, Snacks[i], "$" + Price[i]);
        Title(Snacks[Row], "FRESH ENOUGH");
        RectInt art = Picture();
        C.Disc(art.x + art.width / 2, art.y + art.height / 2 + 4 * Mathf.Sin(Now * 3f), 30, 22, T.Ink);
        Lines("TASTES LIKE THE LAST ONE.", "", "PRICE ....... $" + Price[Row], "REFUNDS ..... NO");
        Button("BUY", () => Bought++);
        Footer("W/S ROW    E BUY    MOUSE CLICK");
    }
}
```

The owner shows it with a `TermScreen`: one call from `Update`, one from `OnGUI`.

```csharp
public sealed class SnackMachine : MonoBehaviour
{
    private TermScreen screen;

    private void Awake()
    {
        var page = new SnackPage();
        screen = new TermScreen(page);
        page.Exit = () => screen.Open = false;
        screen.Open = true;
    }

    private void Update() => screen.Tick();
    private void OnGUI() => screen.Draw();
    private void OnDestroy() => screen.Free();
}
```

While the screen is open, free the mouse and lock the player (`ILocalBody.InputLocked`), as the lift and the wardrobe do.

## A small panel that leaves the game visible

Give the page its own size and the screen a corner. Each page pixel is then a whole number of screen pixels.

```csharp
public sealed class NotePage : TermPage
{
    public NotePage() : base("Note", TermTheme.Ice, 200, 60) { }

    protected override void Draw()
    {
        Background();
        Header("QUOTA", null, "DAY 2");
        C.Text(Pad, 28, "$120 OF $400", T.Pale, 2);
        C.Frame(0, 0, W, H, T.Mid);
    }
}

// in the owner
screen = new TermScreen(new NotePage(), TextAnchor.UpperRight);
```

The distance from the window edges is in page pixels: `new TermScreen(page, TextAnchor.LowerLeft, 11, 34)` is 11 from the left and 34 from the bottom.

On a panel a row can be its own button: `RowAt(0, 6, 22, W - 12, 18, "LEAVE TO MENU", null, null, TermTone.Normal, Leave)`. Such a row is chosen by the pointer and pressed by a click or E.

## A screen in the world

A monitor on a mesh needs no `TermScreen`. Paint the page yourself and put its texture on your own material:

```csharp
page.Paint(Time.time, .1f);   // about ten times a second is enough
page.C.Send();
myMaterial.mainTexture = page.C.tex;
```

## Testing a page

A test does what a player does: it moves a simulated mouse and presses simulated keys of the Input System.

- `TermScreen.All` lists the screens that exist. Find yours by the name of its page: `TermScreen.All.First(s => s.Page.Name == "Snack machine")`.
- `screen.PointerAt("button", out Vector2 position)` gives the place of a part for the simulated mouse. Parts are `"row0"`, `"row1"`..., `"button"`, `"field"`, `"exit"`, and whatever name you gave to `Zone`.
- `screen.Live` is true once the page is fully open and takes input.
- Examples: `Core/Network/NetSmoke.cs` (the two-window test started with `-netsmoke host|client -menu`) and `Core/Editor/SmokeTestArena.cs`.

## Rules

- Text the player sees is English, in capitals, short.
- Every page works with the keyboard alone and with the mouse alone.
- Never read input from IMGUI (`GUI.Button`, `GUI.TextField`, `Event.current`). `TermScreen` reads the Input System and passes the keys to the page.
- One theme for one terminal.
- No new fonts, textures or materials for menus. If a part is missing in the kit, add it to the kit.

## Where to look

- `Core/Network/ConnectPage.cs`: the crew terminal (host, join, quit), a full page with a diagram, pictures and a text field.
- `Core/Network/PausePage.cs`: the panel in the game, a small page in a corner whose rows are their own buttons.
- `Core/Network/ConnectMenu.cs`: the owner of both.
- `Player/Fakes/ArenaPage.cs`: the start page of the test arena `Test_Antek`, its stopwatch and its microphone panel.
- `Player/Scripts/StatPage.cs`: the health and stamina boxes of the player.
- `Core/Day/ShiftPage.cs`: the shift box in the top right corner (clock, day of the quota, what the train does) and the one-line notice across the top. `Core/Day/ShiftPanel.cs` fills and shows them.
- `World/CaveTest/Scripts/LiftPage.cs`, `WardrobePage.cs`, `Board.cs`: the pages this style comes from. They still use their own copy of the canvas.

## Stone: menus and the drawings over the game

Since 0.8 the main menu, HOST, JOIN, pause, settings and everything drawn over the game (health, stamina, tool slots,
shift clock, notices, hints, microphone) are made of stone. For the drawings over the game there is a second look, the
thin one below, which the player picks in the settings: GAME, GAME HUD. Stone is the default. Screens inside the world (terminals, lift, wardrobe, map, quota board) keep the pixel look above.

- Code: `Core/UI/Stone.cs` (pictures, fonts, slab, meter, text) and `World/CaveTest/Scripts/MainMenuStone.cs` (menu).
- Pictures: `Core/UI/Resources/Stone/*.bytes`. They are PNG files with another ending, so that no import setting changes
  them. Still pictures are drawn at twice their size with 4 pixels of room on every side. `_lit` is the same stone with
  glowing ore, `_sheet` holds the cracked stone and its pieces for the breaking animation, `pieces.bytes` their paths
  (`Core/UI/StoneBreak.cs`).
- Layout: units of a window 900 high. In a window narrower than 16:10 panels get smaller.
- Colours: cream text, amber for what is chosen, gold stone for what is in use and for SAVE, red for danger.
- Fonts: Bungee for titles and buttons, Barlow for the rest. All text in English.

Buttons act at once, nothing waits for the animation. The stone breaks on top of the page that opened (0.67 s, in the
settings 0.4 s), and several can break at the same time. All pictures are read once, when the menu is made (`Stone.Ready`).

## Sketch: the thin look of the drawings over the game

With `Hud.Thin` on, health, stamina, tool slots, clock, notices, hints, tutorial, microphone and frame counter are thin drawn strokes and
letters with a dark edge, without any panel behind them (`Core/UI/Sketch.cs`). All of it is on one sheet,
`Core/UI/Resources/Stone/hud.bytes`. White is normal, orange is what is in use or a key, red is danger. Sizes of letters
are the height of a capital letter in units of a window 900 high: 13 for hints, 10 to 11 for small things.

A panel over the game is a `TermPage` with a size in `Slab` that draws itself in `Carve()`. It has to know both looks:

    internal sealed class DepthPage : TermPage
    {
        internal string Depth = "";
        internal DepthPage() : base("Depth", TermTheme.Ice, 8, 8) { }
        public override Vector2 Slab => Hud.Thin ? new(200, 40) : new(200, 50);
        protected override void Draw() { }
        public override void Carve()
        {
            if (Hud.Thin)
            {
                Sketch.Text(new Rect(0, 0, 200, 20), Depth, 13, Sketch.White);
                Sketch.Meter("line", 0, 30, 200, 11, .5f);
                return;
            }
            Stone.Slab(new Rect(0, 0, 200, 50));
            Stone.Text(new Rect(24, 0, 152, 50), Depth, 20, Stone.Cream);
        }
    }
