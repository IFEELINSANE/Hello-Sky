using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Itachi.Core;
using Itachi.Core.Store;
using Itachi.Service;
using SherpaOnnx;

namespace Itachi.Voice;

static class Where
{
    public static string Audio(string f) => Near(Path.Combine("audio", f));
    /// <summary>The small models come with the program. A copy in the models folder is used first.</summary>
    static string Near(string f) { var own = Path.Combine(Paths.Models, f); if (File.Exists(own)) return own; var with = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "models", f)); return File.Exists(with) ? with : own; }
    public static string Kws(string f) => Near(Path.Combine("audio", "sherpa-onnx-kws-zipformer-gigaspeech-3.3M-2024-01-01", f));
    public static string Kokoro(string f) => Path.Combine(Paths.Models, "audio", "kokoro-multi-lang-v1_0", f);
}

/// <summary>Cleans, finds and cuts out speech. Runs on one thread, on 32 ms frames.</summary>
public sealed class Ears : IDisposable
{
    readonly VoiceActivityDetector _vad; readonly OnlineSpeechDenoiser? _clean; KeywordSpotter? _spot; OnlineStream? _wake; bool _was; readonly List<float> _keep = []; int _hot, _quiet; readonly float _pause; readonly List<float> _past = []; int _from = -1;
    /// <summary>Started: speech is certain. Paused: a short gap, worth starting recognition on. Resumed: the gap wasn't the end. Finished: the turn is over.</summary>
    public event Action? Started; public event Action<float[]>? Paused; public event Action? Resumed; public event Action<float[]>? Finished; public event Action? Woken; public bool Wake { get; private set; }

    /// <param name="pause">Silence that ends a turn. Shorter feels quicker but cuts people off.</param>
    public Ears(bool denoise, float pause = 1.25f)
    {
        var v = new VadModelConfig { SampleRate = Mic.Rate, NumThreads = 1 }; v.SileroVad.Model = Where.Audio("silero_vad.onnx"); v.SileroVad.Threshold = .65f; v.SileroVad.MinSilenceDuration = .28f; _pause = pause; v.SileroVad.MinSpeechDuration = .18f; v.SileroVad.MaxSpeechDuration = 25; v.SileroVad.WindowSize = Mic.Frame; _vad = new(v, 40);
        if (denoise) { var d = new OnlineSpeechDenoiserConfig(); d.Model.Gtcrn.Model = Where.Audio("gtcrn_simple.onnx"); d.Model.NumThreads = 1; _clean = new(d); }
    }

    /// <summary>How readily the name is heard: tuned for reliable "Hey Sky" / "Hello Sky" / "Hi Sky" detection even with neural denoising enabled.</summary>
    public static float Boost = 2.6f, Sure = .06f;

    public void EnableWake(bool on)
    {
        Wake = on; if (!on || _spot != null) return;
        var c = new KeywordSpotterConfig { MaxActivePaths = 4, KeywordsScore = Boost, KeywordsThreshold = Sure }; c.FeatConfig.SampleRate = Mic.Rate; c.FeatConfig.FeatureDim = 80; c.ModelConfig.Transducer.Encoder = Where.Kws("encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx"); c.ModelConfig.Transducer.Decoder = Where.Kws("decoder-epoch-12-avg-2-chunk-16-left-64.onnx"); c.ModelConfig.Transducer.Joiner = Where.Kws("joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx"); c.ModelConfig.Tokens = Where.Kws("tokens.txt"); c.ModelConfig.NumThreads = 1;
        // The library reads the names once, from a file (handed over in memory they lose their accents), so the file is this moment's own.
        var file = Path.Combine(Path.GetTempPath(), $"itachi-names-{Guid.NewGuid():n}.txt"); File.WriteAllText(file, Names(), new UTF8Encoding(false)); c.KeywordsFile = file;
        try { _spot = new(c); _wake = _spot.CreateStream(); } finally { try { File.Delete(file); } catch (IOException) { } }
    }
    /// <summary>Spellings of the name in the spotter's own word pieces, covering how people say it.</summary>
    static string Names()
    {
        var known = File.ReadLines(Where.Kws("tokens.txt")).Select(l => l.Split(' ')[0]).ToHashSet();
        // Keep only variants representable with the packaged model's vocabulary.
        const string hey = "\u2581HE Y \u2581S K Y";
        string[] say = [hey, "\u2581HE Y \u2581S K I", "\u2581HE Y \u2581S K I E",
                        "\u2581HE L LO \u2581S K Y", "\u2581HE L L O \u2581S K Y", "\u2581HE LO \u2581S K Y",
                        "\u2581HE L LO \u2581S K I", "\u2581HE L LO \u2581S K I E", "\u2581HI \u2581S K Y"];
        var valid = say.Where(s => s.Split(' ').All(known.Contains)).ToArray();
        if (!valid.Contains(hey)) throw new InvalidDataException("Missing Hey Sky wake tokens.");
        return string.Join('\n', valid.Select(s => s + " @HELLO_SKY"));
    }

