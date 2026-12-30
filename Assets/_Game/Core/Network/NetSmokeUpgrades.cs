using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The workshop, used by two instances.
    //     -netsmoke host|client -upgrades [-port <n>] [-out <folder>] [-shots <folder>]
    // The client pays for Stamina with a stack of $500, is too poor for the next level, buys Second Wind from the credit,
    // pays the mechanic, buys Tough Hide and takes the rest back. Then the host buys everything there is. Before and
    // after, the client sprints across the square: its stamina, its speed and the noise the host hears must fit the
    // levels. At the end a new game starts, and all of it is gone. Works with -batchmode, not with -nographics.
    public sealed partial class NetSmoke
    {
        private const float SprintSeconds = 1.5f;
        private static readonly Vector3 SprintFrom = new Vector3(-14f, .1f, -10f);   // 17 m of empty square along +X
        private bool upgradesRun;

        private static UpgradeDesk TheDesk => FindFirstObjectByType<UpgradeDesk>();
        private static string LevelsNow => string.Join(" ", Enumerable.Range(0, CrewUpgrades.Count).Select(i => TheDesk.LevelOf((Upgrade)i)));
        private static int AllPrices => TheDesk.Settings.offers.Sum(o => o.prices.Sum());

        // Money for the host's shopping, without carrying it stack by stack.
        private sealed class Wallet : ICash
        {
            public int Amount { get; set; }
            public void ServerTake() => Amount = 0;
        }

        // ---------- for the run with whole days (NetSmokeDay.cs) ----------

        // Host: Stamina 1 and Second Wind 1. They change nothing that run measures.
        private void BuyForDays()
        {
            TheDesk.ServerTakeCash(new Wallet { Amount = TheDesk.PriceOf(Upgrade.Stamina) + TheDesk.PriceOf(Upgrade.Recovery) });
            foreach (var card in TheDesk.GetComponentsInChildren<UpgradeCard>())
                if (card.Kind is Upgrade.Stamina or Upgrade.Recovery) card.ServerInteract(0);
            Check(TheDesk.Credit == 0 && TheDesk.LevelOf(Upgrade.Stamina) == 1 && TheDesk.LevelOf(Upgrade.Recovery) == 1, "upgrades: the host bought two (" + LevelsNow + ")");
        }

        // The upgrades live through the ride, the night and the next day, on both machines, until a new game starts.
        private IEnumerator Owned(string when, int level)
        {
            string wanted = level + " " + level + " 0 0 0 0 0 0";
            float bonus = level * TheDesk.Settings.Of(Upgrade.Stamina).step;
            bool Fits() => LevelsNow == wanted && Mathf.Abs(CrewUpgrades.Of(Upgrade.Stamina) - bonus) < .001f;
            for (float t = 0f; t < 2f && !Fits(); t += .1f) yield return Wait(.1f);
            Check(Fits(), "upgrades " + when + ": this machine has " + LevelsNow + ", stamina +" + CrewUpgrades.Of(Upgrade.Stamina).ToString("0.00", Plain) + " (expected " + wanted + ")");
        }

        private static Vector3 CardOf(Upgrade kind) =>
            TheDesk.transform.InverseTransformPoint(TheDesk.GetComponentsInChildren<UpgradeCard>().First(c => c.Kind == kind).transform.position);

        private IEnumerator AtCard(Upgrade kind, string offer)
        {
            var point = CardOf(kind);
            yield return Offered(TheDesk, point.x, point, offer);
        }

        private static readonly Vector3 Mechanic = new Vector3(1.65f, 1.45f, .22f);

        // Both machines have the same levels and credit, and the same health for both players.
        private IEnumerator Bought(string point, string levels, int credit, int health)
        {
            yield return Meet(point);
            if (failed) yield break;
            string Now() => "levels " + LevelsNow + " credit " + TheDesk.Credit + " health " +
                string.Join(" ", PlayerRegistry.All.Select(p => p.Body.GetComponent<PlayerHealth>()).Select(h => h.Health + "/" + h.MaxHealth));
            string wanted = "levels " + levels + " credit " + credit + " health " + health + "/" + health + " " + health + "/" + health;
            for (float t = 0f; t < 3f && Now() != wanted; t += .1f) yield return Wait(.1f);
            Check(Now() == wanted, "upgrades " + point + ": this machine reads \"" + Now() + "\"" + (Now() == wanted ? "" : " (expected \"" + wanted + "\")"));
            bool applied = Enumerable.Range(0, CrewUpgrades.Count).All(i =>
                Mathf.Abs(CrewUpgrades.Of((Upgrade)i) - TheDesk.LevelOf((Upgrade)i) * TheDesk.Settings.offers[i].step) < .001f);
            Check(applied, "upgrades " + point + ": the bonuses fit the levels");
        }

        private IEnumerator WorkshopOpens()
        {
            Devices();
            PlayerLook.Unattended = true;
            yield return Until(() => TheDesk && TheDesk.IsSpawned, 20f, "upgrades: the board stands in the lobby");
            if (failed) yield break;
            GameServices.World.GetLobbyPlace(LobbyPlaces.Upgrades, out var at, out float yaw);
            Check(Flat(TheDesk.transform.position, at) < .1f && Mathf.Abs(Mathf.DeltaAngle(TheDesk.transform.eulerAngles.y, yaw)) < 1f && Shown(TheDesk.NetworkObject) && Solid(TheDesk.NetworkObject),
                "upgrades: the board stands at " + Text(TheDesk.transform.position) + " and is to be seen and touched");
            var offers = TheDesk.Settings.offers;
            Check(offers.Length == CrewUpgrades.Count && offers.All(o => o.prices.Length > 0 && o.prices.Zip(o.prices.Skip(1), (a, b) => a < b).All(up => up)),
                "upgrades: " + offers.Length + " upgrades, every level costs more than the one before");
        }

        // Host: another stack beside the mechanic.
        private void PutCash(int dollars)
        {
            var spot = DeskPart<Transform>(TheDesk, "changeSpot");
            var stack = Instantiate(OrePrefab(), spot.position + Vector3.up * .12f, spot.rotation).GetComponent<OreItem>();
            stack.ServerSetupCash(dollars);
            stack.NetworkObject.Spawn(true);
        }

        // ---------- the sprint ----------

        // Client: runs in a straight line with the real keys and says what one second cost and how fast it was.
        private IEnumerator Sprint(string point, System.Action<float, float> done)
        {
            yield return Meet(point + " ready");
            if (failed) yield break;
            GameServices.LocalBody.Teleport(SprintFrom, 90f);
            yield return Wait(.8f);
            Keep(Key.W, Key.LeftShift);
            yield return Wait(.5f);
            float stamina = Mine.Stamina, began = Time.time;
            var from = Self.position;
            yield return Wait(SprintSeconds);
            float took = Time.time - began, drain = (stamina - Mine.Stamina) / took, speed = Flat(from, Self.position) / took;
            Keep();
            Step("sprint " + point + ": " + speed.ToString("0.00", Plain) + " m/s, " + (drain * 100f).ToString("0.0", Plain) + " % of the stamina a second");
            Check(speed > 5f && drain > .02f, "upgrades: the client really sprinted (" + point + ")");
            done(drain, speed);
            yield return Wait(.6f);
            yield return Meet(point + " over");
        }

        // Host: the loudest step of the client in the meantime.
        private IEnumerator Listen(string point, System.Action<float> done)
        {
            float loudest = 0f;
            ulong client = PlayerRegistry.All.First(p => p.Body != Self).ClientId;
            void Heard(NoiseInfo noise)
            {
                if (noise.Kind == NoiseKind.Footstep && noise.SourceClientId == client) loudest = Mathf.Max(loudest, noise.Radius);
            }
            yield return Meet(point + " ready");
            GameEvents.NoiseMade += Heard;
            yield return Meet(point + " over");
            GameEvents.NoiseMade -= Heard;
            Step("sprint " + point + ": the steps are heard " + loudest.ToString("0.0", Plain) + " m far");
            done(loudest);
        }

        // Blows on the ore itself until the stone lets it go, on average over some walls. As OreDeposit.ServerHit does it.
        private static float Blows(float sharp)
        {
            const int walls = 12;
            const float bite = .21f, grip = .4f;
            int sum = 0;
            var loose = new List<Vector3>();
            for (int seed = 1; seed <= walls; seed++)
            {
                var stone = new OreBoulder(seed, OreCatalog.RadiusOf(3f), true);
                for (int blow = 0; blow < 60 && stone.Grip > grip; blow++, sum++)
                {
                    float a = blow * 2.39996f + seed;
                    var hit = stone.Gem + new Vector3(Mathf.Cos(a) * .5f, .8f, Mathf.Sin(a) * .5f) * stone.GemRadius;
                    var piece = stone.Aim(hit, true, bite * sharp, sharp);
                    stone.Bite(piece, piece.w, loose);
                }
            }
            return (float)sum / walls;
        }

        // ---------- the host ----------

        private IEnumerator UpgradesHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            yield return WorkshopOpens();
            if (failed) yield break;
            yield return View(TheDesk, "upgrades_1_front", 0f, -3.4f, 1.4f);
            float before = 0f, after = 0f;
            yield return Bought("nothing bought", "0 0 0 0 0 0 0 0", 0, 100);
            yield return Listen("sprint 1", far => before = far);
            if (failed) yield break;

            PutCash(500);
            yield return Bought("stamina", "1 0 0 0 0 0 0 0", 250, 100);
            yield return Bought("too poor", "1 0 0 0 0 0 0 0", 250, 100);
            yield return Bought("second wind", "1 1 0 0 0 0 0 0", 50, 100);
            if (failed) yield break;
            PutCash(500);
            yield return Bought("tough hide", "1 1 0 1 0 0 0 0", 250, 120);
            yield return View(TheDesk, "upgrades_2_bought", -.6f, -1.9f, 1.4f);
            yield return Bought("paid back", "1 1 0 1 0 0 0 0", 0, 120);
            if (failed) yield break;

            // Everything there is.
            int spent = 250 + 200 + 300;
            TheDesk.ServerTakeCash(new Wallet { Amount = AllPrices - spent });
            foreach (var card in TheDesk.GetComponentsInChildren<UpgradeCard>())
                for (int i = 0; i < 5; i++) card.ServerInteract(0);
            yield return Bought("everything", "3 3 3 3 3 3 3 3", 0, 160);
            yield return View(TheDesk, "upgrades_3_full", -.6f, -1.9f, 1.4f);
            yield return AtCard(Upgrade.Speed, "Fast Boots is complete");
            yield return Until(() => Says(TheDesk, "Can't make that any better."), 3f, "upgrades: the mechanic says that it is complete");
            var full = new Wallet { Amount = 100 };
            TheDesk.GetComponentsInChildren<UpgradeCard>()[0].ServerTakeCash(full);
            Check(full.Amount == 100 && TheDesk.Credit == 0, "upgrades: nothing takes money for an upgrade that is complete");
            yield return Listen("sprint 2", far => after = far);
            if (failed) yield break;
            Check(before > 0f && Mathf.Abs(after / before - .4f) < .06f, "upgrades: the steps carry " + (after / before).ToString("0.00", Plain) + " of the way (expected 0.40)");

            float dull = Blows(1f), sharp = Blows(1.45f);
            Check(sharp < dull * .75f, "upgrades: an ore of 3 kg in a wall takes " + sharp.ToString("0.0", Plain) + " blows with the sharpest pick, " + dull.ToString("0.0", Plain) + " without");

            // A new game.
            GameEvents.RaiseRunStarted();
            yield return Bought("new game", "0 0 0 0 0 0 0 0", 0, 100);
            yield return Meet("upgrades done");
            yield return Until(() => Players == 1, 20f, "the client left");
            connection.Leave();
        }

        // ---------- the client ----------

        private IEnumerator UpgradesClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return WorkshopOpens();
            if (failed) yield break;
            float drain = 0f, speed = 0f, drainFull = 0f, speedFull = 0f;
            yield return Bought("nothing bought", "0 0 0 0 0 0 0 0", 0, 100);
            yield return Sprint("sprint 1", (d, s) => { drain = d; speed = s; });
            if (failed) yield break;

            // Cash in the hand buys at the card, the rest is credit.
            yield return AtCard(Upgrade.Stamina, "Stamina 1 is $250  (pay with cash)");
            yield return Until(() => Says(TheDesk, "Cash only."), 3f, "upgrades: the mechanic wants cash");
            yield return TakeCash(TheDesk, 500);
            if (failed) yield break;
            yield return AtCard(Upgrade.Stamina, "Pay for Stamina 1  $250");
            yield return Until(() => !Hands(Self).Holding && TheDesk.LevelOf(Upgrade.Stamina) == 1, 3f, "upgrades: the cash became Stamina 1");
            yield return Until(() => Says(TheDesk, "Done. The whole crew has it."), 3f, "upgrades: the mechanic says that it is done");
            yield return Bought("stamina", "1 0 0 0 0 0 0 0", 250, 100);
            yield return AtCard(Upgrade.Stamina, "Stamina 2 is $500  (pay with cash)");
            yield return Wait(.5f);
            yield return Bought("too poor", "1 0 0 0 0 0 0 0", 250, 100);
            yield return AtCard(Upgrade.Recovery, "Buy Second Wind 1  $200");
            yield return Until(() => TheDesk.LevelOf(Upgrade.Recovery) == 1, 3f, "upgrades: Second Wind 1 from the credit");
            yield return Bought("second wind", "1 1 0 0 0 0 0 0", 50, 100);
            if (failed) yield break;

            // Paid to the mechanic, bought at the card, the rest taken back.
            yield return TakeCash(TheDesk, 500);
            if (failed) yield break;
            yield return Offered(TheDesk, Mechanic.x, Mechanic, "Pay the mechanic");
            yield return Until(() => !Hands(Self).Holding && TheDesk.Credit == 550, 3f, "upgrades: the mechanic took the cash");
            yield return AtCard(Upgrade.Health, "Buy Tough Hide 1  $300");
            yield return Until(() => TheDesk.LevelOf(Upgrade.Health) == 1, 3f, "upgrades: Tough Hide 1");
            yield return Snap("upgrades_client_card");
            yield return Bought("tough hide", "1 1 0 1 0 0 0 0", 250, 120);
            yield return Offered(TheDesk, Mechanic.x, Mechanic, "Take $250 back");
            yield return Until(() => TheDesk.Credit == 0 && CashAt(TheDesk) is { } back && back && back.Amount == 250, 4f, "upgrades: $250 came back");
            yield return Bought("paid back", "1 1 0 1 0 0 0 0", 0, 120);
            if (failed) yield break;

            yield return Bought("everything", "3 3 3 3 3 3 3 3", 0, 160);
            yield return Sprint("sprint 2", (d, s) => { drainFull = d; speedFull = s; });
            if (failed) yield break;
            Check(Mathf.Abs(drainFull / drain - 1f / 2.05f) < .05f, "upgrades: sprinting costs " + (drainFull / drain).ToString("0.00", Plain) + " of the stamina (expected 0.49)");
            Check(Mathf.Abs(speedFull / speed - 1.15f) < .04f, "upgrades: sprinting is " + (speedFull / speed).ToString("0.00", Plain) + " times as fast (expected 1.15)");

            yield return Bought("new game", "0 0 0 0 0 0 0 0", 0, 100);
            yield return Meet("upgrades done");
            connection.Leave();
            yield return Wait(1f);
        }
    }
}
