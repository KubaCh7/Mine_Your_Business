using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MineYourBusiness.Core
{
    // The line to our own server (folder "server" in this repo): bug reports and the number of players.
    // Without internet or with the server down nothing waits and nothing complains. There is no key in the game.
    // The editor, test builds and -netsmoke talk as a test: the server answers, but stores nothing and counts nobody.
    // In -netsmoke the line is dead unless the run is about it (-report, and -reportdead for a server that is gone).
    public sealed class Hotline : MonoBehaviour
    {
        private const string Server = "https://mine-your-business-hotline.vercel.app/api/", Nowhere = "https://127.0.0.1:9/api/";

        public static Hotline Instance { get; private set; }
        public static bool Test { get; private set; }
        private static string server;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool smoke = Array.IndexOf(args, "-netsmoke") >= 0, dead = Array.IndexOf(args, "-reportdead") >= 0;
            Instance = null;
            BugReport.Reset();
            Headcount.Reset();
            if (smoke && !dead && Array.IndexOf(args, "-report") < 0) return;
            Test = smoke || Application.isEditor || Application.productName != "Mine Your Business";
            server = dead ? Nowhere : Server;
            Instance = new GameObject("Hotline").AddComponent<Hotline>();
            DontDestroyOnLoad(Instance.gameObject);
            BugReport.Listen();
            Instance.StartCoroutine(Headcount.Run());
        }

        // done gets the code of the answer, 0 when there was none, and its text.
        internal static IEnumerator Post(string path, string json, int seconds, Action<long, string> done)
        {
            using var request = new UnityWebRequest(server + path, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)) { contentType = "application/json" },
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = seconds,
                redirectLimit = 0
            };
            yield return request.SendWebRequest();
            bool answer = request.result == UnityWebRequest.Result.Success || request.result == UnityWebRequest.Result.ProtocolError;
            done(answer ? request.responseCode : 0, answer ? request.downloadHandler.text : "");
        }

        private void OnDestroy()
        {
            if (Instance == this) BugReport.Deafen();
        }
    }
}
