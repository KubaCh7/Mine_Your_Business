using System.Globalization;
using MineYourBusiness.Core;
using TMPro;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Look at an ore, also through a gap in its rock, to see its name, weight and value.
    // One local panel per machine. It follows the main camera and sends nothing.
    internal sealed class OreHologram : MonoBehaviour
    {
        private const float Reach = 4.5f;
        private static OreHologram instance;
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private SpriteRenderer panel, bar, beam;
        private TextMeshPro title, details;
        private IOreInfo target;
        private float open;
        private int shownValue = -1, shownType;
        private float shownKg;

        internal static void Ensure()
        {
            if (!instance) instance = new GameObject("Ore hologram").AddComponent<OreHologram>();
        }

        private void Awake()
        {
            var pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f), 4f);
            panel = Quad("Panel", pixel, new Vector3(0, 0, .002f), new Vector2(1.5f, .62f), 9);
            bar = Quad("Bar", pixel, new Vector3(-.725f, 0, .001f), new Vector2(.05f, .62f), 10);
            beam = Quad("Beam", pixel, new Vector3(0, -.42f, .001f), new Vector2(.012f, .22f), 9);
            title = Text(new Vector3(.03f, .17f, 0), 1.75f);
            details = Text(new Vector3(.03f, -.11f, 0), 1.3f);
            transform.localScale = Vector3.zero;
        }

        private SpriteRenderer Quad(string name, Sprite sprite, Vector3 position, Vector2 size, int order)
        {
            var quad = new GameObject(name).AddComponent<SpriteRenderer>();
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = position;
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            quad.sprite = sprite;
            quad.sortingOrder = order;
            return quad;
        }

        private TextMeshPro Text(Vector3 position, float size)
        {
            var text = new GameObject("Text").AddComponent<TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.rectTransform.sizeDelta = new Vector2(1.36f, .36f);
            text.rectTransform.localPosition = position;
            // Long names shrink to stay inside the panel.
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .6f;
            text.fontSizeMax = size;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.sortingOrder = 11;
            return text;
        }

        private void LateUpdate()
        {
            var view = Camera.main;
            var found = view ? Find(view.transform) : null;
            if (found != null) target = found;
            // A destroyed ore still compares as an object, so ask Unity.
            if (target is Object item && !item) target = null;
            if (target != null && !target.HasInfo) target = null;
            open = Mathf.MoveTowards(open, found != null ? 1f : 0f, Time.deltaTime / (found != null ? .14f : .1f));
            if (target == null || !view || open <= 0f)
            {
                open = 0f;
                transform.localScale = Vector3.zero;
                return;
            }
            Fill();
            var eye = view.transform;
            var point = target.LabelPoint;
            float distance = Vector3.Distance(eye.position, point);
            float size = Mathf.Clamp(distance * .30f, .32f, 1.1f);
            transform.SetPositionAndRotation(point + Vector3.up * (.53f * size + .05f) - eye.forward * .05f, eye.rotation);
            float ease = 1f - (1f - open) * (1f - open);
            transform.localScale = new Vector3(size * ease, size * Mathf.Lerp(.15f, 1f, ease), size);
            // Slight flicker of a cheap projector.
            float glow = ease * (.93f + .07f * Mathf.PerlinNoise(Time.time * 9f, .3f));
            var color = OreCatalog.ColorOf(OreCatalog.Main.Get(target.OreTypeId).rarity);
            panel.color = new Color(.02f + color.r * .06f, .05f + color.g * .06f, .08f + color.b * .06f, .80f * glow);
            bar.color = new Color(color.r, color.g, color.b, glow);
            beam.color = new Color(color.r, color.g, color.b, .55f * glow);
            title.color = new Color(color.r, color.g, color.b, glow);
            details.color = new Color(.92f, .97f, 1f, glow);
        }

        private void Fill()
        {
            int value = target.Value;
            if (value == shownValue && target.OreTypeId == shownType && target.WeightKg == shownKg) return;
            shownValue = value;
            shownType = target.OreTypeId;
            shownKg = target.WeightKg;
            var type = OreCatalog.Main.Get(shownType);
            title.text = TitleOf(type);
            details.text = shownKg.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " kg     <b>" + value + " $</b>" +
                (target.Condition < .995f ? "\n<size=70%><color=#FF8A6A>stan " + Mathf.RoundToInt(target.Condition * 100f) + "%</color></size>" : "");
        }

        internal static string TitleOf(OreType type) =>
            type.name + "  <size=55%>" + OreCatalog.NameOf(type.rarity) + "</size>";

        private IOreInfo Find(Transform eye)
        {
            int count = Physics.RaycastNonAlloc(eye.position, eye.forward, hits, Reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            IOreInfo best = null;
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i].collider;
                if (hits[i].distance >= nearest || hit.GetComponentInParent<PlayerCarry>()) continue;
                var ore = hit.GetComponentInParent<IOreInfo>();
                // A deposit answers only for its core, not for the rocks around it.
                if (ore is OreDeposit deposit && !deposit.IsCore(hit)) ore = null;
                if (hit.isTrigger && ore == null) continue;
                nearest = hits[i].distance;
                best = ore;
            }
            return best != null && best.HasInfo ? best : null;
        }
    }
}
