using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
namespace CaveTest
{
    /// Jedno miejsce na klawisze: dziala z nowym i starym systemem wejscia.
    public static class Inp
    {
        /// down = gracz lezy po upadku, test = sterowanie przejal test; w obu przypadkach klawisze i mysz nie dzialaja
        public static bool down, test; static bool Off { get { return down || test; } }
        /// Klawisze pianina: dolny rzad od Z i gorny od Q, razem dwie oktawy i jeden dzwiek
        public const int Tones = 25;
#if ENABLE_INPUT_SYSTEM
        static bool H(Key k) { return !Off && Keyboard.current != null && Keyboard.current[k].isPressed; }
        static bool D(Key k) { return !Off && Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame; }
        public static Vector2 Move { get { return new Vector2((H(Key.D) ? 1 : 0) - (H(Key.A) ? 1 : 0), (H(Key.W) ? 1 : 0) - (H(Key.S) ? 1 : 0)); } }
        public static Vector2 Look { get { return Off || Mouse.current == null ? Vector2.zero : Mouse.current.delta.ReadValue() * .09f; } }
        /// Lezacy gracz: tylko rzucanie sie i rozgladanie, reszta klawiszy nadal nie dziala
        static bool W(Key k) { return !test && Keyboard.current != null && Keyboard.current[k].isPressed; }
        public static Vector2 LieMove { get { return new Vector2((W(Key.D) ? 1 : 0) - (W(Key.A) ? 1 : 0), (W(Key.W) ? 1 : 0) - (W(Key.S) ? 1 : 0)); } }
        public static Vector2 LieLook { get { return test || Mouse.current == null || Cursor.lockState != CursorLockMode.Locked ? Vector2.zero : Mouse.current.delta.ReadValue() * .09f; } }
        public static bool LieJump { get { return W(Key.Space); } }
        public static bool Run { get { return H(Key.LeftShift); } }
        public static bool Jump { get { return H(Key.Space); } }
        public static bool Use { get { return D(Key.E); } }
        public static bool Lamp { get { return D(Key.F); } }
        public static bool Map { get { return D(Key.M); } }
        public static bool Floor { get { return D(Key.Q); } }
        public static bool New { get { return D(Key.R); } }
        public static bool Home { get { return D(Key.H); } }
        public static bool Fly { get { return D(Key.V); } }
        public static bool Dynamite { get { return D(Key.G); } }
        public static bool Esc { get { return D(Key.Escape); } }
        public static Vector2 Point { get { return Mouse.current == null ? Vector2.zero : Mouse.current.position.ReadValue(); } }
        public static bool Up { get { return D(Key.W) || D(Key.UpArrow); } }
        public static bool Down { get { return D(Key.S) || D(Key.DownArrow); } }
        public static bool Enter { get { return D(Key.Enter) || D(Key.NumpadEnter); } }
        public static bool Left { get { return D(Key.A) || D(Key.LeftArrow); } }
        public static bool Right { get { return D(Key.D) || D(Key.RightArrow); } }
        public static bool Hold { get { return !Off && Mouse.current != null && Mouse.current.leftButton.isPressed; } }
        /// Kolko myszy: 1 = w dol, -1 = w gore
        public static int Wheel { get { float y = Off || Mouse.current == null ? 0 : Mouse.current.scroll.ReadValue().y; return y > 0 ? -1 : y < 0 ? 1 : 0; } }
        public static bool Click { get { return !Off && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame; } }
        public static int Num { get { return D(Key.Digit1) || D(Key.Numpad1) ? 1 : D(Key.Digit2) || D(Key.Numpad2) ? 2 : D(Key.Digit3) || D(Key.Numpad3) ? 3 : 0; } }
        static readonly Key[] tones = { Key.Z, Key.S, Key.X, Key.D, Key.C, Key.V, Key.G, Key.B, Key.H, Key.N, Key.J, Key.M, Key.Q, Key.Digit2, Key.W, Key.Digit3, Key.E, Key.R, Key.Digit5, Key.T, Key.Digit6, Key.Y, Key.Digit7, Key.U, Key.I };
        public static bool Tone(int i) { return H(tones[i]); }
#else
        public static Vector2 Move { get { return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")); } }
        public static Vector2 Look { get { return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 2; } }
        public static Vector2 LieMove { get { return Move; } }
        public static Vector2 LieLook { get { return Cursor.lockState != CursorLockMode.Locked ? Vector2.zero : Look; } }
        public static bool LieJump { get { return Jump; } }
        public static bool Run { get { return Input.GetKey(KeyCode.LeftShift); } }
        public static bool Jump { get { return Input.GetKey(KeyCode.Space); } }
        public static bool Use { get { return Input.GetKeyDown(KeyCode.E); } }
        public static bool Lamp { get { return Input.GetKeyDown(KeyCode.F); } }
        public static bool Map { get { return Input.GetKeyDown(KeyCode.M); } }
        public static bool Floor { get { return Input.GetKeyDown(KeyCode.Q); } }
        public static bool New { get { return Input.GetKeyDown(KeyCode.R); } }
        public static bool Home { get { return Input.GetKeyDown(KeyCode.H); } }
        public static bool Fly { get { return Input.GetKeyDown(KeyCode.V); } }
        public static bool Dynamite { get { return Input.GetKeyDown(KeyCode.G); } }
        public static bool Esc { get { return Input.GetKeyDown(KeyCode.Escape); } }
        public static Vector2 Point { get { return Input.mousePosition; } }
        public static bool Up { get { return Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow); } }
        public static bool Down { get { return Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow); } }
        public static bool Enter { get { return Input.GetKeyDown(KeyCode.Return); } }
        public static bool Left { get { return Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow); } }
        public static bool Right { get { return Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow); } }
        public static bool Hold { get { return Input.GetMouseButton(0); } }
        public static int Wheel { get { float y = Input.mouseScrollDelta.y; return y > 0 ? -1 : y < 0 ? 1 : 0; } }
        public static bool Click { get { return Input.GetMouseButtonDown(0); } }
        public static int Num { get { return Input.GetKeyDown(KeyCode.Alpha1) ? 1 : Input.GetKeyDown(KeyCode.Alpha2) ? 2 : Input.GetKeyDown(KeyCode.Alpha3) ? 3 : 0; } }
        static readonly KeyCode[] tones = { KeyCode.Z, KeyCode.S, KeyCode.X, KeyCode.D, KeyCode.C, KeyCode.V, KeyCode.G, KeyCode.B, KeyCode.H, KeyCode.N, KeyCode.J, KeyCode.M, KeyCode.Q, KeyCode.Alpha2, KeyCode.W, KeyCode.Alpha3, KeyCode.E, KeyCode.R, KeyCode.Alpha5, KeyCode.T, KeyCode.Alpha6, KeyCode.Y, KeyCode.Alpha7, KeyCode.U, KeyCode.I };
        public static bool Tone(int i) { return !Off && Input.GetKey(tones[i]); }
#endif
    }
}
