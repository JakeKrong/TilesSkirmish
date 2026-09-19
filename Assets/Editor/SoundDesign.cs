using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Every sound effect in the game, synthesised from scratch and written straight to WAV.
///
/// The first pass was additive tones and one-pole-smoothed noise with an exponential fade, and it
/// sounded like a handheld from 1989 - square-wave fanfares, a sword that was a hiss and a beep.
/// Nothing was wrong with the idea of synthesising, only with the toolkit. These are the pieces
/// that close most of the gap to recorded foley:
///
/// - <b>Resonant filters</b> (RBJ biquads, swept over time). Real whooshes, crunches and fire are
///   noise with a moving spectral peak; a one-pole smoother cannot make a peak at all.
/// - <b>Modal synthesis</b> for anything struck. Metal, wood and bells ring at partials that are
///   not whole multiples of the fundamental, and that inharmonicity is most of what makes a clang
///   read as steel rather than as a tone.
/// - <b>Karplus-Strong</b> for strings, because a bowstring is a plucked string and there is no
///   cheaper way to sound like one.
/// - <b>Additive brass</b> whose brightness swells on the attack, which is what makes a horn blat
///   instead of beep.
/// - <b>A small Schroeder reverb</b>, so a sound sits in a space instead of stopping dead.
///
/// It is all seeded: every clip draws from its own xorshift stream keyed on its file name, so
/// regenerating twice produces identical bytes and adding a clip never reshuffles another one's
/// noise. That is the "run it twice, zero diff" rule in CLAUDE.md.
/// </summary>
public static class SoundDesign
{
    const string AudioDir = "Assets/Audio";

    public static AudioClip[] SynthesiseAll()
    {
        return new[]
        {
            Save("sfx_ui_move", UiMove),
            Save("sfx_ui_confirm", UiConfirm),
            Save("sfx_ui_cancel", UiCancel),
            Save("sfx_step", Step),
            Save("sfx_sword", Sword),
            Save("sfx_bow", Bow),
            Save("sfx_impact", Impact),
            Save("sfx_fire", Fire),
            Save("sfx_shield", Shield),
            Save("sfx_teleport", Teleport),
            Save("sfx_death", Death),
            Save("sfx_turn", TurnWarning),
            Save("sfx_start", MatchStart),
            Save("sfx_victory", Victory),
            Save("sfx_defeat", Defeat),
            Save("sfx_arcane", Arcane),
            Save("sfx_volley", Volley),
            Save("sfx_lightning", Lightning),
            Save("sfx_vanish", Vanish),
            Save("sfx_dash", Dash),
            Save("sfx_bird", Bird),
            Save("sfx_mist", Mist),
            Save("sfx_heal", Heal),
        };
    }

    // ================================================================ interface

    /// <summary>A soft wooden tick. It fires on every cursor step, so it has to be nearly nothing.</summary>
    static Synth UiMove(Synth s)
    {
        s.Init(0.09f);
        var l = s.Layer();
        Dsp.Modal(l, s.Rng, 0f, 1900f, new[] { 1f, 2.71f }, new[] { 1f, 0.35f }, new[] { 0.018f, 0.008f }, 0.6f);
        Dsp.NoiseBurst(l, s.Rng, 0f, 0.0005f, 0.003f, 0.2f);
        Dsp.Filter(l, Dsp.Kind.HighPass, 400f, 0.7f);
        Dsp.Filter(l, Dsp.Kind.LowPass, 6000f, 0.7f);
        s.Add(l, 1f);
        return s.Finish(0.45f);
    }

    /// <summary>Two marimba notes a fifth apart, rising - "yes".</summary>
    static Synth UiConfirm(Synth s)
    {
        s.Init(0.85f);
        var l = s.Layer();
        Marimba(l, s.Rng, 0.000f, 659f, 0.8f, 1f);
        Marimba(l, s.Rng, 0.075f, 988f, 1.0f, 1f);
        s.Add(l, 1f);
        s.Reverb(0.4f, 0.5f, 0.18f);
        return s.Finish(0.6f);
    }

    /// <summary>
    /// The same instrument falling a fourth and damped, so the pair reads as one vocabulary with
    /// the answer reversed rather than as two unrelated noises.
    /// </summary>
    static Synth UiCancel(Synth s)
    {
        s.Init(0.5f);
        var l = s.Layer();
        Marimba(l, s.Rng, 0.00f, 440f, 0.9f, 0.4f);
        Marimba(l, s.Rng, 0.07f, 330f, 1.0f, 0.4f);
        Dsp.Filter(l, Dsp.Kind.LowPass, 2500f, 0.7f);
        s.Add(l, 1f);
        s.Reverb(0.3f, 0.6f, 0.12f);
        return s.Finish(0.5f);
    }

    // ================================================================ movement

    /// <summary>Two footfalls on packed earth: a heel thud under a gritty crunch.</summary>
    static Synth Step(Synth s)
    {
        s.Init(0.34f);
        var thud = s.Layer();
        var crunch = s.Layer();
        Footfall(thud, crunch, s.Rng, 0.00f, 1.0f);
        Footfall(thud, crunch, s.Rng, 0.15f, 0.7f);
        Dsp.Filter(crunch, Dsp.Kind.BandPass, 1600f, 0.8f);
        Dsp.Filter(crunch, Dsp.Kind.LowPass, 5000f, 0.7f);
        s.Add(thud, 1f);
        s.Add(crunch, 0.6f);
        return s.Finish(0.7f);
    }

    /// <summary>Swift Step: a fast rush of air with the feet barely touching down under it.</summary>
    static Synth Dash(Synth s)
    {
        s.Init(0.5f);
        var air = s.Layer();
        Dsp.NoiseBurst(air, s.Rng, 0f, 0.07f, 0.06f, 1f);
        Dsp.Filter(air, Dsp.Kind.BandPass, t => t < 0.08f
            ? Dsp.Sweep(t, 0f, 0.08f, 400f, 3000f)
            : Dsp.Sweep(t, 0.08f, 0.25f, 3000f, 800f), 1.4f);
        Dsp.Filter(air, Dsp.Kind.LowPass, 5000f, 0.7f);
        s.Add(air, 1f);

        var thud = s.Layer();
        var crunch = s.Layer();
        Footfall(thud, crunch, s.Rng, 0.02f, 0.35f);
        Footfall(thud, crunch, s.Rng, 0.09f, 0.30f);
        Footfall(thud, crunch, s.Rng, 0.16f, 0.25f);
        Dsp.Filter(crunch, Dsp.Kind.BandPass, 1800f, 0.8f);
        s.Add(thud, 1f);
        s.Add(crunch, 0.6f);
        return s.Finish(0.7f);
    }

