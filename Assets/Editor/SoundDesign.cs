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
/// that close most of the gap to recorded foley, aimed at a medieval battlefield - wood, steel,
/// mail, bowstrings, fire, drums and horns, and nothing that rings like a menu:
///
/// - <b>Resonant filters</b> (RBJ biquads, swept over time). Real whooshes, crunches and fire are
///   noise with a moving spectral peak; a one-pole smoother cannot make a peak at all.
/// - <b>Modal synthesis</b> for anything struck. Metal, wood and bells ring at partials that are
///   not whole multiples of the fundamental, and that inharmonicity is most of what makes a clang
///   read as steel rather than as a tone.
/// - <b>Karplus-Strong</b> for the bowstring, damped hard so it slaps rather than sings.
/// - <b>Amplitude flutter</b> - flame, cloth and thunder are noise whose loudness wanders fast;
///   a smooth decay is what makes a synthesised fire sound like a sound effect.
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
            Save("sfx_shove", Shove),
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
            Save("sfx_relic_rise", RelicRise),
            Save("sfx_relic_take", RelicTake),
        };
    }

    // ================================================================ interface
    //
    // Low wooden knocks, like pieces moved on a war table. The first set were marimba notes and a
    // bell, and pitched that high anything that fires on every cursor step reads as a toy - the
    // interface should sound like the game's own world, not like a menu laid over it.

    /// <summary>
    /// Selecting - a class, an order, a tile. A low, weighted thud with only a trace of wood on top.
    /// It was a knock at 380 Hz and sounded hollow: a wooden block's resonance is the hollowness,
    /// so the body here is a falling low tone and the wood is just the edge of the contact.
    /// </summary>
    static Synth UiMove(Synth s)
    {
        s.Init(0.14f);
        var l = s.Layer();
        Dsp.Osc(l, 0f, 0.12f, 150f, 85f, 1f, 0.001f, 0.025f);
        Dsp.NoiseBurst(l, s.Rng, 0f, 0.0005f, 0.008f, 0.35f);
        Wood(l, s.Rng, 0f, 260f, 0.2f, 0.3f);
        Dsp.Filter(l, Dsp.Kind.LowPass, 1200f, 0.7f);
        Dsp.Saturate(l, 1.6f);
        s.Add(l, 1f);
        return s.Finish(0.75f);
    }

    /// <summary>
    /// A piece pushed in and set down: a short clatter of wood against wood settling into one firm
    /// knock, with a little weight under it. Committing an order should feel like a decision.
    /// </summary>
    static Synth UiConfirm(Synth s)
    {
        s.Init(0.32f);
        var l = s.Layer();
        Wood(l, s.Rng, 0.000f, 610f, 0.30f, 0.5f);
        Wood(l, s.Rng, 0.018f, 540f, 0.35f, 0.5f);
        Wood(l, s.Rng, 0.034f, 660f, 0.30f, 0.5f);
        Wood(l, s.Rng, 0.060f, 300f, 1.00f, 1.0f);
        Dsp.Osc(l, 0.060f, 0.12f, 120f, 80f, 0.5f, 0.002f, 0.03f);
        Dsp.Filter(l, Dsp.Kind.LowPass, 3200f, 0.7f);
        s.Add(l, 1f);
        s.Reverb(0.2f, 0.7f, 0.06f);
        return s.Finish(0.6f);
    }

    /// <summary>One lower, muffled knock - a piece lifted back off the table.</summary>
    static Synth UiCancel(Synth s)
    {
        s.Init(0.2f);
        var l = s.Layer();
        Wood(l, s.Rng, 0f, 220f, 1f, 0.7f);
        Dsp.Filter(l, Dsp.Kind.LowPass, 1400f, 0.7f);
        s.Add(l, 1f);
        return s.Finish(0.5f);
    }

    // ================================================================ movement

    /// <summary>
    /// Two booted footfalls on packed earth. No mail jingle and nothing above a few kilohertz:
    /// with both, it sounded like glass being set down rather than like someone walking.
    /// </summary>
    static Synth Step(Synth s)
    {
        s.Init(0.4f);
        var thud = s.Layer();
        var crunch = s.Layer();
        Footfall(thud, crunch, s.Rng, 0.00f, 1.0f);
        Footfall(thud, crunch, s.Rng, 0.17f, 0.75f);
        FilterGround(crunch);
        s.Add(thud, 1f);
        s.Add(crunch, 0.7f);
        return s.Finish(0.75f);
    }

    /// <summary>Swift Step: a rush of air and a cloak snapping, with the feet barely touching down.</summary>
    static Synth Dash(Synth s)
    {
        s.Init(0.5f);
        var air = s.Layer();
        Dsp.NoiseBurst(air, s.Rng, 0f, 0.07f, 0.06f, 1f);
        Dsp.Filter(air, Dsp.Kind.BandPass, t => t < 0.08f
            ? Dsp.Sweep(t, 0f, 0.08f, 400f, 2500f)
            : Dsp.Sweep(t, 0.08f, 0.25f, 2500f, 600f), 1.2f);
        Dsp.Filter(air, Dsp.Kind.LowPass, 4000f, 0.7f);
        s.Add(air, 1f);

        var cloth = s.Layer();
        Cloth(cloth, s.Rng, 0.02f, 0.18f);
        s.Add(cloth, 0.5f);

        var thud = s.Layer();
        var crunch = s.Layer();
        Footfall(thud, crunch, s.Rng, 0.02f, 0.35f);
        Footfall(thud, crunch, s.Rng, 0.09f, 0.30f);
        Footfall(thud, crunch, s.Rng, 0.16f, 0.25f);
        FilterGround(crunch);
        s.Add(thud, 1f);
        s.Add(crunch, 0.6f);
        return s.Finish(0.7f);
    }

    /// <summary>
    /// Shadowstep: a cloak swept round and a puff of smoke closing in - the filter sweeps down,
    /// the way the shroud on the board draws in on the caster.
    /// </summary>
    static Synth Vanish(Synth s)
    {
        s.Init(1.0f);
        var cloth = s.Layer();
        Cloth(cloth, s.Rng, 0f, 0.25f);
        s.Add(cloth, 0.8f);

        var puff = s.Layer();
        Dsp.NoiseBurst(puff, s.Rng, 0.05f, 0.10f, 0.18f, 1f);
        Dsp.Filter(puff, Dsp.Kind.LowPass, t => Dsp.Sweep(t, 0.05f, 0.6f, 2500f, 250f), 0.8f);
        s.Add(puff, 1f);

        s.Reverb(0.5f, 0.6f, 0.2f);
        return s.Finish(0.6f);
    }

    /// <summary>No class teleports at the moment; kept so a skill that does is never silent.</summary>
    static Synth Teleport(Synth s)
    {
        s.Init(0.9f);
        var air = s.Layer();
        Dsp.NoiseBurst(air, s.Rng, 0f, 0.15f, 0.2f, 1f);
        Dsp.Filter(air, Dsp.Kind.BandPass, t => Dsp.Sweep(t, 0f, 0.5f, 3000f, 400f), 1.5f);
        s.Add(air, 1f);

        var pop = s.Layer();
        Dsp.NoiseBurst(pop, s.Rng, 0.3f, 0.005f, 0.06f, 1f);
        Dsp.Filter(pop, Dsp.Kind.LowPass, 900f, 0.7f);
        s.Add(pop, 0.8f);

        s.Reverb(0.5f, 0.5f, 0.2f);
        return s.Finish(0.7f);
    }

    // ================================================================ weapons

    /// <summary>
    /// A blade swung hard: a heavy whoosh through the lower band and a brief glint of steel, damped
    /// rather than ringing. The blow landing is the separate impact sound on the next beat.
    /// </summary>
    static Synth Sword(Synth s)
    {
        s.Init(0.5f);
        var swing = s.Layer();
        Dsp.NoiseBurst(swing, s.Rng, 0f, 0.11f, 0.05f, 1f);
        Dsp.Filter(swing, Dsp.Kind.BandPass, t => t < 0.11f
            ? Dsp.Sweep(t, 0f, 0.11f, 300f, 1500f)
            : Dsp.Sweep(t, 0.11f, 0.3f, 1500f, 500f), 1.3f);
        Dsp.Filter(swing, Dsp.Kind.LowPass, 3500f, 0.7f);
        s.Add(swing, 1f);

        var steel = s.Layer();
        Dsp.Modal(steel, s.Rng, 0.09f, 1150f, new[] { 1f, 2.76f, 5.40f, 1.006f },
            new[] { 0.6f, 0.4f, 0.2f, 0.5f }, new[] { 0.08f, 0.05f, 0.03f, 0.08f }, 1f);
        var scrape = s.Layer();
        Dsp.NoiseBurst(scrape, s.Rng, 0.07f, 0.02f, 0.04f, 1f);
        Dsp.Filter(scrape, Dsp.Kind.BandPass, 4500f, 2.5f);
        s.Add(steel, 0.18f);
        s.Add(scrape, 0.25f);

        s.Reverb(0.25f, 0.6f, 0.08f);
        return s.Finish(0.8f);
    }

    /// <summary>
    /// A war bow loosed: the string slapping the limbs and bracer - a damped thwack, not a
    /// musical note - and the fletching hissing away with its pitch falling as it goes.
    /// </summary>
    static Synth Bow(Synth s)
    {
        s.Init(0.45f);
        var release = s.Layer();
        Loose(release, s.Rng, 0f, 1f);
        s.Add(release, 1f);

        var flight = s.Layer();
        Arrow(flight, s.Rng, 0.015f, 3200f, 1400f, 0.2f);
        s.Add(flight, 0.55f);

        s.Reverb(0.2f, 0.6f, 0.06f);
        return s.Finish(0.85f);
    }

    /// <summary>
    /// Volley: a ragged line of bows loosed together, the shafts hissing overhead, then landing in
    /// a scatter of thunks into earth and wood. The landing is what tells it from a single shot.
    /// </summary>
    static Synth Volley(Synth s)
    {
        s.Init(1.5f);
        var release = s.Layer();
        float[] loose = { 0.000f, 0.030f, 0.055f, 0.090f };
        for (int k = 0; k < loose.Length; k++) Loose(release, s.Rng, loose[k], 1f - 0.15f * k);
        s.Add(release, 0.9f);

        var flight = s.Layer();
        for (int k = 0; k < 5; k++)
            Arrow(flight, s.Rng, 0.18f + k * 0.06f, s.Rng.Range(2400f, 3200f), s.Rng.Range(900f, 1300f), 0.4f);
        s.Add(flight, 0.35f);

        var land = s.Layer();
        float[] at = { 0.78f, 0.83f, 0.88f, 0.93f, 1.00f };
        for (int k = 0; k < at.Length; k++)
        {
            Wood(land, s.Rng, at[k], s.Rng.Range(170f, 260f), 0.8f, 0.6f);
            Dsp.NoiseBurst(land, s.Rng, at[k], 0.0005f, 0.012f, 0.35f);
        }
        Dsp.Filter(land, Dsp.Kind.LowPass, 2500f, 0.7f);
        s.Add(land, 1f);

        s.Reverb(0.4f, 0.5f, 0.12f);
        return s.Finish(0.8f);
    }

    /// <summary>
    /// The Mage's staff: a bolt of fire flung off - a quick fwoosh that flutters as flame does,
    /// a few sparks, a low push of air. The Mage's projectile is drawn as fire, so it sounds of it.
    /// </summary>
    static Synth Arcane(Synth s)
    {
        s.Init(0.6f);
        var flame = s.Layer();
        Dsp.NoiseBurst(flame, s.Rng, 0f, 0.03f, 0.12f, 1f);
        Dsp.Roll(flame, s.Rng, 25f, 0.45f);
        Dsp.Filter(flame, Dsp.Kind.LowPass, t => t < 0.04f
            ? Dsp.Sweep(t, 0f, 0.04f, 400f, 3000f)
            : Dsp.Sweep(t, 0.04f, 0.35f, 3000f, 700f), 0.9f);
        s.Add(flame, 1f);

        var push = s.Layer();
        Dsp.NoiseBurst(push, s.Rng, 0f, 0.01f, 0.08f, 1f);
        Dsp.Filter(push, Dsp.Kind.LowPass, 250f, 0.7f);
        s.Add(push, 1.5f);

        var sparks = s.Layer();
        Dsp.Crackle(sparks, s.Rng, 0.02f, 0.3f, 80f, 1f, 0.12f, 0.001f);
        Dsp.Filter(sparks, Dsp.Kind.BandPass, 3000f, 0.8f);
        s.Add(sparks, 0.4f);

        s.Reverb(0.3f, 0.5f, 0.1f);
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

    /// <summary>
    /// Two armoured bodies meeting over one tile: a dull low thump of mass against mass, mail and
    /// buckles shaken by it, a scrape of leather, and boots dragging through grit as the ground is
    /// given up.
    ///
    /// Written against <see cref="Impact"/> rather than beside it, because what it must not sound
    /// like is a blow landing. The two are told apart by *when* the brightness arrives, not by how
    /// much there is. Impact's sits almost entirely in its first twenty milliseconds and decays from
    /// there - saturation and a burst above 3.5kHz, the crack of something giving way - and this has
    /// neither. What brightness it has arrives late and climbs: mail shaken by a collision that has
    /// already happened, loudest a couple of windows in. Nothing broke; two people collided. The
    /// thump under it is pitched below Impact's and rings half again as long, which is the
    /// difference between a body checked and a body struck.
    ///
    /// The drag is what names the event. A thump alone is any collision; the grit going out from
    /// under someone for a fifth of a second is a fighter losing ground, and that is the fact the
    /// rules just settled.
    /// </summary>
    static Synth Shove(Synth s)
    {
        s.Init(0.5f);

        var thump = s.Layer();
        Dsp.Osc(thump, 0f, 0.3f, 95f, 38f, 1f, 0.004f, 0.09f);
        Dsp.Filter(thump, Dsp.Kind.LowPass, 320f, 0.7f);
        s.Add(thump, 1f);

        // The padding between them: a wide, soft contact with nothing bright in it.
        var pad = s.Layer();
        Dsp.NoiseBurst(pad, s.Rng, 0f, 0.006f, 0.05f, 1f);
        Dsp.Filter(pad, Dsp.Kind.LowPass, 900f, 0.7f);
        s.Add(pad, 0.55f);

        var mail = s.Layer();
        Jingle(mail, s.Rng, 0.005f, 0.16f, 110f, 0.5f, 0.05f);
        s.Add(mail, 0.4f);

        var leather = s.Layer();
        Cloth(leather, s.Rng, 0.01f, 0.13f);
        s.Add(leather, 0.3f);

        // Boots losing their purchase, a moment after the contact rather than with it: you are
        // pushed first and slide second.
        var drag = s.Layer();
        Dsp.NoiseBurst(drag, s.Rng, 0.03f, 0.02f, 0.14f, 0.7f);
        Dsp.Crackle(drag, s.Rng, 0.035f, 0.2f, 190f, 0.3f, 1f, 0.002f);
        FilterGround(drag);
        s.Add(drag, 0.6f);

        s.Reverb(0.3f, 0.6f, 0.09f);
        return s.Finish(0.8f);
    }

    // ================================================================ skills

    /// <summary>
    /// Fireball: flame catching all at once - the "fwoomp" of a lowpass flung open in a few tens of
    /// milliseconds - settling into a roar that flutters as real fire does, with embers cracking
    /// on after it. The flutter is the flame's loudness wandering at a dozen hertz or so; a smooth
    /// decay is what made the old one read as a sound effect rather than as fire.
    /// </summary>
    static Synth Fire(Synth s)
    {
        s.Init(1.5f);
        var catchFire = s.Layer();
        Dsp.NoiseBurst(catchFire, s.Rng, 0f, 0.04f, 0.1f, 1f);
        Dsp.Filter(catchFire, Dsp.Kind.LowPass, t => t < 0.05f
            ? Dsp.Sweep(t, 0f, 0.05f, 150f, 4500f)
            : Dsp.Sweep(t, 0.05f, 0.3f, 4500f, 900f), 0.9f);
        s.Add(catchFire, 1f);

        var roar = s.Layer();
        Dsp.NoiseBurst(roar, s.Rng, 0.03f, 0.08f, 0.45f, 1f);
        Dsp.Roll(roar, s.Rng, 14f, 0.35f);
        Dsp.Filter(roar, Dsp.Kind.LowPass, 1100f, 0.7f);
        Dsp.Filter(roar, Dsp.Kind.HighPass, 80f, 0.7f);
        s.Add(roar, 1.1f);

        var whump = s.Layer();
        Dsp.NoiseBurst(whump, s.Rng, 0f, 0.015f, 0.15f, 1f);
        Dsp.Filter(whump, Dsp.Kind.LowPass, 160f, 0.7f);
        Dsp.Filter(whump, Dsp.Kind.LowPass, 160f, 0.7f);
        s.Add(whump, 3f);

        var embers = s.Layer();
        Dsp.Crackle(embers, s.Rng, 0.05f, 1.2f, 110f, 1f, 0.4f, 0.0012f);
        Dsp.Filter(embers, Dsp.Kind.BandPass, 2800f, 0.7f);
        s.Add(embers, 0.45f);

        s.Reverb(0.45f, 0.5f, 0.14f);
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
        Dsp.NoiseBurst(sub, s.Rng, 0.03f, 0.05f, 0.5f, 1f);
        Dsp.Filter(sub, Dsp.Kind.LowPass, 70f, 0.7f);
        Dsp.Filter(sub, Dsp.Kind.LowPass, 70f, 0.7f);
        s.Add(sub, 4f);

        s.Reverb(0.85f, 0.5f, 0.28f);
        return s.Finish(0.9f);
    }

    /// <summary>
    /// Shield Wall: wooden shields slammed into line one after another - dull heavy thocks with the
    /// iron boss clanking briefly on each - and the mail of the men behind them jingling as they
    /// brace. Wood, not a ringing plate: the old one hummed like a gong.
    /// </summary>
    static Synth Shield(Synth s)
    {
        s.Init(0.9f);
        var shields = s.Layer();
        float[] at = { 0.00f, 0.07f, 0.15f };
        for (int k = 0; k < at.Length; k++)
        {
            float amp = 1f - 0.2f * k;
            Wood(shields, s.Rng, at[k], 150f + 12f * k, amp, 1.4f);
            Dsp.Osc(shields, at[k], 0.15f, 95f, 60f, 0.8f * amp, 0.001f, 0.04f);
            Dsp.Modal(shields, s.Rng, at[k], 720f + 40f * k, new[] { 1f, 2.3f, 3.9f }, new[] { 1f, 0.5f, 0.25f },
                new[] { 0.05f, 0.03f, 0.02f }, 0.25f * amp);
        }
        Dsp.Saturate(shields, 1.5f);
        Dsp.Filter(shields, Dsp.Kind.LowPass, 3000f, 0.7f);
        s.Add(shields, 1f);

        var mail = s.Layer();
        Jingle(mail, s.Rng, 0.02f, 0.4f, 100f, 0.5f, 0.15f);
        s.Add(mail, 0.4f);

        s.Reverb(0.35f, 0.6f, 0.1f);
        return s.Finish(0.8f);
    }

    /// <summary>
    /// Scouting Bird: a few heavy wingbeats taking off, then a falcon's cry from above - a harsh,
    /// falling "kee-ahh" with a rasp through it, the bird a falconer would actually send.
    /// </summary>
    static Synth Bird(Synth s)
    {
        s.Init(1.2f);
        var wings = s.Layer();
        for (int k = 0; k < 4; k++)
            Dsp.NoiseBurst(wings, s.Rng, k * 0.1f, 0.015f, 0.035f, 1f - 0.15f * k);
        Dsp.Filter(wings, Dsp.Kind.LowPass, 800f, 0.7f);
        s.Add(wings, 1f);

        var cry = s.Layer();
        Dsp.Cry(cry, s.Rng, 0.42f, 0.42f, 2300f, 2700f, 1800f, 0.5f);
        Dsp.Filter(cry, Dsp.Kind.LowPass, 5000f, 0.7f);
        s.Add(cry, 1f);

        s.Reverb(0.6f, 0.4f, 0.18f);
        return s.Finish(0.7f);
    }

    /// <summary>
    /// A relic foretold: one horn a long way off, calling a rising fourth over a single soft drum.
    /// Everyone on the field hears it, because everyone is told. It is the horn from the muster
    /// heard from across the valley - darker, slower and mostly reverb - so it reads as the same
    /// world summoning people to a place, and not as a notification.
    /// </summary>
    static Synth RelicRise(Synth s)
    {
        s.Init(2.4f);
        var horn = s.Layer();
        Dsp.Brass(horn, 0.05f, 0.55f, 146.8f, 0.5f, 0.4f);
        Dsp.Brass(horn, 0.55f, 1.15f, 196f, 0.6f, 0.5f);
        Dsp.Brass(horn, 0.55f, 1.15f, 98f, 0.25f, 0.3f);
        Dsp.Filter(horn, Dsp.Kind.LowPass, 1500f, 0.7f);
        s.Add(horn, 1f);

        var drum = s.Layer();
        Drum(drum, s.Rng, 0.55f, 82f, 56f, 0.28f, 0.6f);
        s.Add(drum, 0.7f);

        s.Reverb(0.9f, 0.55f, 0.42f);
        return s.Finish(0.6f);
    }

    /// <summary>
    /// A relic lifted: the heal's warm swell an octave fuller, over a low drum, with a short
    /// breath of brass on top as it opens. Louder and longer than holding because it is rarer and
    /// it is news - the whole room hears this one, where the heal is only ever its owner's.
    /// </summary>
    static Synth RelicTake(Synth s)
    {
        s.Init(2.0f);
        var warm = s.Layer();
        float[] chord = { 98f, 146.8f, 196f, 293.7f };
        for (int k = 0; k < chord.Length; k++)
        {
            Dsp.Osc(warm, 0f, 1.6f, chord[k], chord[k] * 1.006f, 0.3f, 0.18f, 0.5f);
            Dsp.Osc(warm, 0f, 1.6f, chord[k] * 2f, chord[k] * 2.01f, 0.07f, 0.18f, 0.4f);
        }
        s.Add(warm, 1f);

        var brass = s.Layer();
        Dsp.Brass(brass, 0.10f, 0.7f, 293.7f, 0.35f, 0.55f);
        Dsp.Brass(brass, 0.10f, 0.7f, 392f, 0.22f, 0.55f);
        Dsp.Filter(brass, Dsp.Kind.LowPass, 2200f, 0.7f);
        s.Add(brass, 0.5f);

        var drum = s.Layer();
        Drum(drum, s.Rng, 0.02f, 90f, 60f, 0.22f, 0.9f);
        s.Add(drum, 0.8f);

        var breath = s.Layer();
        Dsp.NoiseBurst(breath, s.Rng, 0f, 0.3f, 0.4f, 1f);
        Dsp.Filter(breath, Dsp.Kind.BandPass, 1100f, 1f);
        Dsp.Filter(breath, Dsp.Kind.LowPass, 2400f, 0.7f);
        s.Add(breath, 0.08f);

        s.Reverb(0.75f, 0.5f, 0.3f);
        return s.Finish(0.7f);
    }

    /// <summary>
    /// Holding and recovering: a slow warm swell with a breath of air over it. Only ever played to
    /// the healed player. A swell, not a chime - nothing in the game rings any more.
    /// </summary>
    static Synth Heal(Synth s)
    {
        s.Init(1.5f);
        var warm = s.Layer();
        float[] chord = { 196f, 247f, 294f };
        for (int k = 0; k < chord.Length; k++)
        {
            Dsp.Osc(warm, 0f, 1.1f, chord[k], chord[k] * 1.01f, 0.3f, 0.25f, 0.35f);
            Dsp.Osc(warm, 0f, 1.1f, chord[k] * 2f, chord[k] * 2.02f, 0.08f, 0.25f, 0.3f);
        }
        s.Add(warm, 1f);

        var breath = s.Layer();
        Dsp.NoiseBurst(breath, s.Rng, 0f, 0.25f, 0.3f, 1f);
        Dsp.Filter(breath, Dsp.Kind.BandPass, 900f, 1f);
        Dsp.Filter(breath, Dsp.Kind.LowPass, 2000f, 0.7f);
        s.Add(breath, 0.1f);

        s.Reverb(0.6f, 0.5f, 0.25f);
        return s.Finish(0.5f);
    }

    /// <summary>
    /// The mists closing in: wind gusting over open ground, a thin whistle wandering in it, a low
    /// rumble underneath, and a dark drone - two notes a semitone apart beating slowly against
    /// each other, which is what makes it sit wrong. Swells slowly on purpose: a threat arriving.
    /// </summary>
    static Synth Mist(Synth s)
    {
        s.Init(3.6f);
        var wind = s.Layer();
        Dsp.NoiseBurst(wind, s.Rng, 0f, 0.8f, 0.9f, 1f);
        var whistle = (float[])wind.Clone();
        Dsp.Roll(wind, s.Rng, 1.2f, 0.25f);
        Dsp.Filter(wind, Dsp.Kind.LowPass, t => 450f + 250f * Mathf.Sin(2f * Mathf.PI * 0.35f * t), 0.9f);
        Dsp.Filter(whistle, Dsp.Kind.BandPass, t => 650f + 220f * Mathf.Sin(2f * Mathf.PI * 0.5f * t + 1f), 12f);
        s.Add(wind, 1.4f);
        s.Add(whistle, 0.5f);

        var rumble = s.Layer();
        Dsp.NoiseBurst(rumble, s.Rng, 0f, 0.8f, 0.9f, 1f);
        Dsp.Filter(rumble, Dsp.Kind.LowPass, 90f, 0.7f);
        Dsp.Filter(rumble, Dsp.Kind.LowPass, 90f, 0.7f);
        s.Add(rumble, 3f);

        var drone = s.Layer();
        Dsp.Osc(drone, 0f, 3.4f, 73.4f, 71f, 0.35f, 0.9f, 0.8f);
        Dsp.Osc(drone, 0f, 3.4f, 77.8f, 75f, 0.3f, 0.9f, 0.8f);
        Dsp.Osc(drone, 0.2f, 3.2f, 146.8f, 142f, 0.1f, 0.9f, 0.7f);
        s.Add(drone, 1f);

        s.Reverb(0.9f, 0.6f, 0.3f);
        return s.Finish(0.7f);
    }

    // ================================================================ death and the match

    /// <summary>
    /// A soldier going down: knees, then the body in mail hitting the ground with the links
    /// jingling, then the dropped sword clattering - bouncing twice and settling.
    /// </summary>
    static Synth Death(Synth s)
    {
        s.Init(1.4f);
        var fall = s.Layer();
        Dsp.Osc(fall, 0.00f, 0.25f, 100f, 45f, 0.6f, 0.001f, 0.05f);
        Dsp.Osc(fall, 0.22f, 0.35f, 110f, 38f, 1.0f, 0.001f, 0.09f);
        Dsp.NoiseBurst(fall, s.Rng, 0.22f, 0.002f, 0.05f, 0.5f);
        Dsp.Saturate(fall, 2f);
        Dsp.Filter(fall, Dsp.Kind.LowPass, 1500f, 0.7f);
        s.Add(fall, 1f);

        var mail = s.Layer();
        Jingle(mail, s.Rng, 0.2f, 0.35f, 160f, 0.6f, 0.12f);
        s.Add(mail, 0.4f);

        var sword = s.Layer();
        float[] bounce = { 0.42f, 0.56f, 0.63f };
        for (int k = 0; k < bounce.Length; k++)
            Dsp.Modal(sword, s.Rng, bounce[k], 980f, new[] { 1f, 2.76f, 5.4f, 1.007f },
                new[] { 1f, 0.6f, 0.3f, 0.7f }, new[] { 0.12f, 0.07f, 0.04f, 0.12f }, 0.45f - 0.12f * k);
        Dsp.Filter(sword, Dsp.Kind.LowPass, 6000f, 0.7f);
        s.Add(sword, 1f);

        s.Reverb(0.4f, 0.5f, 0.12f);
        return s.Finish(0.85f);
    }

    /// <summary>Two war-drum beats - hurry. A drum rather than a bell, in keeping with everything else.</summary>
    static Synth TurnWarning(Synth s)
    {
        s.Init(0.8f);
        var l = s.Layer();
        Drum(l, s.Rng, 0.00f, 120f, 75f, 0.12f, 1.0f);
        Drum(l, s.Rng, 0.22f, 120f, 75f, 0.12f, 0.85f);
        s.Add(l, 1f);
        s.Reverb(0.4f, 0.5f, 0.12f);
        return s.Finish(0.55f);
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
        Dsp.Brass(horns, 0.45f, 1.3f, 146.8f, 0.6f, 0.85f);
        Dsp.Brass(horns, 0.45f, 1.3f, 220f, 0.4f, 0.85f);
        Dsp.Filter(horns, Dsp.Kind.LowPass, 3000f, 0.7f);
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

    /// <summary>
    /// A knock on wood: a block's partials, crowded low and dying fast - wood damps its upper
    /// modes much quicker than metal, which is most of why it knocks instead of ringing - over a
    /// short contact noise. <paramref name="ring"/> scales the decay.
    /// </summary>
    static void Wood(float[] b, Rng rng, float start, float f, float amp, float ring)
    {
        Dsp.Modal(b, rng, start, f, new[] { 1f, 2.57f, 4.21f, 6.03f }, new[] { 1f, 0.45f, 0.2f, 0.08f },
            new[] { 0.035f * ring, 0.014f * ring, 0.007f * ring, 0.004f * ring }, amp);
        var contact = new float[b.Length];
        Dsp.NoiseBurst(contact, rng, start, 0.0003f, 0.002f, 0.4f * amp);
        Dsp.Filter(contact, Dsp.Kind.LowPass, 4000f, 0.7f);
        for (int i = 0; i < b.Length; i++) b[i] += contact[i];
    }

    /// <summary>Mail and buckles: a shower of tiny, short-lived high metallic pings.</summary>
    static void Jingle(float[] b, Rng rng, float start, float dur, float perSecond, float amp, float envTau)
    {
        int count = Mathf.Max(1, Mathf.RoundToInt(perSecond * dur));
        for (int k = 0; k < count; k++)
        {
            float t = rng.Range(0f, dur);
            float level = rng.Range(0.3f, 1f) * amp * Mathf.Exp(-t / envTau);
            Dsp.Modal(b, rng, start + t, rng.Range(2400f, 5500f), new[] { 1f, 1.48f }, new[] { 1f, 0.4f },
                new[] { rng.Range(0.008f, 0.02f), 0.006f }, level);
        }
    }

    /// <summary>A cloak swept through the air: a whoosh whose loudness flaps at tens of hertz.</summary>
    static void Cloth(float[] b, Rng rng, float start, float length)
    {
        var air = new float[b.Length];
        Dsp.NoiseBurst(air, rng, start, length * 0.35f, length * 0.3f, 1f);
        Dsp.Roll(air, rng, 32f, 0.3f);
        Dsp.Filter(air, Dsp.Kind.BandPass, t => Dsp.Sweep(t, start, start + length, 700f, 1800f), 0.9f);
        for (int i = 0; i < b.Length; i++) b[i] += air[i];
    }

    /// <summary>
    /// The moment a bow is loosed: the string slapping the limbs - a very damped low pluck, gone
    /// before it can become a note - and the thwack of it against the bracer.
    /// </summary>
    static void Loose(float[] b, Rng rng, float start, float amp)
    {
        var slap = new float[b.Length];
        Dsp.Pluck(slap, rng, start, 95f, 0.035f, 3, amp);
        Dsp.Osc(slap, start, 0.08f, 140f, 70f, 0.5f * amp, 0.001f, 0.02f);
        Dsp.NoiseBurst(slap, rng, start, 0.0005f, 0.012f, 0.9f * amp);
        Dsp.Filter(slap, Dsp.Kind.BandPass, 600f, 0.7f);
        for (int i = 0; i < b.Length; i++) b[i] += slap[i];
    }

    static void Drum(float[] b, Rng rng, float start, float f0, float f1, float ring, float amp)
    {
        Dsp.Osc(b, start, ring * 5f, f0, f1, amp, 0.001f, ring);
        var skin = new float[b.Length];
        Dsp.NoiseBurst(skin, rng, start, 0.0005f, 0.05f, 0.5f * amp);
        Dsp.Filter(skin, Dsp.Kind.LowPass, 1200f, 0.7f);
        for (int i = 0; i < b.Length; i++) b[i] += skin[i];
    }

    /// <summary>
    /// One footfall, heel then sole: a low thump as the heel lands into <paramref name="thud"/>,
    /// then the scuff of the sole rolling down and a little grit under it into
    /// <paramref name="crunch"/>, which the caller passes through <see cref="FilterGround"/>.
    /// </summary>
    static void Footfall(float[] thud, float[] crunch, Rng rng, float start, float amp)
    {
        Dsp.Osc(thud, start, 0.1f, 110f, 55f, 0.9f * amp, 0.002f, 0.03f);
        var heel = new float[thud.Length];
        Dsp.NoiseBurst(heel, rng, start, 0.001f, 0.015f, 0.8f * amp);
        Dsp.Filter(heel, Dsp.Kind.LowPass, 400f, 0.7f);
        for (int i = 0; i < thud.Length; i++) thud[i] += heel[i];

        Dsp.NoiseBurst(crunch, rng, start + 0.035f, 0.004f, 0.03f, 0.6f * amp);
        Dsp.Crackle(crunch, rng, start + 0.01f, 0.07f, 150f, 0.25f * amp, 1f, 0.0015f);
    }

    /// <summary>Earth and grit under a boot: low-mid only. Anything bright reads as glass or coins.</summary>
    static void FilterGround(float[] crunch)
    {
        Dsp.Filter(crunch, Dsp.Kind.BandPass, 900f, 0.7f);
        Dsp.Filter(crunch, Dsp.Kind.LowPass, 2500f, 0.7f);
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
        { "shove", "sfx_shove" },
        { "fire", "sfx_fire" }, { "shield", "sfx_shield" }, { "teleport", "sfx_teleport" },
        { "death", "sfx_death" }, { "arcane", "sfx_arcane" }, { "volley", "sfx_volley" },
        { "lightning", "sfx_lightning" }, { "vanish", "sfx_vanish" }, { "dash", "sfx_dash" },
        { "bird", "sfx_bird" }, { "heal", "sfx_heal" },
        { "relicRise", "sfx_relic_rise" }, { "relicTake", "sfx_relic_take" },
        { "turnWarning", "sfx_turn" }, { "matchStart", "sfx_start" }, { "victory", "sfx_victory" },
        { "defeat", "sfx_defeat" }, { "mist", "sfx_mist" },
    };

    /// <summary>
    /// Clips that are supplied rather than synthesised. Wired exactly like the table above, but a
    /// missing one warns instead of erroring, because the fix is different: everything in
    /// <see cref="BankClips"/> is rebuilt by Regenerate Art and Audio, so "regenerate first" is
    /// real advice for it and useless for these - no amount of regenerating will conjure a sound
    /// somebody recorded. AudioBank.Play falls back for both, so a gap is never silence.
    /// </summary>
    static readonly string[,] SourcedBankClips =
    {
        { "eldritch", "sfx_eldritch" }, { "pact", "sfx_pact" },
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

            for (int i = 0; i < SourcedBankClips.GetLength(0); i++)
            {
                SerializedProperty field = so.FindProperty(SourcedBankClips[i, 0]);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + SourcedBankClips[i, 1] + ".wav");
                if (field == null) { Debug.LogError("AudioBank has no field " + SourcedBankClips[i, 0]); continue; }
                if (clip == null)
                {
                    Debug.LogWarning("No " + SourcedBankClips[i, 1] + ".wav yet - "
                                     + SourcedBankClips[i, 0] + " falls back until one is added.");
                    continue;
                }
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
        /// A bird of prey's cry: a harmonic tone whose pitch rises to a peak a quarter of the way in
        /// and falls away, with a fast rasp through its loudness - a hawk screams, it does not whistle.
        /// </summary>
        public static void Cry(float[] b, Rng rng, float start, float dur, float from, float peak, float to, float rasp)
        {
            int offset = Sample(start), count = Sample(dur);
            double phase = 0;
            float[] harmonics = { 1f, 0.35f, 0.12f };
            float wobble = 0f;
            for (int i = 0; i < count; i++)
            {
                int n = offset + i;
                if (n < 0) continue;
                if (n >= b.Length) break;

                float u = i / (float)count;
                float f = u < 0.25f ? Mathf.Lerp(from, peak, u / 0.25f) : Sweep(u, 0.25f, 1f, peak, to);
                wobble = Mathf.Lerp(wobble, rng.Signed(), 0.02f);
                phase += f * (1f + 0.01f * wobble) / Rate;

                float t = i / (float)Rate;
                float grit = 1f - rasp * 0.5f * (1f + Mathf.Sin(Tau * 85f * t));
                float env = Mathf.Min(1f, t / 0.02f) * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Max(u, 0.5f)), 0.7f);

                float sum = 0f;
                for (int h = 0; h < harmonics.Length; h++)
                    sum += (float)Math.Sin(phase * Tau * (h + 1)) * harmonics[h];
                b[n] += sum * 0.5f * grit * env;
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
