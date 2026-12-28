using MineYourBusiness.Core;
using TMPro;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // "-$40" that jumps out of a damaged ore and fades away.
    internal sealed class OrePopup : MonoBehaviour
    {
        private TextMeshPro text;
        private float age, scale;

        internal static void Show(Vector3 point, string message, Color color, float scale)
        {
            var popup = new GameObject("Ore popup").AddComponent<OrePopup>();
            // Beside the ore, so it does not cover the hologram above it.
            var view = Camera.main;
            popup.transform.position = point + (view ? view.transform.right * .45f : Vector3.zero) - Vector3.up * .1f;
            popup.scale = scale;
            popup.text = popup.gameObject.AddComponent<TextMeshPro>();
            popup.text.rectTransform.sizeDelta = new Vector2(6f, 1f);
            popup.text.alignment = TextAlignmentOptions.Center;
            popup.text.fontSize = 2.8f;
            GameFont.Apply(popup.text);
            popup.text.color = color;
            popup.text.text = message;
            popup.text.sortingOrder = 12;
            popup.transform.localScale = Vector3.zero;
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            if (age > 1.5f)
            {
                Destroy(gameObject);
                return;
            }
            transform.position += Vector3.up * (Time.deltaTime * .95f * (1f - age / 1.5f));
            float pop = Mathf.Min(1f, age / .12f) * (1f + .35f * Mathf.Clamp01(1f - age / .3f));
            transform.localScale = Vector3.one * (pop * scale);
            text.alpha = Mathf.Clamp01((1.5f - age) / .5f);
            if (Camera.main) transform.rotation = Camera.main.transform.rotation;
        }
    }
}
