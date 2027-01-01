using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Itachi.Core;

namespace Itachi.Service;

/// <summary>
/// Parses invisible [MOOD:...] emotion tags from model replies so voice prosody and the emblem's
/// facial expression dynamically match the emotion — while never displaying or speaking the tag aloud.
/// </summary>
public static class Emotion
{
    public static volatile string Current = "warm";
    static readonly Regex Tag = new(@"^\s*\[(?:MOOD|EMOTION)\s*:\s*([a-z]+)\s*\]\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly HashSet<string> Valid = new(["warm", "happy", "excited", "calm", "caring", "focused", "playful", "sorry"], StringComparer.OrdinalIgnoreCase);

    public static (string Mood, string CleanText) Parse(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return ("warm", "");
        var m = Tag.Match(raw);
        var mood = m.Success && Valid.Contains(m.Groups[1].Value) ? m.Groups[1].Value.ToLowerInvariant() : "warm";
        var clean = m.Success ? raw[m.Length..].TrimStart() : raw;
        // Strip any stray inline mood tags if a model emits one later
        clean = Regex.Replace(clean, @"\[(?:MOOD|EMOTION)\s*:\s*[a-z]+\s*\]\s*", "", RegexOptions.IgnoreCase).Trim();
        Current = mood;
        return (mood, clean);
    }

    // Expressive, warm, natural human prosody (lower stability unlocks real breath & pitch warmth, zero flat AI monotone)
    public static (double Stability, double Similarity, double Style, double SpeedFactor) VoiceTone(string mood) => mood switch
    {
        "happy"   => (0.36, 0.82, 0.50, 1.02),
        "excited" => (0.34, 0.80, 0.56, 1.05),
        "playful" => (0.36, 0.82, 0.52, 1.02),
        "caring"  => (0.42, 0.85, 0.42, 0.92),
        "sorry"   => (0.44, 0.85, 0.36, 0.90),
        "calm"    => (0.48, 0.84, 0.28, 0.94),
        "focused" => (0.46, 0.82, 0.24, 0.98),
        _         => (0.40, 0.84, 0.40, 0.96), // warm & intimate default
    };
}

/// <summary>
/// Persistent, human-readable Markdown memory under HelloSky/data so the owner can inspect, edit or prune
/// anything Hello Sky remembers across restarts.
/// </summary>
public static class MarkdownMemory
{
    static readonly Lock Gate = new();
    public static string MainFile => Path.Combine(Paths.Data, "MEMORY.md");
    public static string NotesDir => Path.Combine(Paths.Data, "notes");
    public static string DailyFile(DateTimeOffset when) => Path.Combine(NotesDir, $"{when.LocalDateTime:yyyy-MM-dd}.md");

    static readonly Regex SecretLike = new(@"password|passcode|otp|\bcvv\b|api.?key|secret|bearer\s+\S+|\b(sk|gsk|AIza)[\w\-]{12,}|\b\d{12,19}\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static void Ensure()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Paths.Data);
            Directory.CreateDirectory(NotesDir);
            if (!File.Exists(MainFile))
            {
                File.WriteAllText(MainFile, """
                    # Hello Sky Memory

                    ## About You
                    - (Add or tell Hello Sky things to remember about you.)

                    ## Preferences
                    - Speaks with a calm, warm, natural female voice (ElevenLabs / Kokoro fallback).
                    - Understands English, Hindi, and Hinglish naturally.

                    ## Ongoing Topics & Projects

                    ## Notes
                    """, Encoding.UTF8);
            }
        }
    }

    public static string ReadSummary(int maxChars = 2800)
    {
        Ensure();
        lock (Gate)
        {
            var text = File.ReadAllText(MainFile, Encoding.UTF8).Trim();
            if (text.Length > maxChars) text = text[^maxChars..];
            // Also include the tail of today's daily note so recent context persists seamlessly
            var today = DailyFile(DateTimeOffset.Now);
            if (File.Exists(today))
            {
                var d = File.ReadAllText(today, Encoding.UTF8).Trim();
                if (d.Length > 1000) d = d[^1000..];
                if (d.Length > 0) text += "\n\n## Today's Recent Notes\n" + d;
            }
            return text;
        }
    }

    public static string ReadFile(string which)
    {
        Ensure();
        lock (Gate)
        {
            var path = which.Equals("today", StringComparison.OrdinalIgnoreCase)
                ? DailyFile(DateTimeOffset.Now)
                : MainFile;
            if (!File.Exists(path)) return "(empty)";
            var s = File.ReadAllText(path, Encoding.UTF8);
            return s.Length > 6000 ? s[^6000..] : s;
        }
    }

    public static string Append(string section, string note)
    {
        if (string.IsNullOrWhiteSpace(note)) return "Nothing to save.";
        if (SecretLike.IsMatch(note)) return "Refused: I never save passwords, API keys, or secrets in Markdown memory.";
        Ensure();
        lock (Gate)
        {
            var cleanSection = section switch
            {
                "about" or "About You" => "About You",
                "pref" or "preferences" or "Preferences" => "Preferences",
                "project" or "projects" or "Ongoing Topics & Projects" => "Ongoing Topics & Projects",
                _ => "Notes",
            };
            var content = File.ReadAllText(MainFile, Encoding.UTF8);
            var header = "## " + cleanSection;
            var line = $"- [{DateTimeOffset.Now.LocalDateTime:yyyy-MM-dd HH:mm}] {note.Trim().ReplaceLineEndings(" ")}";
            var idx = content.IndexOf(header, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                content = content.TrimEnd() + $"\n\n{header}\n{line}\n";
            }
            else
            {
                var after = idx + header.Length;
                var next = content.IndexOf("\n## ", after, StringComparison.Ordinal);
                content = next < 0
                    ? content.TrimEnd() + "\n" + line + "\n"
                    : content[..next].TrimEnd() + "\n" + line + "\n\n" + content[(next + 1)..];
            }
            File.WriteAllText(MainFile, content, Encoding.UTF8);
        }
        return $"Saved to MEMORY.md under {section}.";
    }

