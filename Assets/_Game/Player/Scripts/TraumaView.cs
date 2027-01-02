using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using Zone = MineYourBusiness.Player.PlayerHealth.Zone;

namespace MineYourBusiness.Player
{
    // The miner faces us. His right arm is on the left side of the diagram.
    internal sealed class TraumaView
    {
        private static readonly string[] Names = { "", "Head", "Torso", "Left arm", "Right arm", "Left leg", "Right leg" };
        private static readonly string[] Effects = { "", "Vision", "Regeneration", "Arm strength", "Arm strength", "Stamina", "Stamina" };
        private static readonly Rect[] Parts = {
            default, new(306,79,68,74), new(295,155,90,116),
            new(389,158,43,145), new(248,158,43,145),
            new(343,275,48,141), new(289,275,48,141)
        };
        private static readonly Rect[] Tags = {
            default, new(33,88,157,49), new(490,130,157,49),
            new(490,222,157,49), new(33,209,157,49),
            new(490,337,157,49), new(33,337,157,49)
        };
        private static readonly Color Ink = new(.042f,.082f,.1f,.97f), Paper = new(.94f,.95f,.89f),
            Amber = new(1,.75f,.24f), Mint = new(.39f,.88f,.76f), Muted = new(.58f,.69f,.7f),
            Panel = new(.09f,.15f,.17f), Red = new(1,.32f,.25f);
        private Texture2D shade;
        private GUIStyle label;
        private static float Scale => Mathf.Min(1.65f, Mathf.Min(Screen.width / 760f, Screen.height / 552f));
        private static Vector2 Origin => new((Screen.width - 680 * Scale) / 2, (Screen.height - 500 * Scale) / 2);

        internal static Zone Hover()
        {
            if (Mouse.current == null) return Zone.None;
            var at = Mouse.current.position.ReadValue();
            at.y = Screen.height - at.y;
            at = (at - Origin) / Scale;
            for (int i = 1; i < Parts.Length; i++)
                if (Parts[i].Contains(at) || Tags[i].Contains(at)) return (Zone)i;
            return Zone.None;
        }

        private static void Fill(Rect area, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
        }

        private void Text(Rect area, string value, int size, Color color, bool bold = true, bool right = false)
        {
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(), wordWrap = false };
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            label.normal.textColor = color;
            GUI.color = Color.white;
            GUI.Label(area, value, label);
        }