    public void Hear(float[] frame)
    {
        if (_clean != null) { _keep.AddRange(_clean.Run(frame, Mic.Rate).Samples ?? []); if (_keep.Count < Mic.Frame) return; frame = [.. _keep.Take(Mic.Frame)]; _keep.RemoveRange(0, Mic.Frame); }
        // Feed neural-denoised frames directly to both wake spotter and Silero VAD so background noise is stripped first.
        if (Wake && _spot != null && _wake != null)
        {
            _wake.AcceptWaveform(Mic.Rate, frame);
            while (_spot.IsReady(_wake)) { _spot.Decode(_wake); if (_spot.GetResult(_wake).Keyword.Length > 0) { _spot.Reset(_wake); Woken?.Invoke(); } }
        }
        _vad.AcceptWaveform(frame); while (!_vad.IsEmpty()) _vad.Pop(); var now = _vad.IsSpeechDetected(); _past.AddRange(frame);
        if (now && !_was) { if (_from < 0) _from = Math.Max(0, _past.Count - Mic.Rate * 55 / 100); else if (_quiet > 0) Resumed?.Invoke(); _quiet = 0; } // the detector needs a moment, so reach back for the first word
        _hot = now ? _hot + 1 : 0; if (_hot == 1) Started?.Invoke();
        if (!now && _was) { _quiet = Mic.Rate * 22 / 100; Paused?.Invoke(Cut()); } else if (!now && _from >= 0) _quiet += frame.Length;
        if (_from >= 0 && (!now && _quiet >= _pause * Mic.Rate || _past.Count - _from > Mic.Rate * 28)) { var s = Cut(); _from = -1; _quiet = 0; _past.Clear(); Finished?.Invoke(s); }
        if (_from < 0 && _past.Count > Mic.Rate * 2) _past.RemoveRange(0, _past.Count - Mic.Rate); _was = now;
    }
    float[] Cut() => [.. _past.Skip(_from).SkipLast(Math.Max(0, _quiet - Mic.Rate * 15 / 100))];
    public void Reset() { _vad.Reset(); _hot = _quiet = 0; _was = false; _from = -1; _keep.Clear(); _past.Clear(); }
    public bool Hearing => _was;
    public void Dispose() { _vad.Dispose(); _clean?.Dispose(); _wake?.Dispose(); _spot?.Dispose(); }
}

public sealed record Heard(string Text, string Lang, double Ms);