    public static void AppendDaily(string ownerText, string replyText)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ownerText) || SecretLike.IsMatch(ownerText) || SecretLike.IsMatch(replyText)) return;
            Ensure();
            lock (Gate)
            {
                var path = DailyFile(DateTimeOffset.Now);
                var ot = ownerText.Trim().ReplaceLineEndings(" ");
                var rt = replyText.Trim().ReplaceLineEndings(" ");
                if (ot.Length > 200) ot = ot[..200] + "…";
                if (rt.Length > 260) rt = rt[..260] + "…";
                var entry = $"- **{DateTimeOffset.Now.LocalDateTime:HH:mm}** You: {ot}  \n  Sky: {rt}\n";
                if (!File.Exists(path))
                    File.WriteAllText(path, $"# Hello Sky Notes — {DateTimeOffset.Now.LocalDateTime:yyyy-MM-dd}\n\n{entry}", Encoding.UTF8);
                else
                    File.AppendAllText(path, entry, Encoding.UTF8);
            }
        }
        catch (Exception e) { Log.Error("daily markdown note", e); }
    }
}

/// <summary>
/// Open-Skydive style screen capture: captures the primary screen (or foreground window) downscaled to JPEG
/// with a small red/white pointer ring showing the exact live mouse position, ready for Gemini Vision.
/// </summary>
public static class ScreenEye
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);

    public static (string DataUrl, int CursorX, int CursorY, int Width, int Height) CaptureJpeg(bool activeWindowOnly = false, int maxWidth = 1280, long quality = 72)
    {
        int x = 0, y = 0, w = Math.Max(1, GetSystemMetrics(0)), h = Math.Max(1, GetSystemMetrics(1));
        if (activeWindowOnly && GetForegroundWindow() is var fg && fg != 0 && GetWindowRect(fg, out var rc) && rc.Right - rc.Left > 120 && rc.Bottom - rc.Top > 120)
        {
            x = Math.Max(0, rc.Left);
            y = Math.Max(0, rc.Top);
            w = Math.Min(w - x, rc.Right - x);
            h = Math.Min(h - y, rc.Bottom - y);
        }

        GetCursorPos(out var cur);
        using var full = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(full))
        {
            g.CopyFromScreen(x, y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
            // Highlight exact mouse pointer position so the vision model sees what the owner is pointing at
            int cx = cur.X - x, cy = cur.Y - y;
            if (cx >= 0 && cy >= 0 && cx < w && cy < h)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var outer = new Pen(Color.FromArgb(235, 255, 50, 70), 4f);
                using var inner = new Pen(Color.FromArgb(245, 255, 255, 255), 2f);
                g.DrawEllipse(outer, cx - 18, cy - 18, 36, 36);
                g.DrawEllipse(inner, cx - 14, cy - 14, 28, 28);
            }
        }

        Bitmap target = full;
        Bitmap? scaled = null;
        if (w > maxWidth)
        {
            int nw = maxWidth;
            int nh = Math.Max(1, (int)Math.Round(h * (maxWidth / (double)w)));
            scaled = new Bitmap(nw, nh, PixelFormat.Format24bppRgb);
            using var sg = Graphics.FromImage(scaled);
            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            sg.DrawImage(full, 0, 0, nw, nh);
            target = scaled;
        }

        try
        {
            var codec = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
            using var enc = new EncoderParameters(1);
            enc.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            using var ms = new MemoryStream();
            target.Save(ms, codec, enc);
            var url = "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
            return (url, cur.X, cur.Y, w, h);
        }
        finally
        {
            scaled?.Dispose();
        }
    }

    /// <summary>Ask the active cloud vision model (Gemini 2.5 Flash) to inspect a fresh screenshot with the user's question.</summary>
    public static async Task<string> Inspect(CloudMind cloud, string question, bool activeWindowOnly, CancellationToken c)
    {
        if (!cloud.Available) return "Vision isn't available because no cloud AI model is ready.";
        var (dataUrl, cx, cy, w, h) = CaptureJpeg(activeWindowOnly);
        var msgs = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "system",
                ["content"] = "You are a precise desktop vision assistant. Look carefully at the screenshot (the red/white circle marks the owner's live mouse pointer). Answer the question clearly and concisely with exact visible labels, text, error messages, icons, and positions."
            },
            new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonArray
                {
                    new JsonObject { ["type"] = "text", ["text"] = $"{question}\n(Capture: {w}x{h}, mouse pointer at {cx},{cy})" },
                    new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = dataUrl } }
                }
            }
        };
        var res = await cloud.Chat(msgs, null, false, 800, null, c);
        return res.GetProperty("choices")[0].GetProperty("message").Str("content") ?? "I couldn't read the screen image.";
    }
}
