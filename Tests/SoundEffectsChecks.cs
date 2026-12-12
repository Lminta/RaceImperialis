using System.Numerics;
using RaceImperialis.Audio;

internal static class SoundEffectsChecks
{
    public static int Run()
    {
        var backend = new CountingBackend();
        using var mixer = new SfxSystem(backend, new SoundSettings { Sfx = new() { ImpactCooldownSeconds = .2f } });
        var impact = new SfxImpact(1001, Vector2.Zero, "car", 10);
        var otherImpact = impact with { SourceId = 1002 };

        mixer.Update(new(Vector2.Zero, Vector2.UnitY, [], [impact, impact, otherImpact], true, 0));
        if (backend.PlayCount != 2)
            throw new Exception("Same-frame impact cooldowns did not distinguish sources.");
        mixer.Update(new(Vector2.Zero, Vector2.UnitY, [], [], false, .25f));
        mixer.Update(new(Vector2.Zero, Vector2.UnitY, [], [impact], true, .1f));
        if (backend.PlayCount != 2)
            throw new Exception("Paused time expired an impact cooldown.");
        mixer.Update(new(Vector2.Zero, Vector2.UnitY, [], [impact], true, .1f));
        if (backend.PlayCount != 3)
            throw new Exception("A source could not play again after its cooldown expired.");

        var horn = new SfxFrame(Vector2.Zero, Vector2.UnitY, [], [], true, .016f) { HornPosition = Vector2.Zero };
        mixer.Update(horn);
        mixer.Update(horn with { HornPosition = null });
        if (backend.PlayCount != 4 || backend.LastCue != SfxCue.Horn || backend.LastLoop)
            throw new Exception("A horn signal should play the horn clip as a single one-shot.");

        return 4;
    }

    private sealed class CountingBackend : ISfxBackend<SfxCue>
    {
        public int PlayCount { get; private set; }
        public SfxCue LastCue { get; private set; }
        public bool LastLoop { get; private set; }

        public ISfxVoice Play(SfxCue cue, bool loop, float phase = 0, int emitterId = 0, int? variantIndex = null)
        {
            PlayCount++;
            LastCue = cue;
            LastLoop = loop;
            return new FinishedVoice();
        }

        public void SetPaused(bool paused) { }
        public void Dispose() { }
    }

    private sealed class FinishedVoice : ISfxVoice
    {
        public bool Finished => true;
        public void SetMix(float volume, float pan, float pitch) { }
        public void Dispose() { }
    }
}
