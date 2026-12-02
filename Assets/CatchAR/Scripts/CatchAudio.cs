using UnityEngine;

namespace CatchAR
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class CatchAudio : MonoBehaviour
    {
        public AudioClip[] buttons, catches, bonuses;
        public AudioClip tick, urgentTick, countdown, start, timeUp, allCaught;

        AudioSource source;
        int lastButton = -1, lastCatch = -1, lastBonus = -1;

        void Awake() => source = GetComponent<AudioSource>();

        public void Button() => PlayVariant(buttons, ref lastButton, .38f);

        public void Catch(bool special)
        {
            if (special) PlayVariant(bonuses, ref lastBonus, .46f);
            else PlayVariant(catches, ref lastCatch, .46f);
        }

        public void Countdown() => Play(countdown, .36f);
        public void StartRound() => Play(start, .48f);
        public void Tick(bool urgent) => Play(urgent ? urgentTick : tick, urgent ? .27f : .15f);
        public void Finish(bool completedHunt) => Play(completedHunt ? allCaught : timeUp, .47f);

        void PlayVariant(AudioClip[] clips, ref int previous, float volume)
        {
            if (clips == null || clips.Length == 0) return;
            int index = Random.Range(0, clips.Length - (previous >= 0 && clips.Length > 1 ? 1 : 0));
            if (previous >= 0 && clips.Length > 1 && index >= previous) index++;
            previous = index;
            Play(clips[index], volume);
        }

        void Play(AudioClip clip, float volume)
        {
            if (source != null && clip != null) source.PlayOneShot(clip, volume);
        }
    }
}
