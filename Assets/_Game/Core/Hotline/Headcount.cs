using System;
using System.Collections;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // How many people have the game open right now. The game says so every minute and a half, with a random number
    // that is new with every start and belongs to nobody.
    public static class Headcount
    {
        private const float First = 2f, Usual = 90f, Longest = 900f;

        [Serializable] private class Call { public string id; public bool test; }
        [Serializable] private class Answer { public int online = -1; public float next; }

        private static int online = -1;
        private static float until;

        // -1: not known, so the menu shows nothing.
        public static int Online => online >= 0 && Time.realtimeSinceStartup < until ? online : -1;

        internal static void Reset() => online = -1;

        internal static IEnumerator Run()
        {
            string json = JsonUtility.ToJson(new Call { id = Guid.NewGuid().ToString("N"), test = Hotline.Test });
            float wait = First, after = Usual;
            while (true)
            {
                yield return new WaitForSecondsRealtime(wait);
                bool ok = false;
                yield return Hotline.Post("online", json, 10, (code, text) =>
                {
                    Answer answer = null;
                    try { if (code == 200) answer = JsonUtility.FromJson<Answer>(text); }
                    catch (ArgumentException) { }
                    if (answer == null || answer.online < 0) return;
                    ok = true;
                    // A player who reads this is there, also when the server has not caught up yet.
                    online = Hotline.Test ? answer.online : Mathf.Max(1, answer.online);
                    // The server can ask for fewer calls when there are many players.
                    after = answer.next > 0 ? Mathf.Clamp(answer.next, 30f, Longest) : Usual;
                    // Two missed answers are fine, then the number is too old to show.
                    until = Time.realtimeSinceStartup + after * 3f + 60f;
                });
                wait = ok ? after : Mathf.Min(Mathf.Max(wait, Usual / 2f) * 2f, Longest);
            }
        }
    }
}