/// <summary>Whisper on the local GPU, as a small server that starts with listening and leaves after a while.</summary>
public sealed class Whisper(Settings settings) : IDisposable
{
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(120) }; readonly SemaphoreSlim _gate = new(1); Process? _p; int _port; long _used;
    static string Exe => Path.Combine(Paths.Models, "bin", "whisper", "Release", "whisper-server.exe"); static string Model => Path.Combine(Paths.Models, "asr", "ggml-large-v3-turbo-q5_0.bin");
    public static bool Installed => File.Exists(Exe) && File.Exists(Model); public bool Running => _p is { HasExited: false };
    // Names the model would otherwise mishear. It is a hint to the recogniser, nothing more.
    string Hint(string lang) => (lang switch {
        "hi" => "हे स्काई, हिंदी, YouTube, Chrome, Notepad.",
        "bn" => "হে স্কাই, বাংলা, YouTube, Chrome, Notepad.",
        "en" => "Hey Sky, YouTube, Chrome, Notepad.",
        _ => "Hey Sky, हे स्काई, হে স্কাই, YouTube, Chrome, Notepad."
    }) + " " + settings.Get("voice.words", "");
    public static string LanguageCode(string? name) => name?.Trim().ToLowerInvariant() switch {
        "hindi" or "hi" => "hi", "bengali" or "bangla" or "bn" => "bn",
        "english" or "en" => "en", "urdu" or "ur" => "ur", _ => "auto"
    };
    string InputLanguage => LanguageCode(settings.Get("voice.lang","auto")) switch {
        "ur" => "auto", var code => code
    };
    public static bool RetryHindi(string mode,string detected,string transcript) =>
        mode=="auto" && LanguageCode(detected)=="ur" && !transcript.Any(ch=>ch is >= 'ঀ' and <= '৿');


    public async Task Ready(CancellationToken c = default)
    {
        await _gate.WaitAsync(c);
        try
        {
            _used = Environment.TickCount64; if (Running) return; if (!Installed) throw new InvalidOperationException("The local speech recogniser isn't installed.");
            var l = new TcpListener(System.Net.IPAddress.Loopback, 0); l.Start(); _port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            var i = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(Exe)! }; foreach (var a in new[] { "-m", Model, "--host", "127.0.0.1", "--port", _port.ToString(), "-l", "auto", "-fa", "-t", "4" }) i.ArgumentList.Add(a);
            _p = Process.Start(i)!; Leash.Hold(_p); _p.ErrorDataReceived += (_, _) => { }; _p.OutputDataReceived += (_, _) => { }; _p.BeginErrorReadLine(); _p.BeginOutputReadLine(); var w = Stopwatch.StartNew();
            while (w.Elapsed < TimeSpan.FromSeconds(120)) { if (_p.HasExited) throw new InvalidOperationException("The speech recogniser stopped while starting."); try { (await _http.GetAsync($"http://127.0.0.1:{_port}/", c)).Dispose(); _ = await Once(new float[Mic.Rate], "en", c); Log.Info($"speech recogniser ready in {w.ElapsedMilliseconds} ms"); return; } catch (HttpRequestException) { await Task.Delay(60, c); } }
            Stop(); throw new TimeoutException("The speech recogniser took too long to start.");
        }
        finally { _gate.Release(); }
    }

    public async Task<Heard> Read(float[] s, CancellationToken c = default)
    {
        var w = Stopwatch.StartNew(); await Ready(c);
        var mode=InputLanguage;
        var (t,l)=await Once(s,mode,c);
        if(RetryHindi(mode,l,t)) (t,l)=await Once(s,"hi",c);
        _used=Environment.TickCount64;
        var clean=Tidy(t);
        var script=Itachi.Core.Mind.Router.Language(clean);
        return new(clean,script is "hi" or "bn" or "hinglish" ? script : LanguageCode(l),w.Elapsed.TotalMilliseconds);
    }
    /// <summary>What was said and when, for subtitles.</summary>
    public async Task<List<Itachi.Service.Line>> Timed(float[] s, CancellationToken c = default)
    {
        await Ready(c); var mode=InputLanguage; var d = await Send(s, mode, c); var l = d.Str("detected_language") ?? d.Str("language") ?? "en"; if (RetryHindi(mode,l,d.Str("text")??"")) d = await Send(s, "hi", c); _used = Environment.TickCount64;
        if (!d.TryGetProperty("segments", out var g)) return []; var made = new List<Itachi.Service.Line>();
        // A segment that doesn't begin with a space continues the word before it, so the two belong together.
        foreach (var x in g.EnumerateArray()) { var t = x.Str("text") ?? ""; if (made.Count > 0 && t.Length > 0 && !char.IsWhiteSpace(t[0])) made[^1] = made[^1] with { To = x.Num("end") ?? made[^1].To, Text = made[^1].Text + t }; else made.Add(new(x.Num("start") ?? 0, x.Num("end") ?? 0, t)); }
        return [.. made.Select(x => x with { Text = Tidy(x.Text) }).Where(x => x.Text.Length > 0)];
    }
    async Task<(string, string)> Once(float[] s, string lang, CancellationToken c)
    {
        var d = await Send(s, lang, c); return (d.Str("text") ?? "", d.Str("detected_language") ?? d.Str("language") ?? (lang == "auto" ? "en" : lang));
    }
    async Task<JsonElement> Send(float[] s, string lang, CancellationToken c)
    {
        using var f = new MultipartFormDataContent(); var b = new ByteArrayContent(Wav.Bytes(s, Mic.Rate)); b.Headers.ContentType = new MediaTypeHeaderValue("audio/wav"); f.Add(b, "file", "a.wav"); f.Add(new StringContent("verbose_json"), "response_format"); f.Add(new StringContent(lang), "language"); f.Add(new StringContent("0.0"), "temperature"); f.Add(new StringContent(Hint(lang)), "prompt");
        using var r = await _http.PostAsync($"http://127.0.0.1:{_port}/inference", f, c); r.EnsureSuccessStatusCode(); return Json.Read<JsonElement>(await r.Content.ReadAsStringAsync(c));
    }
    /// <summary>Drops the phrases Whisper invents from silence, and repairs the ways it spells the name.</summary>
    public static string Tidy(string t)
    {
        t = Regex.Replace(t, @"\[[^\]]*\]|\([^)]*\)|♪", "").ReplaceLineEndings(" "); t = Regex.Replace(t, @"\s+", " ").Trim(); if (Regex.IsMatch(t, @"^(thank you( for watching| very much)?|thanks for watching|bye|you|\.+|please subscribe.*|subtitles by.*|धन्यवाद|सब्सक्राइब.*)[.! ।]*$", RegexOptions.IgnoreCase)) return "";
        return Regex.Replace(t, @"(?i)(?<!\w)(?:hello[ ,]+sky|\u0939\u0948\u0932\u094b\s+\u0938\u094d\u0915\u093e\u0908)(?!\w)", "Hello Sky");
    }
    public void Trim(TimeSpan idle) { if (Running && Environment.TickCount64 - _used > idle.TotalMilliseconds) Stop(); }
    public void Stop() { var p = _p; _p = null; if (p is { HasExited: false }) { p.Kill(); p.WaitForExit(3000); } p?.Dispose(); }
    public void Dispose() { Stop(); _http.Dispose(); }
}

