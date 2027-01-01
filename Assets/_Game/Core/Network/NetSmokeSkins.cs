using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -skins: one window, -netsmoke host -skins -shots <folder>. Clothes that flicker.
    // PLAY starts the intro with one outfit after the other. In the close-up at the kitchen table ten frames in a row are
    // saved for each of them: nothing but the slow camera and the miner may move, no seam may jump from frame to frame.
    public sealed partial class NetSmoke
    {
        private bool skinsRun;

        // The one of Kuba's film first, then the four outfits of the wardrobe, then layers that lie close together.
        private static readonly string[] Dressed =
        {
            "Eyes_Crazy,Mouth_GapTooth,Hair_Balding,Beard_Mustache,,,Top_TankTop,Vest_HiVis,Bottom_TrackPants,Shoes_SocksSandals,,,,Neck_GoldChain;6B4A2F;EAB28C;1||0",
            null, null, null, null,
            "Eyes_Normal,Mouth_Grumpy,Hair_Bun,,,,Top_TShirt,Vest_HiVis,Bottom_Overalls,Shoes_Wellies,Gloves_Work,Back_Backpack,Belt_ToolBelt,Neck_Scarf;1F1A18;C98D64;1||1",
            "Eyes_Sleepy,Mouth_GoldTooth,Hair_Mohawk,Beard_Full,Hat_MinerHelmet,Eyewear_Sunglasses,Top_Flannel,Vest_HiVis,Bottom_Jeans,Shoes_WorkBoots,Gloves_Work,,Belt_Dynamite,Neck_GoldChain;B5562A;E2A27C;-1||0"
        };

        private IEnumerator SkinsHost()
        {
            Devices();
            yield return MenuReady();
            if (failed) yield break;
            var miner = FindFirstObjectByType<CaveTest.Miner>();
            Check(miner, "the menu has a miner");
            if (!miner) yield break;
            // Copies, because every mesh is only worked on once.
            int count = 0;
            var watch = new Stopwatch();
            foreach (var part in miner.parts)
            {
                var copy = Instantiate(part.sharedMesh);
                watch.Start();
                CaveTest.Layers.Lift(copy, part.name, 1f);
                watch.Stop();
                count++;
            }
            Step("measure: lifting " + count + " pieces of clothing takes " + watch.ElapsedMilliseconds + " ms, once, when the first miner is made");

            for (int i = 0; i < Dressed.Length; i++)
            {
                string look = Dressed[i] ?? CaveTest.MinerLook.Preset(i - 1), name = "look " + i;
                CaveTest.MinerLook.Try(look);
                yield return MenuReady();
                if (failed) yield break;
                menu.Front.Find("PLAY");
                menu.Front.Do(CaveTest.MainMenu.Cmd.Enter);
                yield return Until(() => CaveTest.IntroFilm.Now && CaveTest.IntroFilm.Now.shot == CaveTest.Shot.Home && CaveTest.IntroFilm.Now.t > 3.5f, 60f, name + ": the kitchen");
                if (failed) yield break;
                foreach (float at in new[] { 3.5f, 4.9f })
                {
                    yield return new WaitUntil(() => !CaveTest.IntroFilm.Now || CaveTest.IntroFilm.Now.t >= at || CaveTest.IntroFilm.Now.shot != CaveTest.Shot.Home);
                    if (shots == null) break;
                    Directory.CreateDirectory(shots);
                    for (int f = 0; f < 10; f++)
                    {
                        ScreenCapture.CaptureScreenshot(Path.Combine(shots, "skin" + i + "_" + at.ToString("0.0", Plain) + "_" + f + ".png"));
                        yield return null;
                    }
                }
                Check(CaveTest.IntroFilm.Now && CaveTest.IntroFilm.Now.shot == CaveTest.Shot.Home, name + ": still the same scene after the pictures");
                yield return LeaveGame(name);
                if (failed) yield break;
                yield return Wait(1f);
            }
        }
    }
}