    /// <summary>
    /// Shadowstep. A puff of smoke closing in - the filter sweeps down, the way the shroud on the
    /// board draws in on the caster - with a pitch falling away under it.
    /// </summary>
    static Synth Vanish(Synth s)
    {
        s.Init(1.0f);
        var puff = s.Layer();
        Dsp.NoiseBurst(puff, s.Rng, 0f, 0.08f, 0.15f, 1f);
        Dsp.Filter(puff, Dsp.Kind.LowPass, t => Dsp.Sweep(t, 0f, 0.5f, 4000f, 350f), 0.9f);
        s.Add(puff, 0.9f);

        var drop = s.Layer();
        Dsp.Osc(drop, 0f, 0.5f, 520f, 130f, 0.25f, 0.02f, 0.2f);
        Dsp.Osc(drop, 0f, 0.5f, 787f, 195f, 0.12f, 0.02f, 0.2f);
        s.Add(drop, 1f);

        s.Reverb(0.7f, 0.6f, 0.3f);
        return s.Finish(0.65f);
    }

    static Synth Teleport(Synth s)
    {
        s.Init(1.1f);
        var shimmer = s.Layer();
        for (int k = 0; k < 6; k++)
        {
            float f = 500f * Mathf.Pow(1.25f, k);
            Dsp.Osc(shimmer, k * 0.04f, 0.5f, f, f * 2f, 0.3f, 0.03f, 0.2f);
        }
        s.Add(shimmer, 1f);

        var air = s.Layer();
        Dsp.NoiseBurst(air, s.Rng, 0f, 0.2f, 0.25f, 1f);
        Dsp.Filter(air, Dsp.Kind.BandPass, t => Dsp.Sweep(t, 0f, 0.5f, 800f, 5000f), 3f);
        s.Add(air, 0.3f);

        s.Reverb(0.7f, 0.3f, 0.3f);
        return s.Finish(0.7f);
    }

    // ================================================================ weapons

    /// <summary>
    /// A blade: the swing's whoosh rising through the band, then steel on steel. The clang is a
    /// struck bar - partials at 2.76 and 5.40 times the fundamental, not at 2 and 3 - with one mode
    /// doubled a hair sharp so the two beat against each other the way a real blade shimmers.
    /// </summary>
    static Synth Sword(Synth s)
    {
        s.Init(1.0f);
        var swing = s.Layer();
        Dsp.NoiseBurst(swing, s.Rng, 0f, 0.10f, 0.03f, 1f);
        Dsp.Filter(swing, Dsp.Kind.BandPass, t => Dsp.Sweep(t, 0f, 0.12f, 500f, 2600f), 1.2f);
        s.Add(swing, 0.55f);

        var steel = s.Layer();
        Dsp.Modal(steel, s.Rng, 0.11f, 540f,
            new[] { 1f, 2.76f, 5.40f, 8.93f, 13.34f, 1.004f },
            new[] { 1f, 0.6f, 0.35f, 0.15f, 0.06f, 0.6f },
            new[] { 0.25f, 0.16f, 0.10f, 0.06f, 0.04f, 0.25f }, 0.7f);
        var click = s.Layer();
        Dsp.NoiseBurst(click, s.Rng, 0.11f, 0.0003f, 0.006f, 0.9f);
        Dsp.Filter(click, Dsp.Kind.BandPass, 3000f, 0.8f);
        s.Add(steel, 1f);
        s.Add(click, 0.6f);

        s.Reverb(0.35f, 0.4f, 0.14f);
        return s.Finish(0.85f);
    }

    /// <summary>A plucked bowstring, the thump of the stave, and the arrow leaving - pitch falling as it goes.</summary>
    static Synth Bow(Synth s)
    {
        s.Init(0.6f);
        var str = s.Layer();
        Dsp.Pluck(str, s.Rng, 0f, 105f, 0.18f, 2, 1f);
        Dsp.Osc(str, 0f, 0.15f, 80f, 55f, 0.5f, 0.001f, 0.04f);
        Dsp.Filter(str, Dsp.Kind.LowPass, 1800f, 0.8f);
        s.Add(str, 0.9f);

        var flight = s.Layer();
        Arrow(flight, s.Rng, 0.03f, 2200f, 900f, 0.32f);
        s.Add(flight, 0.5f);
        return s.Finish(0.9f);
    }

    /// <summary>
    /// Volley: three strings loosed a beat apart, the arrows passing overhead, then landing in a
    /// scatter of thunks. The last part is what tells it apart from a single shot at a glance.
    /// </summary>
    static Synth Volley(Synth s)
    {
        s.Init(1.3f);
        var str = s.Layer();
        Dsp.Pluck(str, s.Rng, 0.000f, 110f, 0.16f, 2, 0.8f);
        Dsp.Pluck(str, s.Rng, 0.045f, 123f, 0.16f, 2, 0.7f);
        Dsp.Pluck(str, s.Rng, 0.085f, 98f, 0.16f, 2, 0.7f);
        Dsp.Filter(str, Dsp.Kind.LowPass, 1800f, 0.8f);
        s.Add(str, 0.8f);

        var flight = s.Layer();
        for (int k = 0; k < 4; k++)
            Arrow(flight, s.Rng, 0.20f + k * 0.07f, 2600f - k * 150f, 1000f, 0.35f);
        s.Add(flight, 0.3f);

        var land = s.Layer();
        var bite = s.Layer();
        float[] at = { 0.78f, 0.84f, 0.90f, 0.97f };
        for (int k = 0; k < at.Length; k++)
        {
            Dsp.Osc(land, at[k], 0.08f, 180f, 90f, 0.5f, 0.001f, 0.02f);
            Dsp.NoiseBurst(bite, s.Rng, at[k], 0.0005f, 0.01f, 0.4f);
        }
        Dsp.Filter(bite, Dsp.Kind.BandPass, 900f, 1f);
        s.Add(land, 1f);
        s.Add(bite, 1f);

        s.Reverb(0.4f, 0.5f, 0.15f);
        return s.Finish(0.8f);
    }