public static class Wav
{
    public static byte[] Bytes(float[] s, int rate)
    {
        var m = new MemoryStream(44 + s.Length * 2); using var b = new BinaryWriter(m); b.Write("RIFF"u8); b.Write(36 + s.Length * 2); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(rate); b.Write(rate * 2); b.Write((short)2); b.Write((short)16); b.Write("data"u8); b.Write(s.Length * 2); foreach (var x in s) b.Write((short)(Math.Clamp(x, -1, 1) * 32767)); b.Flush(); return m.ToArray();
    }
    public static (float[] S, int Rate) Read(string f)
    {
        var d = File.ReadAllBytes(f); int i = 12, rate = 0, ch = 1; while (i + 8 <= d.Length) { var id = Encoding.ASCII.GetString(d, i, 4); var n = BitConverter.ToInt32(d, i + 4); if (id == "fmt ") { ch = BitConverter.ToInt16(d, i + 10); rate = BitConverter.ToInt32(d, i + 12); } if (id == "data") { n = Math.Min(n, d.Length - i - 8); var s = new float[n / 2 / ch]; for (int k = 0; k < s.Length; k++) s[k] = BitConverter.ToInt16(d, i + 8 + k * 2 * ch) / 32768f; return (s, rate); } i += 8 + n + (n & 1); }
        throw new InvalidDataException("Not a wave file.");
    }
    public static float[] Resample(float[] s, int from, int to) { if (from == to) return s; var o = new float[(long)s.Length * to / from]; for (int i = 0; i < o.Length; i++) { var x = (double)i * from / to; var k = (int)x; var f = (float)(x - k); o[i] = s[k] * (1 - f) + (k + 1 < s.Length ? s[k + 1] : 0) * f; } return o; }
}

