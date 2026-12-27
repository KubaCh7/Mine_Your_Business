using System;
using System.Collections.Generic;
using MineYourBusiness.World;
using UnityEngine;

namespace CaveTest
{
    /// Uklad i logika garderoby, rysowane w pikselach 640 x 360: po lewej czesci stroju, w srodku okno na model 3D, po prawej wybor i kolory.
    /// Kazda rzecz, w ktora mozna kliknac, zglasza swoj prostokat (Zone), wiec mysz i obrazek zawsze sie zgadzaja.
    public class WardrobePage
    {
        public const int W = 640, H = 360, PX = 192, PY = 30, PW = 244, PH = 292; const int RX = 448, RW = 176, Rows = 11;
        public readonly Canvas c; public int row; public Vector2 mouse = -Vector2.one; public Action done; public Action<bool> changed;
        readonly Miner m; struct Spot { public RectInt r; public Action act; } readonly List<Spot> spots = new List<Spot>(); int scroll; float since = 9; int preset = -1;

        static readonly string[] Label = { "OUTFITS", "BODY", "EYES", "MOUTH", "HAIR", "BEARD", "HAT", "GLASSES", "TOP", "VEST", "PANTS", "SHOES", "GLOVES", "BACK", "BELT", "NECK" };
        static readonly string[] Outfits = { "SUNDAY SHIFT", "THE FOREMAN", "DEMOLITION", "THE BOSS" };
        static readonly int[] Skins = { 0xF6D3B8, 0xEAB28C, 0xE2A27C, 0xC98D64, 0xA8704A, 0x8A5A3C, 0x633D28, 0x422A1E, 0x8FBF6A, 0x7FA8D8, 0xB48AD0, 0x9AA39C };
        static readonly int[] Hairs = { 0x1F1A18, 0x4A2F1E, 0x6B4A2F, 0xB5562A, 0xD9A441, 0xE8D9A8, 0x9A9A96, 0xF2F0EA, 0x3FAE5A, 0x3C7DD9, 0xD94F9A, 0xC23A32 };
        static readonly int[] Dyes = { 0xF2B01E, 0xE06A28, 0xC23A32, 0xD94F9A, 0x7A4FB0, 0x3C6DB8, 0x3FA39A, 0x4F8A3C, 0x7A5A3A, 0xE8E2D0, 0x7C8084, 0x26282C };
        static readonly float[] Builds = { -1, -.5f, 0, .5f, 1 };

        static Color32 C(int h, float k = 1) { return new Color32((byte)((h >> 16 & 255) * k), (byte)((h >> 8 & 255) * k), (byte)((h & 255) * k), 255); }
        public static readonly Color32 Back = C(0x050D0A); static readonly Color32 Mint = C(0x6FE0AE), Mid = C(0x3F9474), Dark = C(0x14382B), Deep = C(0x0B1F18), Pale = C(0xF2EAD6), Amber = C(0xFFA83C);

        public WardrobePage(Canvas canvas, Miner miner) { c = canvas; m = miner; }

        string Slot { get { return row < 2 ? null : CharacterCustomizer.Slots[row - 2]; } }
        /// Bez oczu, ust i spodni nikt nie wychodzi z kwatery
        static bool Needed(string slot) { return slot == "Eyes" || slot == "Mouth" || slot == "Bottom"; }
        List<string> Options(string slot) { var l = m.look.GetVariants(slot); if (!Needed(slot)) l.Insert(0, CharacterCustomizer.None); return l; }
        /// "Hat_MinerHelmet" -> "MINER HELMET"
        public static string Nice(string part)
        {
            if (part == CharacterCustomizer.None) return "NONE"; string n = part.Substring(part.IndexOf('_') + 1), s = ""; for (int i = 0; i < n.Length; i++) { if (i > 0 && char.IsUpper(n[i]) && char.IsLower(n[i - 1])) s += " "; s += n[i]; } return s.ToUpperInvariant();
        }

