using System;
using System.IO;
using System.Linq;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;

// Offline voice synthesis. Never look up or install a voice on the user's behalf.
internal static class Speech {
    private static void Render(string path, string key, string language, VoiceGender gender, string[] numbers) {
        using (var speech = new SpeechSynthesizer()) {
            var voices = speech.GetInstalledVoices().Where(v => v.Enabled)
                .Select(v => v.VoiceInfo)
                .Where(v => v.Culture.TwoLetterISOLanguageName == language)
                .OrderByDescending(v => v.Gender == gender)
                .ThenByDescending(v => v.Culture.Name == (language == "zh" ? "zh-CN" : "en-US"));
            var selected = voices.FirstOrDefault();
            if (selected == null) {
                Console.WriteLine("No {0} speech pack. Using tones for {1}.", language, key);
                return;
            }
            speech.SelectVoice(selected.Name);
            var format = new SpeechAudioFormatInfo(22050, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
            for (int n = 1; n <= 10; n++) {
                string file = Path.Combine(path, key + n + ".wav");
                speech.SetOutputToWaveFile(file, format);
                speech.Volume = 100;
                speech.Rate = language == "zh" ? -1 : 0;
                speech.Speak(numbers[n] + (language == "zh" ? "。" : "!"));
                speech.SetOutputToNull();
            }
        }
    }

    private static void Main(string[] args) {
        var en = new[]{"","One","Two","Three","Four","Five","Six","Seven","Eight","Nine","Ten"};
        var zh = new[]{"","一","二","三","四","五","六","七","八","九","十"};
        Render(args[0], "male", "en", VoiceGender.Male, en);
        Render(args[0], "female", "en", VoiceGender.Female, en);
        Render(args[0], "zh", "zh", VoiceGender.Female, zh);
    }
}
