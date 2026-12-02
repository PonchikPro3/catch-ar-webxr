using UnityEngine;

namespace CatchAR
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class CatchAudio : MonoBehaviour
    {
        public AudioClip button, pickup;
        public AudioClip tick, urgentTick, countdown, start, victory;

        AudioSource source;

        void Awake() => source = GetComponent<AudioSource>();

        public void Button() => Play(button, .85f);
        public void Catch() => Play(pickup, .46f);

        public void Countdown() => Play(countdown, .36f);
        public void StartRound() => Play(start, .48f);
        public void Tick(bool urgent) => Play(urgent ? urgentTick : tick, urgent ? .27f : .15f);
        public void Finish() => Play(victory, .62f);

        void Play(AudioClip clip, float volume)
        {
            if (source != null && clip != null) source.PlayOneShot(clip, volume);
        }
    }
}
