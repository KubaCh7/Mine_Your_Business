using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MineYourBusiness.Core
{
    // Talks to the Discord program on this computer through its local pipe, on a thread of its own, so a missing or
    // hanging Discord never holds the game up. It can only show a status: nobody signs in and nothing comes back to the game.
    // A packet is two little-endian numbers, kind and length, and then JSON in UTF-8.
    // Windows functions are called directly because the pipes of Mono cannot look for data without waiting for it.
    internal sealed class DiscordPipe
    {
        private const int Hello = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4;
        // Discord takes five changes in twenty seconds.
        private const int Step = 250, Gap = 5000, Again = 15000, Longest = 64 * 1024;

        private readonly string app;
        private readonly int process;
        private readonly Thread thread;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly byte[] head = new byte[8];
        private IntPtr pipe = Nothing;
        private volatile string wanted;
        private volatile string note;

        public DiscordPipe(string app)
        {
            this.app = app;
            using (var me = System.Diagnostics.Process.GetCurrentProcess()) process = me.Id;
            thread = new Thread(Run) { IsBackground = true, Name = "Discord status" };
            thread.Start();
        }

        // The activity as JSON. Discord gets the newest one, also when it is started after the game.
        public void Show(string activity) => wanted = activity;

        // Something worth a line in the log, once. Null: nothing new.
        public string TakeNote()
        {
            string text = note;
            if (text != null) note = null;
            return text;
        }

        // Discord takes the status away by itself when the pipe closes.
        public void Stop()
        {
            stop.Set();
            thread.Join(300);
        }

        private void Run()
        {
            try
            {
                while (!stop.WaitOne(0))
                {
                    // A wrong number of the application will not get better.
                    if (Open() && !Talk()) return;
                    Shut();
                    if (stop.WaitOne(Again)) return;
                }
            }
            catch (Exception e) { note = "stopped, " + e.Message; }
            finally { Shut(); }
        }

        private bool Open()
        {
            // A second Discord on the same computer has the next number.
            for (int i = 0; i < 10; i++)
            {
                pipe = CreateFileW(@"\\.\pipe\discord-ipc-" + i, 0xC0000000, 0, IntPtr.Zero, 3, 0x00110000, IntPtr.Zero);
                if (pipe != Nothing) return Send(Hello, "{\"v\":1,\"client_id\":\"" + app + "\"}");
            }
            return false;
        }

        // False: do not try again.
        private bool Talk()
        {
            bool ready = false;
            string shown = null;
            int wait = 0;
            while (!stop.WaitOne(Step))
            {
                wait -= Step;
                while (true)
                {
                    if (!PeekNamedPipe(pipe, IntPtr.Zero, 0, IntPtr.Zero, out uint there, IntPtr.Zero)) return true;
                    if (there < 8) break;
                    if (!Receive(out int kind, out string text)) return true;
                    if (kind == Ping && !Send(Pong, text)) return true;
                    if (kind == Close)
                    {
                        note = "closed by Discord, " + text;
                        return !text.Contains("4000");
                    }
                    if (kind != Frame) continue;
                    if (text.Contains("\"evt\":\"ERROR\"")) note = "refused, " + text;
                    else if (!ready && text.Contains("\"evt\":\"READY\"")) { ready = true; note = "status is on"; }
                }
                string next = wanted;
                if (!ready || wait > 0 || next == null || next == shown) continue;
                if (!Send(Frame, "{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"" + Guid.NewGuid() + "\",\"args\":{\"pid\":" + process + ",\"activity\":" + next + "}}")) return true;
                shown = next;
                wait = Gap;
            }
            return true;
        }

        private bool Send(int kind, string text)
        {
            byte[] body = Encoding.UTF8.GetBytes(text), all = new byte[8 + body.Length];
            Put(all, 0, kind);
            Put(all, 4, body.Length);
            Buffer.BlockCopy(body, 0, all, 8, body.Length);
            return WriteFile(pipe, all, (uint)all.Length, out uint done, IntPtr.Zero) && done == all.Length;
        }

        private bool Receive(out int kind, out string text)
        {
            text = "";
            kind = 0;
            if (!Fill(head)) return false;
            kind = Get(head, 0);
            int length = Get(head, 4);
            if (length < 0 || length > Longest) return false;
            var body = new byte[length];
            if (!Fill(body)) return false;
            text = Encoding.UTF8.GetString(body);
            return true;
        }

        private bool Fill(byte[] to)
        {
            int have = 0;
            while (have < to.Length)
            {
                var part = new byte[to.Length - have];
                if (!ReadFile(pipe, part, (uint)part.Length, out uint got, IntPtr.Zero) || got == 0) return false;
                Buffer.BlockCopy(part, 0, to, have, (int)got);
                have += (int)got;
            }
            return true;
        }

        private static void Put(byte[] to, int at, int n)
        {
            for (int i = 0; i < 4; i++) to[at + i] = (byte)(n >> 8 * i);
        }

        private static int Get(byte[] from, int at) => from[at] | from[at + 1] << 8 | from[at + 2] << 16 | from[at + 3] << 24;

        private void Shut()
        {
            if (pipe == Nothing) return;
            CloseHandle(pipe);
            pipe = Nothing;
        }

        private static readonly IntPtr Nothing = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool PeekNamedPipe(IntPtr pipe, IntPtr buffer, uint size, IntPtr read, out uint there, IntPtr left);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr file, byte[] buffer, uint size, out uint got, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr file, byte[] buffer, uint size, out uint done, IntPtr overlapped);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
