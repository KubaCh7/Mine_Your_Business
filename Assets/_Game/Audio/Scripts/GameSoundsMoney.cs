using MineYourBusiness.Core;
using MineYourBusiness.Economy;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // The shop, the quota and the screens.
    public sealed partial class GameSounds
    {
        private Shop shop;
        private Transform bubble, line;
        private float shopAt, soldAt, paidAt, pipeAt, spokeAt;
        private bool shopKnown, quotaKnown, quotaPaid, talking, screensKnown;
        private int bill, handed, change;
        private Vector3 lineSize;
        private DayPhase phase;
        private bool map, liftPage, wardrobe;

        private void ForgetMoney()
        {
            shop = null;
            bubble = line = null;
            shopKnown = quotaKnown = screensKnown = talking = false;
            soldAt = spokeAt = paidAt = pipeAt = -9;
        }

        private void TickMoney()
        {
            TickShop();
            var quota = GameServices.Quota;
            var day = GameServices.Day;
            if (quota == null || day == null) { quotaKnown = false; return; }
            if (quotaKnown)
            {
                if (quota.Paid && !quotaPaid) Own("quota_paid", .5f, 1, 0);
                // The cutscene of a lost game brings its own sounds.
                if (day.Phase == DayPhase.GameOver && phase != DayPhase.GameOver && CaveTest.Game.Loss == null) Own("game_over", .6f, 1, 0);
                if (quota.Change < change && Time.time > pipeAt + .4f && GameServices.World != null)
                {
                    pipeAt = Time.time;
                    GameServices.World.GetCashPipe(out var mouth, out _);
                    At("pipe", mouth, .6f, 35, 1, .05f, 4);
                }
            }
            quotaKnown = true;
            quotaPaid = quota.Paid;
            change = quota.Change;
            phase = day.Phase;
        }

        private void TickShop()
        {
            if (!shop)
            {
                shopKnown = false;
                if (Time.time < shopAt) return;
                shopAt = Time.time + 1;
                shop = FindAnyObjectByType<Shop>();
                if (!shop) return;
                foreach (var t in shop.GetComponentsInChildren<Transform>(true)) if (t.name == "Speech bubble") bubble = t;
                line = bubble ? FirstPlate(bubble) : null;
            }
            if (!shop.IsSpawned) { shopKnown = false; return; }
            var desk = bubble ? bubble.position : shop.transform.position;
            int total = shop.Total, paid = shop.PaidIn;
            bool talks = bubble && bubble.gameObject.activeInHierarchy;
            var size = line ? line.localScale : Vector3.zero;
            if (shopKnown)
            {
                if (total > bill) At("scan", desk, .16f, 16, 1, .01f, 2);
                if (paid > handed || paid < handed && total > 0) At("cash", desk, .4f, 16, 1, .05f, 2);
                if (total == 0 && bill > 0) soldAt = Time.time;
                if (talks && (!talking || size != lineSize)) { spokeAt = Time.time; At("clerk", desk, .30f, 18, 1, .03f, 2.5f); }
                // The bill is settled when it goes to nothing and the clerk has something to say about it. Goods taken
                // back off the counter clear the bill too, but in silence.
                if (Mathf.Abs(soldAt - spokeAt) < .5f && soldAt > 0) { soldAt = -9; At("sale", desk, .5f, 24, 1, .01f, 3); }
            }
            shopKnown = true;
            bill = total;
            handed = paid;
            talking = talks;
            lineSize = size;
        }

        private static Transform FirstPlate(Transform root)
        {
            var plate = root.GetComponentInChildren<PixelPlate>(true);
            return plate ? plate.transform : null;
        }

        private void TickScreens()
        {
            bool page = game.lobby.lift && game.lobby.lift.open, dress = game.lobby.screens && game.lobby.screens.dress;
            if (screensKnown && !game.cut)
            {
                Screen(game.map, map);
                Screen(page, liftPage);
                Screen(dress, wardrobe);
            }
            screensKnown = true;
            map = game.map;
            liftPage = page;
            wardrobe = dress;
        }

        private void Screen(bool on, bool was)
        {
            if (on != was) Own(on ? "screen_on" : "screen_off", .12f, 1, 0);
        }
    }
}
