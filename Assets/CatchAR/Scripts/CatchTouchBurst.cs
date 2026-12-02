using UnityEngine;
namespace CatchAR
{
    public sealed class CatchTouchBurst : MonoBehaviour
    {
        RectTransform rect;
        CanvasGroup opacity;
        Vector2 start, travel;
        float elapsed, duration, spin, angle, gravity;
        bool confetti;

        public void Play(CanvasGroup group, Vector2 motion, float lifetime, float rotation = 0, float fall = 0)
        {
            rect = (RectTransform)transform;
            opacity = group;
            start = rect.anchoredPosition;
            angle = rect.localEulerAngles.z;
            travel = motion;
            duration = lifetime;
            spin = rotation;
            gravity = fall;
            confetti = fall > 0;
        }

        void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1 - (1 - t) * (1 - t);
            float pop = Mathf.Clamp01(t * 3);
            float overshoot = 1 + 2.7f * Mathf.Pow(pop - 1, 3) + 1.7f * Mathf.Pow(pop - 1, 2);
            rect.localScale = Vector3.one * Mathf.LerpUnclamped(.24f, 1f, overshoot);
            rect.anchoredPosition = start + travel * (confetti ? t : ease) - Vector2.up * (gravity * t * t);
            rect.localRotation = Quaternion.Euler(0, 0, angle + t * spin);
            opacity.alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(confetti ? .52f : .32f, 1, t));
            if (t >= 1) Destroy(gameObject);
        }
    }
}
