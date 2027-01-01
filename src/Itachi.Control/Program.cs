using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Itachi.Core;
using Itachi.Core.Wire;
using static Itachi.Control.Kit;

namespace Itachi.Control;

static class Program
{
    [STAThread] static void Main(string[] a) { using var one = new Mutex(true, @"Local\HelloSkySettings-" + Peer.Name, out var mine); if (!mine) return; var app = new Application(); app.Run(new Window_(a.FirstOrDefault() ?? "AI")); }
}

/// <summary>Everything the owner can inspect or change. It runs only while open and holds nothing itself.</summary>
sealed partial class Window_ : Window
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int n);
    readonly TextBlock _heading = Text("",29,Ice, FontWeights.SemiBold); readonly PipeClient _core = new(); readonly StackPanel _page = new() { HorizontalAlignment = HorizontalAlignment.Left }; readonly StackPanel _nav = new(); readonly TextBlock _say = Text("", 15, Mist); readonly ScrollViewer _scroll; string _at = ""; int _turn;
    readonly (string Name, Func<Task> Draw)[] _pages; Dictionary<string, string> _set = [];

    public Window_(string first)
    {
        Title = "Hello Sky  /  Settings"; Width = Math.Min(1160,SystemParameters.WorkArea.Width-30); Height = Math.Min(820,SystemParameters.WorkArea.Height-32); MinWidth = 850; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Ground; FontFamily = Anek; UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        _pages = [("Start", Start), ("You", You), ("AI", Ai), ("Offline", Offline), ("Voice", Voice), ("Connections", Connections), ("Permissions", Permissions), ("Memory", Memory_), ("Day", Day), ("Behaviour", Behaviour), ("History", History), ("Usage", Usage), ("About", About)];
        var icons=new[] { "\uE80F","\uE77B","\uE945","\uE896","\uE720","\uE71B","\uE72E","\uE8B7","\uE787","\uE713","\uE81C","\uE9D9","\uE946" };
        int ni=0;
        foreach (var (n, _) in _pages) {
            if(n is "Start" or "Connections" or "History") _nav.Children.Add(Text(n=="Start"?"SETUP":n=="Connections"?"WORKSPACE":"SYSTEM",11,Faint,FontWeights.Bold).Gap(16,16,0,8));
            var glyph=Text(icons[ni++],16,Mist); glyph.Width=21;glyph.FontFamily=new FontFamily("Segoe MDL2 Assets");
            var row=new StackPanel { Orientation=Orientation.Horizontal, Children={glyph.Gap(10,3,14,0),Text(n=="Behaviour"?"Appearance":n=="AI"?"AI providers":n,15,Ice)} };
            var button=Do(n,()=>Go(n)); button.Content=row; button.HorizontalContentAlignment=HorizontalAlignment.Left; button.HorizontalAlignment=HorizontalAlignment.Stretch;
            var tile=new Border { Child=button, CornerRadius=new(6), Padding=new(0,2,0,2), Margin=new(0,1,0,1), BorderThickness=new(3,0,0,0), Tag=n };
            _nav.Children.Add(tile);
        }
        _scroll = new() { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }; _scroll.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Thin); _scroll.SizeChanged += (_, e) => _page.Width = Math.Min(860, Math.Max(400, e.NewSize.Width - 40));
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = new(222) }); g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var logo = new StackPanel {Orientation=Orientation.Horizontal, Margin=new(22,20,0,12)};
        {
            var symbol = new Grid { Width=32,Height=32 };
            symbol.Children.Add(new System.Windows.Shapes.Path { Data=Geometry.Parse("M1,21 L16,4 L31,21 L16,12 Z"),Fill=Signal });
            symbol.Children.Add(new System.Windows.Shapes.Path { Data=Geometry.Parse("M5,29 L16,16 L27,29 L16,23 Z"),Fill=Ice });
            logo.Children.Add(symbol);
        }
        logo.Children.Add(Text("HELLO SKY",20,Ice,FontWeights.Bold).Gap(12,3));
        var rail=new DockPanel(); DockPanel.SetDock(logo,Dock.Top);rail.Children.Add(logo);
        var menu=new ScrollViewer { Content=_nav, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new(12,0,8,10) };
        menu.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar),Thin);rail.Children.Add(menu);
        g.Children.Add(new Border { Child=rail,Background=B(23,23,29),BorderBrush=Line,BorderThickness=new(0,0,1,0) });
        var main=new DockPanel { Margin=new(34,24,12,14) };Grid.SetColumn(main,1);
        var top=new DockPanel();
        var key=Text("Ctrl + Alt + H    /    Dashboard",13,Mist).Gap(0,12,24,0);
        DockPanel.SetDock(key,Dock.Right);top.Children.Add(key);top.Children.Add(_heading);
        var header=new Border {Child=top,BorderBrush=Line,BorderThickness=new(0,0,0,1),Padding=new(0,0,0,14),Margin=new(0,0,18,16)};
        DockPanel.SetDock(header,Dock.Top);main.Children.Add(header);
        _say.MinHeight=22;_say.Margin=new(0,8,0,0);AutomationProperties.SetLiveSetting(_say,AutomationLiveSetting.Polite);
        DockPanel.SetDock(_say,Dock.Bottom);main.Children.Add(_say);main.Children.Add(_scroll);g.Children.Add(main);Content=g;
        Say = s => Dispatcher.Invoke(() => { _say.Text = s; }); SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; int on = 1, ground = 0x141010; DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref ground, 4); DwmSetWindowAttribute(h, 34, ref ground, 4); };
        _core.Event += (name, data) => { if(name=="quit") Dispatcher.BeginInvoke(new Action(Close)); };
        Loaded += async (_, _) => { try { await _core.Connect(4000); await Go(_pages.Any(p => p.Name == first) ? first : "AI"); } catch (Exception e) when (e is TimeoutException or IOException) { _page.Children.Add(Text("Hello Sky isn't running. Start it, then open this window again.", 20).Gap(t: 60)); } }; Closed += (_, _) => _core.Dispose();
    }

    async Task Go(string name)
    {
        var n = ++_turn; _at = name; _heading.Text=name switch {"Start"=>"Set up Hello Sky","AI"=>"AI providers","Behaviour"=>"Appearance","You"=>"Your profile",_=>name};
        foreach(var tile in _nav.Children.OfType<Border>()){
            bool selected=(string)tile.Tag==name;
            tile.Background=selected?B(57,31,39):Brushes.Transparent;tile.BorderBrush=selected?Signal:Brushes.Transparent;
            var pair=(StackPanel)((Button)tile.Child).Content;
            ((TextBlock)pair.Children[0]).Foreground=selected?Signal:Faint;
            ((TextBlock)pair.Children[1]).Foreground=selected?Ice:Mist;
        }
        _set = (await Call("settings")).Deserialize<Dictionary<string, string>>() ?? []; if (n != _turn) return; _page.Children.Clear(); _say.Text = ""; _scroll.ScrollToTop(); await _pages.First(p => p.Name == name).Draw();
    }
    Task<JsonElement> Call(string m, object? a = null) => _core.Call(m, a ?? new { }, 600_000);
    Func<string, Task> Keep(string key) => async v => { await Call("settings.set", new { key, value = v }); _set[key] = v; Say?.Invoke("Saved."); };
    string V(string k, string d) => _set.GetValueOrDefault(k) is { Length: > 0 } v ? v : d; bool On(string k) => V(k, "false") is "true" or "1" or "on";
    void Put(params UIElement[] e) { foreach (var x in e) _page.Children.Add(x); }
    static string When(JsonElement e, string n) => DateTimeOffset.TryParse(e.Str(n), out var t) ? t.LocalDateTime.Date == DateTime.Today ? t.LocalDateTime.ToString("h:mm tt") : t.LocalDateTime.ToString("d MMM, h:mm tt") : "never";

    async Task Connections()
    {
        var list = await Call("connectors"); var google = list.EnumerateArray().Any(c => c.Str("id") is "gmail" or "calendar" && c.Str("state") is not "setup");
        foreach (var c in list.EnumerateArray())
        {
            var st = c.Str("state"); var (word, ink) = st switch { "connected" => ("Connected", Good), "broken" => ("Not working", Amber), "waiting" => ("Not checked yet", Mist), "limited" => ("Limited", Mist), "unsupported" => ("Not available", Faint), _ => ("Not connected", Faint) };
            var does = string.Join("; ", c.GetProperty("abilities").EnumerateArray().Select(a => a.Str("what"))); Put(Row(c.Str("name")!, $"{(does.Length > 0 ? char.ToUpper(does[0]) + does[1..] + ". " : "")}{c.Str("detail")}{(c.Str("synced") != null ? $" Last checked {When(c, "synced")}." : "")}", Text(word, 16, ink)));
        }
        Put(Head("Google"), Text("Create a desktop OAuth client in your own Google Cloud project, then paste its ID and secret. It takes about ten minutes, once, and is free. Values are encrypted for your Windows account and never shown again.", 15, Mist), Do("Open the guide", () => { Guide("INTEGRATIONS.md"); return Task.CompletedTask; }).Gap(t: 6));
        Put(Row("Client ID", "Press Enter to save.", Secret("google.client")), Row("Client secret", null, Secret("google.secret")), Row("Allow reply drafts in Gmail", "Adds permission to write drafts. Hello Sky has no way to send mail.", Switch("Allow reply drafts in Gmail", On("google.drafts"), Keep("google.drafts"))), Row("Keep a sponsorship sheet", "One spreadsheet that Hello Sky creates. It can't see your others.", Switch("Keep a sponsorship sheet", On("sheets.sponsorships"), Keep("sheets.sponsorships"))));
        Put(Do("Sign in to Google", async () => { Say?.Invoke("Finish signing in in your browser."); await Call("google.signin"); await Go("Connections"); }).Gap(t: 14), Do("Sign out and withdraw permission", async () => { await Call("google.signout"); await Go("Connections"); }, Mist).Gap(t: 4));
        Put(Head("GitHub"), Row("GitHub token", "A fine-grained token with read-only access is enough.", Secret("github")));
        var code = new StackPanel(); Put(Head("Phone"), Text("Your phone page runs on your own free Cloudflare account, which only ever holds encrypted text. The guide has the steps.", 15, Mist), Row("Address of your node", "Enter it to make new keys and a pairing code. A phone paired earlier stops working.", Field("Address of your node", V("phone.url", ""), async u => { if (u.Length == 0) { await Call("phone.unpair"); await Go("Connections"); return; } var r = await Call("phone.pair", new { url = u }); ShowPairing(code, r); }, 340)), code);
        Put(Do("Check everything now", async () => { Say?.Invoke("Checking."); await Call("connectors.sync"); await Go("Connections"); }).Gap(t: 22));
        Put(Head("Other assistants on this PC"), Row("Let them use Hello Sky", "Claude Desktop or Claude Code can then read your plan and memory, and add tasks. Nothing else. What they read goes to their provider. The steps are in the guide.", Switch("Let other assistants use Hello Sky", On("mcp"), Keep("mcp"))));
        var chats = await Call("chats"); Put(Head("Earlier conversations"), Text(chats.GetArrayLength() == 0 ? "Nothing has been imported. Use the export file from ChatGPT, Claude or Google Takeout." : string.Join("   ", chats.EnumerateArray().Select(c => $"{c.Str("source")}: {c.Num("conversations")}")), 15, Mist), Do("Import an export file", async () => { var d = new Microsoft.Win32.OpenFileDialog { Filter = "Exports|*.zip;*.json" }; if (d.ShowDialog(this) != true) return; var r = await Call("chats.import", new { file = d.FileName }); await Go("Connections"); Say?.Invoke($"{r.Num("added")} added, {r.Num("updated")} updated."); }).Gap(t: 8));
    }
    /// <summary>The code is the key. It is drawn here, on this screen, and kept nowhere else.</summary>
    static void ShowPairing(StackPanel at, JsonElement r)
    {
        using var g = new QRCoder.QRCodeGenerator(); using var d = g.CreateQrCode(r.Str("link")!, QRCoder.QRCodeGenerator.ECCLevel.M); var png = new QRCoder.PngByteQRCode(d).GetGraphic(8); var i = new System.Windows.Media.Imaging.BitmapImage(); i.BeginInit(); i.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(png); i.EndInit();
        FrameworkElement Copy(string n, string v) => Row(n, v, Do("Copy", () => { Clipboard.SetText(v); Say?.Invoke("Copied."); return Task.CompletedTask; })); at.Children.Clear(); at.Children.Add(Text("Set these two values on the node, then scan the code with your phone. Don't let anyone else photograph it.", 15, Mist).Gap(t: 12)); at.Children.Add(Copy("PC_HASH", r.Str("pcHash")!)); at.Children.Add(Copy("PHONE_HASH", r.Str("phoneHash")!)); at.Children.Add(new Image { Source = i, Width = 230, Height = 230, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 18, 0, 0) });
    }
    FrameworkElement Secret(string n, Func<Task>? then = null) => Field(n, "", async v => { await Call("secret.set", new { name = n, value = v }); Say?.Invoke("Saved and encrypted."); if (then != null) await then(); }, 260, true);

    async Task Permissions()
    {
        Put(Row("How much I may do alone", "Observer suggests and never acts. Balanced does what can be undone and asks for the rest. Autonomous also clicks and types in apps you have allowed.", Pick("Autonomy", [("observer", "Observer"), ("balanced", "Balanced"), ("autonomous", "Autonomous")], V("autonomy", "balanced"), Keep("autonomy"))));
        var caps = await Call("capabilities"); var grants = (await Call("grants")).EnumerateArray().ToList();
        foreach (var (risk, head, about) in new[] { ("reversible", "Can be undone", ""), ("consequential", "Changes something outside", ""), ("irreversible", "Can't be undone", "These always ask, whatever is set above.") })
        {
            Put(Head(head)); if (about.Length > 0) Put(Text(about, 15, Mist)); foreach (var c in caps.EnumerateArray().Where(c => c.Str("risk") == risk && c.Bool("ownerOnly") != true))
            {
                var id = c.Str("id")!; var g = grants.FirstOrDefault(x => x.Str("capability") == id && x.Str("scope") == "*"); var now = g.ValueKind == JsonValueKind.Object ? g.Str("mode")! : "ask"; var what = c.Str("what")!; (string, string)[] of = risk == "irreversible" ? [("ask", "Ask"), ("never", "Never")] : [("ask", "Usual"), ("always", "Always"), ("never", "Never")];
                Put(Row(char.ToUpper(what[0]) + what[1..], null, Pick(what, of, now, async v => { await Call("grants.set", new { capability = id, mode = v }); Say?.Invoke("Saved."); })));
            }
        }
        var narrow = grants.Where(g => g.Str("scope") != "*").ToList(); if (narrow.Count > 0) { Put(Head("Allowed for one app or site")); foreach (var g in narrow) Put(Row($"{g.Str("capability")}, {g.Str("scope")}", g.Str("mode"), Do("Remove", async () => { await Call("grants.set", new { capability = g.Str("capability"), scope = g.Str("scope"), mode = "ask" }); await Go("Permissions"); }, Mist))); }
    }

    async Task Memory_()
    {
        var found = new StackPanel(); async Task Find(string q)
        {
            var r = await Call("memory", new { query = q }); found.Children.Clear(); if (r.GetArrayLength() == 0) found.Children.Add(Text(q.Length == 0 ? "Nothing is remembered yet. Tell Hello Sky “remember that…”." : "Nothing matches.", 17, Mist).Gap(t: 24)); string last = "";
            foreach (var f in r.EnumerateArray())
            {
                if (f.Str("entity") != last) { last = f.Str("entity")!; found.Children.Add(Head(char.ToUpper(last[0]) + last[1..])); } var id = f.Str("id")!; var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(Field(f.Str("key")!, f.Str("value")!, async v => { await Call("memory.correct", new { id, value = v }); await Find(q); }, 340)); row.Children.Add(Do("Forget", async () => { await Call("memory.forget", new { id }); await Find(q); }, Mist).Gap(18));
                found.Children.Add(Row(f.Str("key")!, $"{char.ToUpper(f.Str("certainty")![0])}{f.Str("certainty")![1..]}. {(f.Str("source") is "you told me" or "owner" ? "You told me" : "From " + f.Str("source"))}, {When(f, "updated")}", row));
            }
        }
        var box = (TextBox)Field("Search memory", "", Find, 420); box.TextAlignment = TextAlignment.Left; box.HorizontalAlignment = HorizontalAlignment.Left; Put(Text("Search what I remember, change it, or make me forget it. Press Enter.", 15, Mist), box, found); await Find("");
    }

    async Task Voice()
    {
        var sound = await Call("audio"); var ai = await Call("ai"); var gemini = ai.Str("voice") == "gemini" || ai.Bool("elevenlabs") == true; var hasEleven = ai.Bool("elevenlabs") == true; (string, string)[] Of(string n) => [("", "Windows' own choice"), .. sound.GetProperty(n).EnumerateArray().Select(d => (d.Str("id")!, d.Str("name")!))];
        FrameworkElement Device(string title, string list, string key) { var at = new StackPanel(); var all = Of(list); var now = V(key, ""); return Stack(Row(title, null, Side(Text(all.FirstOrDefault(d => d.Item1 == now) is { Item2: { } w } ? w : "Not plugged in", 16, Mist), Do("Change", () => { Offer(at, all, now, async v => { await Keep(key)(v); await Go("Voice"); Say?.Invoke("Saved. It is used the next time you talk to me."); }); return Task.CompletedTask; }))), at); }
        var s = await Call("status"); if (s.TryGetProperty("voice", out var v) && v.ValueKind == JsonValueKind.Object) Put(Row("Speaking through", v.Str("fallback") ?? "This is what is really in use right now.", Text(v.Str("provider") switch { "elevenlabs" => "ElevenLabs (Female)", "gemini-live" => "Gemini Live", _ => "This PC (Female)" }, 16, Good)));
        Put(Head("ElevenLabs Female Voice"));
        Put(Row("ElevenLabs API key", hasEleven ? "Saved securely on this PC. Paste a new key and press Enter to replace it." : "Paste your ElevenLabs key here and press Enter. Stored encrypted with Windows protection.", Side(Secret("elevenlabs", () => Go("Voice")), Link("Get a key", "https://elevenlabs.io/app/settings/api-keys"))));
        var voiceList = new StackPanel();
        Put(Row("My ElevenLabs voices (live from account)", "Loads ONLY real usable voices on your ElevenLabs plan (free/premade female voices first) so you never hit a paid-voice error.", Do("Load voices", async () =>
        {
            Say?.Invoke("Loading voices from ElevenLabs...");
            var list = await Call("elevenlabs.voices");
            var opts = list.EnumerateArray().Select(x => (
                x.Str("id") ?? "",
                $"{x.Str("name")}  [{(x.Bool("premade") == true ? "Premade" : "Library")} · {(x.Str("gender") is { Length: > 0 } g ? g : "voice")}{(x.Str("accent") is { Length: > 0 } ac ? " · " + ac : "")}]"
            )).Where(o => o.Item1.Length > 0).ToArray();
            Offer(voiceList, opts, V("voice.elevenlabs.id", "EXAVITQu4vr4xnSDxMaL"), async id =>
            {
                await Keep("voice.elevenlabs.id")(id);
                Say?.Invoke("Saved voice! Click Test voice to hear it.");
            });
            Say?.Invoke($"Loaded {opts.Length} voices from your ElevenLabs account.");
        })));
        Put(voiceList);
        Put(Row("Daily conversation notes", "Save an extra local text diary of model chats. Regular chat history is stored separately.", Switch("Daily notes", On("memory.dailyNotes"), Keep("memory.dailyNotes"))));
        Put(Row("Share saved notes with cloud AI", "Include saved notes and previous sessions in online chat. When off, online chat still uses recent turns since launch.", Switch("Share notes", On("memory.cloudNotes"), Keep("memory.cloudNotes"))));
        Put(Row("Custom ElevenLabs Voice ID", "Custom voices must be labeled female in your ElevenLabs account.", Field("Voice ID", V("voice.elevenlabs.id", "EXAVITQu4vr4xnSDxMaL"), Keep("voice.elevenlabs.id"), 260)));
        Put(Row("Language", "Auto detects English, Hindi & Bengali — or lock a language for both hearing & ElevenLabs speech.", Pick("Language", [("auto", "Auto"), ("en", "English"), ("hi", "Hindi"), ("bn", "Bengali")], V("voice.lang", "auto"), Keep("voice.lang"))));
        Put(Row("ElevenLabs model", "Try Multilingual v2 for expressive speech or Flash v2.5 for quicker replies. Both use online credits.", Pick("ElevenLabs model", [("eleven_multilingual_v2", "Multilingual v2"), ("eleven_flash_v2_5", "Flash v2.5")], V("voice.elevenlabs.model", "eleven_multilingual_v2"), Keep("voice.elevenlabs.model"))));
        Put(Row("Test female voice", "Plays a warm greeting in your selected language through ElevenLabs and animates the emblem.", Do("Test voice", async () => { await Call("voice.test"); Say?.Invoke("Speaking test greeting..."); })));
        Put(Head("General Voice"));
        if (!gemini) Put(Row("Gemini key", "Optional backup live voice. Paste it and press Enter.", Side(Secret("gemini", () => Go("Voice")), Link("Get a key", "https://aistudio.google.com/apikey"))));
        Put(Device("Microphone", "microphones", "voice.microphone"), Device("Speakers", "speakers", "voice.speakers"), Row("I use headphones", "Then you can always interrupt me by speaking.", Switch("I use headphones", On("voice.headphones"), Keep("voice.headphones"))));
        Put(Row("Voice service", "ElevenLabs replaces Google Gemini's voice with your female ElevenLabs voice (uses local Whisper CUDA hearing on your RTX 3050).", Pick("Voice service", [("elevenlabs", "ElevenLabs (Female)"), ("gemini", "Gemini Live (Female)"), ("local", "Only this PC (Female)")], V("voice.provider", "elevenlabs"), Keep("voice.provider"))), Row("Wake word", "Listens for “Hello Sky” on this PC. The microphone stays open while this is on. It misses more in noise.", Switch("Wake word", On("voice.wake"), Keep("voice.wake"))), Row("Speak answers aloud", null, Pick("Speak answers aloud", [("false", "Yes"), ("true", "No")], On("voice.silent") ? "true" : "false", Keep("voice.silent"))));
        Put(Row("English fallback voice on this PC", "Female Kokoro voices (used offline).", Pick("English voice", [("3", "Heart (F)"), ("21", "Emma (F)")], V("voice.local.en", "3"), Keep("voice.local.en"))), Row("Hindi fallback voice on this PC", "Female Kokoro voices (used offline).", Pick("Hindi voice", [("31", "Alpha (F)"), ("32", "Beta (F)")], V("voice.local.hi", "31"), Keep("voice.local.hi"))), Row("Gemini fallback voice", "Only used if you switch back to Gemini Live (Aoede is female).", Pick("Gemini voice", [("Aoede", "Aoede (F)")], "Aoede", Keep("voice.gemini"))));
        Put(Row("Live screen watch", "When On, automatically sends a fresh downscaled screenshot (with a red ring around your mouse pointer) on each turn so Hello Sky can see what you're looking at.", Switch("Live screen watch", On("vision.watch"), Keep("vision.watch"))));
        Put(Row("Voice isolation (remove background noise)", "Uses the built-in GTCRN neural denoiser + stricter speech threshold so only your voice triggers listening.", Pick("Noise filter", [("on", "On"), ("off", "Off")], V("voice.denoise", "on"), Keep("voice.denoise"))));
        Put(Row("Speed of speech", "0.90 is calm and natural (ElevenLabs supports 0.7 to 1.2).", Field("Speed", V("voice.speed", "0.90"), Keep("voice.speed"), 60)), Row("Wait for you to finish", "Seconds of silence that end your turn (1.25 feels natural and unhurried).", Field("Wait", V("voice.pause", "1.25"), Keep("voice.pause"), 60)), Row("Keep listening after I answer", "Seconds.", Field("Keep listening", V("voice.followup", "20"), Keep("voice.followup"), 60)), Row("Words I should know", "Names I tend to mishear, separated by commas.", Field("Words I should know", V("voice.words", ""), Keep("voice.words"), 340)), Row("Pronunciations", "Word=how it sounds, separated by commas.", Field("Pronunciations", V("voice.say", ""), Keep("voice.say"), 340)), Head("Sound"), Row("Voice", "0 to 1", Field("Voice volume", V("volume.voice", "0.9"), Keep("volume.voice"), 80)), Row("Interface", null, Field("Interface volume", V("volume.interface", "0.7"), Keep("volume.interface"), 80)), Row("Start-up", null, Field("Start-up volume", V("volume.startup", "0.8"), Keep("volume.startup"), 80)), Row("Mute everything", null, Switch("Mute everything", On("mute"), Keep("mute"))));
    }

    Task Day()
    {
        Put(Row("Home from", "Personal time begins.", Field("Home from", V("routine.home", "13:00"), Keep("routine.home"), 90)), Row("Work starts", "The briefing comes at this time, and a note ten minutes earlier.", Field("Work starts", V("routine.start", "15:00"), Keep("routine.start"), 90)), Row("Work ends", "Nothing is planned after this.", Field("Work ends", V("routine.end", "21:00"), Keep("routine.end"), 90)), Row("Upload every", "Days between videos.", Field("Upload every", V("cadence.days", "3"), Keep("cadence.days"), 60)), Row("Topics for ideas", "Separated by commas.", Field("Topics", V("creator.topics", ""), Keep("creator.topics"), 340)));
        Put(Head("Discipline"), Row("When entertainment runs into work time", "Gentle mentions it once. Contextual speaks only when a deadline is at risk. Enforced may also pause and minimise the apps you list.", Pick("Discipline", [("disabled", "Off"), ("gentle", "Gentle"), ("contextual", "Contextual"), ("enforced", "Enforced")], V("discipline", "gentle"), Keep("discipline"))), Row("Apps it may pause", "Only used by Enforced. Nothing is ever closed.", Field("Apps it may pause", V("discipline.apps", ""), Keep("discipline.apps"), 340))); return Task.CompletedTask;
    }

    async Task Behaviour()
    {
        Put(Row("Start-up sequence", null, Pick("Start-up sequence", [("full", "Full"), ("off", "Off")], V("startup.sequence", "full"), Keep("startup.sequence"))), Row("Flight mark", "Choose an accent for deep focus.", Pick("Focus accent", [("original", "Scarlet"), ("sharingan", "Ember")], V("eye", "original"), Keep("eye"))), Row("Less motion", "Replaces movement with fades. Windows' own setting is followed too.", Switch("Less motion", On("motion.reduced"), Keep("motion.reduced"))), Row("Start with Windows", null, Switch("Start with Windows", Startup.On, v => { Startup.Set(v == "true"); Say?.Invoke("Saved."); return Task.CompletedTask; })));
        var list = await Call("workflows"); Put(Head("Your phrases")); if (list.GetArrayLength() == 0) Put(Text("None yet. Try “when I say film time, open OBS, then do not disturb”.", 17, Mist).Gap(t: 12));
        foreach (var w in list.EnumerateArray()) { var n = w.Str("name")!; Put(Row(n, string.Join(", then ", w.GetProperty("steps").EnumerateArray().Select(x => x.ToString())), Do("Forget", async () => { await Call("workflows.forget", new { name = n }); await Go("Behaviour"); }))); }
    }

    async Task History()
    {
        var s = await Call("status"); Put(Text(s.Bool("historyIntact") == true ? "Every action is listed here, and the record hasn't been altered." : "This record has been altered outside Hello Sky.", 15, s.Bool("historyIntact") == true ? Mist : Amber)); var h = await Call("history", new { limit = 80 }); if (h.GetArrayLength() == 0) Put(Text("No actions yet.", 17, Mist).Gap(t: 24));
        foreach (var e in h.EnumerateArray().GroupBy(e => e.Str("action")).Select(g => g.OrderByDescending(x => x.Num("seq")).First())) { var ph = e.Str("phase")!; Put(Row(e.Str("objective") is { Length: > 0 } o ? o : e.Str("capability")!, $"{When(e, "at")}, asked by {(e.Str("origin") switch { "owner" => "you", "model" => "the model", "system" => "Hello Sky", var x => x })}", Text(ph == "done-unverified" ? "Not confirmed" : char.ToUpper(ph[0]) + ph[1..], 16, ph is "verified" ? Good : ph is "denied" or "failed" or "stopped" ? Amber : Mist))); }
    }

    async Task Usage()
    {
        Put(Text("What was sent this month. I can't see what a service charges; its own page shows that. The daily limit is under AI.", 15, Mist)); var u = await Call("usage"); if (u.GetArrayLength() == 0) Put(Text("Nothing has been used this month.", 17, Mist).Gap(t: 24));
        foreach (var x in u.EnumerateArray()) Put(Row(x.Str("provider")!, $"{x.Num("requests"):N0} requests{(x.Num("unitsIn") > 0 ? $", {x.Num("unitsIn"):N0} in and {x.Num("unitsOut"):N0} out" : "")}", Text(x.Str("provider") == "local" ? "On this PC" : "Online", 16, Mist)));
        var s = await Call("status"); Put(Head("Right now"), Row("Memory used by the core", null, Text($"{s.Num("memoryMb"):0} MB", 16, Mist)), Row("Local model", s.GetProperty("localModel").Str("suspended") is { } w ? $"Paused because {w}." : null, Text(s.GetProperty("localModel").Bool("running") == true ? "Loaded" : "Asleep", 16, Mist)));
    }
}

/// <summary>A shortcut in the owner's own Startup folder: visible in Task Manager, removable by hand.</summary>
static class Startup
{
    static string Link => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Hello Sky Public.lnk");
    public static bool On => File.Exists(Link);
    public static void Set(bool on)
    {
        if (!on) { File.Delete(Link); return; }
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!; var l = sh.CreateShortcut(Link); var look = Path.Combine(AppContext.BaseDirectory, "HelloSky.exe"); if (!File.Exists(look)) look = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "v2", "HelloSky.exe")); var now = File.Exists(look);
        l.TargetPath = now ? look : Path.Combine(AppContext.BaseDirectory, "Itachi.exe"); if (now) l.Arguments = "--quiet-start --rest"; l.WorkingDirectory = Path.GetDirectoryName((string)l.TargetPath); l.Save(); // at sign-in only the small eye appears, never the whole cockpit
    }
}