    /// <summary>
    /// The Mage's staff. Frequency modulation whose index collapses as it falls - the classic zap -
    /// with a few sparks above it, so the basic attack sounds like magic rather than like a bow.
    /// </summary>
    static Synth Arcane(Synth s)
    {
        s.Init(0.7f);
        var zap = s.Layer();
        Dsp.Fm(zap, 0f, 0.35f, 1200f, 500f, 1.5f, 3.5f, 0.08f, 1f, 0.005f, 0.12f);
        Dsp.Filter(zap, Dsp.Kind.LowPass, 7000f, 0.7f);
        s.Add(zap, 0.8f);

        var sparks = s.Layer();
        for (int k = 0; k < 5; k++)
            Dsp.Osc(sparks, s.Rng.Range(0f, 0.15f), 0.1f, s.Rng.Range(3000f, 6000f), s.Rng.Range(3000f, 6000f),
                0.15f, 0.002f, 0.03f);
        s.Add(sparks, 1f);

        var air = s.Layer();
        Dsp.NoiseBurst(air, s.Rng, 0f, 0.03f, 0.1f, 1f);
        Dsp.Filter(air, Dsp.Kind.BandPass, 3500f, 1.5f);
        s.Add(air, 0.2f);

        s.Reverb(0.5f, 0.3f, 0.22f);
        return s.Finish(0.75f);
    }

    /// <summary>A blow landing: a saturated body thud, the slap of cloth and flesh, and a bright crack on top.</summary>
    static Synth Impact(Synth s)
    {
        s.Init(0.4f);
        var body = s.Layer();
        Dsp.Osc(body, 0f, 0.25f, 130f, 45f, 1f, 0.001f, 0.06f);
        Dsp.Saturate(body, 2.5f);
        s.Add(body, 1f);

        var smack = s.Layer();
        Dsp.NoiseBurst(smack, s.Rng, 0f, 0.001f, 0.03f, 1f);
        Dsp.Filter(smack, Dsp.Kind.LowPass, 2000f, 0.7f);
        s.Add(smack, 0.7f);

        var crack = s.Layer();
        Dsp.NoiseBurst(crack, s.Rng, 0f, 0.0002f, 0.006f, 1f);
        Dsp.Filter(crack, Dsp.Kind.HighPass, 3500f, 0.7f);
        s.Add(crack, 0.35f);

        s.Reverb(0.25f, 0.5f, 0.08f);
        return s.Finish(0.85f);
    }

    // ================================================================ skills

    /// <summary>
    /// Fireball: the whoomph of ignition (a lowpass flung open and closing again), a rumble and a
    /// sub drop underneath, and embers crackling on after the flash - the board's fire burns down
    /// over most of the beat, so the sound lingers with it.
    /// </summary>
    static Synth Fire(Synth s)
    {
        s.Init(1.4f);
        var whoomph = s.Layer();
        Dsp.NoiseBurst(whoomph, s.Rng, 0f, 0.09f, 0.18f, 1f);
        Dsp.Filter(whoomph, Dsp.Kind.LowPass, t => t < 0.1f
            ? Dsp.Sweep(t, 0f, 0.1f, 250f, 3200f)
            : Dsp.Sweep(t, 0.1f, 0.6f, 3200f, 600f), 0.9f);
        s.Add(whoomph, 1f);

        var rumble = s.Layer();
        Dsp.NoiseBurst(rumble, s.Rng, 0f, 0.02f, 0.45f, 1f);
        Dsp.Filter(rumble, Dsp.Kind.LowPass, 140f, 0.7f);
        Dsp.Filter(rumble, Dsp.Kind.LowPass, 140f, 0.7f);
        s.Add(rumble, 2.5f);

        var sub = s.Layer();
        Dsp.Osc(sub, 0f, 0.8f, 70f, 35f, 0.6f, 0.01f, 0.25f);
        Dsp.Saturate(sub, 1.8f);
        s.Add(sub, 1f);

        var embers = s.Layer();
        Dsp.Crackle(embers, s.Rng, 0.05f, 1.1f, 90f, 1f, 0.35f, 0.0015f);
        Dsp.Filter(embers, Dsp.Kind.BandPass, 3000f, 0.7f);
        s.Add(embers, 0.5f);

        s.Reverb(0.5f, 0.5f, 0.18f);
        return s.Finish(0.9f);
    }

    /// <summary>
    /// Wayward Bolt: a split-second broadband crack, the sizzle of the strike, and thunder rolling
    /// in behind it. The roll is the noise's loudness wandering at a few hertz - thunder is many
    /// echoes arriving out of order, not one decaying boom.
    /// </summary>
    static Synth Lightning(Synth s)
    {
        s.Init(2.4f);
        var crack = s.Layer();
        Dsp.NoiseBurst(crack, s.Rng, 0f, 0.0002f, 0.02f, 1f);
        Dsp.Filter(crack, Dsp.Kind.HighPass, 700f, 0.7f);
        Dsp.Filter(crack, Dsp.Kind.LowPass, 7000f, 0.7f);
        Dsp.Saturate(crack, 4f);
        s.Add(crack, 0.6f);

        var sizzle = s.Layer();
        Dsp.Crackle(sizzle, s.Rng, 0f, 0.35f, 1500f, 1f, 0.12f, 0.0008f);
        Dsp.Filter(sizzle, Dsp.Kind.BandPass, 3500f, 0.8f);
        s.Add(sizzle, 0.25f);

        var thunder = s.Layer();
        Dsp.NoiseBurst(thunder, s.Rng, 0.03f, 0.05f, 0.6f, 1f);
        Dsp.Roll(thunder, s.Rng, 6f, 0.3f);
        Dsp.Filter(thunder, Dsp.Kind.LowPass, t => Dsp.Sweep(t, 0.03f, 1.2f, 900f, 120f), 0.7f);
        s.Add(thunder, 3f);

        var sub = s.Layer();
        Dsp.Osc(sub, 0.02f, 1.2f, 55f, 30f, 0.5f, 0.02f, 0.4f);
        s.Add(sub, 1f);

        s.Reverb(0.85f, 0.5f, 0.28f);
        return s.Finish(0.9f);
    }

