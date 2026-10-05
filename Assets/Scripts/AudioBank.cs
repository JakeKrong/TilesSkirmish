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
        public AudioClip shove;
        public AudioClip fire;
        public AudioClip shield;
        public AudioClip teleport;
        public AudioClip death;
        public AudioClip arcane;
        public AudioClip volley;
        public AudioClip lightning;
        public AudioClip vanish;
        public AudioClip dash;
        public AudioClip bird;
        public AudioClip heal;

        [Tooltip("A relic foretold, and a relic lifted. Both are heard by the whole room: the " +
                 "relic's tile and its turn are announced to everyone, and so is its going.")]
        public AudioClip relicRise;
        public AudioClip relicTake;

        [Tooltip("The Warlock's two. Sourced rather than synthesised, so unlike every clip above " +
                 "these are not rebuilt by Regenerate Art and Audio - Wire Audio Bank still finds " +
                 "them by filename. Left empty they fall back inside AudioBank.Play rather than " +
                 "going silent, because a skill with no sound reads as an order that was dropped.")]
        public AudioClip eldritch;
        public AudioClip pact;

        [Header("Match")]
        public AudioClip turnWarning;
        public AudioClip matchStart;
        public AudioClip victory;
        public AudioClip defeat;
        public AudioClip mist;

        [Range(0f, 1f)] public float volume = 0.75f;

        AudioSource[] voices;
        int nextVoice;

        void Awake()
        {
            Instance = this;

            // Eight rather than five: a busy turn can now stack a step, two weapon sounds, a
            // skill, the hit, a death and the mist on one beat. A reused voice does not cut its
            // old one-shot, but setting its pitch for the new one bends the old one mid-play.
            voices = new AudioSource[8];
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

        public static void PlayUiMove() { if (Instance != null) Play(Instance.uiMove, Wobble(), 0.8f); }
        public static void PlayUiConfirm() { if (Instance != null) Play(Instance.uiConfirm, 1f, 0.7f); }
        public static void PlayUiCancel() { if (Instance != null) Play(Instance.uiCancel, 1f, 0.6f); }

        public static void PlayStep() { if (Instance != null) Play(Instance.step, Wobble(), 0.55f); }
        public static void PlayImpact() { if (Instance != null) Play(Instance.impact, Wobble(), 0.85f); }

        /// <summary>
        /// Two fighters colliding over one tile. Its own clip now: it used to be the impact clip
        /// dropped a fourth, which kept the shape of a blow landing - a bright crack over a
        /// saturated thud - and only moved it out of the way. A shove has no crack in it, because
        /// nothing gave way; see SoundDesign.Shove.
        /// </summary>
        public static void PlayShove() { if (Instance != null) Play(Instance.shove, Wobble(), 0.7f); }
        public static void PlayDeath() { if (Instance != null) Play(Instance.death, 1f, 0.9f); }

        /// <summary>Played only for the player who recovered - see MatchController.PlayImpactSounds.</summary>
        public static void PlayHeal() { if (Instance != null) Play(Instance.heal, 1f, 0.6f); }
        public static void PlayMist() { if (Instance != null) Play(Instance.mist, 1f, 0.75f); }

        /// <summary>Played straight, like the horns at the muster: a call is not a thing to wobble.</summary>
        public static void PlayRelicRise() { if (Instance != null) Play(Instance.relicRise, 1f, 0.7f); }
        public static void PlayRelicTake() { if (Instance != null) Play(Instance.relicTake, 1f, 0.8f); }

        /// <summary>The sound for an attack or skill, as named by its <see cref="SoundCue"/>.</summary>
        public static void Play(SoundCue cue)
        {
            AudioBank bank = Instance;
            if (bank == null) return;

            switch (cue)
            {
                case SoundCue.Blade: Play(bank.sword, Wobble(), 0.85f); break;
                case SoundCue.Arrow: Play(bank.bow, Wobble(), 0.8f); break;
                case SoundCue.Arcane: Play(bank.arcane, Wobble(), 0.8f); break;
                case SoundCue.Fire: Play(bank.fire, Wobble(), 0.9f); break;
                case SoundCue.Volley: Play(bank.volley, Wobble(), 0.85f); break;
                case SoundCue.Lightning: Play(bank.lightning, Wobble(), 0.9f); break;
                case SoundCue.Guard: Play(bank.shield, Wobble(), 0.8f); break;
                case SoundCue.Shadow: Play(bank.vanish, Wobble(), 0.8f); break;
                case SoundCue.Dash: Play(bank.dash, Wobble(), 0.75f); break;
                case SoundCue.Bird: Play(bank.bird, Wobble(), 0.75f); break;
                case SoundCue.Blink: Play(bank.teleport, Wobble(), 0.8f); break;

                // Played straight: at pitch, at full gain, and only wobbled when falling back.
                //
                // Every clip above is synthesised, fires constantly, and wobbles so repetition does
                // not turn mechanical. These two are authored, and both of those arguments invert.
                // A recognisable sound resampled a few percent either way each cast is a sound the
                // player never hears twice the same, and on a skill with a three-turn cooldown
                // there is no repetition to disguise - the wobble was only ever taking the edges
                // off something someone had already shaped.
                //
                // The fallbacks keep their wobble, because they are the synthesised clips doing
                // their usual job. They are near neighbours on purpose: the beam is lit like the
                // Mage's stroke, and the pact weapon is still a blade.
                case SoundCue.Eldritch:
                    if (bank.eldritch != null) Play(bank.eldritch, 1f, 1f);
                    else Play(bank.lightning, Wobble(), 0.9f);
                    break;
                case SoundCue.Pact:
                    if (bank.pact != null) Play(bank.pact, 1f, 1f);
                    else Play(bank.sword, Wobble(), 0.9f);
                    break;
            }
        }

        public static void PlayTurnWarning() { if (Instance != null) Play(Instance.turnWarning, 1f, 0.5f); }
        public static void PlayMatchStart() { if (Instance != null) Play(Instance.matchStart, 1f, 0.9f); }
        public static void PlayVictory() { if (Instance != null) Play(Instance.victory, 1f, 0.95f); }
        public static void PlayDefeat() { if (Instance != null) Play(Instance.defeat, 1f, 0.9f); }
    }
}