public interface ITalk { string Id { get; } bool Available { get; } IAsyncEnumerable<float[]> Speak(string text, string lang, CancellationToken c); }

/// <summary>ElevenLabs cloud female voice using raw 24 kHz PCM so it plays natively with zero delay and drives lip-sync.</summary>
public sealed class ElevenLabsVoice(Secrets secrets, Settings settings) : ITalk, IDisposable
{
    public const string DefaultVoiceId = "EXAVITQu4vr4xnSDxMaL"; // Sarah (warm premade female voice)
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(12) };
    public string Id => "elevenlabs";
    public bool Available => secrets.Has("elevenlabs");

    public sealed record VoiceOption(string Id, string Name, string Category, string Gender, string Accent, string Description, bool Premade);

    /// <summary>Fetches the actual voices usable on the owner's ElevenLabs API key, sorted with free/premade female voices first.</summary>
    public async Task<List<VoiceOption>> ListVoicesAsync(CancellationToken c = default)
    {
        var key = secrets.Get("elevenlabs");
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("No ElevenLabs API key saved yet.");
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.elevenlabs.io/v1/voices");
        req.Headers.TryAddWithoutValidation("xi-api-key", key);
        using var res = await _http.SendAsync(req, c);
        var json = await res.Content.ReadAsStringAsync(c);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"ElevenLabs voices error ({(int)res.StatusCode}): {(json.Length > 160 ? json[..160] : json)}");
        var list = new List<VoiceOption>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("voices", out var arr))
        {
            foreach (var v in arr.EnumerateArray())
            {
                var id = v.Str("voice_id") ?? "";
                var name = v.Str("name") ?? id;
                var cat = v.Str("category") ?? "";
                var desc = v.Str("description") ?? "";
                var gender = "";
                var accent = "";
                if (v.TryGetProperty("labels", out var lbl) && lbl.ValueKind == JsonValueKind.Object)
                {
                    gender = lbl.Str("gender") ?? "";
                    accent = lbl.Str("accent") ?? "";
                }
                var premade = cat.Equals("premade", StringComparison.OrdinalIgnoreCase) || cat.Equals("generated", StringComparison.OrdinalIgnoreCase) || cat.Equals("cloned", StringComparison.OrdinalIgnoreCase);
                list.Add(new(id, name, cat, gender, accent, desc, premade));
            }
        }
        return [.. list.Where(v => string.Equals(v.Gender, "female", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.Premade)
            .ThenByDescending(v => v.Gender.Equals("female", StringComparison.OrdinalIgnoreCase))
            .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)];
    }

    readonly System.Collections.Concurrent.ConcurrentDictionary<string,bool> _verified = new();
    async Task<bool> Female(string id, CancellationToken c)
    {
        if (id == DefaultVoiceId || _verified.ContainsKey(id)) return true;
        var voices = await ListVoicesAsync(c);
        if (!voices.Any(v => v.Id == id && string.Equals(v.Gender,"female",StringComparison.OrdinalIgnoreCase))) return false;
        _verified[id] = true;
        return true;
    }

    public static object Delivery(string mood, string model)
    {
        var t = Emotion.VoiceTone(mood);
        if (model == "eleven_multilingual_v2")
            return new { stability=t.Stability, similarity_boost=t.Similarity, speed=t.SpeedFactor, style=Math.Min(.22,t.Style*.4) };
        return new { stability=t.Stability, similarity_boost=t.Similarity, speed=t.SpeedFactor };
    }

    public async IAsyncEnumerable<float[]> Speak(string text, string lang, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken c)
    {
        var key = secrets.Get("elevenlabs");
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("No ElevenLabs API key saved.");
        var voiceId = settings.Get("voice.elevenlabs.id", DefaultVoiceId).Trim();
        if (voiceId.Length == 0) voiceId = DefaultVoiceId;
        if (!await Female(voiceId,c)) throw new InvalidOperationException("Select a verified female voice in Settings.");
        var modelId = settings.Get("voice.elevenlabs.model", "eleven_multilingual_v2").Trim();
        if (modelId.Length == 0) modelId = "eleven_multilingual_v2";

        // Determine explicit language code for Flash/Turbo models when user explicitly locks Hindi/Bengali/English

        var activeLang = lang is "hi" or "bn" or "en" ? lang : null;
        var mood = Emotion.Current;
        var payloadText = text.Trim();
        if (payloadText.Length == 0) yield break;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var url = $"https://api.elevenlabs.io/v1/text-to-speech/{Uri.EscapeDataString(voiceId)}/stream?output_format=pcm_24000";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.TryAddWithoutValidation("xi-api-key", key);
            var body = new Dictionary<string, object?>
            {
                ["text"] = payloadText,
                ["model_id"] = modelId,
            };
            if (modelId is "eleven_multilingual_v2" or "eleven_flash_v2_5" or "eleven_turbo_v2_5")
                body["voice_settings"] = Delivery(mood,modelId);
            // eleven_flash_v2_5 / eleven_turbo_v2_5 reject language_code='bn' with HTTP 400 -> only send for 'en' or 'hi'
            if (activeLang is "en" or "hi" && (modelId.Contains("flash", StringComparison.OrdinalIgnoreCase) || modelId.Contains("turbo", StringComparison.OrdinalIgnoreCase)))
                body["language_code"] = activeLang;

            req.Content = new StringContent(Json.Write(body), Encoding.UTF8, "application/json");
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, c);
            if (!res.IsSuccessStatusCode)
            {
                var err = await res.Content.ReadAsStringAsync(c);
                if ((int)res.StatusCode == 402 && attempt == 0 && voiceId != DefaultVoiceId)
                {
                    voiceId = DefaultVoiceId; // session only, preserve the owner's choice
                    continue;
                }
                throw new InvalidOperationException($"ElevenLabs error ({(int)res.StatusCode}): {(err.Length > 180 ? err[..180] : err)}");
            }
            await using var stream = await res.Content.ReadAsStreamAsync(c);
            var raw = new byte[16384];
            var carry = -1;
            while (true)
            {
                var n = await stream.ReadAsync(raw, c);
                if (n == 0) break;
                int total = n + (carry >= 0 ? 1 : 0);
                int pairs = total / 2;
                if (pairs == 0) { carry = raw[0]; continue; }
                var buf = new byte[pairs * 2];
                int off = 0;
                if (carry >= 0) { buf[0] = (byte)carry; carry = -1; off = 1; }
                int take = buf.Length - off;
                Buffer.BlockCopy(raw, 0, buf, off, take);
                if (take < n) carry = raw[take];
                var samples = new float[pairs];
                for (int i = 0; i < pairs; i++)
                    samples[i] = BitConverter.ToInt16(buf, i * 2) / 32768f;
                yield return samples;
            }
            yield break;
        }
    }
    public void Dispose() => _http.Dispose();
}

