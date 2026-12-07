using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using Xunit;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    /// <summary>A small custom drum kit over a fallback bank only replaces the keys it defines.</summary>
    public class DrumKeyFallbackTests
    {
        /// <summary>A bank whose only preset is a 128:0 kit with one zone on key 36.</summary>
        private static SoundFontFile KickOnlyKit()
        {
            var b = new SoundFontBuilder("Kick only");
            var s = b.AddSample("Kick", TestBanks.Sine441(), TestBanks.Rate, 36);
            var inst = b.AddInstrument("KickInst");
            b.AddZone(inst, s, 36, 36).SetGenerator(GeneratorType.SampleModes, 1);
            b.AddPreset("Kit", 128, 0, inst);
            return b.Build();
        }

        private static SoundFontSynthesizer Create(params SoundFontFile[] banks)
        {
            var s = new SoundFontSynthesizer(banks) { ReverbLevel = 0f, ChorusLevel = 0f };
            s.Initialize(48000);
            return s;
        }

        [Fact]
        public void KitKeyMissingInFirstBank_PlaysFallbackBanksKit()
        {
            var s = Create(KickOnlyKit(), TestBanks.CreateSineBank()); // second bank's kit has keys 42 and 46
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 36, 100));
            Assert.Equal(1, s.ActiveVoiceCount);  // the custom kit's own key
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 42, 100));
            Assert.Equal(2, s.ActiveVoiceCount);  // filled in from the fallback kit
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 50, 100));
            Assert.Equal(2, s.ActiveVoiceCount);  // neither kit has it
        }

        [Fact]
        public void WithoutFallbackBank_MissingKitKeyIsSilent()
        {
            var s = Create(KickOnlyKit());
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 42, 100));
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void MelodicChannels_DoNotFallBackPerKey()
        {
            // Preset 0:2 "Split" covers keys 60-72 only; a melodic key outside it stays silent even with a second bank.
            var s = Create(TestBanks.CreateSineBank(), TestBanks.CreateSineBank());
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 2));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 50, 100));
            Assert.Equal(0, s.ActiveVoiceCount);
        }
    }
}
