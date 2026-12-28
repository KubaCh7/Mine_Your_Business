using UnityEngine;

namespace MineYourBusiness.Core
{
    // The colours of one terminal. A terminal keeps one theme on all its pages.
    // Ice is the lift computer and the default for menus, Mint is the wardrobe, Amber is the train board.
    public struct TermTheme
    {
        public Color32 Back;   // page background
        public Color32 Grid;   // the dot grid on the background
        public Color32 Deep;   // header bar, row under the pointer
        public Color32 Dark;   // selected row, thin lines, frames of things that are off
        public Color32 Mid;    // second-rank text, rules
        public Color32 Ink;    // normal text, buttons
        public Color32 Pale;   // the brightest: selected text, titles
        public Color32 Warn;   // busy, in progress, pay attention
        public Color32 Bad;    // errors, sealed things
        public Color32 Rust;   // quiet colour for decoration
        public Color Backdrop; // the window around a full page
        public Color Flash;    // the bright line a screen opens with
        public byte Scan;      // strength of the scanlines, 0-255

        public static readonly TermTheme Ice = new TermTheme
        {
            Back = Hex(0x07090B), Grid = Hex(0x1A2229), Deep = Hex(0x11161B), Dark = Hex(0x222B33), Mid = Hex(0x6C8090),
            Ink = Hex(0xC4D6E6), Pale = Hex(0xF6F8FA), Warn = Hex(0xFFA83C), Bad = Hex(0xFF5030), Rust = Hex(0x7A4A2C),
            Backdrop = new Color(.014f, .017f, .020f), Flash = new Color(.88f, .95f, 1f), Scan = 55
        };

        public static readonly TermTheme Mint = new TermTheme
        {
            Back = Hex(0x050D0A), Grid = Hex(0x15291F), Deep = Hex(0x0B1F18), Dark = Hex(0x14382B), Mid = Hex(0x3F9474),
            Ink = Hex(0x6FE0AE), Pale = Hex(0xF2EAD6), Warn = Hex(0xFFA83C), Bad = Hex(0xFF5030), Rust = Hex(0x2F7059),
            Backdrop = new Color(.010f, .018f, .014f), Flash = new Color(.85f, 1f, .92f), Scan = 60
        };

        public static readonly TermTheme Amber = new TermTheme
        {
            Back = Hex(0x0B0704), Grid = Hex(0x22160A), Deep = Hex(0x2A1708), Dark = Hex(0x4A2A0C), Mid = Hex(0x8A5520),
            Ink = Hex(0xFFA83C), Pale = Hex(0xFFE2B0), Warn = Hex(0xFFE2B0), Bad = Hex(0xFF5030), Rust = Hex(0x5A3A18),
            Backdrop = new Color(.020f, .014f, .010f), Flash = new Color(1f, .93f, .80f), Scan = 74
        };

        // 0xRRGGBB, optionally darker: k = 1 keeps the colour, 0 is black.
        public static Color32 Hex(int rgb, float k = 1f)
        {
            return new Color32((byte)((rgb >> 16 & 255) * k), (byte)((rgb >> 8 & 255) * k), (byte)((rgb & 255) * k), 255);
        }

        // The same colour, darker.
        public static Color32 Shade(Color32 c, float k)
        {
            return new Color32((byte)Mathf.RoundToInt(c.r * k), (byte)Mathf.RoundToInt(c.g * k), (byte)Mathf.RoundToInt(c.b * k), c.a);
        }
    }
}