    /// <summary>
    /// Shield Wall: a shield slammed into place - a circular plate's partials, which crowd much
    /// closer together than a bar's, so it thunks and rings rather than singing - a rattle of kit,
    /// and a low hum swelling under it for the guard that holds.
    /// </summary>
    static Synth Shield(Synth s)
    {
        s.Init(1.3f);
        var plate = s.Layer();
        Dsp.Modal(plate, s.Rng, 0f, 190f,
            new[] { 1f, 1.59f, 2.14f, 2.30f, 2.65f, 2.92f, 3.16f, 3.50f, 4.15f },
            new[] { 1f, 0.8f, 0.7f, 0.6f, 0.5f, 0.45f, 0.4f, 0.3f, 0.25f },
            new[] { 0.5f, 0.4f, 0.35f, 0.3f, 0.25f, 0.22f, 0.2f, 0.15f, 0.12f }, 0.8f);
        s.Add(plate, 1f);

        var strike = s.Layer();
        Dsp.NoiseBurst(strike, s.Rng, 0f, 0.0003f, 0.01f, 0.8f);
        Dsp.Filter(strike, Dsp.Kind.LowPass, 2500f, 0.7f);
        s.Add(strike, 1f);

        var rattle = s.Layer();
        Dsp.Crackle(rattle, s.Rng, 0.01f, 0.12f, 600f, 0.5f, 0.05f, 0.001f);
        Dsp.Filter(rattle, Dsp.Kind.BandPass, 2500f, 0.9f);
        s.Add(rattle, 0.3f);

        var hum = s.Layer();
        Dsp.Osc(hum, 0f, 0.9f, 110f, 110f, 0.25f, 0.15f, 0.4f);
        Dsp.Osc(hum, 0f, 0.9f, 165f, 165f, 0.15f, 0.15f, 0.4f);
        s.Add(hum, 1f);

        s.Reverb(0.5f, 0.4f, 0.2f);
        return s.Finish(0.8f);
    }

    /// <summary>Scouting Bird: a few wingbeats taking off, then two chirps from somewhere above.</summary>
    static Synth Bird(Synth s)
    {
        s.Init(1.1f);
        var wings = s.Layer();
        for (int k = 0; k < 5; k++)
            Dsp.NoiseBurst(wings, s.Rng, k * 0.085f, 0.008f, 0.025f, 1f - 0.12f * k);
        Dsp.Filter(wings, Dsp.Kind.LowPass, 1100f, 0.7f);
        s.Add(wings, 1f);

        var song = s.Layer();
        Dsp.Chirp(song, 0.50f, 0.07f, 2600f, 4200f, 3000f, 0.35f);
        Dsp.Chirp(song, 0.62f, 0.09f, 2800f, 4600f, 3200f, 0.35f);
        s.Add(song, 1f);

        s.Reverb(0.45f, 0.4f, 0.15f);
        return s.Finish(0.7f);
    }

    /// <summary>Holding and recovering: three quick soft chimes climbing. Only ever played to the healed player.</summary>
    static Synth Heal(Synth s)
    {
        s.Init(1.4f);
        var l = s.Layer();
        float[] notes = { 784f, 988f, 1175f };
        for (int k = 0; k < notes.Length; k++)
        {
            float t = k * 0.07f;
            Dsp.Osc(l, t, 0.8f, notes[k], notes[k], 0.5f, 0.004f, 0.35f);
            Dsp.Osc(l, t, 0.5f, notes[k] * 2f, notes[k] * 2f, 0.15f, 0.004f, 0.15f);
            Dsp.Osc(l, t, 0.3f, notes[k] * 3.01f, notes[k] * 3.01f, 0.06f, 0.004f, 0.08f);
        }
        s.Add(l, 1f);
        s.Reverb(0.6f, 0.3f, 0.3f);
        return s.Finish(0.55f);
    }

    /// <summary>
    /// The mists closing in: wind through two resonances that wander independently, over a low
    /// detuned drone. Swells slowly on purpose - it is a threat arriving, not a hit.
    /// </summary>
    static Synth Mist(Synth s)
    {
        s.Init(3.0f);
        var wind = s.Layer();
        Dsp.NoiseBurst(wind, s.Rng, 0f, 0.7f, 0.9f, 1f);
        var gust = (float[])wind.Clone();
        Dsp.Filter(wind, Dsp.Kind.BandPass, t => 350f + 250f * Mathf.Sin(2f * Mathf.PI * 0.6f * t), 2.5f);
        Dsp.Filter(gust, Dsp.Kind.BandPass, t => 700f + 300f * Mathf.Sin(2f * Mathf.PI * 0.45f * t + 1f), 3f);

        // A bandpass's skirts fall only 6 dB an octave, so left alone the wind kept a hiss that
        // reached the top of the spectrum. Wind has no top end; cut it.
        Dsp.Filter(wind, Dsp.Kind.LowPass, 2000f, 0.7f);
        Dsp.Filter(gust, Dsp.Kind.LowPass, 2000f, 0.7f);
        s.Add(wind, 1f);
        s.Add(gust, 0.6f);

        var drone = s.Layer();
        Dsp.Osc(drone, 0f, 2.3f, 55f, 55f, 0.35f, 0.6f, 1.0f);
        Dsp.Osc(drone, 0f, 2.3f, 55.8f, 55.8f, 0.35f, 0.6f, 1.0f);
        Dsp.Osc(drone, 0f, 2.3f, 82.4f, 82.4f, 0.25f, 0.6f, 1.0f);
        s.Add(drone, 1f);

        s.Reverb(0.9f, 0.6f, 0.3f);
        return s.Finish(0.7f);
    }

    // ================================================================ death and the match

    /// <summary>A body going down in armour - thud, clatter, second thud - and a low bell tolling once.</summary>
    static Synth Death(Synth s)
    {
        s.Init(2.8f);
        var fall = s.Layer();
        Dsp.Osc(fall, 0.00f, 0.3f, 110f, 40f, 1.0f, 0.001f, 0.08f);
        Dsp.Osc(fall, 0.20f, 0.3f, 95f, 38f, 0.6f, 0.001f, 0.07f);
        Dsp.Saturate(fall, 2f);
        s.Add(fall, 1f);

        var kit = s.Layer();
        Dsp.Modal(kit, s.Rng, 0.02f, 620f, new[] { 1f, 2.76f, 5.4f }, new[] { 1f, 0.6f, 0.4f },
            new[] { 0.1f, 0.06f, 0.04f }, 0.35f);
        Dsp.Crackle(kit, s.Rng, 0.20f, 0.15f, 400f, 0.4f, 0.05f, 0.001f);
        Dsp.Filter(kit, Dsp.Kind.LowPass, 4500f, 0.7f);
        s.Add(kit, 1f);

        var toll = s.Layer();
        Bell(toll, s.Rng, 0.12f, 147f, 0.45f, 0.9f);
        s.Add(toll, 1f);

        s.Reverb(0.75f, 0.5f, 0.28f);
        return s.Finish(0.85f);
    }

    /// <summary>Two strikes of a small high bell - hurry.</summary>
    static Synth TurnWarning(Synth s)
    {
        s.Init(1.2f);
        var l = s.Layer();
        Bell(l, s.Rng, 0.0f, 1175f, 0.6f, 0.35f);
        Bell(l, s.Rng, 0.2f, 1175f, 0.5f, 0.35f);
        s.Add(l, 1f);
        s.Reverb(0.4f, 0.4f, 0.15f);
        return s.Finish(0.5f);
    }

