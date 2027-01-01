using Itachi.Core;
using Itachi.Core.Mind;
using System.Text.RegularExpressions;

namespace Itachi.Service;

public sealed partial class Assistant
{
    // Only confirmed app names can bind "it". No inferred target for closing or typing.
    sealed record RecentApp(string Name, DateTime Until);
    RecentApp? _app;
    static readonly Regex JoinRequests = new(
        @"\s*(?:,\s*|\s+)(?:and then|then|and|aur phir|uske baad|phir|aur|और फिर|उसके बाद|फिर|और|তারপর|এরপর|আর|এবং)\s+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));

    public static Intent? DesktopIntent(string raw,string? previous=null)
    {
        var s=Router.Strip(raw).Trim().TrimEnd('!','?','।','.').ToLowerInvariant();
        if(s.Length>130 || Regex.IsMatch(s,@"\b(?:not|never|don't|mat|don't|nahi|मत|नहीं|না)\b"))return null;
        s=Regex.Replace(s,@"^(?:please |zara |ज़रा |একটু |can you |could you |would you )+","");
        const string verbs=@"(?<op>minimi[zs]e|maximi[zs]e|minimise|restore|मिनिमाइज़|मिनिमाइज|मैक्सिमाइज|मिनिमाइज़|মিনিমাইজ|ম্যাক্সিমাইজ|छोटा|बड़ा)";
        const string target=@"(?<app>[\p{L}\p{M}\d ._-]{1,42}?)";
        var match=Regex.Match(s,@"^(?:"+verbs+@" (?:the )?"+target+@"|"+target+@"(?: को| ko| টা|টা)? "+verbs+@")(?: कर दो| करो| kar do| kardo| karo| করে দাও| করো| please)?$");
        if(!match.Success)return null;
        var name=Regex.Replace(match.Groups["app"].Value,@"(?: app| window| application| ऐप|টাকে|টা)$","").Trim();
        if(name is "it" or "this" or "that" or "isko" or "ise" or "usko" or "इसे" or "उसको" or "इसको" or "এটা" or "ওটা" or "এটাকে" or "ওটাকে")
            name=previous??"this";
        if(name.Length==0 || JoinRequests.IsMatch(name))return null;
        var op=match.Groups["op"].Value switch {
            "restore"=>"restore","maximize" or "maximise" or "मैक्सिमाइज" or "बड़ा" or "ম্যাক্সিমাইজ"=>"maximize",_=>"minimize"};
        return new("window",Router.Language(raw),new(){["app"]=name,["op"]=op});
    }

    DateTime _chatUntil;
    static bool IsReply(string text)=>text.Length<=250 && !Regex.IsMatch(text,@"\b(open|click|start|search|send|delete|move|type|play|show|screen|pause|change|switch|close|run|find|remind|remember|kholo|chalao|karo|kar do|bajao)\b|खोल|चलाओ|करो|कर दो|भेज|খুল|চালাও|করো|পাঠাও",RegexOptions.IgnoreCase);
    static bool IsConversation(string raw)=>Regex.IsMatch(Router.Strip(raw).Trim(),
        @"^(?:(?:hey|hi|hello|namaste|नमस्ते|হ্যালো)[!.?। ]*|(?:i feel|i'm feeling|i am feeling|i had a rough|i just want to talk|can we talk|just listen|i'm worried|i am worried|i'm stressed|i'm tired|i need to vent|how are you|aaj (?:mera |mujhe |mood|mann)|mera mood|yaar aaj|bas suno|kaise ho|कैसी हो|कैसे हो|मेरा मन|आज मेरा|मुझे बहुत|मुझे लग रहा|बस सुनो|আমার মন|আজ আমার|আমি খুব|মনটা|কেমন আছো|tumi kemon|amar mon)(?:\s|[.!?।]|$))",RegexOptions.IgnoreCase);

    public static string[]? Compose(string text)
    {
        if(text.Length>360 || text.IndexOfAny(['"','“','”','\n'])>=0)return null;
        var parts=JoinRequests.Split(Router.Strip(text)).Select(x=>x.Trim(' ',',','.','।')).ToArray();
        if(parts.Length is <2 or >5)return null;
        bool results=false;
        for(int n=0;n<parts.Length;n++){
            var i=YouTubeIntent(parts[n],results)??DesktopIntent(parts[n])??Router.Read(parts[n]);
            if(i?.Name is not ("time" or "sum" or "status" or "app.open" or "media.pause" or "volume" or "window" or "yt.play" or "yt.search" or "yt.pick" or "yt.quality"))return null;
            if(i.Name=="window" && i["op"] is not ("minimize" or "maximize" or "restore" or "left" or "right"))return null;
            if(i.Name=="yt.quality")return null; // the pinned video path owns this sequence
            results=i.Name=="yt.search";
        }
        return parts;
    }

    Intent? Resolve(string text,bool external=false)
    {
        var app=_app; var last=app?.Until>DateTime.UtcNow?app.Name:null;
        return external ? Router.Read(text) : CurrentYouTube(text) ?? DesktopIntent(text,last) ?? Router.Read(text);
    }

    void RememberTarget(Intent? i,Reply reply)
    {
        if(i?.Name is not ("app.open" or "window"))return;
        _app=null;
        if(reply.Ok && reply.Approval==null && i["app"] is {Length:>0} app && app!="this" && i["op"]!="close"
           && reply.Scene?.Parts.OfType<Notice>().Any(n=>n.Tone=="quiet")!=true)
            _app=new(app,DateTime.UtcNow.AddMinutes(2));
    }

    async Task<Reply> Converse(string text,string lang,CancellationToken c)
    {
        // No desktop tools, screenshots, profile files or action permissions in this path.
        var messages=Talk().TakeLast(8).ToList();
        messages.Add(("user",text));
        var prompt=$"""
            You are Sky, a warm female desktop assistant. Answer in {Instructions(lang)}.
            Speak in one or two natural sentences. Use feminine self-reference in Hindi.
            Respond to a concrete detail, not a canned acknowledgment. Let someone vent without forcing advice.
            Ask one question only when it helps. Respect corrections. No diagnoses, fake memories or claims about their private feelings.
            This is conversation only. Never claim PC actions, screen access or knowledge of vocal tone from a transcript.
            Begin with one hidden tag [MOOD:calm], [MOOD:caring], [MOOD:happy], [MOOD:playful] or [MOOD:warm].
            """;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(c);
        deadline.CancelAfter(TimeSpan.FromSeconds(16));
        try {
            if(k.Cortex.Available()){
                var thought=await k.Cortex.Think(prompt,messages,[],false,false,null,deadline.Token,maxSteps:0).WaitAsync(deadline.Token);
                var (tone,answer)=Emotion.Parse(thought.Text);
                if(answer.Length>0 && !Claims(answer)){
                    c.ThrowIfCancellationRequested();
                    _chatUntil=DateTime.UtcNow.AddMinutes(2);
                    k.Pipe.Broadcast("emotion",new {mood=tone});
                    return new(answer,null,lang,"conversation");
                }
            }
        } catch(OperationCanceledException) when(!c.IsCancellationRequested) {}
          catch(Exception ex) when(ex is HttpRequestException or TimeoutException or InvalidOperationException or System.Text.Json.JsonException) {}
        c.ThrowIfCancellationRequested();
        return new(lang switch {
            "hi"=>"अभी बातचीत का कनेक्शन नहीं मिल रहा। पीसी के सीधे काम कर सकती हूँ।",
            "hinglish"=>"Abhi chat connect nahi ho rahi. PC ke direct commands chal rahe hain.",
            "bn"=>"এখন চ্যাটে সংযোগ হচ্ছে না। কম্পিউটারের সরাসরি কমান্ডগুলো এখনও চলছে।",
            _=>"I couldn't connect to chat. Local PC commands still work."
        },null,lang,"chat.unavailable",Ok:false);
    }
}