using System.Text.RegularExpressions;
using Itachi.Core.Mind;
using Itachi.Core.Guardian;
using Itachi.Hands;

namespace Itachi.Service;

public sealed partial class Assistant
{
    sealed record YtContext(string Query, DateTime Until);
    volatile YtContext? _yt;
    DateTime _qualityUntil;
    public Intent? CurrentYouTube(string text)=>YouTubeIntent(text,_yt?.Until>DateTime.UtcNow,_qualityUntil>DateTime.UtcNow);
    public static Intent? YouTubeIntent(string raw, bool results=false, bool qualityPrompt=false)
    {
        var s=Router.Strip(raw).Trim().TrimEnd('.','?','!','।').ToLowerInvariant();
        s=Regex.Replace(s,@"[০-৯०-९]",m=>char.GetNumericValue(m.Value[0]).ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("অটো","auto");
        if(s.Length>250 || Regex.IsMatch(s,@"^(?:don't|do not|never|how|why|what|kaise|कैसे)\b|(?:^|\s)(?:mat|मत|nahi|नहीं|instead|except|not)(?:\s|$)")) return null;
        Intent Make(string action,string value="")=>new("yt."+action,Router.Language(raw),new(){["q"]=value});
        if(Regex.IsMatch(s,@"quality|resolution|কোয়ালিটি|কোয়ালিটি|क्वालिटी|रेजोल्यूशन")){
            var pair=Regex.Match(s,@"^(?<first>.+?)\s+(?:and then|and|then|aur phir|aur|और फिर|और|फिर|তারপর|আর|এবং)\s+(?<last>[^,]{2,72})$");
            if(pair.Success && Regex.IsMatch(pair.Groups["last"].Value,@"quality|resolution|কোয়ালিটি|কোয়ালিটি|क्वालिटी|रेजोल्यूशन")){
                var first=YouTubeIntent(pair.Groups["first"].Value,results);
                var last=YouTubeIntent(pair.Groups["last"].Value,false,true);
                if(first?.Name is "yt.play" or "yt.pick" && last?.Name=="yt.quality"){
                    if(Regex.IsMatch(first["q"]!,@"^(?:একটা |একটি |एक |a |koi )?(?:গান|ভিডিও|गाना|वीडियो|song|video|gaana|gana)$"))return Make("title");
                    first.Slots["quality"]=last["q"]!;
                    return first with {Lang=Router.Language(raw)};
                }
                if(first!=null)return Make("clarify");
            }
        }
        const string site=@"(?:youtube|you tube|यूट्यूब|यूट्युब|ইউটিউব(?:ে|[ -]এ)?)";
        const string play=@"(?:play|chala|chalao|lagao|laga|bajao|baja|चलाओ|चला|लगाओ|लगा|बजाओ|प्ले|চালাও|চালাও তো|চালিয়ে দাও|বাজাও|প্লে করো)(?: (?:kar|कर|karo|करो|kardo))?(?: (?:do|दो|dena|दीजिए))?";
        var m=Regex.Match(s,@"^(?:(?:play|open|chalao|haan|हाँ) )?(?:the |wo |us |ye |is )?(?<n>first|প্রথম|প্রথমটা|দ্বিতীয়টা|pehla|pahla|pehli|पहला|पहले|1st|second|dusra|दूसरा|2nd|third|teesra|तीसरा|3rd|it|that|this|isko|ise|ye|yahi|इसको|इसे|यह|ये|यही|इस|उस)(?: (?:wala|वाला|वाले|वाली|গান|ভিডিও|song|gaana|gana|गाना|गाने|video|वीडियो|result|ko|को)){0,4}(?: "+play+")?$");
        if(results && m.Success && (Regex.IsMatch(s,@"^(play|open|chalao) |^(?:first|second|third|pehla|dusra|पहला|दूसरा)$")||Regex.IsMatch(s,@"(?:^| )"+play+"$")))
            return Make("pick",m.Groups["n"].Value switch {"দ্বিতীয়টা" or "second" or "dusra" or "दूसरा" or "2nd"=>"2","third" or "teesra" or "तीसरा" or "3rd"=>"3",_=>"1"});
        var res=Regex.Matches(s,@"(?<![\w])(?:144|240|360|480|720|1080|1440|2160|4320)(?:\s*(?:p|पी|পি)(?:60)?)?(?![\w])|\b(?:auto|4k|8k)\b|ऑटो");
        bool quality=Regex.IsMatch(s,@"quality|resolution|কোয়ালিটি|কোয়ালিটি|কোয়ালিটি|क्वालिटी|रेजोल्यूशन");
        if(quality && Regex.IsMatch(s,@"(?:\b(?:camera|photo|image|recording|export|sound|audio|print|streamlabs|netflix|prime|spotify|game|graphics|obs)\b|कैमरा|फोटो)"))return null;
        if(quality || qualityPrompt && res.Count==1 && res[0].Value==s || Regex.IsMatch(s,@"^(?:set |change )?"+site+@" (?:to )?\d{3,4}p(?: kar do)?$")){
            if(!qualityPrompt && !Regex.IsMatch(s,@"\b(?:set|change|switch|kar|karo|kardo|badal|badlo)\b|कर|बदल|করো|বদল|"+site+@"|^\d+p(?: quality)?$"))return null;
            if(res.Count!=1) return Make("ask");
            var val=res[0].Value switch {"auto" or "ऑटो"=>"Auto","4k"=>"2160p","8k"=>"4320p",var v=>Regex.Match(v,@"^\d+").Value+"p"};
            return Make("quality",val);
        }
        var t=Regex.Replace(s,@"^(?:go to |open |jao |जाओ )?"+site+@"(?: (?:pe|par|पे|पर|में|mein|me|jaake|jake|जाके|जाकर|and)){0,3} +| (?:on|in) "+site+@"$","");
        if(t==s)return null;
        t=Regex.Replace(t,@"^(?:jao aur |जाओ और |and )","");
        var action=Regex.IsMatch(t,@"^play |(?:^| )"+play+"$")?"play":"search";
        var q=Regex.Replace(t,@"^(?:play|find|search(?: for)?|सर्च) +| +(?:(?:को |ko )?(?:search|सर्च|সার্চ|খুঁজে)(?: (?:karo|kar do|kardo|করো|দাও|करो|कर दो))?(?: and| aur| और)? )?"+play+@"$| (?:search|सर्च|সার্চ|খুঁজে)(?: (?:karo|kar do|kardo|করো|দাও|करो|कर दो))?$","").Trim();
        if(q.Length<2 || q==t || Regex.IsMatch(q,@"^(?:the |this |current )?(?:video|music|it|গান|ভিডিও|song|gaana|gana|गाना|next|pause)$"))return null;
        return Make(action,q);
    }

    async Task<Reply> YouTubeTask(Intent i,string text,CancellationToken c)
    {
        var q=i["q"]!; var g=i.Lang;
        if(i.Name is "yt.title" or "yt.clarify") return new(g=="bn"?"কোন ভিডিওটা চালাব আর কত রেজোলিউশন রাখব?":g=="hi"?"कौन सा वीडियो चलाऊँ और किस क्वालिटी पर?":"Which video and quality should I use?",null,g,Ok:false);
        if(i.Name=="yt.ask"){
            _qualityUntil=DateTime.UtcNow.AddSeconds(45);
            return new(g=="bn"?"কোন কোয়ালিটি রাখব? ১৪৪পি, ৭২০পি না অটো?":L(g,"Which YouTube quality? For example, 144p, 720p or Auto.","Kaunsi quality chahiye? 144p, 720p ya Auto?","कौन सी क्वालिटी चाहिए? 144p, 720p या ऑटो?"),null,g);
        }
        _qualityUntil=default;
        if(i.Name=="yt.quality") {
            var h=Desk.Working()?.Handle??0;
            return await Act("input.act",new{app="YouTube",quality=q},$"Set YouTube quality to {q}",text,x=>HandsService.YtQuality(h,q,x),g,c:c);
        }
        int index=1;
        if(i.Name=="yt.pick"){
            index=int.Parse(q);
            if(_yt is not {} session || session.Until<DateTime.UtcNow)return new("Please search YouTube first.",null,g,Ok:false);
            q=session.Query;
        } else {
            _yt=null;
            var url="https://www.youtube.com/results?search_query="+Uri.EscapeDataString(q);
            var open=await Act("url.open",new{host="youtube.com",q},$"Search YouTube for {q}",text,async x=>{
                var requested=await k.Hands.Browse(url,x);
                if(!requested.Ok)return requested;
                return await HandsService.FindResults(q,x);
            },g,c:c);
            if(!open.Ok || open.Approval!=null)return open;
            _yt=new(q,DateTime.UtcNow.AddMinutes(4));
            if(i.Name=="yt.search")return open with {Text=g switch{
                "hi"=>"नतीजे आ गए। कौन सा चलाऊँ?", "hinglish"=>"Results aa gaye. Kaunsa chalaun?",
                "bn"=>"ফলাফল এসেছে। কোনটা চালাব?", _=>open.Text }};
        }
        string? videoId=null;
        var result=await Act("input.act",new{app="YouTube",index,q},$"Play YouTube result {index} for {q}",text,x=>HandsService.YtPick(q,index,x,id=>videoId=id),g,c:c);
        if(!result.Ok || result.Approval!=null)return result;
        _yt=null;
        if(i["quality"] is not {} quality)return result;
        if(videoId==null)return new("Playback unverified. I left the quality unchanged.",null,g,Ok:false);
        c.ThrowIfCancellationRequested();
        var window=Desk.Working()?.Handle??0;
        var changed=await Act("input.act",new{app="YouTube",quality,videoId},$"Set this YouTube video to {quality}",text,
            x=>HandsService.YtQuality(window,quality,x,videoId),g,c:c);
        return changed with {Text=result.Text+" "+changed.Text};
    }
}