/// <summary>The offline voice: Kokoro on the processor, defaulting strictly to female voices.</summary>
public sealed class LocalVoice(Settings settings) : ITalk, IDisposable
{
    OfflineTts? _t; Phonemes? _p; readonly SemaphoreSlim _gate = new(1); readonly Dictionary<string, float[]> _short = []; long _used;
    public string Id => "kokoro"; public bool Available => File.Exists(Where.Kokoro("model.onnx")); public bool Loaded => _t != null;
    public Phonemes Phonemes { get { Load(); return _p!; } }
    void Load()
    {
        if (_t != null) return; _p = new(Where.Kokoro("lexicon-gb-en.txt"), Where.Kokoro("tokens.txt")); foreach (var l in settings.Get("voice.say", "").Split(['\n', ','], StringSplitOptions.RemoveEmptyEntries)) if (l.Split('=', 2) is [var a, var b]) _p.Learn(a, b);
        var c = new OfflineTtsConfig(); var k = c.Model; k.Kokoro.Model = Where.Kokoro("model.onnx"); k.Kokoro.Voices = Where.Kokoro("voices.bin"); k.Kokoro.Tokens = Where.Kokoro("tokens.txt"); k.Kokoro.Lexicon = Where.Kokoro("lexicon-gb-en.txt"); k.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4); k.Provider = "cpu"; c.Model = k; c.MaxNumSentences = 1; _t = new(c);
    }
    public async Task Warm() { await _gate.WaitAsync(); try { await Task.Run(() => { Load(); Make("ɛm.", 3); }); } finally { _gate.Release(); } }
    float[] Make(string p, int voice, float speed = 1f) { var s = _t!.GenerateWithConfig("", new OfflineTtsGenerationConfig { Sid = voice, Speed = speed, PhonemeCodepoints = [[.. p.Select(x => (int)x)]] }, null).Samples ?? []; return Trimmed(s, p[^1] is ',' ? .10 : .24); }
    static float[] Trimmed(float[] s, double tail) { int a = 0, b = s.Length - 1; while (a < b && Math.Abs(s[a]) < .012f) a++; while (b > a && Math.Abs(s[b]) < .012f) b--; a = Math.Max(0, a - 360); b = Math.Min(s.Length - 1, b + 480); var o = new float[b - a + 1 + (int)(Speaker.Rate * tail)]; Array.Copy(s, a, o, 0, b - a + 1); return o; }
    // Female-only defaults: 3 = Heart (English female), 31 = Alpha (Hindi female)
    public int VoiceFor(string lang) => lang is "hi" or "hinglish"
        ? (settings.Number("voice.local.hi",31)==32 ? 32 : 31)
        : (settings.Number("voice.local.en",3)==21 ? 21 : 3);

    public async IAsyncEnumerable<float[]> Speak(string text, string lang, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken c)
    {
        await _gate.WaitAsync(c);
        try
        {
            if (_t == null) await Task.Run(Load, c); var v = VoiceFor(lang); var speed = (float)Math.Clamp(settings.Number("voice.speed",1)*Emotion.VoiceTone(Emotion.Current).SpeedFactor,.75,1.25); _used = Environment.TickCount64;
            foreach (var p in _p!.Read(text, lang))
            {
                c.ThrowIfCancellationRequested(); var key = $"{v}:{speed}:{p}"; if (!_short.TryGetValue(key, out var s)) { s = await Task.Run(() => Make(p, v, speed), c); if (p.Length < 40 && _short.Count < 200) _short[key] = s; }
                yield return s;
            }
        }
        finally { _gate.Release(); }
    }
    public void Trim(TimeSpan idle) { if (_t != null && Environment.TickCount64 - _used > idle.TotalMilliseconds && _gate.Wait(0)) { try { _t.Dispose(); _t = null; } finally { _gate.Release(); } } }
    public void Dispose() => _t?.Dispose();
}