    /// <summary>Three war-drum hits and two horns a fifth apart.</summary>
    static Synth MatchStart(Synth s)
    {
        s.Init(2.7f);
        var drums = s.Layer();
        Drum(drums, s.Rng, 0.00f, 95f, 62f, 0.18f, 1.0f);
        Drum(drums, s.Rng, 0.30f, 95f, 62f, 0.18f, 0.8f);
        Drum(drums, s.Rng, 0.45f, 95f, 62f, 0.18f, 1.0f);
        s.Add(drums, 1f);

        var horns = s.Layer();
        Dsp.Brass(horns, 0.45f, 1.3f, 146.8f, 0.6f, 1f);
        Dsp.Brass(horns, 0.45f, 1.3f, 220f, 0.4f, 1f);
        Dsp.Filter(horns, Dsp.Kind.LowPass, 3500f, 0.7f);
        s.Add(horns, 1f);

        s.Reverb(0.8f, 0.45f, 0.3f);
        return s.Finish(0.85f);
    }

    /// <summary>A brass pickup of three quick notes into a held C major chord, with timpani and a cymbal.</summary>
    static Synth Victory(Synth s)
    {
        s.Init(2.9f);
        var brass = s.Layer();
        for (int k = 0; k < 3; k++) Dsp.Brass(brass, k * 0.13f, 0.11f, 392f, 0.45f, 1f);
        float[] chord = { 261.6f, 329.6f, 392f, 523.3f };
        for (int k = 0; k < chord.Length; k++) Dsp.Brass(brass, 0.40f, 1.4f, chord[k], 0.32f, 1f);
        Dsp.Filter(brass, Dsp.Kind.LowPass, 4500f, 0.7f);
        s.Add(brass, 1f);

        var perc = s.Layer();
        Drum(perc, s.Rng, 0.40f, 98f, 90f, 0.5f, 0.8f);
        var cymbal = s.Layer();
        Dsp.NoiseBurst(cymbal, s.Rng, 0.40f, 0.005f, 0.9f, 1f);
        Dsp.Filter(cymbal, Dsp.Kind.HighPass, 5000f, 0.7f);
        s.Add(perc, 1f);
        s.Add(cymbal, 0.08f);

        s.Reverb(0.8f, 0.4f, 0.3f);
        return s.Finish(0.9f);
    }

    /// <summary>A muted horn sinking A, G#, F over a low drone and one soft drum.</summary>
    static Synth Defeat(Synth s)
    {
        s.Init(3.0f);
        var horn = s.Layer();
        Dsp.Brass(horn, 0.0f, 0.55f, 220f, 0.5f, 0.45f);
        Dsp.Brass(horn, 0.5f, 0.55f, 207.65f, 0.5f, 0.45f);
        Dsp.Brass(horn, 1.0f, 1.1f, 174.6f, 0.55f, 0.45f);
        Dsp.Brass(horn, 1.0f, 1.1f, 87.3f, 0.35f, 0.35f);
        Dsp.Filter(horn, Dsp.Kind.LowPass, 1800f, 0.7f);
        s.Add(horn, 1f);

        var drum = s.Layer();
        Drum(drum, s.Rng, 1.0f, 80f, 55f, 0.3f, 0.6f);
        s.Add(drum, 1f);

        s.Reverb(0.85f, 0.6f, 0.32f);
        return s.Finish(0.8f);
    }

    // ================================================================ instruments

    /// <summary>A marimba bar: partials near 1, 3.9 and 9.2, and a mallet click. <paramref name="ring"/> scales the decay.</summary>
    static void Marimba(float[] b, Rng rng, float start, float f, float amp, float ring)
    {
        Dsp.Modal(b, rng, start, f, new[] { 1f, 3.93f, 9.2f }, new[] { 1f, 0.25f, 0.08f },
            new[] { 0.28f * ring, 0.07f * ring, 0.03f * ring }, amp);
        Dsp.NoiseBurst(b, rng, start, 0.0003f, 0.004f, 0.15f * amp);
    }

    /// <summary>A church-bell spectrum: the hum an octave down, the minor-third "tierce", and the rest.</summary>
    static void Bell(float[] b, Rng rng, float start, float f, float amp, float ring)
    {
        Dsp.Modal(b, rng, start, f,
            new[] { 0.5f, 1f, 1.183f, 1.506f, 2.0f, 2.514f, 2.662f, 3.011f },
            new[] { 0.6f, 1f, 0.6f, 0.4f, 0.5f, 0.25f, 0.2f, 0.15f },
            new[] { 1.4f * ring, ring, 0.8f * ring, 0.6f * ring, 0.5f * ring, 0.35f * ring, 0.3f * ring, 0.25f * ring },
            amp);
    }

    static void Drum(float[] b, Rng rng, float start, float f0, float f1, float ring, float amp)
    {
        Dsp.Osc(b, start, ring * 5f, f0, f1, amp, 0.001f, ring);
        var skin = new float[b.Length];
        Dsp.NoiseBurst(skin, rng, start, 0.0005f, 0.05f, 0.5f * amp);
        Dsp.Filter(skin, Dsp.Kind.LowPass, 1200f, 0.7f);
        for (int i = 0; i < b.Length; i++) b[i] += skin[i];
    }

    /// <summary>A heel thud into <paramref name="thud"/> and the gravel under it into <paramref name="crunch"/>, filtered by the caller.</summary>
    static void Footfall(float[] thud, float[] crunch, Rng rng, float start, float amp)
    {
        Dsp.Osc(thud, start, 0.09f, 95f, 50f, 0.9f * amp, 0.002f, 0.025f);
        Dsp.NoiseBurst(crunch, rng, start, 0.003f, 0.04f, amp);
        Dsp.Crackle(crunch, rng, start, 0.06f, 400f, 0.6f * amp, 1f, 0.002f);
    }

    /// <summary>An arrow in flight: air through a narrow band whose pitch falls as it passes - Doppler, cheaply.</summary>
    static void Arrow(float[] b, Rng rng, float start, float fromHz, float toHz, float length)
    {
        var air = new float[b.Length];
        Dsp.NoiseBurst(air, rng, start, length * 0.4f, length * 0.3f, 1f);
        Dsp.Filter(air, Dsp.Kind.BandPass, t => Dsp.Sweep(t, start, start + length, fromHz, toHz), 3f);
        for (int i = 0; i < b.Length; i++) b[i] += air[i];
    }

    // ================================================================ wiring

