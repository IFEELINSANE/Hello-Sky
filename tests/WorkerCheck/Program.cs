using Itachi.Core;
using Itachi.Core.Mind;
using Itachi.Core.Guardian;
using Itachi.Service;
using Itachi.Voice;
using System.Reflection;

try {
    var dir=Path.GetFullPath("obj/worker-check-"+Guid.NewGuid().ToString("N"));
    Environment.SetEnvironmentVariable("HELLOSKYPUBLIC_DATA",dir);
    Environment.SetEnvironmentVariable("HELLOSKYPUBLIC_MODELS",dir+"/models");
    Environment.SetEnvironmentVariable("HELLOSKYPUBLIC_NO_KEYS","1");
    Environment.SetEnvironmentVariable("HELLOSKYPUBLIC_NO_SETUP","1");
    Environment.SetEnvironmentVariable("HELLOSKYPUBLIC_PIPE","worker-check-"+Environment.ProcessId);
    var probe=new ProbeMind();
    using var k=new Kernel(dir,minds:_=>new IMind[]{probe});
    k.Settings.Set("mute","true",Origin.Owner);
    k.Settings.Set("voice.denoise","off",Origin.Owner);
    foreach(var (requestText,name,value) in new[]{
        ("ইউটিউবে নাসা সার্চ করো","search","নাসা"),("প্রথমটা চালাও","pick","1"),
        ("YouTube pe NASA Earth from space search karo","search","nasa earth from space"),
        ("play NASA Earth from space on YouTube","play","nasa earth from space"),
        ("YouTube pe NASA chala do","play","nasa"),
        ("YouTube pe NASA search karo aur chala do","play","nasa"),
        ("यूट्यूब पे नासा चला दो","play","नासा"),
        ("play the first result","pick","1"),("dusra wala chala do","pick","2"),
        ("इस गाने को लगाओ","pick","1"),("haan ye gaana lagao","pick","1"),
        ("set YouTube quality to 144p","quality","144p"),("quality 720p kar do","quality","720p"),
        ("क्वालिटी 144 पी कर दो","quality","144p"),("change quality","ask",""),
        ("৭২০পি","quality","720p"),("१४४ पी","quality","144p"),("720p","quality","720p"),("change quality to 360p or 720p","ask","")})
    {
        var intent=Assistant.YouTubeIntent(requestText,true,true);
        if(intent?.Name!="yt."+name || intent["q"]!=value)throw new Exception($"{requestText} -> {intent?.Name} {intent?["q"]}");
    }
    foreach(var requestText in new[]{"don't change quality to 144p","play the first result","open Notepad","720p","how to set quality","notepad kholo"})
        if(Assistant.YouTubeIntent(requestText)!=null)throw new Exception("Unexpected action: "+requestText);
    if(Itachi.Hands.HandsService.YouTubePage("https://www.youtube.com.evil.invalid/watch?v=abcdefghijk")!=null
        || Itachi.Hands.HandsService.YouTubePage("https://www.youtube.com/results?search_query=other","NASA")!=null
        || Itachi.Hands.HandsService.YouTubePage("https://www.youtube.com/results?search_query=NASA+Earth","nasa earth")==null
        || Itachi.Hands.HandsService.YtLabel("1440p","144p") || Itachi.Hands.HandsService.YtLabel("1080p Premium","1080p")
        || !Itachi.Hands.HandsService.YtLabel("1080p60 HD","1080p")) throw new Exception("YouTube guard checks failed");
    Console.WriteLine("YouTube routing, follow-ups, origin and quality checks passed");
    foreach(var sample in new[]{"play NASA on YouTube and set quality to 144p","YouTube pe NASA chala do aur quality 144p kar do","यूट्यूब पे NASA चला दो और क्वालिटी 144 पी कर दो","ইউটিউবে NASA চালাও আর কোয়ালিটি 144p করে দাও"}){
        var plan=Assistant.YouTubeIntent(sample);
        if(plan?.Name!="yt.play" || plan["q"]!="nasa" || plan["quality"]!="144p")throw new Exception("Bad combined plan: "+sample+" -> "+plan?.Name+" "+plan?["q"]);
    }
    if(Assistant.YouTubeIntent("ইউটিউবে একটা গান চালাও আর কোয়ালিটি 144p করে দাও")?.Name!="yt.title")throw new Exception("Missing title not clarified");
    Console.WriteLine("4 combined playback + quality plans, missing title check passed");
    var waiting=new Itachi.Service.Run{AwaitingApproval=true};
    var blockedTools=Itachi.Service.Tools.For(k,k.Assistant,"test","en",waiting,(_,_)=>{},_=>{});
    if(blockedTools.Count==0)throw new Exception("No tools available");
    foreach(var tool in blockedTools)
        if(!(await tool.Run(System.Text.Json.JsonSerializer.SerializeToElement(new{}),default)).StartsWith("Pending approval"))throw new Exception("Approval gate: "+tool.Name);
    Console.WriteLine($"Pending approval blocked {blockedTools.Count} tool calls");
    var question=await k.Assistant.Ask("change quality","typed",false);
    if(question.Intent!="yt.ask"||k.Assistant.CurrentYouTube("720p")?["q"]!="720p")throw new Exception("Quality follow-up failed");
    Console.WriteLine("Quality clarification and follow-up passed");
    var (mood,words)=Emotion.Parse("[MOOD:caring] Take your time.");
    var gentle=System.Text.Json.JsonSerializer.SerializeToElement(ElevenLabsVoice.Delivery(mood,"eleven_multilingual_v2"));
    var bright=System.Text.Json.JsonSerializer.SerializeToElement(ElevenLabsVoice.Delivery("happy","eleven_flash_v2_5"));
    if(words!="Take your time." || gentle.GetProperty("speed").GetDouble() >= bright.GetProperty("speed").GetDouble()
       || bright.TryGetProperty("style",out _) || !gentle.TryGetProperty("style",out _)) throw new Exception("Voice delivery mismatch");
    Console.WriteLine("Mood tags removed, caring/happy delivery and provider settings passed");
    using var v=new Conversation(k,new TestMic(),new SilentSpeaker());
    k.Voice=v;
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    typeof(Conversation).GetField("_open",flags)!.SetValue(v,true);
    k.Settings.Set("mind.cloud","true",Origin.Owner);
    k.Settings.Set("cloud.private","false",Origin.Owner);
    k.Settings.Set("cloud.provider","gemini",Origin.Owner);
    var persona=typeof(Assistant).GetMethod("Persona",flags)!;
    var prompt=(string)persona.Invoke(k.Assistant,new object[]{"hinglish",false})!;
    if(!prompt.Contains("Saved notes withheld.") || k.Settings.Flag("memory.dailyNotes")) throw new Exception("Note defaults incorrect");
    k.Settings.Set("mind.cloud","false",Origin.Owner);
    Console.WriteLine("Cloud prompt withheld saved notes. Daily diary off.");
    var method=typeof(Conversation).GetMethod("Turn",flags)!;
    Task Run(Task<Heard> input)=>(Task)method.Invoke(v,new object[]{Array.Empty<float>(),input})!;
    foreach(var (phrase,expected) in new[]{("Hello Sky, can you please tell me the time?", "time"), ("notepad kholo","app.open"),("notepad open kar do","app.open"),("youtube pe NASA search karo","search"),("what is 7 plus 4","sum")}) {
        var intent=Router.Read(phrase);
        Console.WriteLine(phrase+" -> "+intent?.Name);
        if(intent?.Name!=expected || (expected=="search" &&
            (intent["where"]!="youtube" || !string.Equals(intent["q"],"NASA",StringComparison.OrdinalIgnoreCase))))
            throw new Exception("Incorrect routing: "+phrase);
    }
    var named=typeof(Conversation).GetField("_named",flags)!;
    named.SetValue(v,true);
    await Run(Task.FromResult(new Heard("Hey Sky!", "en", 1))).WaitAsync(TimeSpan.FromSeconds(5));
    if(v.State!=Talk.Listening || (bool)named.GetValue(v)!) throw new Exception("Wake-only phrase failed");
    Console.WriteLine("Hey Sky -> Listening");
    named.SetValue(v,true);
    await Run(Task.FromResult(new Heard("Hey Sky, what is 7 plus 4?", "en", 1))).WaitAsync(TimeSpan.FromSeconds(5));
    var reply=k.Db.Query("SELECT text FROM turns WHERE who='itachi' ORDER BY id DESC LIMIT 1",null,r=>r.Str("text")).First();
    Console.WriteLine("Reply "+reply);
    if(reply.TrimEnd('.')!="11") throw new Exception("Incorrect result");
    Console.WriteLine(v.State);
    if(v.State!=Talk.Listening) throw new Exception("Listener did not recover");
    if(Whisper.RetryHindi("auto","bengali","এখন কটা বাজে") || Whisper.RetryHindi("bn","ur","") || !Whisper.RetryHindi("auto","urdu","") || Whisper.LanguageCode("Bengali")!="bn")throw new Exception("ASR language selection failed");
    foreach(var (phrase,code,marker) in new[]{("हे स्काई, अभी कितने बज रहे हैं?","hi","बज"),("হে স্কাই, এখন কটা বাজে?","bn","এখন")}) {
        var typed=await k.Assistant.Ask(phrase,"typed",false);
        Console.WriteLine($"{code}: {typed.Intent} {typed.Text}");
        if(typed.Intent!="time"||typed.Lang!=code||!typed.Text.Contains(marker))throw new Exception("Typed language failed");
        named.SetValue(v,true);
        await Run(Task.FromResult(new Heard(phrase,code,1))).WaitAsync(TimeSpan.FromSeconds(4));
        var spoken=k.Db.Query("SELECT text FROM turns WHERE who='itachi' AND session='voice' ORDER BY id DESC LIMIT 1",null,r=>r.Str("text")).First();
        if(!spoken.Contains(marker)||v.State!=Talk.Listening)throw new Exception("Voice transcript failed");
    }
    if(Router.Language("yaar thoda suno")!="hinglish" || Router.Language("tumi kemon acho")!="bn" || Router.Read("নোটপ্যাড খুলে দাও")?["app"]!="notepad") throw new Exception("Language routing failed");
    await k.Assistant.Ask("हिंदी में बोलो","typed",false);
    var switched=await k.Assistant.Ask("এখন কটা বাজে","typed",false);
    if(switched.Lang!="hi")throw new Exception("Reply preference");
    await k.Assistant.Ask("auto language","typed",false);
    var bengali=(string)persona.Invoke(k.Assistant,new object[]{"bn",false})!;
    if(!bengali.Contains("everyday Bengali"))throw new Exception("Bengali prompt");
    Console.WriteLine("Hindi, Bengali and mixed language checks passed");
    var blocked=Run(new TaskCompletionSource<Heard>().Task);
    if(v.State!=Talk.Thinking) throw new Exception("Unexpected state");
    await v.Listen();
    await blocked.WaitAsync(TimeSpan.FromSeconds(2));
    Console.WriteLine(v.State);
    if(v.State!=Talk.Off) throw new Exception("Cancel failed");
    if(Assistant.DesktopIntent("minimize it","notepad")?["app"]!="notepad" ||
       Assistant.DesktopIntent("ChatGPT ko minimize kar do")?["app"]!="chatgpt" ||
       Assistant.DesktopIntent("চ্যাটজিপিটি মিনিমাইজ করো")?["op"]!="minimize" ||
       Assistant.Compose("open Notepad then delete everything")!=null)
        throw new Exception("Window target check failed");
    probe.Available=true;
    var a=await k.Assistant.Ask("I feel exhausted after practice","typed",false);
    var b=await k.Assistant.Ask("Especially the last round","typed",false);
    if(a.Intent!="conversation"||b.Intent!="conversation"||!probe.Prompt.Contains("after practice")||!probe.NoTools||a.Text.Contains("[MOOD"))
        throw new Exception("Dialogue context or isolation failed "+a.Intent+" "+b.Intent);
    probe.Stall=true;
    var pending=k.Assistant.Ask("I feel stuck again","typed",false);
    await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
    var stop=await k.Assistant.Ask("stop","typed",false);
    var stopped=await pending.WaitAsync(TimeSpan.FromSeconds(2));
    var recovery=await k.Assistant.Ask("what is 7 plus 4","typed",false);
    if(stop.Intent!="stop" || stopped.Ok || recovery.Text!="11.")throw new Exception("Stop/recovery failed");
    Console.WriteLine("Scripted provider: isolated chat, follow-up context, cancellation and recovery passed");
    return 0;
} catch(Exception e){Console.Error.WriteLine(e);return 1;}