/// <summary>Windows' built-in speech (prefers female voice). Only for emergencies, and always announced as a fallback.</summary>
public sealed class WindowsVoice : ITalk
{
    public string Id => "windows"; public bool Available => true;
    public async IAsyncEnumerable<float[]> Speak(string text, string lang, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken c)
    {
        using var s = new Windows.Media.SpeechSynthesis.SpeechSynthesizer();
        var pref = lang switch { "hi" or "hinglish"=>"hi", "bn"=>"bn", _=>"en" };
        var v = Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.FirstOrDefault(x => x.Language.StartsWith(pref, StringComparison.OrdinalIgnoreCase) && x.Gender == Windows.Media.SpeechSynthesis.VoiceGender.Female)
             ?? (pref=="en" ? Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.FirstOrDefault(x => x.Gender == Windows.Media.SpeechSynthesis.VoiceGender.Female) : null)
             ?? throw new InvalidOperationException("No female Windows voice available. Read the caption.");
        s.Voice = v;
        using var o = await s.SynthesizeTextToStreamAsync(text); using var m = new MemoryStream(); await o.AsStreamForRead().CopyToAsync(m, c); var f = Path.GetTempFileName(); try { await File.WriteAllBytesAsync(f, m.ToArray(), c); var (a, r) = Wav.Read(f); yield return Wav.Resample(a, r, Speaker.Rate); } finally { File.Delete(f); }
    }
}
