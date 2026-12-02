using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CatchAR
{
    public sealed class CatchUiEffects : MonoBehaviour
    {
        public Sprite strokes, cross, pop, wow, crown;
        public Sprite[] confetti;
        public TMP_Text scoreStyle;
        static readonly Color[] Colors = { WarmPalette.Red, WarmPalette.Orange, WarmPalette.Peach, WarmPalette.Cream };

        public void Catch(Vector2 screenPoint, int points, bool special)
        {
            if (!((RectTransform)transform).rect.Contains(LocalPoint(screenPoint))) return;
            Vector2 point = LocalPoint(screenPoint);
            Sticker(cross, point, Vector2.zero, 154, .32f, WarmPalette.Cream, 35);
            Sticker(strokes, point, new Vector2(30, 18), 133, .44f, WarmPalette.Peach, -20);
            float side = point.x > 0 ? -1 : 1;
            float above = point.y > ((RectTransform)transform).rect.yMax - 210 ? -1 : 1;
            Sticker(special ? wow : pop, point + new Vector2(76 * side, 58 * above),
                new Vector2(25 * side, 77 * above), special ? 186 : 135, .63f, special ? WarmPalette.Orange : WarmPalette.Cream, 12 * side);
            Sprinkle(point, special ? 13 : 8, 24, 132, .62f, false);

            var delta = Element("Catch points", point + new Vector2(-40 * side, 40 * above), new Vector2(150, 69));
            var label = delta.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = scoreStyle.font;
            label.fontSharedMaterial = scoreStyle.fontSharedMaterial;
            label.fontSize = special ? 56 : 43;
            label.fontStyle = scoreStyle.fontStyle;
            label.alignment = TextAlignmentOptions.Center;
            label.color = special ? WarmPalette.Peach : WarmPalette.Cream;
            label.raycastTarget = false;
            label.text = "+" + points;
            Animate(delta, new Vector2(-13 * side, 112 * above), .8f);
        }

        public void Score(RectTransform counter, bool special)
        {
            Vector2 center = LocalPoint(RectTransformUtility.WorldToScreenPoint(null, counter.position));
            float side = counter.rect.width * .42f;
            for (int i = -1; i <= 1; i += 2)
            {
                var point = center + new Vector2(i * side, 0);
                Sticker(confetti[2], point, new Vector2(i * 83, 37), special ? 68 : 47, .46f, WarmPalette.Cream, i * 95);
                Sticker(confetti[0], point, new Vector2(i * 54, -44), 29, .41f, WarmPalette.Orange, i * 100);
            }
        }

        public void Finish(RectTransform window, bool success)
        {
            Vector2 center = LocalPoint(RectTransformUtility.WorldToScreenPoint(null, window.position));
            float side = window.rect.width * .35f;
            float rise = window.rect.height * .39f;
            var top = center + Vector2.up * rise;
            Sticker(crown, top, Vector2.up * 78, 162, 1.2f, WarmPalette.Peach, -17);
            Sticker(success ? wow : pop, top + new Vector2(side, -37), new Vector2(52, 48), 152, 1f, WarmPalette.Cream, 13);
            Sprinkle(top + Vector2.left * side, 16, 23, 280, 1.25f, true);
            Sprinkle(top + Vector2.right * side, 16, 23, 280, 1.25f, true);
        }

        public void Record(RectTransform badge)
        {
            Vector2 center = LocalPoint(RectTransformUtility.WorldToScreenPoint(null, badge.position));
            float edge = badge.rect.width * .46f;
            for (int direction = -1; direction <= 1; direction += 2)
            {
                var point = center + new Vector2(edge * direction, 0);
                Sticker(confetti[2], point, new Vector2(102 * direction, 67), 76, .93f, WarmPalette.Cream, direction * 105);
                Sticker(confetti[2], point, new Vector2(82 * direction, -47), 43, .76f, WarmPalette.Orange, direction * 72);
                Sprinkle(point, 11, 24, 136, .9f, false);
            }
        }

        void Sprinkle(Vector2 point, int count, float size, float spread, float lifetime, bool shower)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                if (shower) direction.y = Mathf.Abs(direction.y);
                Sticker(confetti[i % confetti.Length], point, direction * Random.Range(spread * .48f, spread),
                    size * Random.Range(.62f, 1.42f), lifetime * Random.Range(.72f, 1.12f),
                    Colors[i % Colors.Length], Random.Range(-230f, 230f), shower ? Random.Range(210f, 420f) : 0);
            }
        }

        Vector2 LocalPoint(Vector2 screenPoint)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screenPoint, null, out Vector2 point);
            return point;
        }

        void Sticker(Sprite sprite, Vector2 point, Vector2 travel, float width, float duration, Color color, float spin, float gravity = 0)
        {
            var rect = Element(sprite.name, point, new Vector2(width, width * sprite.rect.height / sprite.rect.width));
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            rect.localRotation = Quaternion.Euler(0, 0, Random.Range(-22f, 22f));
            Animate(rect, travel, duration, spin, gravity);
        }

        RectTransform Element(string name, Vector2 point, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchoredPosition = point;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * .24f;
            return rect;
        }

        static void Animate(RectTransform rect, Vector2 travel, float duration, float spin = 0, float gravity = 0)
        {
            var group = rect.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            rect.gameObject.AddComponent<CatchTouchBurst>().Play(group, travel, duration, spin, gravity);
        }
    }
}