sealed class TestMic:IMic {
    public event Action<float[]>? Heard { add{} remove{} }
    public void Start(){} public void Stop(){} public void Dispose(){}
    public bool Running=>true; public bool Echo=>false; public string Name=>"test";
}
sealed class SilentSpeaker:ISpeaker {
    public void Play(float[] samples){} public void Cut(){} public void Dispose(){}
    public Task Drained()=>Task.CompletedTask;
    public bool Playing=>false; public float Level=>0;
}

sealed class ProbeMind:IMind {
    public bool Private=>true;
    public bool Available {get;set;}
    public string Id=>"test";
    public bool Stall;
    public bool NoTools=true;
    public string Prompt="";
    public TaskCompletionSource<bool> Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<System.Text.Json.JsonElement> Chat(System.Text.Json.Nodes.JsonArray messages,System.Text.Json.Nodes.JsonArray? tools,bool deep,int maxTokens,System.Text.Json.Nodes.JsonNode? schema,CancellationToken c){
        NoTools &= tools==null || tools.Count==0;
        Prompt=messages.ToJsonString();
        if(Stall){ Started.TrySetResult(true);await Task.Delay(Timeout.Infinite,c);}
        return System.Text.Json.JsonSerializer.SerializeToElement(new {choices=new[]{new {message=new {content="[MOOD:calm] Which part?"}}}});
    }
}
