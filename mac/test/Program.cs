using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using MineYourBusiness.Core;

// Tries the files behind UPDATE on a real Mac with two tiny stand-ins for the game. No Unity.
// A stand-in is a signed .app whose program writes its version to "ran.txt" next to the .app.
static class Program
{
    static int bad;

    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }

    static void Sh(string line, string folder)
    {
        using var p = Process.Start(new ProcessStartInfo("/bin/sh") { ArgumentList = { "-ec", line }, WorkingDirectory = folder });
        p.WaitForExit();
        if (p.ExitCode != 0) throw new Exception("sh " + p.ExitCode + ": " + line);
    }

    static void Make(string folder, string version)
    {
        string inside = Path.Combine(folder, MacUpdate.App, "Contents");
        Directory.CreateDirectory(Path.Combine(inside, "MacOS"));
        File.WriteAllText(Path.Combine(inside, "Info.plist"), "<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict><key>CFBundleExecutable</key><string>game</string>"
            + "<key>CFBundleIdentifier</key><string>com.mineyourbusiness.standin</string><key>CFBundlePackageType</key><string>APPL</string></dict></plist>");
        File.WriteAllText(Path.Combine(folder, "game.c"), "#include <stdio.h>\n#include <string.h>\n#include <unistd.h>\nint main(int n,char**a){char p[2048];strcpy(p,a[0]);for(int i=0;i<4;i++)*strrchr(p,'/')=0;"
            + "strcat(p,\"/ran.txt\");FILE*f=fopen(p,\"w\");fprintf(f,\"" + version + " %s\",n>1?a[1]:\"\");fclose(f);return 0;}\n");
        Sh("cc game.c -o '" + MacUpdate.App + "/Contents/MacOS/game' && rm game.c && codesign --force --deep --sign - '" + MacUpdate.App + "'", folder);
    }

    static string Wait(string file)
    {
        for (int i = 0; i < 40; i++) { if (File.Exists(file)) { Thread.Sleep(300); return File.ReadAllText(file); } Thread.Sleep(500); }
        return "nothing";
    }

    static int Main()
    {
        // A letter like those in a Polish name, and a space.
        string root = Path.Combine(Path.GetTempPath(), "myb test ż" + Environment.ProcessId), game = Path.Combine(root, "game"), made = Path.Combine(root, "made"), zip = Path.Combine(root, "new.zip");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(made);
        Make(game, "old");
        Make(made, "new");
        Sh("ditto -c -k --keepParent '" + MacUpdate.App + "' ../new.zip", made);
        string app = Path.Combine(game, MacUpdate.App), ran = Path.Combine(game, "ran.txt"), work = Path.Combine(game, UpdateFiles.Folder);
        Check(MacUpdate.AppOf(app + "/Contents") == app && !MacUpdate.Fixed(app), "the game finds itself");
        Check(MacUpdate.Fixed("/private/var/folders/x/AppTranslocation/1/d/" + MacUpdate.App) && MacUpdate.Fixed("/Applications/Other.app"), "a hidden copy and a renamed game update by hand");

        long size = new FileInfo(zip).Length;
        using (UpdateFiles.Begin(game))
        {
            File.Copy(zip, Path.Combine(work, "game.zip"));
            string said = "";
            try { MacUpdate.Unpack(game, size, new string('0', 64), null); } catch (UpdateFiles.Problem e) { said = e.Message; }
            Check(said != "", "a wrong checksum is refused: " + said);
            Check(MacUpdate.Unpack(game, size, UpdateFiles.Sum(zip), null).Count == 1, "the download unpacks and its signature holds");
        }
        // The running game is a process that ends two seconds later.
        using (var old = Process.Start("/bin/sleep", "2"))
        {
            MacUpdate.StartSwap(game, old.Id, "-hello");
            Thread.Sleep(800);
            Check(!File.Exists(ran) && Directory.Exists(Path.Combine(work, "new", MacUpdate.App)), "nothing moves while the game runs");
            old.WaitForExit();
        }
        Check(Wait(ran) == "new -hello", "the new game starts by itself with its arguments");
        Check(UpdateFiles.Clean(game, out bool? ok) && ok == true && !Directory.Exists(work), "the next start cleans up and knows it worked");

        // No new game in the work folder: the old one has to come back.
        File.Delete(ran);
        using (UpdateFiles.Begin(game)) { }
        MacUpdate.StartSwap(game, 999999, "");
        Check(Wait(ran) == "new ", "a failed swap starts the game that was there");
        Check(UpdateFiles.Clean(game, out ok) && ok == false && Directory.Exists(app), "and says that it failed");
        Directory.Delete(root, true);
        Console.WriteLine("END errors " + bad);
        return bad == 0 ? 0 : 1;
    }
}
