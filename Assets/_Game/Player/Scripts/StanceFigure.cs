using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player
{
    // The own miner above the health while the player crouches: the real model in the player's clothes, in the pose the
    // body has right now, so one can see at a glance that the steps are quiet. Nothing is there while the player stands.
    // Like the picture of the wardrobe it is taken in a small studio far from the world, with a camera and lamps of its
    // own, so it can be seen in the darkest cave. All of it is switched off while nobody crouches.
    internal sealed class StanceFigure
    {
        private const int Pixels = 256;
        private const float High = 400;      // metres above the world: over every cave and every water
        private const float Size = 128;      // units of the layout, the window is 900 high
        private const float Turn = 38;       // degrees the miner looks past the camera
        private const float Every = 1f / 30f;

        private readonly GameObject studio;
        private readonly MinerReflection twin;
        private readonly Camera camera;
        private readonly Light[] lamps;
        private readonly RenderTexture picture;
        private float shown, next;
        private int ticked = -1;

        internal static StanceFigure Create(Miner own)
        {
            var studio = new GameObject("Crouching miner (HUD)");
            studio.transform.position = Vector3.up * High;
            var twin = MinerReflection.Create(own, studio.transform, GameServices.World != null);
            if (twin == null)
            {
                Object.Destroy(studio);
                return null;
            }
            return new StanceFigure(studio, twin, own.Code);
        }

        private StanceFigure(GameObject studio, MinerReflection twin, string code)
        {
            this.studio = studio;
            this.twin = twin;
            twin.Miner.Apply(code);
            twin.Miner.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, Turn, 0f));

            picture = new RenderTexture(Pixels, Pixels, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Crouching miner" };
            var holder = new GameObject("Camera");
            holder.transform.SetParent(studio.transform, false);
            holder.transform.SetLocalPositionAndRotation(new Vector3(0f, .92f, 3.7f), Quaternion.LookRotation(new Vector3(0f, -.07f, -1f)));
            camera = holder.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 24f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 8f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.allowHDR = false;
            camera.targetTexture = picture;
            var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.volumeLayerMask = 0;
            lamps = new[]
            {
                Lamp(new Vector3(1.6f, 2.4f, 2.4f), new Color(1f, .93f, .82f), 14f),
                Lamp(new Vector3(-2.2f, 1.3f, 1.8f), new Color(.72f, .84f, 1f), 7f),
                Lamp(new Vector3(-.8f, 2.2f, -1.9f), new Color(1f, .72f, .38f), 9f)
            };
            studio.SetActive(false);
        }

        private Light Lamp(Vector3 place, Color colour, float strength)
        {
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(studio.transform, false);
            lamp.transform.localPosition = place;
            lamp.type = LightType.Point;
            lamp.color = colour;
            lamp.intensity = strength;
            lamp.range = 8f;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
            return lamp;
        }

        internal void Wear(string code) => twin.Miner.Apply(code);

        // Once per frame, after the own body is posed.
        internal void Tick(bool crouching, float dt)
        {
            ticked = Time.frameCount;
            shown = Mathf.MoveTowards(shown, crouching ? 1f : 0f, dt * 5f);
            bool on = shown > 0f;
            if (studio.activeSelf != on)
            {
                studio.SetActive(on);
                next = 0f;
            }
            if (!on || Hud.Hidden || Time.unscaledTime < next) return;
            next = Time.unscaledTime + Every;
            Take();
        }

        private void Take()
        {
            twin.Copy();
            twin.Show(true);
            foreach (var lamp in lamps) lamp.enabled = true;
            try { camera.Render(); }
            finally
            {
                foreach (var lamp in lamps) lamp.enabled = false;
                twin.Show(false);
            }
        }

        // From OnGUI. left and below: the left edge and the top edge of what is under the miner, in pixels.
        internal void Draw(float left, float below, float visible)
        {
            // No tick: the body lies, sleeps or is held by something, and the picture is an old one.
            if (shown <= 0f || below <= 0f || Time.frameCount - ticked > 1 || Event.current.type != EventType.Repaint) return;
            float unit = Stone.Unit;
            var colour = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, shown) * visible);
            GUI.DrawTexture(new Rect(left, below - (Size + 2f) * unit, Size * unit, Size * unit), picture, ScaleMode.StretchToFill, true);
            GUI.color = colour;
        }

        internal void Dispose()
        {
            twin.Dispose();
            camera.targetTexture = null;
            picture.Release();
            Object.Destroy(picture);
            Object.Destroy(studio);
        }
    }
}
