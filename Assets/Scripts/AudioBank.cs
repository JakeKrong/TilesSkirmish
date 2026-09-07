using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Every sound in the game, played through a small voice pool so overlapping hits do not
    /// cut each other off. Clips are synthesised by TilesSkirmish > Regenerate Art and Audio.
    /// </summary>
    public class AudioBank : MonoBehaviour
    {
        public static AudioBank Instance { get; private set; }

        [Header("Interface")]
        public AudioClip uiMove;
        public AudioClip uiConfirm;
        public AudioClip uiCancel;

        [Header("Battle")]
        public AudioClip step;
        public AudioClip sword;
        public AudioClip bow;
        public AudioClip impact;
        public AudioClip fire;
        public AudioClip shield;
        public AudioClip teleport;
        public AudioClip death;

        [Header("Match")]
        public AudioClip turnWarning;
        public AudioClip matchStart;
        public AudioClip victory;
        public AudioClip defeat;

        [Range(0f, 1f)] public float volume = 0.75f;

        AudioSource[] voices;
        int nextVoice;

        void Awake()
        {
            Instance = this;

            voices = new AudioSource[5];
            for (int i = 0; i < voices.Length; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                voices[i] = source;
            }
        }

        static void Play(AudioClip clip, float pitch, float gain)
        {
            if (Instance == null || clip == null) return;

            AudioSource source = Instance.voices[Instance.nextVoice];
            Instance.nextVoice = (Instance.nextVoice + 1) % Instance.voices.Length;

            source.pitch = pitch;
            source.PlayOneShot(clip, Mathf.Clamp01(gain * Instance.volume));
        }

        static float Wobble()
        {
            return Random.Range(0.95f, 1.05f);
        }

        public static void PlayUiMove() { if (Instance != null) Play(Instance.uiMove, Wobble(), 0.5f); }
        public static void PlayUiConfirm() { if (Instance != null) Play(Instance.uiConfirm, 1f, 0.7f); }
        public static void PlayUiCancel() { if (Instance != null) Play(Instance.uiCancel, 1f, 0.6f); }

        public static void PlayStep() { if (Instance != null) Play(Instance.step, Wobble(), 0.55f); }
        public static void PlaySword() { if (Instance != null) Play(Instance.sword, Wobble(), 0.85f); }
        public static void PlayBow() { if (Instance != null) Play(Instance.bow, Wobble(), 0.8f); }
        public static void PlayImpact() { if (Instance != null) Play(Instance.impact, Wobble(), 0.85f); }

        /// <summary>
        /// Two fighters colliding over one tile. The impact clip a fourth lower and softer, because
        /// a shove is a collision and not a wound - at its own pitch this clip is what a blow
        /// landing sounds like, and the two must not be confused.
        /// </summary>
        public static void PlayShove() { if (Instance != null) Play(Instance.impact, Wobble() * 0.75f, 0.55f); }
        public static void PlayFire() { if (Instance != null) Play(Instance.fire, Wobble(), 0.9f); }
        public static void PlayShield() { if (Instance != null) Play(Instance.shield, Wobble(), 0.8f); }
        public static void PlayTeleport() { if (Instance != null) Play(Instance.teleport, Wobble(), 0.8f); }
        public static void PlayDeath() { if (Instance != null) Play(Instance.death, 1f, 0.9f); }

        public static void PlayTurnWarning() { if (Instance != null) Play(Instance.turnWarning, 1f, 0.5f); }
        public static void PlayMatchStart() { if (Instance != null) Play(Instance.matchStart, 1f, 0.9f); }
        public static void PlayVictory() { if (Instance != null) Play(Instance.victory, 1f, 0.95f); }
        public static void PlayDefeat() { if (Instance != null) Play(Instance.defeat, 1f, 0.9f); }
    }
}
