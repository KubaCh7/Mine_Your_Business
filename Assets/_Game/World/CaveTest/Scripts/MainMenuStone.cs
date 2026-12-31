using System;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Kamienny wyglad menu: skaly z ruda, ktore pekaja po kliknieciu. Obrazki i liczby z paczki "MineYourBusiness_UI", rysuje je Stone.
    /// Przycisk, ktory zmienia strone, najpierw peka (Crack), a dopiero potem dziala. SAVE, RESET, COPY CODE i zakladki dzialaja od razu, a skala peka na wierzchu.
    /// Do(Enter) z testow dziala zawsze od razu.
    public partial class MainMenu
    {
        /* Wait: tyle czeka zmiana strony po kliknieciu, reszta odlamkow spada juz na nowej stronie */ const int Frames = 20; const float Rate = 45, Wait = .1f, Regrow = .38f; const float Edge = 4;
        /// Pekajacy przycisk: gdzie, z jakiego arkusza, ktora czesc arkusza to klatka i co zrobic na koncu
        class Break { public Rect at; public string sheet, name, under; public float since; public Action then; }
        Break crack; string grown; float grownAt = -9, turn, openedAt = -9; Vector2 openedBy;
        /// Drugie klikniecie w to samo miejsce tuz po otwarciu strony: gracz kliknal dwa razy poprzednia skale, nie te nowa pod kursorem
        bool Echo(Vector2 p) { return Time.unscaledTime - openedAt < .4f && (p - openedBy).sqrMagnitude < 200; }
        /// Skala peka i za chwile zmieni strone: menu nie przyjmuje polecen
        public bool Busy { get { return crack != null && crack.then != null; } }

        /// Obrazek przycisku. say = napis pisany w grze, bo na obrazku go nie ma
        struct Look { public string art, sheet, say; public int size; }
        Look Art(Row r)
        {
            string s = r.text != null ? r.text() : r.name; switch (r.name)
            {
                case "PLAY": return Of("play"); case "HOST GAME": return Of("host"); case "JOIN GAME": return Of("join"); case "SETTINGS": return Of("settings"); case "EXIT": return Of("exit"); case "RESUME": return Of("resume"); case "MAIN MENU": return Of("mainmenu"); case "RESET THIS PAGE": return Of("reset");
                case "BACK": return s == "BACK" ? Of("back") : Of("reset_plain", s, 19); case "SAVE": return Of("save", s, 30); case "ADDRESS": case "NAME": return new Look { art = "slab", say = s, size = r.name == "NAME" ? 24 : 30 };
                case "START GAME": return Of("host_plain", s, 36); case "JOIN": return Of("join_plain", s, 27); case "INTERNET": case "LOCAL": return Of("reset_plain", s, 24); default: return Of("host_plain", s, 27);
            }
        }
        static Look Of(string art, string say = null, int size = 0) { return new Look { art = art, sheet = art + "_sheet", say = say, size = size }; }
        static string Hollow(Rect r) { return r.height > 74 ? "hollow_big" : r.width > 340 ? "hollow" : "hollow_small"; }

        // ---------- pekanie ----------
        /// Enter albo klikniecie gracza w wybrany wiersz
        void Hit()
        {
            var r = rows[pick]; if (r.Dead || r.act == null) return; bool stone = page != Page.Settings || r.foot; if (!stone || r.name == "ADDRESS" || r.soon) { Do(Cmd.Enter); return; }
            // drugie klikniecie w czasie dzwonienia albo otwierania linii nic nie robi, wiec skala tez stoi
            if (r.name != "BACK" && (Calling || Opening) || r.name == "JOIN" && Address.Text == "") { Do(Cmd.Enter); return; }
            var k = new Break { at = r.at, sheet = Art(r).sheet, name = r.name, under = Hollow(r.at), since = Time.unscaledTime }; bool stays = r.name == "SAVE" || r.name == "RESET THIS PAGE" || r.name == "COPY CODE" || r.name == "BACK" && (Calling || Opening);
            if (stays) { Do(Cmd.Enter); crack = k; Knock(); return; }
            var act = r.act; k.then = () => act(); crack = k; Knock(); Sound(press);
        }
        void Knock() { if (stoneHit == null) stoneHit = Resources.Load<AudioClip>("GameSounds/hit_ore_1"); if (stoneHit) voice.PlayOneShot(stoneHit, .35f * Options.Effects); }
        AudioClip stoneHit;
        /// Zmiana strony ustawien: zlota zakladka jest od razu, a stara skala z niej opada
        void Turn(int to)
        {
            tab = to; Show(page); Sound(tick); crack = new Break { at = TabAt(to), sheet = "tab_" + Tabs[to].ToLowerInvariant() + "_sheet", since = Time.unscaledTime }; turn = Time.unscaledTime;
        }
        /// Prawda, dopoki skala peka i menu ma czekac
        bool Cracking()
        {
            if (crack == null) return false; var k = crack; float t = Time.unscaledTime - k.since;
            // strona sie zmienia, a odlamki leca dalej na wierzchu. Show() gasi pekanie, wiec wraca ono tutaj
            if (k.then != null) { if (t < Wait) return true; var act = k.then; k.then = null; k.name = null; act(); crack = On ? k : null; openedAt = Time.unscaledTime; openedBy = Point(); return true; }
            if (t < Frames / Rate) return false; crack = null; if (k.name != null) { grown = k.name; grownAt = Time.unscaledTime; } return false;
        }
        void Shatter()
        {
            if (crack == null) return; int n = Mathf.FloorToInt((Time.unscaledTime - crack.since) * Rate); if (n >= Frames) return; var at = crack.at;
            // klatka jest wieksza od przycisku: 40 po bokach, 84 u gory, 130 na dole; arkusz ma 4 x 5 klatek i moze byc dopelniony do wielokrotnosci 4
            Vector2 unit = crack.sheet.StartsWith("tab_") ? new Vector2(272, 56) : crack.sheet.StartsWith("back") || crack.sheet.StartsWith("reset") ? new Vector2(330, 50) : new Vector2(432, crack.sheet.StartsWith("play") || crack.sheet.StartsWith("resume") ? 80 : 60);
            float kx = at.width / unit.x, ky = at.height / unit.y, w = unit.x + 80, h = unit.y + 214; var t = Stone.Get(crack.sheet);
            var uv = new Rect(n % 4 * w / t.width, 1 - (n / 4 + 1) * h / t.height, w / t.width, h / t.height); Stone.Part(crack.sheet, new Rect(at.x - 40 * kx, at.y - 84 * ky, w * kx, h * ky), uv);
        }

        // ---------- rysowanie ----------
        static Rect Grow(Rect r, float by) { return new Rect(r.x - by, r.y - by, r.width + by * 2, r.height + by * 2); }
        void Plate(Row r)
        {
            var a = Art(r); var at = r.at; if (crack != null && crack.name == r.name) { Stone.Picture(crack.under, Grow(at, Edge)); return; }
            float no = Time.unscaledTime - r.deny; if (no < .35f) at.x += Mathf.Sin(no * 60) * 7 * (1 - no / .35f); float back = Time.unscaledTime - grownAt; if (grown == r.name && back < Regrow) { float k = back / Regrow; k = 1 - (1 - k) * (1 - k); Stone.Fade = k; var m = at.center; at.size *= Mathf.Lerp(.9f, 1, k); at.center = m; }
            var full = Grow(at, Edge); if (a.sheet == null) Stone.Slab(full, a.art); else { Stone.Picture(a.art, full); float lit = r.lit * r.lit * (3 - 2 * r.lit); if (lit > 0) Stone.Picture(a.art + "_lit", full, lit * (.84f + .16f * Mathf.Cos(Time.unscaledTime * 2.618f))); }
            bool gold = r.name == "SAVE"; float pad = at.width > 340 ? 38 : 24; int size = a.size; while (a.say != null && size > 14 && Stone.Wide(a.say, size, true) > at.width - pad * 2) size--; if (a.say != null) Stone.Text(new Rect(at.x + pad, at.y, at.width, at.height), a.say, size, gold ? Stone.Ink : Stone.Cream, true, edge: !gold);
            float done = r.full != null ? Mathf.Clamp01(r.full()) : 0; if (done > 0) Stone.Meter(new Rect(at.x + pad, at.yMax - 13, at.width - pad * 2, 5), done, Stone.Amber);
            if (r.name == "NAME") Stone.Text(new Rect(at.xMax - 200, at.y, 176, at.height), "NAME", 18, Stone.Soft, anchor: TextAnchor.MiddleRight);
            if (r.soon) Stone.Text(new Rect(at.xMax - 200, at.y, 170, at.height), "SOON", 20, Stone.Amber, anchor: TextAnchor.MiddleRight);
            Stone.Fade = 1;
        }
        /// Cztery kaski: pelna ekipa. Zapalonych jest tyle, ilu gornikow
        void Crew(Rect r, int n) { for (int i = 0; i < 4; i++) Stone.Picture(i < n ? "helmet_on" : "helmet_off", new Rect(r.x + i * 54, r.y + 6, 42, 34), i < n ? 1 : .55f); }

        void Settings(float w)
        {
            Box(new Rect(0, 0, w, H), new Color(Ink.r, Ink.g, Ink.b, .88f)); float x = Left, wide = Wide;
            // ozdoby stoja obok strony, wiec w waskim oknie ich nie ma
            if (w - (x + wide) > 250)
            {
                float side = x + wide; Stone.Picture("light", new Rect(side - 80, -20, 480, 480)); Stone.Picture("boulder", new Rect(side + 10, 655, 268, 221)); var old = GUI.matrix; var top = GUI.matrix.MultiplyPoint(new Vector3(side + 160, 0)); GUIUtility.RotateAroundPivot(1.6f * Mathf.Sin(Time.unscaledTime * 1.047f), new Vector2(side + 160, 0)); Stone.Picture("lantern", new Rect(side + 50, -20, 220, 320)); GUI.matrix = old;
            }
            Stone.Text(new Rect(x, 50, wide, 60), "SETTINGS", 50, Cream, true); Stone.Picture("rail_long", new Rect(x, 118, wide, 14));
            for (int i = 0; i < Tabs.Length; i++) { var t = Grow(TabAt(i), Edge); string art = "tab_" + Tabs[i].ToLowerInvariant(); if (i == tab) Stone.Picture(art + "_gold", t); else { Stone.Picture(art, t); if (TabAt(i).Contains(mouse)) Stone.Picture(art + "_lit", t); } }
            for (int i = 0; i < rows.Count; i++) { var r = rows[i]; if (r.foot) Plate(r); else Line(r, i == pick); }
            if (!string.IsNullOrEmpty(rows[pick].help)) Stone.Text(new Rect(x + 22, 802, wide, 30), rows[pick].help, 21, Cream); Stone.Text(new Rect(x + 22, 840, wide, 30), "W/S choose     A/D change     Q/E page     Esc back", 20, Dim); Stone.Text(new Rect(x + wide - 322, 840, 300, 30), "VERSION " + Application.version, 20, Cream, anchor: TextAnchor.MiddleRight); Shatter();
        }
        /// Jeden wiersz ustawien: nazwa, a po prawej strzalki, wozek na torze albo klawisz
        void Line(Row r, bool on)
        {
            bool dead = r.Dead, key = IsKey(r); var c = dead ? new Color(Cream.r, Cream.g, Cream.b, .45f) : on ? Amber : Cream; var at = r.at; int size = at.height < 34 ? 18 : 21;
            if (on) { Box(at, new Color(1, .66f, .24f, .13f)); Stone.Picture("marker", new Rect(at.x - 9, at.center.y - 9, 18, 18)); }
            Stone.Text(new Rect(at.x + 22, at.y, at.width, at.height), r.name, size, c); if (r.value == null) return; string v = r.value();
            if (key) { float w = Mathf.Max(48, Stone.Wide(v, 19) + 30), h = Mathf.Min(32, at.height - 4); var cap = new Rect(at.xMax - w - 14, at.center.y - h / 2, w, h); Stone.Slab(cap, on ? "slab_gold" : "slab"); Stone.Text(cap, v, Mathf.Min(19, size), on ? Stone.Ink : Cream, anchor: TextAnchor.MiddleCenter, edge: !on); return; }
            if (r.bar != null) { var b = Bar(at); float q = b.width * r.bar(); Box(b, new Color(1, 1, 1, .22f)); Box(new Rect(b.x, b.y, q, b.height), dead ? new Color(.91f, .53f, .12f, .4f) : Stone.Gold); Stone.Picture("cart", new Rect(b.x + q - 20, b.y - 28, 40, 30), dead ? .45f : 1); Stone.Text(new Rect(at.xMax - 100, at.y, 78, at.height), v, size, c, anchor: TextAnchor.MiddleRight); return; }
            var box = new Rect(at.xMax - ValueW, at.y, ValueW, at.height); Stone.Text(box, v, size, c, anchor: TextAnchor.MiddleCenter); if (r.step == null || dead) return; Arrow(new Vector2(box.x + 23, box.center.y), -1, on ? Amber : Dim); Arrow(new Vector2(box.xMax - 23, box.center.y), 1, on ? Amber : Dim);
        }
        static void Arrow(Vector2 at, int way, Color c) { Stone.Text(new Rect(at.x - 20, at.y - 20, 40, 40), way < 0 ? "<" : ">", 22, c, true, TextAnchor.MiddleCenter); }
    }
}
