using System;
using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation
{
    // Effects come from the files in Resources/MuhanokAudio/Sfx (docs/AUDIO.md). An effect whose file is missing falls back to
    // the tone synthesised below. Music: the layered loops of MusicLibrary through MusicPlayer (menu, mine, prison, result);
    // without the library, a synthesised step sequencer. The zoo map plays its own song (MapMusicPlaying).
    // Siren: synthesised (Kenney has none), rises with chase pressure.
    public sealed class GameAudio : MonoBehaviour
    {
        private const int Rate = 44100;
        private RunSession session;
        private AudioSource music, siren, effects, varied;
        // Music ducking: an important effect (hit) lowers the music by DuckDb for DuckHold seconds, then it recovers over DuckRelease.
        private const float DuckDb = 5f, DuckHold = .4f, DuckRelease = .5f;
        private float duckUntil = -1f, duck = 1f;
        private const string SfxFolder = "MuhanokAudio/Sfx/";
        private AudioClip crack;
        private AudioClip[] jump, land, hit, bonk, cue, item, shield, beep, go, step, slip;
        private AudioClip[] warning, caught, newRecord, forkBlocked, gateDown, rescue;
        // Effects that wait a moment (warning after a slip, caught after the hit).
        private readonly System.Collections.Generic.List<(float at, AudioClip[] clips, float gain, bool duck)> later =
            new System.Collections.Generic.List<(float at, AudioClip[] clips, float gain, bool duck)>();
        private float lastSlipAt = -10f, lastForkBlockedAt = -10f, resultAt = -1f;
        private readonly System.Random pick = new System.Random();
        private float musicVolume = .35f, effectsVolume = .7f;
        // Read on the audio thread.
        private volatile float tempo = 96f, energy = .3f, level;
        private double phase;
        private int lastRescued, lastItems, lastShields;
        private bool warningSoon;
        private bool wasAirborne, wasSlowing;
        private GameFlowState lastState;
        private MusicPlayer loops;
        // A map that plays its own song (the zoo) silences the loops meanwhile.
        public bool MapMusicPlaying { get; set; }
        public float MusicVolume => musicVolume;
        public float EffectsVolume => effectsVolume;
        // The current ducking share of the music (1 normal); maps that play their own song follow it.
        public float MusicDuck => duck;
        // Whether the run that just ended set a new personal best (the bootstrap reads RunResults); new_record on the result.
        public Func<bool> NewBest { get; set; }
        public MusicSong Song => loops != null ? loops.Current : MusicSong.None;
        public void Configure(RunSession run, float musicLevel, float effectsLevel)
        {
            session = run; musicVolume = musicLevel; effectsVolume = effectsLevel;
            music = Source("Music", true); music.clip = AudioClip.Create("Muhanok Music", Rate * 2, 1, Rate, true, FillMusic); music.loop = true;
            var library = MusicLibrary.Load();
            if (MusicPlayer.Complete(library)) loops = new MusicPlayer(library, transform); else music.Play();
            siren = Source("Siren", true); siren.clip = Siren(); siren.loop = true; siren.volume = 0; siren.Play();
            effects = Source("Effects", false);
            varied = Source("Varied effects", false);
            beep = Load(() => Tone(.15f, f => 660, .4f), "count_beep");
            go = Load(() => Tone(.35f, f => 990, .45f), "count_go");
            jump = Load(() => Tone(.18f, f => 300 + f * 2600, .35f), "jump");
            step = Load(() => Tone(.09f, f => 150 - f * 80, .6f), "footstep_0", "footstep_1", "footstep_2", "footstep_3", "footstep_4");
            land = Load(() => Tone(.09f, f => 150 - f * 80, .6f), "land_0", "land_1", "land_2");
            hit = Load(() => Noise(.4f), "hit");
            bonk = Load(() => beep[0], "bonk_0", "bonk_1", "bonk_2");
            cue = Load(() => beep[0], "cue");
            slip = Load(() => Tone(.3f, f => 700 - f * 500, .4f), "slip");
            item = Load(() => Tone(.4f, f => 523 * Mathf.Pow(2, Mathf.Floor(f * 10) / 12f * 4), .4f), "item");
            shield = Load(() => Tone(.35f, f => 880 - f * 900, .45f), "shield");
            warning = Load(() => Tone(.3f, f => 700 - f * 300, .45f), "warning");
            caught = Load(() => Tone(.6f, f => 520 - f * 260, .45f), "caught");
            newRecord = Load(() => Tone(.6f, f => 523 * Mathf.Pow(2, Mathf.Floor(f * 4) / 12f * 4), .45f), "new_record");
            forkBlocked = Load(() => Noise(.25f), "fork_blocked");
            gateDown = Load(() => Noise(.5f), "gate_down");
            rescue = Load(() => Tone(.4f, f => 600 + f * 600, .4f), "monkey_rescue");
            crack = Shatter(.16f);
        }
        private AudioSource Source(string id, bool loop)
        {
            var node = new GameObject(id); node.transform.SetParent(transform, false);
            var source = node.AddComponent<AudioSource>(); source.playOnAwake = false; source.loop = loop; source.spatialBlend = 0; return source;
        }
        // Loads the named effect files (variants of one sound); an effect with no file found uses the synthesised fallback.
        private static AudioClip[] Load(Func<AudioClip> fallback, params string[] names)
        {
            var clips = new System.Collections.Generic.List<AudioClip>(names.Length);
            foreach (var name in names) { var clip = Resources.Load<AudioClip>(SfxFolder + name); if (clip != null) clips.Add(clip); }
            if (clips.Count == 0) clips.Add(fallback());
            return clips.ToArray();
        }
        // True when the named effect has a file (it is not the synthesised fallback); tests use it.
        public static bool HasEffectFile(string name) => Resources.Load<AudioClip>(SfxFolder + name) != null;
        private void Play(AudioClip[] clips, float gain)
        {
            if (effects == null || clips == null || clips.Length == 0) return;
            effects.PlayOneShot(clips[clips.Length == 1 ? 0 : pick.Next(clips.Length)], effectsVolume * gain);
        }
        // Repeating effects (footsteps, landings): a random variant at a pitch within +-5 % so the repeats sound less alike.
        private void PlayVaried(AudioClip[] clips, float gain)
        {
            if (varied == null || clips == null || clips.Length == 0) return;
            varied.pitch = 1f + ((float)pick.NextDouble() * 2f - 1f) * .05f;
            varied.PlayOneShot(clips[clips.Length == 1 ? 0 : pick.Next(clips.Length)], effectsVolume * gain);
        }
        // Lowers the music under an effect the player must hear.
        public void Duck() { duckUntil = Time.unscaledTime + DuckHold; }
        // In-game gain of each effect relative to the effects volume (files are all peak-normalised to -1 dBFS).
        // Tuned with Tools/Audio/check_sfx_mix.py against the loudest state of every song (see docs/AUDIO.md).
        private const float JumpGain = .8f, LandGain = .6f, StepGain = .6f, HitGain = 1f, BonkGain = .75f, CueGain = .75f,
            BeepGain = .9f, GoGain = .75f, SlipGain = .75f, ItemGain = .8f, ShieldGain = .6f;
        private const float WarningGain = 1f, CaughtGain = 1f, NewRecordGain = 1f, ForkBlockedGain = 1f, GateGain = .9f, RescueGain = .7f,
            RoarGain = .6f, AlarmGain = .45f;
        // Sound review: the warning waits 0.15 s after a slip so the two do not smear; the blocked-fork clunk repeats at most
        // every 0.4 s while the runner keeps leaning; caught follows the hit; new record a moment after the result opens.
        public const float WarningAfterSlip = .15f, ForkBlockedGap = .4f, CaughtAfterHit = .35f, NewRecordDelay = .8f;
        private void Later(float delay, AudioClip[] clips, float gain, bool duck)
        {
            if (delay <= 0f) { Play(clips, gain); if (duck) Duck(); } else later.Add((Time.unscaledTime + delay, clips, gain, duck));
        }
        // Leaning into the blocked rail at the fork (closed map): a short clunk, at most every ForkBlockedGap seconds.
        public void ForkBlocked()
        {
            if (Time.unscaledTime - lastForkBlockedAt < ForkBlockedGap) return;
            lastForkBlockedAt = Time.unscaledTime; Play(forkBlocked, ForkBlockedGain); Duck();
        }
        // The iron gate of the zoo comes down.
        public void GateDown() => Play(gateDown, GateGain);
        // A monkey joins the troop (the prison stage plays its own rescue clip at the cell door).
        public void MonkeyRescued() => Play(rescue, RescueGain);
        public void SetVolumes(float musicLevel, float effectsLevel) { musicVolume = Mathf.Clamp01(musicLevel); effectsVolume = Mathf.Clamp01(effectsLevel); }
        public void Countdown(bool final) { if (final) Play(go, GoGain); else Play(beep, BeepGain); }
        // A short step for a KneeStep on the stairs (the bootstrap calls it with the camera effect), under the music.
        public void Footstep() => PlayVaried(step, StepGain);
        // The zoo lion's paws: quiet far away, full at the heels (closeness 0..1). They repeat, so they do not duck the music.
        public const float LionStepFar = .08f, LionStepNear = 1f;
        private AudioClip[] lionStep;
        public static float LionStepGain(float closeness) => Mathf.Lerp(LionStepFar, LionStepNear, Mathf.Clamp01(closeness) * Mathf.Clamp01(closeness));
        public void LionStep(float closeness)
        {
            if (lionStep == null) lionStep = Load(() => Tone(.12f, f => 90 - f * 40, .6f), "lion_step_0", "lion_step_1", "lion_step_2");
            PlayVaried(lionStep, LionStepGain(closeness));
        }
        // A short glassy break when the ranking strip passes a row.
        public void Crack() { if (effects != null && crack != null) effects.PlayOneShot(crack, effectsVolume * .55f); }
        // The guard's baton hits in the capture scene.
        public void Bonk() => Play(bonk, BonkGain);
        // A coach hint line appears.
        public void Cue() => Play(cue, CueGain);
        // A map's own effect clip (prison lock clicks, the cell opening) at the effects volume.
        public void PlayEffect(AudioClip clip, float gain = 1f) { if (effects != null && clip != null) effects.PlayOneShot(clip, effectsVolume * gain); }

        // Chaser sound hook (plan 6-8): played when a warning lands. Files MuhanokAudio/Sfx/lion_roar and alarm_bell when
        // present; the police use the siren swell, the others fall back to the hit sound.
        private AudioClip[] roar, alarmBell;
        private int lastLunges;
        public void ChaserCue(ChaserSound sound)
        {
            if (sound == ChaserSound.Siren) { if (siren != null) siren.volume = Mathf.Max(siren.volume, effectsVolume * .45f); return; }
            if (roar == null) { roar = Load(() => hit[0], "lion_roar"); alarmBell = Load(() => hit[0], "alarm_bell"); }
            if (sound == ChaserSound.Roar) Play(roar, RoarGain); else Play(alarmBell, AlarmGain);
            Duck();
        }
        private void Update()
        {
            if (session == null) return;
            // The chaser lunged (the prison alarm): its sound and the alert tone.
            if (session.Lunges > lastLunges && session.Flow.State == GameFlowState.Running)
            {
                ChaserCue(session.Chaser.Sound);
                Later(Time.unscaledTime - lastSlipAt < .3f ? WarningAfterSlip : 0f, warning, WarningGain, true);
            }
            for (int i = later.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= later[i].at) { var due = later[i]; later.RemoveAt(i); Play(due.clips, due.gain); if (due.duck) Duck(); }
            lastLunges = session.Lunges;
            var state = session.Flow.State;
            bool running = state == GameFlowState.Running && !session.Paused;
            // On foot: fast and full, a little faster each lap; the cart: slow and soft; menus: calm.
            bool cart = session.Runner.Riding;
            int lap = RouteSurface.CycleAt(RouteSurface.SequenceAt(session.Runner.Z));
            tempo = running ? (cart ? 92f : 128f + 4f * Math.Min(6, lap)) : 84f;
            energy = running ? (cart ? .35f : 1f) : .3f;
            float target = state == GameFlowState.Result || state == GameFlowState.Caught ? .25f : running ? 1f : .6f;
            level = Mathf.MoveTowards(level, target, Time.unscaledDeltaTime);
            duck = Time.unscaledTime < duckUntil ? Mathf.Pow(10f, -DuckDb / 20f)
                : Mathf.MoveTowards(duck, 1f, (1f - Mathf.Pow(10f, -DuckDb / 20f)) * Time.unscaledDeltaTime / DuckRelease);
            music.volume = loops != null || MapMusicPlaying ? 0f : musicVolume * duck;
            if (loops != null)
            {
                var prison = session.Prison;
                var musicTarget = MusicPlayer.Decide(state, session.Paused, session.Sections.Current.Kind, prison.Phase, prison.WardenChasing,
                    session.ChaserVisible ? session.Pursuit.Closeness : 0f, MapMusicPlaying, loops.Hiding);
                loops.Tick(musicTarget, musicVolume * duck, Time.unscaledDeltaTime);
            }
            // The siren swells as the police come within ShowGap (distance chase).
            float danger = running && !session.Runner.Riding ? Mathf.InverseLerp(ChaseTuning.ShowGap, 0f, session.ChaseGap) : 0f;
            // The looping siren is the police; the lion and the warden have their own cue (ChaserCue) until they get loops.
            if (session.Chaser.Sound != ChaserSound.Siren) danger = 0f;
            siren.volume = Mathf.MoveTowards(siren.volume, danger * effectsVolume * .45f, Time.unscaledDeltaTime);
            if (state == GameFlowState.Running)
            {
                // Every rescue (mine wall, call item, prison cell, roof) goes through RunSession.Rescue and grows the troop.
                if (session.Troop.Rescued > lastRescued) MonkeyRescued();
                // The chaser is coming close (RunSession.CueGap): a short cue, from farther away with the sharp ears trait.
                if (session.ChaserCloseCue && !warningSoon) Cue();
                warningSoon = session.ChaserCloseCue;
                if (session.Items.Collected > lastItems) Play(item, ItemGain);
                if (session.ShieldSaves > lastShields) Play(shield, ShieldGain);
                bool airborne = session.Runner.Y > .05f;
                if (airborne && !wasAirborne) Play(jump, JumpGain);
                if (!airborne && wasAirborne) PlayVaried(land, LandGain);
                wasAirborne = airborne;
                // A missed knee step on the stairs also slows the runner; only a real slip (banana, floor) squelches.
                bool slowing = session.Runner.Slowing;
                if (slowing && !wasSlowing && (session.LastSlipSource == SlipSource.Banana || session.LastSlipSource == SlipSource.Floor)) { Play(slip, SlipGain); lastSlipAt = Time.unscaledTime; }
                wasSlowing = slowing;
            }
            if (state == GameFlowState.Caught && lastState != GameFlowState.Caught) { Play(hit, HitGain); Duck(); Later(CaughtAfterHit, caught, CaughtGain, true); }
            if (state == GameFlowState.Result && lastState != GameFlowState.Result) resultAt = Time.unscaledTime + NewRecordDelay;
            if (resultAt >= 0f && Time.unscaledTime >= resultAt)
            {
                resultAt = -1f;
                if (state == GameFlowState.Result && NewBest != null && NewBest()) { Play(newRecord, NewRecordGain); Duck(); }
            }
            lastRescued = session.Troop.Rescued; lastItems = session.Items.Collected; lastShields = session.ShieldSaves; lastState = state;
        }

        // Audio thread: 16-step pattern in A minor pentatonic with kick, hat, bass and lead.
        private static readonly int[] Lead = { 0, 3, 5, 7, 10, 7, 5, 3, 0, 5, 7, 12, 10, 7, 5, 3 };
        private static readonly int[] Bass = { 0, 0, 7, 0, 5, 5, 3, 3 };
        private uint noise = 22222;
        private void FillMusic(float[] data)
        {
            float bpm = tempo, e = energy, l = level;
            double stepLength = Rate * 60.0 / bpm / 4.0;
            for (int i = 0; i < data.Length; i++)
            {
                int step = (int)(phase / stepLength) % 16;
                double inStep = (phase % stepLength) / stepLength;
                double t = phase / Rate;
                float kick = step % 4 == 0 ? (float)(Math.Sin(2 * Math.PI * (55 + 90 * Math.Exp(-inStep * 18)) * inStep * stepLength / Rate) * Math.Exp(-inStep * 7)) : 0f;
                noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
                float hat = step % 2 == 1 ? ((noise & 0xFFFF) / 32768f - 1f) * (float)Math.Exp(-inStep * 30) * .25f * e : 0f;
                double bassFreq = 55 * Math.Pow(2, Bass[step / 2] / 12.0);
                float bass = (Math.Sin(2 * Math.PI * bassFreq * t) > 0 ? .22f : -.22f) * (float)Math.Exp(-inStep * 2.5);
                double leadFreq = 440 * Math.Pow(2, Lead[step] / 12.0);
                float lead = (float)(Math.Sin(2 * Math.PI * leadFreq * t) + .3 * Math.Sin(4 * Math.PI * leadFreq * t)) * (float)Math.Exp(-inStep * 5) * .12f * e;
                data[i] = (kick * .55f * (.4f + .6f * e) + hat + bass + lead) * .55f * l;
                phase += 1;
            }
            if (phase > Rate * 600.0) phase = 0;
        }

        private static AudioClip Tone(float seconds, Func<float, float> frequency, float volume)
        {
            int length = (int)(Rate * seconds); var samples = new float[length]; double phase = 0;
            for (int i = 0; i < length; i++)
            {
                float f = i / (float)length;
                phase += 2 * Math.PI * frequency(f) / Rate;
                samples[i] = (float)Math.Sin(phase) * volume * (1 - f) * Mathf.Clamp01(i / 200f);
            }
            var clip = AudioClip.Create("tone", length, 1, Rate, false); clip.SetData(samples, 0); return clip;
        }
        private static AudioClip Shatter(float seconds)
        {
            int length = (int)(Rate * seconds); var samples = new float[length]; var random = new System.Random(11);
            for (int i = 0; i < length; i++) { float f = i / (float)length; float env = Mathf.Exp(-f * 9); samples[i] = ((float)random.NextDouble() * 2 - 1) * env * .45f + (float)Math.Sin(i * 2 * Math.PI * 2400 / Rate) * env * .25f; }
            var clip = AudioClip.Create("crack", length, 1, Rate, false); clip.SetData(samples, 0); return clip;
        }
        private static AudioClip Noise(float seconds)
        {
            int length = (int)(Rate * seconds); var samples = new float[length]; var random = new System.Random(7);
            for (int i = 0; i < length; i++) { float f = i / (float)length; samples[i] = ((float)random.NextDouble() * 2 - 1) * (1 - f) * (1 - f) * .7f + (float)Math.Sin(i * 2 * Math.PI * 70 / Rate) * (1 - f) * .5f; }
            var clip = AudioClip.Create("hit", length, 1, Rate, false); clip.SetData(samples, 0); return clip;
        }
        private static AudioClip Siren()
        {
            int length = Rate * 2; var samples = new float[length]; double phase = 0;
            for (int i = 0; i < length; i++)
            {
                double f = i < length / 2 ? 650 : 900;
                phase += 2 * Math.PI * f / Rate;
                samples[i] = (float)(Math.Sin(phase) > 0 ? .3 : -.3) * .5f + (float)Math.Sin(phase) * .25f;
            }
            var clip = AudioClip.Create("siren", length, 1, Rate, false); clip.SetData(samples, 0); return clip;
        }
    }
}