        private void Tunnel(float amount)
        {
            if (amount <= 0) return;
            if (!shade)
            {
                const int n = 128;
                shade = new Texture2D(n,n,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[n*n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float r = new Vector2(x - 63.5f,y - 63.5f).magnitude / 64;
                        pixels[x+n*y] = new Color(1,1,1,Mathf.SmoothStep(0,1,(r-.22f)/.92f));
                    }
                shade.SetPixels32(pixels);
                shade.Apply(false,true);
            }
            float pulse = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Time.time * 7.7f)),4);
            GUI.color = new Color(.095f,.009f,.019f,amount * (.82f + .16f * pulse));
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),shade);
        }

        private static bool HasPocket(PlayerHealth miner) => miner.Injured || miner.Bandages != 0;

        // How much room the bandages take above the health, in units of the layout.
        internal static float PocketTall(PlayerHealth miner) => !HasPocket(miner) ? 0f : Hud.Thin ? 34f : 51f;

        // The bandages in the pocket, right above the health. In the thin look the cross of the health says if one is needed.
        private static void Pocket(PlayerHealth miner, float left, float below)
        {
            if (Hud.Thin)
            {
                float k = Stone.Unit;
                Stone.Begin(left, below - 34 * k, k);
                Sketch.Picture("bandage", new Rect(1, 0, 32, 32));
                Sketch.Text(new Rect(44, 0, 100, 32), miner.Bandages + "/3", 12, miner.Injured && miner.Bandages == 0 ? Sketch.Red : Sketch.White);
                Stone.End();
                return;
            }
            const float tall = 44f, gap = 7f;
            float unit = Stone.Unit;
            Stone.Begin(left, below - (tall + gap) * unit, unit);
            Stone.Slab(new Rect(0, 0, StatPage.Wide, tall));
            var cross = miner.Injured ? Stone.Red : Mint;
            Stone.Fill(new Rect(24, 19, 16, 6), cross);
            Stone.Fill(new Rect(29, 14, 6, 16), cross);
            var line = new Rect(24, 0, StatPage.Wide - 48, tall);
            Stone.Text(new Rect(49, 0, 150, tall), "BANDAGES", 19, Stone.Cream);
            Stone.Text(line, miner.Bandages + " / 3", 19, Stone.Cream, anchor: TextAnchor.MiddleRight);
            Stone.End();
        }

        // left and below: the left and the top edge of the health bar in pixels. 0: it has no place yet.
        internal void Draw(PlayerHealth miner, float left, float below)
        {
            var color = GUI.color;
            var matrix = GUI.matrix;
            Tunnel(miner.Dimming);
            if (miner.Examining)
            {
                Fill(new Rect(0,0,Screen.width,Screen.height),new Color(.01f,.025f,.03f,.42f));
                GUI.matrix = Matrix4x4.TRS(Origin,Quaternion.identity,Vector3.one * Scale);
                Sheet(miner);
            }
            else
            {
                if (below > 0f && HasPocket(miner)) Pocket(miner, left, below);
                if (miner.Wrapping)
                {
                    const float wide = 250f, tall = 50f;
                    float k = Stone.Unit;
                    Stone.Begin((Screen.width - wide * k) / 2f, Screen.height * .69f, k);
                    if (Hud.Thin)
                    {
                        Sketch.Text(new Rect(0, 0, wide, 28), Names[(int)miner.Dressing], 13, Sketch.White, TextAnchor.MiddleCenter);
                        Sketch.Meter("line_amber", 15, 34, wide - 30, 11, miner.WrapAmount);
                    }
                    else
                    {
                        Stone.Slab(new Rect(0, 0, wide, tall));
                        Stone.Text(new Rect(24, 6, wide - 48, 26), Names[(int)miner.Dressing], 19, Stone.Cream);
                        Stone.Meter(new Rect(24, 34, wide - 48, 6), miner.WrapAmount, Stone.Amber);
                    }
                    Stone.End();
                }
            }
            GUI.matrix = matrix;
            GUI.color = color;
        }

        private void Sheet(PlayerHealth miner)
        {
            var hover = Hover();
            Fill(new Rect(0,0,680,500),Ink);
            Fill(new Rect(0,0,680,4),Amber);
            Fill(new Rect(24,61,632,1),Panel);
            Fill(new Rect(24,436,632,1),Panel);
            Text(new Rect(30,12,320,43),"MINER STATUS",21,Paper);
            Text(new Rect(395,12,252,43),miner.Health + " / " + miner.MaxHealth + " HP",19,
                miner.Injured ? Red : Mint,true,true);
            Text(new Rect(32,444,220,38),"BANDAGES   " + miner.Bandages + " / 3",15,miner.Bandages == 0 ? Muted : Mint);
            Text(new Rect(442,444,205,38),"[ B ]   CLOSE",13,Muted,true,true);
            for (int i = 1; i < Parts.Length; i++)
            {
                var part = (Zone)i;
                bool hurt = miner.Wounded(part), over = hover == part;
                var area = Parts[i];
                var tag = Tags[i];
                var accent = over ? Amber : hurt ? Red : Muted;
                float mid = tag.center.y;
                float a = tag.x < 340 ? tag.xMax : area.xMax;
                float b = tag.x < 340 ? area.x : tag.x;
                Fill(new Rect(a,mid,b-a,1),hurt || over ? accent : Panel);
                Fill(tag, over ? new Color(.23f,.22f,.15f) : hurt ? new Color(.26f,.105f,.11f) : Panel);
                Fill(new Rect(tag.x,tag.y,3,tag.height),accent);
                Text(new Rect(tag.x+13,tag.y+3,141,23),Names[i],16,over ? Amber : Paper);
                Text(new Rect(tag.x+13,tag.y+25,141,19),hurt ? "Bleeding" : "No injuries",13,accent,false);
                var tone = hurt ? Color.Lerp(new Color(.65f,.095f,.1f),Red,.56f+.19f*Mathf.Sin(Time.time*6))
                    : new Color(.33f,.46f,.49f);
                if (over) tone = Color.Lerp(tone,Amber,.46f);
                DrawPart(part,area,tone);
                if (!hurt) continue;
                float x = area.center.x, y = area.center.y;
                Fill(new Rect(x-10,y-10,20,20),new Color(.36f,.04f,.04f));
                Fill(new Rect(x-7,y-2,14,4),Paper);
                Fill(new Rect(x-2,y-7,4,14),Paper);
            }
            if (miner.Wounded(hover))
            {
                Text(new Rect(240,444,230,38), miner.Bandages == 0 ? "No bandages" : "LMB   TREAT",14,Amber);
                Text(new Rect(240,12,212,43), "↓  " + Effects[(int)hover], 14, Red);
            }
        }

        private static void DrawPart(Zone part, Rect rect, Color tone)
        {
            float x = rect.x, y = rect.y, w = rect.width, h = rect.height;
            var dark = Color.Lerp(tone,Ink,.45f);
            var light = Color.Lerp(tone,Paper,.17f);
            Fill(new Rect(x+5,y,w-10,h),tone);
            Fill(new Rect(x,y+7,w,h-14),tone);
            Fill(new Rect(x+3,y+8,5,h-16),light);
            Fill(new Rect(x+w-9,y+8,7,h-16),dark);
            if (part == Zone.Head)
            {
                Fill(new Rect(x-4,y+12,w+8,8),Amber);
                Fill(new Rect(x+7,y-2,w-14,16),Amber);
                Fill(new Rect(x+24,y,20,17),Ink);
                Fill(new Rect(x+28,y+3,12,11),Paper);
                Fill(new Rect(x+10,y+28,w-20,13),Ink);
                Fill(new Rect(x+19,y+54,w-38,8),dark);
            }
            else if (part == Zone.Chest)
            {
                Fill(new Rect(x+13,y,12,90),dark);
                Fill(new Rect(x+65,y,12,90),dark);
                Fill(new Rect(x,y+88,w,16),Ink);
                Fill(new Rect(x+34,y+90,22,12),Amber);
                Fill(new Rect(x+30,y+22,30,7),light);
            }
            else
            {
                bool arm = part == Zone.RightArm || part == Zone.LeftArm;
                Fill(new Rect(x,y+h-35,w,5),Ink);
                Fill(new Rect(x+2,y+h-30,w-4,25),dark);
                Fill(new Rect(x,y+(arm ? 28 : 91),w,7),Amber);
                if (!arm) Fill(new Rect(x-1,y+h-10,w+2,10),dark);
            }
        }

        internal void Dispose()
        {
            if (shade) Object.Destroy(shade);
        }
    }
}