    /// <summary>Each AudioBank field and the clip it plays. Two names predate the convention.</summary>
    static readonly string[,] BankClips =
    {
        { "uiMove", "sfx_ui_move" }, { "uiConfirm", "sfx_ui_confirm" }, { "uiCancel", "sfx_ui_cancel" },
        { "step", "sfx_step" }, { "sword", "sfx_sword" }, { "bow", "sfx_bow" }, { "impact", "sfx_impact" },
        { "fire", "sfx_fire" }, { "shield", "sfx_shield" }, { "teleport", "sfx_teleport" },
        { "death", "sfx_death" }, { "arcane", "sfx_arcane" }, { "volley", "sfx_volley" },
        { "lightning", "sfx_lightning" }, { "vanish", "sfx_vanish" }, { "dash", "sfx_dash" },
        { "bird", "sfx_bird" }, { "heal", "sfx_heal" },
        { "turnWarning", "sfx_turn" }, { "matchStart", "sfx_start" }, { "victory", "sfx_victory" },
        { "defeat", "sfx_defeat" }, { "mist", "sfx_mist" },
    };

    static readonly string[] BankScenes = { "Assets/Scenes/Lobby.unity", "Assets/Scenes/Game.unity" };

    /// <summary>
    /// Points every AudioBank field in both scenes at its clip. Kept apart from the generator,
    /// which touches assets and never scenes; this is the step to run after adding a clip.
    /// </summary>
    [MenuItem("TilesSkirmish/Wire Audio Bank")]
    public static void WireAudioBank()
    {
        foreach (string path in BankScenes)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path,
                UnityEditor.SceneManagement.OpenSceneMode.Single);

            var bank = UnityEngine.Object.FindAnyObjectByType<TilesSkirmish.AudioBank>();
            if (bank == null) { Debug.LogError("No AudioBank in " + path); continue; }