        // ---------- sterowanie ----------
        public void Row(int step) { Pick((row + step + Label.Length) % Label.Length); }
        void Pick(int i) { if (i == row) return; row = i; scroll = 0; since = 0; }
        /// Nastepna rzecz w wybranej kategorii: A/D albo strzalki
        public void Step(int d)
        {
            if (row == 0) { Outfit(preset < 0 ? (d > 0 ? 0 : Outfits.Length - 1) : (preset + d + Outfits.Length) % Outfits.Length); return; }
            if (row == 1) { int b = 2; for (int i = 0; i < Builds.Length; i++) if (Mathf.Abs(Builds[i] - m.Build) < Mathf.Abs(Builds[b] - m.Build)) b = i; Do(() => m.look.SetBuild(Builds[Mathf.Clamp(b + d, 0, Builds.Length - 1)])); return; }
            var o = Options(Slot); Wear(o[(o.IndexOf(m.Worn(Slot)) + d + o.Count) % o.Count]);
        }
        void Do(Action a, bool big = false) { preset = -1; a(); if (changed != null) changed(big); }
        void Wear(string part) { string s = Slot; Do(() => m.look.SetPart(s, part)); }
        void Outfit(int i) { Do(() => m.Apply(CharacterCustomizer.Presets[i] + "||" + (m.BigHead ? "1" : "0")), true); preset = i; }
        public void Shuffle()
        {
            Do(() =>
            {
                m.ClearTints(); m.look.SetHairColor(C(Hairs[UnityEngine.Random.Range(0, Hairs.Length)])); m.look.SetSkinColor(C(Skins[UnityEngine.Random.Range(0, 8)])); m.look.SetBuild(Builds[UnityEngine.Random.Range(0, Builds.Length)]);
                foreach (var s in CharacterCustomizer.Slots)
                {
                    var o = Options(s); string part = o[UnityEngine.Random.Range(0, o.Count)]; if (s == "Top" && part == CharacterCustomizer.None) part = "Top_TShirt"; m.look.SetPart(s, part); if (m.CanTint(part) && UnityEngine.Random.value < .6f) m.SetPartColor(part, C(Dyes[UnityEngine.Random.Range(0, Dyes.Length)]));
                }
            }, true);
        }
        public void Click() { for (int i = spots.Count - 1; i >= 0; i--) if (Over(spots[i].r)) { spots[i].act(); return; } }
        /// Kolko myszy przewija liste po prawej
        public void Wheel(int d) { if (Slot != null && mouse.x >= RX) scroll = Mathf.Clamp(scroll + d, 0, Mathf.Max(0, Options(Slot).Count - Rows)); }
        bool Over(RectInt r) { return mouse.x >= r.x && mouse.x < r.xMax && mouse.y >= r.y && mouse.y < r.yMax; }
        bool Zone(int x, int y, int w, int h, Action a) { var r = new RectInt(x, y, w, h); spots.Add(new Spot { r = r, act = a }); return Over(r); }

