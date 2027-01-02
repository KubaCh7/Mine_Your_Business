using System.Globalization;
using MineYourBusiness.Core;
using TMPro;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Look at an ore to see its name in digital letters, coloured by rarity. Weight and value show only once it is dug out.
    // One local text per machine. It follows the main camera and sends nothing.
    internal sealed class OreHologram : MonoBehaviour
    {
        private const float Reach = 4.5f;
        private static OreHologram instance;
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private TextMeshPro text;
        private float typed;
        private IOreInfo target;
        private float open;
        private int shownValue = -1, shownType;
        private float shownKg;
        private bool shownBuried;

        internal static void Ensure()
        {
            if (!instance) instance = new GameObject("Ore hologram").AddComponent<OreHologram>();
        }

        private void Awake()
        {
            text = Text(Vector3.zero, 2.1f);
            transform.localScale = Vector3.zero;
        }

        private TextMeshPro Text(Vector3 position, float size)
        {
            var text = new GameObject("Text").AddComponent<TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.rectTransform.sizeDelta = new Vector2(3f, .8f);
            text.rectTransform.localPosition = position;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Bottom;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.lineSpacing = -22f;
            text.sortingOrder = 11;
            GameFont.Apply(text);
            // Drawn over the tool in the hand, which would hide half of the words.
            text.fontMaterial.SetFloat(ShaderUtilities.ShaderTag_ZTestMode, (float)UnityEngine.Rendering.CompareFunction.Always);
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
                open = typed = 0f;
                transform.localScale = Vector3.zero;
                return;
            }
            Fill();
            var eye = view.transform;
            var point = target.LabelPoint;
            float distance = Vector3.Distance(eye.position, point);
            float size = Mathf.Clamp(distance * .42f, .42f, 1.5f);
            transform.SetPositionAndRotation(point + eye.up * (.42f * size + .05f) - eye.forward * Mathf.Min(.2f, distance * .2f), eye.rotation);
            float ease = 1f - (1f - open) * (1f - open);
            transform.localScale = new Vector3(size * ease, size * Mathf.Lerp(.15f, 1f, ease), size);
            // The letters are typed in, then flicker slightly like a cheap projector.
            typed = found != null ? typed + Time.deltaTime * 70f : typed;
            text.maxVisibleCharacters = Mathf.FloorToInt(typed);
            var color = GameFont.Green;
            color.a = ease * (.92f + .08f * Mathf.PerlinNoise(Time.time * 9f, .3f));
            text.color = color;
        }

        private void Fill()
        {
            int cash = target.Cash;
            int value = cash > 0 ? cash : target.Value;
            bool buried = target is OreDeposit || target is OreItem { Heavy: { Buried: true } };
            if (buried == shownBuried && value == shownValue && target.OreTypeId == shownType && target.WeightKg == shownKg) return;
            if (buried != shownBuried || target.OreTypeId != shownType || target.WeightKg != shownKg) typed = 0f;
            shownValue = value;
            shownBuried = buried;
            shownType = target.OreTypeId;
            shownKg = target.WeightKg;
            if (cash > 0)
            {
                text.text = "$" + cash + "\n<size=70%>CASH</size>";
                return;
            }
            if (target is Cart cart)
            {
                text.text = (cart.Old ? "TROLLEY " : "CART ") + cart.Load + "\n" + shownKg.ToString("0.0", CultureInfo.InvariantCulture) + " KG  $" + value +
                    (cart.Dollars > 0 ? "\n<size=70%>CASH $" + cart.Dollars + "</size>" : "");
                return;
            }
            var type = OreCatalog.Main.Get(shownType);
            // The weight would give the value away, so a buried ore hides both.
            text.text = buried ? TitleOf(type) : TitleOf(type) + "\n" + shownKg.ToString("0.0", CultureInfo.InvariantCulture) + " KG  $" + value +
                (target.Condition < .995f ? "\n<size=70%>CONDITION " + Mathf.RoundToInt(target.Condition * 100f) + "%</size>" : "");
        }

        internal static string TitleOf(OreType type) =>
            "<color=#" + ColorUtility.ToHtmlStringRGB(OreCatalog.ColorOf(type.rarity)) + ">" + type.name.ToUpperInvariant() +
            "\n<size=70%>" + OreCatalog.NameOf(type.rarity).ToUpperInvariant() + "</size></color>";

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
                // A deposit answers only for its core, not for the rock around it.
                if (ore is OreDeposit deposit && !deposit.IsCore(hit)) ore = null;
                if (hit.isTrigger && ore == null) continue;
                nearest = hits[i].distance;
                best = ore;
            }
            return best != null && best.HasInfo ? best : null;
        }
    }
}