            var so = new SerializedObject(bank);
            for (int i = 0; i < BankClips.GetLength(0); i++)
            {
                SerializedProperty field = so.FindProperty(BankClips[i, 0]);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + BankClips[i, 1] + ".wav");
                if (field == null) { Debug.LogError("AudioBank has no field " + BankClips[i, 0]); continue; }
                if (clip == null) { Debug.LogError("Missing clip " + BankClips[i, 1] + " - regenerate first."); continue; }
                field.objectReferenceValue = clip;
            }

            if (so.ApplyModifiedProperties())
            {
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            }
        }
    }

    // ================================================================ plumbing

    static AudioClip Save(string name, Func<Synth, Synth> design)
    {
        Synth synth = design(new Synth(name));
        return SaveWav(name, synth.Data);
    }

    /// <summary>
    /// Written over the existing file rather than deleted and recreated, so its .meta - and the GUID
    /// every scene uses to find the clip - survives.
    /// </summary>
    static AudioClip SaveWav(string name, float[] data)
    {
        string path = AudioDir + "/" + name + ".wav";
        int samples = data.Length;

        using (var stream = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(stream))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + samples * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);
            w.Write((short)1);              // PCM
            w.Write((short)1);              // mono
            w.Write(Synth.Rate);
            w.Write(Synth.Rate * 2);        // byte rate
            w.Write((short)2);              // block align
            w.Write((short)16);             // bits
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(samples * 2);

            for (int i = 0; i < samples; i++)
                w.Write((short)(Mathf.Clamp(data[i], -1f, 1f) * 32000f));
        }

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

        var importer = (AudioImporter)AssetImporter.GetAtPath(path);
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        settings.compressionFormat = AudioCompressionFormat.PCM;
        importer.defaultSampleSettings = settings;
        importer.forceToMono = true;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    /// <summary>xorshift32, for the same reason terrain uses it: System.Random's sequence is not promised stable.</summary>
    public class Rng
    {
        uint state;

        public Rng(string seed)
        {
            // FNV-1a over the name. string.GetHashCode is not stable across runtimes either.
            uint h = 2166136261u;
            for (int i = 0; i < seed.Length; i++) { h ^= seed[i]; h *= 16777619u; }
            state = h == 0 ? 1u : h;
        }

        public float Next01()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / 16777216f;
        }

        public float Signed() { return Next01() * 2f - 1f; }
        public float Range(float a, float b) { return a + (b - a) * Next01(); }
    }

    /// <summary>One clip being built: the mix bus, and the clip's own random stream.</summary>
    public class Synth
    {
        public const int Rate = 44100;
        public float[] Data { get; private set; }
        public readonly Rng Rng;

        public Synth(string name) { Rng = new Rng(name); }

        public void Init(float seconds) { Data = new float[Mathf.Max(1, (int)(Rate * seconds))]; }

        /// <summary>A silent buffer the length of the clip, to build one layer in before filtering and mixing it.</summary>
        public float[] Layer() { return new float[Data.Length]; }

        public void Add(float[] layer, float gain)
        {
            for (int i = 0; i < Data.Length; i++) Data[i] += layer[i] * gain;
        }

        public void Reverb(float room, float damp, float wet) { Dsp.Reverb(Data, room, damp, wet); }

        /// <summary>Strip DC, normalise to <paramref name="peak"/>, and taper both ends so nothing clicks.</summary>
        public Synth Finish(float peak)
        {
            float x1 = 0f, y1 = 0f;
            for (int i = 0; i < Data.Length; i++)
            {
                float y = Data[i] - x1 + 0.995f * y1;
                x1 = Data[i];
                y1 = y;
                Data[i] = y;
            }

            float loudest = 0f;
            for (int i = 0; i < Data.Length; i++) loudest = Mathf.Max(loudest, Mathf.Abs(Data[i]));
            if (loudest <= 0.0001f) return this;

            float gain = peak / loudest;
            int fadeIn = Mathf.Min(Data.Length / 2, (int)(Rate * 0.001f));
            int fadeOut = Mathf.Min(Data.Length / 2, (int)(Rate * 0.010f));

            for (int i = 0; i < Data.Length; i++)
            {
                float v = Data[i] * gain;
                if (i < fadeIn) v *= i / (float)fadeIn;
                int tail = Data.Length - i;
                if (tail < fadeOut) v *= tail / (float)fadeOut;
                Data[i] = v;
            }
            return this;
        }
    }

    /// <summary>The signal-processing building blocks. Everything works in place on a mono float buffer.</summary>
    public static class Dsp
    {
        const int Rate = Synth.Rate;
        const float Tau = Mathf.PI * 2f;

        public enum Kind { LowPass, HighPass, BandPass }

        static int Sample(float t) { return Mathf.RoundToInt(t * Rate); }

        /// <summary>Exponential interpolation from <paramref name="a"/> to <paramref name="b"/> between two times - pitch and cutoff both move in ratios, not steps.</summary>
        public static float Sweep(float t, float t0, float t1, float a, float b)
        {
            float u = Mathf.Clamp01((t - t0) / Mathf.Max(1e-5f, t1 - t0));
            return a * Mathf.Pow(b / a, u);
        }

        /// <summary>Attack ramp then exponential decay, the envelope nearly everything here uses.</summary>
        static float Envelope(float t, float attack, float tau)
        {
            if (t < 0f) return 0f;
            if (t < attack) return t / attack;
            return Mathf.Exp(-(t - attack) / tau);
        }

        /// <summary>
        /// A tone gliding exponentially from <paramref name="f0"/> to <paramref name="f1"/> over
        /// <paramref name="dur"/>, with a 5 ms release at the end so a cut never clicks.
        /// </summary>
        public static void Osc(float[] b, float start, float dur, float f0, float f1, float amp, float attack, float tau)
        {
            int offset = Sample(start), count = Sample(dur), release = Sample(0.005f);
            double phase = 0;
            for (int i = 0; i < count; i++)
            {
                int index = offset + i;
                if (index < 0) continue;
                if (index >= b.Length) break;

                float t = i / (float)Rate;
                phase += Sweep(t, 0f, dur, f0, f1) / Rate;
                float env = Envelope(t, attack, tau);
                if (count - i < release) env *= (count - i) / (float)release;
                b[index] += (float)Math.Sin(phase * Tau) * amp * env;
            }
        }

        /// <summary>
        /// Two-operator FM: a sine whose phase is pushed around by another at <paramref name="ratio"/>
        /// times its frequency. The modulation index decays with <paramref name="indexTau"/>, so the
        /// tone starts buzzy and clears to a pure note - the "zap".
        /// </summary>
        public static void Fm(float[] b, float start, float dur, float f0, float f1, float ratio,
            float index, float indexTau, float amp, float attack, float tau)
        {
            int offset = Sample(start), count = Sample(dur), release = Sample(0.005f);
            double carrier = 0, modulator = 0;
            for (int i = 0; i < count; i++)
            {
                int n = offset + i;
                if (n < 0) continue;
                if (n >= b.Length) break;

                float t = i / (float)Rate;
                float f = Sweep(t, 0f, dur, f0, f1);
                carrier += f / Rate;
                modulator += f * ratio / Rate;

                float depth = index * Mathf.Exp(-t / indexTau);
                float env = Envelope(t, attack, tau);
                if (count - i < release) env *= (count - i) / (float)release;
                b[n] += (float)Math.Sin(carrier * Tau + depth * Math.Sin(modulator * Tau)) * amp * env;
            }
        }

        /// <summary>A bird's chirp: frequency rising to a peak and falling back, with a fast flutter on it.</summary>
        public static void Chirp(float[] b, float start, float dur, float from, float peak, float to, float amp)
        {
            int offset = Sample(start), count = Sample(dur);
            double phase = 0;
            for (int i = 0; i < count; i++)
            {
                int n = offset + i;
                if (n < 0) continue;
                if (n >= b.Length) break;

                float u = i / (float)count;
                float f = u < 0.4f ? Mathf.Lerp(from, peak, u / 0.4f) : Mathf.Lerp(peak, to, (u - 0.4f) / 0.6f);
                f *= 1f + 0.03f * Mathf.Sin(Tau * 35f * i / Rate);
                phase += f / Rate;
                b[n] += (float)Math.Sin(phase * Tau) * amp * Mathf.Sin(Mathf.PI * u);
            }
        }

        /// <summary>
        /// Something struck: a sum of decaying sines at the given ratios of <paramref name="f"/>. The
        /// ratios are what make it metal, wood or bell; each starts at a random phase so stacked
        /// modes do not all peak on the first sample.
        /// </summary>
        public static void Modal(float[] b, Rng rng, float start, float f, float[] ratios, float[] amps, float[] taus, float amp)
        {
            int offset = Sample(start);
            float attack = 0.0005f;

            for (int m = 0; m < ratios.Length; m++)
            {
                float freq = f * ratios[m];
                if (freq >= Rate * 0.45f) continue;

                float phase = rng.Next01() * Tau;
                int count = Sample(taus[m] * 7f + attack);
                for (int i = 0; i < count; i++)
                {
                    int n = offset + i;
                    if (n < 0) continue;
                    if (n >= b.Length) break;

                    float t = i / (float)Rate;
                    b[n] += Mathf.Sin(phase + Tau * freq * t) * amps[m] * amp * Envelope(t, attack, taus[m]);
                }
            }
        }

        /// <summary>
        /// Karplus-Strong: a burst of noise circulating in a delay line one period long, averaged
        /// each pass. The averaging is a lowpass, so the high partials die first, exactly as they
        /// do on a real string. <paramref name="softness"/> pre-smooths the burst - a duller pluck.
        /// </summary>
        public static void Pluck(float[] b, Rng rng, float start, float f, float tau, int softness, float amp)
        {
            int period = Mathf.Max(2, Mathf.RoundToInt(Rate / f));
            var line = new float[period];
            for (int i = 0; i < period; i++) line[i] = rng.Signed();
            for (int pass = 0; pass < softness; pass++)
                for (int i = 1; i < period; i++) line[i] = 0.5f * (line[i] + line[i - 1]);

            float loss = Mathf.Exp(-(period / (float)Rate) / tau);
            int offset = Sample(start), count = Sample(tau * 7f), at = 0;
            for (int i = 0; i < count; i++)
            {
                int n = offset + i;
                int next = (at + 1) % period;
                float v = line[at];
                line[at] = loss * 0.5f * (line[at] + line[next]);
                at = next;

                if (n < 0) continue;
                if (n >= b.Length) break;
                b[n] += v * amp;
            }
        }

        /// <summary>
        /// Additive brass: harmonics whose upper partials only come in as the note blows open. The
        /// brightness swells over the first 60 ms and settles back - that bloom is what separates
        /// a horn from an organ. The pitch also scoops up from slightly flat, as a lip does.
        /// </summary>
        public static void Brass(float[] b, float start, float dur, float f, float amp, float brightness)
        {
            int offset = Sample(start), count = Sample(dur);
            int harmonics = Mathf.Max(1, Mathf.Min(16, (int)(9000f / f)));
            var phases = new double[harmonics];
            float attack = 0.05f, release = Mathf.Min(0.15f, dur * 0.4f);

            for (int i = 0; i < count; i++)
            {
                int n = offset + i;
                if (n < 0) continue;
                if (n >= b.Length) break;

                float t = i / (float)Rate;
                float env = t < attack ? t / attack : Mathf.Exp(-(t - attack) / 3f);
                if (dur - t < release) env *= (dur - t) / release;

                float bloom = t < 0.06f ? t / 0.06f : Mathf.Lerp(1f, 0.7f, Mathf.Clamp01((t - 0.06f) / 0.3f));
                float bright = brightness * (0.3f + 0.7f * bloom);
                float vibrato = t > 0.3f ? 1f + 0.004f * Mathf.Sin(Tau * 5.2f * t) : 1f;
                float pitch = f * (1f - 0.03f * Mathf.Exp(-t / 0.04f)) * vibrato;

                float sum = 0f;
                for (int h = 0; h < harmonics; h++)
                {
                    phases[h] += pitch * (h + 1) / Rate;
                    sum += (float)Math.Sin(phases[h] * Tau) * Mathf.Exp(-h / (0.8f + 6f * bright));
                }
                b[n] += sum * 0.35f * amp * env;
            }
        }

        /// <summary>White noise shaped by the standard envelope, running until it has decayed to nothing.</summary>
        public static void NoiseBurst(float[] b, Rng rng, float start, float attack, float tau, float amp)
        {
            int offset = Sample(start), count = Sample(attack + tau * 7f);
            for (int i = 0; i < count; i++)
            {
                int n = offset + i;
                if (n < 0) continue;
                if (n >= b.Length) break;
                b[n] += rng.Signed() * amp * Envelope(i / (float)Rate, attack, tau);
            }
        }

        /// <summary>
        /// Sparse random clicks - embers, gravel, rattling kit. <paramref name="perSecond"/> is the
        /// average rate; the whole shower fades with <paramref name="envTau"/> and each click with
        /// <paramref name="clickTau"/>.
        /// </summary>
        public static void Crackle(float[] b, Rng rng, float start, float dur, float perSecond, float amp,
            float envTau, float clickTau)
        {
            int offset = Sample(start), count = Sample(dur), clickLength = Sample(clickTau * 6f);
            float chance = perSecond / Rate;
            for (int i = 0; i < count; i++)
            {
                if (rng.Next01() >= chance) continue;

                float strength = rng.Range(0.2f, 1f) * amp * Mathf.Exp(-(i / (float)Rate) / envTau);
                for (int k = 0; k < clickLength; k++)
                {
                    int n = offset + i + k;
                    if (n < 0) continue;
                    if (n >= b.Length) break;
                    b[n] += rng.Signed() * strength * Mathf.Exp(-(k / (float)Rate) / clickTau);
                }
            }
        }

        /// <summary>Multiplies the buffer by a slowly wandering loudness, for thunder's roll.</summary>
        public static void Roll(float[] b, Rng rng, float hz, float floor)
        {
            int step = Mathf.Max(1, (int)(Rate / hz));
            float from = rng.Next01(), to = rng.Next01();
            for (int i = 0; i < b.Length; i++)
            {
                if (i % step == 0) { from = to; to = rng.Next01(); }
                float u = (i % step) / (float)step;
                u = u * u * (3f - 2f * u);
                b[i] *= floor + (1f - floor) * Mathf.Lerp(from, to, u);
            }
        }

        /// <summary>tanh soft clipping, normalised so a full-scale input stays full-scale. Adds weight to thuds.</summary>
        public static void Saturate(float[] b, float drive)
        {
            float norm = 1f / (float)Math.Tanh(drive);
            for (int i = 0; i < b.Length; i++) b[i] = (float)Math.Tanh(b[i] * drive) * norm;
        }

        public static void Filter(float[] b, Kind kind, float cutoff, float q)
        {
            Filter(b, kind, t => cutoff, q);
        }

        /// <summary>
        /// An RBJ-cookbook biquad whose cutoff can move over time. Coefficients are recomputed every
        /// 16 samples - smooth enough to be inaudible, and a sweep is most of what these sounds are.
        /// </summary>
        public static void Filter(float[] b, Kind kind, Func<float, float> cutoff, float q)
        {
            float b0 = 0, b1 = 0, b2 = 0, a1 = 0, a2 = 0;
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0;

            for (int i = 0; i < b.Length; i++)
            {
                if ((i & 15) == 0)
                {
                    float f = Mathf.Clamp(cutoff(i / (float)Rate), 20f, Rate * 0.45f);
                    float w = Tau * f / Rate, cos = Mathf.Cos(w), alpha = Mathf.Sin(w) / (2f * q);
                    float a0 = 1f + alpha;

                    if (kind == Kind.LowPass) { b0 = (1f - cos) * 0.5f; b1 = 1f - cos; b2 = b0; }
                    else if (kind == Kind.HighPass) { b0 = (1f + cos) * 0.5f; b1 = -(1f + cos); b2 = b0; }
                    else { b0 = alpha; b1 = 0f; b2 = -alpha; }

                    b0 /= a0; b1 /= a0; b2 /= a0;
                    a1 = -2f * cos / a0;
                    a2 = (1f - alpha) / a0;
                }

                float x = b[i];
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x;
                y2 = y1; y1 = y;
                b[i] = y;
            }
        }

        /// <summary>
        /// Freeverb in miniature: four damped comb filters in parallel into two allpasses in series.
        /// <paramref name="room"/> sets the feedback (tail length), <paramref name="damp"/> how fast
        /// the tail darkens, <paramref name="wet"/> how much of it is mixed back in.
        /// </summary>
        public static void Reverb(float[] b, float room, float damp, float wet)
        {
            int[] combs = { 1116, 1188, 1277, 1356 };
            int[] allpasses = { 556, 441 };
            float feedback = 0.7f + 0.28f * room;

            var tail = new float[b.Length];
            foreach (int length in combs)
            {
                var line = new float[length];
                float store = 0f;
                int at = 0;
                for (int i = 0; i < b.Length; i++)
                {
                    float output = line[at];
                    store = output * (1f - damp) + store * damp;
                    line[at] = b[i] * 0.25f + store * feedback;
                    at = (at + 1) % length;
                    tail[i] += output;
                }
            }

            foreach (int length in allpasses)
            {
                var line = new float[length];
                int at = 0;
                for (int i = 0; i < b.Length; i++)
                {
                    float buffered = line[at];
                    float output = buffered - tail[i];
                    line[at] = tail[i] + buffered * 0.5f;
                    at = (at + 1) % length;
                    tail[i] = output;
                }
            }

            for (int i = 0; i < b.Length; i++) b[i] += tail[i] * wet;
        }
    }
}