        // ---------- rysunek ----------
        public void Paint(float t, float dt)
        {
            spots.Clear(); since += dt; bool blink = Mathf.Repeat(t, 1) < .6f; c.Clear(Back); for (int y = 8; y < H; y += 16) for (int x = 8; x < W; x += 16) c.Dot(x, y, C(0x15291F));
            c.Box(0, 0, W, 21, Deep); c.Box(0, 21, W, 1, Mid); c.Text(16, 7, "SHAFT 09 WARDROBE", Mint); c.Mid(7, "CREW FILE", Pale); string id = "MINER #" + (Hash(m.Code) % 10000).ToString("0000"); c.Text(W - 16 - Canvas.Wide(id), 7, id, Mint);
            for (int i = 0; i < Label.Length; i++)
            {
                int y = 30 + i * 18, k = i; bool s = i == row, h = Zone(16, y, 164, 17, () => Pick(k)); if (s) { c.Box(16, y, 164, 17, Dark); c.Box(16, y, 3, 17, Mint); } else if (h) c.Box(16, y, 164, 17, Deep);
                c.Text(25, y + 5, Label[i], s ? Pale : h ? Mint : Mid); if (i < 2) continue; string v = Nice(m.Worn(CharacterCustomizer.Slots[i - 2])); if (v == "NONE") v = "-"; if (v.Length > 15) v = v.Substring(0, 15); c.Text(174 - Canvas.Wide(v), y + 5, v, s ? Mint : C(0x2F7059));
            }
            Window(t, blink); if (row == 0) Presets(); else if (row == 1) Body(); else Parts();
            if (Zone(RX, 288, RW, 15, Shuffle)) c.Box(RX, 288, RW, 15, Dark); c.Frame(RX, 288, RW, 15, Mid); Center(RX + RW / 2, 292, "R - RANDOM LOOK", Mint);
            bool go = Zone(RX, 307, RW, 15, () => done()); c.Box(RX, 307, RW, 15, go || blink ? Mint : C(0x6FE0AE, .78f)); Center(RX + RW / 2, 311, "E - SAVE AND EXIT", Back);
            c.Box(16, 334, W - 32, 1, Dark); c.Text(16, 342, "W/S PART    A/D CHANGE    MOUSE CLICK, DRAG TO TURN", Mid); const string esc = "ESC SAVE AND EXIT"; c.Text(W - 16 - Canvas.Wide(esc), 342, esc, Mid);
        }
        /// Przezroczyste okno: pod nim jest model 3D
        void Window(float t, bool blink)
        {
            c.Box(PX, PY, PW, PH, new Color32(0, 0, 0, 0)); c.Frame(PX - 1, PY - 1, PW + 2, PH + 2, Mid); Corner(PX - 3, PY - 3, PW + 6, PH + 6, Mint); if (blink) c.Disc(PX + 12, PY + 11.5f, 3, 3, C(0xFF4030)); c.Text(PX + 20, PY + 8, "LIVE", Pale);
            // pasek bezpieczenstwa: kask, kamizelka, porzadne buty, rekawice
            int safe = (m.Worn("Hat") == "Hat_MinerHelmet" ? 1 : 0) + (m.Worn("Vest") == CharacterCustomizer.None ? 0 : 1) + (m.Worn("Shoes") == "Shoes_WorkBoots" || m.Worn("Shoes") == "Shoes_Wellies" ? 1 : 0) + (m.Worn("Gloves") == CharacterCustomizer.None ? 0 : 1);
            c.Text(PX + 8, PY + PH - 14, "SAFETY", Mint); for (int i = 0; i < 4; i++) if (i < safe) c.Box(PX + 50 + i * 10, PY + PH - 14, 7, 7, safe < 2 ? Amber : Mint); else c.Frame(PX + 50 + i * 10, PY + PH - 14, 7, 7, Mid);
            string sm = "SMELL " + (m.Worn("Shoes") == "Shoes_SocksSandals" ? "STRONG" : "YES"); c.Text(PX + PW - 8 - Canvas.Wide(sm), PY + PH - 14, sm, Mint);
        }
        void Title(string s) { int n = Mathf.Min(s.Length, (int)(since * 40)); c.Text(RX, 32, s.Substring(0, n), Pale, 2); c.Box(RX, 50, RW, 1, Mid); }
        void Option(int y, string name, bool on, Action a) { bool h = Zone(RX, y, RW, 14, a); if (on) { c.Box(RX, y, RW, 14, Dark); c.Frame(RX, y, RW, 14, Mint); } else if (h) c.Box(RX, y, RW, 14, Deep); c.Text(RX + 8, y + 4, (on ? "> " : "  ") + name, on ? Pale : h ? Mint : Mid); }
        void Presets()
        {
            Title("OUTFITS"); for (int i = 0; i < Outfits.Length; i++) { int k = i; Option(58 + i * 17, Outfits[i], preset == i, () => Outfit(k)); } string[] l = { "READY SETS FROM THE LOCKER.", "PICK ONE, THEN SWAP PARTS", "ON THE LEFT." }; for (int i = 0; i < l.Length; i++) c.Text(RX, 138 + i * 11, l[i], Mid);
        }
        void Body()
        {
            Title("BODY"); c.Text(RX, 58, "BUILD", Mint); for (int i = 0; i < Builds.Length; i++) { float b = Builds[i]; int x = RX + i * 36; bool on = Mathf.Abs(m.Build - b) < .1f, h = Zone(x, 70, 32, 34, () => Do(() => m.look.SetBuild(b))); if (on || h) c.Box(x, 70, 32, 34, on ? Dark : Deep); c.Frame(x, 70, 32, 34, on ? Mint : C(0x2F7059)); var ink = on ? Pale : Mid; c.Disc(x + 16, 79, 3.5f, 3.5f, ink); int w = 7 + i * 3; c.Box(x + 16 - w / 2, 84, w, 10, ink); c.Box(x + 13, 94, 2, 6, ink); c.Box(x + 17, 94, 2, 6, ink); }
            Swatches(114, "SKIN", Skins, m.SkinColor, k => m.look.SetSkinColor(k)); Swatches(174, "HAIR", Hairs, m.HairColor, k => m.look.SetHairColor(k)); Option(238, "BIG HEAD: " + (m.BigHead ? "ON" : "OFF"), m.BigHead, () => Do(() => m.SetBigHead(!m.BigHead)));
        }
        void Parts()
        {
            Title(Label[row]); var o = Options(Slot); string on = m.Worn(Slot); int at = o.IndexOf(on); if (since < .12f) scroll = Mathf.Clamp(at - Rows / 2, 0, Mathf.Max(0, o.Count - Rows));
            for (int i = 0; i < Rows && i + scroll < o.Count; i++) { string part = o[i + scroll]; Option(56 + i * 15, Nice(part), part == on, () => Wear(part)); }
            // czesci z wlasnym kolorem maja farby, wlosy i zarost biora kolor wlosow
            if (Slot == "Hair" || Slot == "Beard") Swatches(228, "HAIR COLOR", Hairs, m.HairColor, k => m.look.SetHairColor(k)); else if (m.CanTint(on)) Swatches(228, "COLOR", Dyes, m.PartColor(on), k => m.SetPartColor(on, k)); else c.Text(RX, 236, "ONE COLOR ONLY", C(0x2F7059));
        }
        void Swatches(int y, string name, int[] set, Color now, Action<Color> use)
        {
            c.Text(RX, y, name, Mint); var n = (Color32)now; for (int i = 0; i < set.Length; i++) { int x = RX + i % 6 * 30, yy = y + 11 + i / 6 * 20; var k = C(set[i]); bool on = Mathf.Abs(k.r - n.r) + Mathf.Abs(k.g - n.g) + Mathf.Abs(k.b - n.b) < 6, h = Zone(x, yy, 26, 16, () => Do(() => use(k))); c.Box(x + 2, yy + 2, 22, 12, k); c.Frame(x, yy, 26, 16, on ? Pale : h ? Mint : Dark); if (on) c.Frame(x + 1, yy + 1, 24, 14, Pale); }
        }
        void Center(int x, int y, string s, Color32 k) { c.Text(x - Canvas.Wide(s) / 2, y, s, k); }
        void Corner(int x, int y, int w, int h, Color32 k) { for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) { c.Box(a == 0 ? x : x + w - 9, b == 0 ? y : y + h - 2, 9, 2, k); c.Box(a == 0 ? x : x + w - 2, b == 0 ? y : y + h - 9, 2, 9, k); } }
        static int Hash(string s) { int h = 17; foreach (char q in s) h = unchecked(h * 31 + q); return h & 0x7fffffff; }
    }
}
