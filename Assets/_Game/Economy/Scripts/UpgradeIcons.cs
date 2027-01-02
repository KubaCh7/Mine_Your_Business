using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // The pictures on the upgrade cards: 16 x 16 dots in colour, drawn twice as large. In the order of Upgrade.
    internal static class UpgradeIcons
    {
        internal const int Side = Size * Zoom;
        private const int Size = 16, Zoom = 2;

        // What the letters below stand for. Capitals are the shadow of the small letter.
        private static Color32 Ink(char dot) => TermTheme.Hex(dot switch
        {
            'w' => 0xF6F8FA, 's' => 0xA9B8C4, 'S' => 0x5F7080, 'y' => 0xFFD23C, 'o' => 0xE07A1E, 'r' => 0xF0403A, 'R' => 0x9C2030,
            'b' => 0xA8622E, 't' => 0xE0A868, 'c' => 0x5CE0E8, 'C' => 0x2A93B0, 'v' => 0x9A7BFF, 'V' => 0x5C44B0, 'p' => 0xFF9AA8, 'P' => 0xC85A72,
            _ => 0
        });

        private static readonly string[] Rows =
        {
            // a flash
            ".........yyyyw.." + "........yyyyw..." + ".......yyyyw...." + "......yyyyw....." +
            ".....yyyyw......" + "....yyyywwwwww.." + "...yyyyyyyyyy..." + "...ooooyyyyy...." +
            "......yyyyo....." + ".....yyyyo......" + ".....yyyo......." + "....yyyo........" +
            "....yyo........." + "...yyo.........." + "...yo..........." + "...o............",
            // an arrow that goes round
            ".....cccccc...c." + "...cccccccccc.cc" + "..cccwwwwwccccc." + ".cccw.....wcccc." +
            ".ccw.......cccc." + "ccc.......ccccc." + "ccc............." + "cc.............." +
            "..............CC" + ".............CCC" + ".CCCCC.......CCC" + ".CCCC.......CCC." +
            ".CCCC......CCCC." + ".CCCCCCCCCCCCC.." + "CC.CCCCCCCCCC..." + "C...CCCCCC......",
            // a boot in a hurry
            "....bbbbbbb....." + "....bttttbb....." + "....bbbbbbb....." + ".ww.bbbbbbb....." +
            "....bbbbbwb....." + "....bbbbbbb....." + "www.bbbbbwb....." + "....bbbbbbbb...." +
            "....bbbbbbwbbb.." + ".ww.bbbbbbbbbbb." + "....bbbbbbbbbbbb" + "....bbbbbbbbbbbb" +
            "....oooooooooooo" + "....yyyyyyyyyyyy" + "....yyyy...yyyyy" + "................",
            // a heart
            "................" + "..rrrr....rrrr.." + ".rrrrrr..rrrrrr." + "rrwwrrrrrrrrrrrr" +
            "rwwrrrrrrrrrrrrr" + "rwrrrrrrrrrrrrrr" + "rrrrrrrrrrrrrrrR" + "rrrrrrrrrrrrrrrR" +
            ".rrrrrrrrrrrrrR." + "..rrrrrrrrrrrR.." + "...rrrrrrrrrR..." + "....rrrrrrrR...." +
            ".....rrrrrR....." + "......rrrR......" + ".......rR......." + "................",
            // a pickaxe
            "...wwwwwww......" + ".wwssssssssww..." + ".sss..sssssssb.." + "..........sbbbs." +
            ".........tbbbsss" + "........tbbb.sss" + ".......tbbb..sss" + "......tbbb...sss" +
            ".....tbbb....sss" + "....tbbb.....Ss." + "...tbbb......Ss." + "..tbbb.......S.." +
            ".tbbb........S.." + "tbbb............" + "bbb............." + ".b..............",
            // a weight
            ".....ssssss....." + "....ssSSSSss...." + "....ss....ss...." + "....ss....ss...." +
            "....sss..sss...." + "...vvvvvvvvvv..." + "..vvwvvvvvvvvv.." + ".vvwvvvvvvvvvvv." +
            ".vwvvvvvvvvvvvV." + ".vvvyyyyyyyyyvV." + ".vvvyooyoyooyvV." + ".vvvyyyyyyyyyvV." +
            ".vvvvvvvvvvvvvV." + "..vvvvvvvvvvvV.." + "...VVVVVVVVVV..." + "................",
            // a loudspeaker, crossed out
            ".......ww......." + "......www......." + ".....wwww.r...r." + "....wwwww.rr.rr." +
            "swwwwwwww..rrr.." + "sswwwwwww...r..." + "sswwwwwww..rrr.." + "sswwwwwww.rr.rr." +
            "sswwwwwww.r...r." + "sswwwwwww......." + "swwwwwwww......." + "....sssww......." +
            ".....ssww......." + "......sww......." + ".......sw......." + "................",
            // lungs
            ".......ss......." + ".......ss......." + ".......ss......." + ".......ss......." +
            "...pp..ss..pp..." + "..pppp.ss.pppp.." + ".ppwpppssppppp.." + ".pwwppp..ppppPp." +
            "pppwppp..pppppPp" + "pppppppppppppPPp" + "ppppppp..pppppPp" + "ppppppp..ppppPPp" +
            "pppppp....pppPPp" + "ppppp......pPPPp" + ".ppp........PPp." + "................"
        };

        internal static void Draw(TermCanvas c, int x, int y, Upgrade kind)
        {
            string rows = Rows[(int)kind];
            for (int i = 0; i < rows.Length; i++)
                if (rows[i] != '.') c.Box(x + i % Size * Zoom, y + i / Size * Zoom, Zoom, Zoom, Ink(rows[i]));
        }
    }
}
