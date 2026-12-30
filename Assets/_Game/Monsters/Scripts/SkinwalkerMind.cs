using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // One instance per hunt. No player transforms or microphone data in the decision layer.
    public sealed class SkinwalkerMind
    {
        public enum Phase : byte { Watch, Retreat, Change, Beckon, Reveal, Seize, Tear }
        public struct Facts
        {
            public bool tracked, studied, exposed, unsafePair, witness, speaking, hasCall;
            public bool hidden, atCover, clearReach, holding, solo, plausible, movingCloser, movingAway, facing;
            public float distance;
        }

        public Phase State { get; private set; }
        public float Since { get; private set; }
        public bool Call { get; private set; }
        public bool CanSpeak { get; private set; }
        public bool Pursuing { get; private set; }
        public bool Kill { get; private set; }
        public bool Deceiving => State == Phase.Change || State == Phase.Beckon;
        private float alone = -1, retry, nearest;
        private int calls;
        private float nextCall, noticed, closeSince;
        private readonly SkinwalkerSettings cfg;

        public SkinwalkerMind(SkinwalkerSettings settings) => cfg = settings;

        private void Enter(Phase phase, float now)
        {
            State = phase;
            Since = now;
            if (phase == Phase.Retreat)
            {
                alone = -1;
                retry = now + cfg.retrySeconds;
            }
        }

        public void Tick(float now, Facts f)
        {
            Call = Kill = CanSpeak = false;
            float age = now - Since;
            if (State == Phase.Tear || State == Phase.Retreat)
            {
                if (age >= cfg.escapeSeconds) Enter(Phase.Watch, now);
                return;
            }

            // Always veto before timers, including the last frame of the grab.
            bool safe = f.tracked && !f.unsafePair && !f.witness && f.plausible;
            if (!safe) alone = -1;
            else if (alone < 0) alone = now;
            if (State != Phase.Watch && !safe) { Enter(Phase.Retreat, now); return; }

            switch (State)
            {
                case Phase.Watch:
                    if (f.exposed) { Enter(Phase.Retreat, now); break; }
                    if (!safe || now < retry || !f.studied || now - alone < cfg.aloneSeconds) break;
                    if (f.solo)
                    {
                        if (f.clearReach && f.distance <= cfg.touch) Enter(Phase.Reveal, now);
                    }
                    else if (f.hidden && f.atCover && !f.speaking && f.distance > cfg.touch + 1)
                        Enter(Phase.Change, now);
                    break;
                case Phase.Change:
                    if (!f.hidden || f.exposed) { Enter(Phase.Retreat, now); break; }
                    if (age >= cfg.changeSeconds)
                    {
                        nearest = f.distance;
                        calls = 0;
                        nextCall = now+cfg.callAfter;
                        noticed = closeSince = -1;
                        Pursuing = false;
                        Enter(Phase.Beckon, now);
                    }
                    break;
                case Phase.Beckon:
                    nearest = Mathf.Min(nearest, f.distance);
                    if (age > cfg.lureSeconds || f.distance > nearest + cfg.separation)
                    {
                        Enter(Phase.Retreat, now);
                        break;
                    }
                    bool withinReach = f.clearReach && f.distance <= cfg.touch;
                    if (withinReach && closeSince < 0) closeSince = now;
                    if (!withinReach || !f.facing) noticed = -1;
                    else if (noticed < 0) noticed = now;
                    // If the victim backs off, close the gap on foot. Never grab through a wall.
                    if (f.movingAway && (closeSince >= 0 || age >= cfg.passFor)) Pursuing = true;
                    bool recognized = noticed >= 0 && now - noticed >= cfg.faceTime;
                    bool waited = closeSince >= 0 && now - closeSince >= cfg.waitInReach;
                    if (withinReach && (Pursuing || (age >= cfg.passFor && (recognized || waited))))
                    {
                        Enter(Phase.Seize, now);
                        break;
                    }
                    CanSpeak = !f.speaking && f.distance <= cfg.voiceRange;
                    if (calls < 3 && CanSpeak && f.hasCall && now >= nextCall && !f.movingCloser &&
                        (calls == 0 || !f.facing || f.distance > 3))
                    {
                        Call = true;
                        calls++;
                        nextCall = now+cfg.speechGap;
                    }
                    break;
                case Phase.Reveal:
                    if (!f.clearReach || f.distance > cfg.touch + .45f) Enter(Phase.Retreat, now);
                    else if (age >= cfg.revealSeconds) Enter(Phase.Seize, now);
                    break;
                case Phase.Seize:
                    if (!f.holding || !f.clearReach || f.distance > cfg.touch + .8f)
                        Enter(Phase.Retreat, now);
                    else if (age >= (f.solo ? cfg.breakSeconds : cfg.slamSeconds))
                    {
                        Kill = true;
                        retry = now + cfg.retrySeconds;
                        alone = -1;
                        Enter(Phase.Tear, now);
                    }
                    break;
            }
        }
    }

    // Last shared sight or audible conversation is a lower bound on travel time.
    public static class SkinwalkerTrust
    {
        public static bool Contradiction(float realToVictim, float realToDouble, bool seenTogether,
            float separation, float voiceRange)
            => seenTogether || realToVictim <= separation || realToDouble <= voiceRange;

        public static bool CouldArrive(Vector3 last, Vector3 here, float elapsed, float speed)
            => (here - last).sqrMagnitude <= Mathf.Pow(Mathf.Max(0, elapsed) * speed + .6f, 2);

        public enum Meaning : byte { Come, Location, Help, Discovery }

        // Only classify a whole phrase that passed Invitation. The text stays on the client.
        public static Meaning Intent(string text)
        {
            if (text.Contains("pom")) return Meaning.Help;
            if (text.Contains("jestem")) return Meaning.Location;
            if (text.Contains("zobacz")) return Meaning.Discovery;
            return Meaning.Come;
        }

        public static bool Fits(Meaning meaning, bool heardVictim, bool recentImpact, bool nearMining)
            => meaning switch
            {
                Meaning.Come => true,
                Meaning.Location => heardVictim,
                Meaning.Help => recentImpact,
                Meaning.Discovery => nearMining,
                _ => false
            };

        public static bool Invitation(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string words = text.Trim().ToLowerInvariant();
            return words is "chodź" or "chodź tu" or "chodź tutaj" or "chodź do mnie" or "chodź szybko"
                or "chodź zobacz" or "podejdź" or "tu jestem" or "tutaj jestem" or "pomóż mi"
                or "pomocy" or "ej chodź" or "ej chodź tu" or "ej pomóż mi" or "zobacz to"
                or "ej" or "ej mordo" or "halo" or "hej" or "siema" or "jesteś tam" or "gdzie jesteś"
                or "chodź za mną" or "chodź ze mną" or "szybko" or "dawaj" or "dawaj tu"
                or "czekaj" or "poczekaj" or "ej czekaj" or "tędy" or "chodź tędy";
        }
    }
}
