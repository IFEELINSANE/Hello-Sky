using Interop.UIAutomationClient;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Itachi.Core.Guardian;

namespace Itachi.Hands;

public sealed partial class HandsService
{
    const TreeScope Below=TreeScope.TreeScope_Descendants;
    static IUIAutomationCondition Prop(int id,object value)=>Uia.Auto.CreatePropertyCondition(id,value);
    static IEnumerable<IUIAutomationElement> Items(IUIAutomationElement root,IUIAutomationCondition cond)
    {
        var a=root.FindAll(Below,cond);
        for(int i=0;i<Math.Min(a.Length,120);i++)yield return a.GetElement(i);
    }
    public static string? YouTubePage(string? address,string? search=null)
    {
        if(!Uri.TryCreate(address,UriKind.Absolute,out var u)||u.Scheme!="https"||u.Host is not ("youtube.com" or "www.youtube.com")|| !u.IsDefaultPort)return null;
        var args=System.Web.HttpUtility.ParseQueryString(u.Query);
        if(search!=null)return u.AbsolutePath=="/results" && string.Equals(args["search_query"],search,StringComparison.OrdinalIgnoreCase)?search:null;
        return u.AbsolutePath=="/watch" && args["v"] is {} id && Regex.IsMatch(id,@"^[A-Za-z0-9_-]{11}$")?id:null;
    }
    static string? WebValue(IUIAutomationElement element)
    {
        if(element.GetCurrentPattern(UIA_PatternIds.UIA_ValuePatternId) is IUIAutomationValuePattern value
            && !string.IsNullOrEmpty(value.CurrentValue))return value.CurrentValue;
        return (element.GetCurrentPattern(UIA_PatternIds.UIA_LegacyIAccessiblePatternId) as IUIAutomationLegacyIAccessiblePattern)?.CurrentValue;
    }
    static IUIAutomationElement? YtDoc(nint h,string? search,out string? id)
    {
        id=null;
        if(h==0 || !InputArmed || Desk.Working()?.Handle!=h || !Browser(h))return null;
        var root=Uia.Auto.ElementFromHandle(h);
        var doc=root.FindFirst(Below,Prop(UIA_PropertyIds.UIA_ControlTypePropertyId,UIA_ControlTypeIds.UIA_DocumentControlTypeId));
        if(doc==null || doc.CurrentIsOffscreen!=0)return null;
        id=YouTubePage(WebValue(doc),search);
        return id==null?null:doc;
    }
    static bool YtClick(nint h,IUIAutomationElement el,CancellationToken c)
    {
        if(Desk.Working()?.Handle!=h || el.CurrentIsEnabled==0 || !InputArmed)return false;
        c.ThrowIfCancellationRequested();
        return Invoke(el);
    }
    static async Task<Outcome> Bounded(Func<CancellationToken,Task<Outcome>> work,CancellationToken c)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(c);
        timeout.CancelAfter(9500);
        try {return await Task.Run(()=>work(timeout.Token),timeout.Token).WaitAsync(timeout.Token);}
        catch(OperationCanceledException) when (!c.IsCancellationRequested){return new(false,"I couldn't verify the YouTube action in time. Check the active tab.");}
        catch(COMException){return new(false,"The YouTube controls changed. Please keep the tab active.");}
    }
    public static Task<Outcome> FindResults(string query,CancellationToken c)=>Bounded(async token=>{
        for(int n=0;n<22;n++){
            token.ThrowIfCancellationRequested();
            var h=Desk.Working()?.Handle??0;
            if(YtDoc(h,query,out _) is {} doc &&
                Items(doc,Prop(UIA_PropertyIds.UIA_AutomationIdPropertyId,"video-title"))
                .Any(el=>el.CurrentControlType==UIA_ControlTypeIds.UIA_HyperlinkControlTypeId && YouTubePage(WebValue(el))!=null))
                return new(true,"YouTube results are ready. Which one should I play?",true);
            await Task.Delay(170,token);
        }
        return new(false,"I couldn't verify a regular result for that search. Check the active YouTube tab.");
    },c);
    public static Task<Outcome> YtPick(string q,int index,CancellationToken c,Action<string>? confirmed=null)=>Bounded(async token=>{
        var h=Desk.Working()?.Handle??0;
        if(index<1||index>3||string.IsNullOrWhiteSpace(q))return new(false,"Choose a result from 1 to 3.");
        for(int j=0;j<26;j++){
            token.ThrowIfCancellationRequested();
            var doc=YtDoc(h,q,out _);
            if(doc!=null){
                var ids=new HashSet<string>();
                foreach(var el in Items(doc,Prop(UIA_PropertyIds.UIA_AutomationIdPropertyId,"video-title"))){
                    if(el.CurrentControlType!=UIA_ControlTypeIds.UIA_HyperlinkControlTypeId)continue;
                    var id=YouTubePage(WebValue(el));
                    if(id==null||!ids.Add(id)||ids.Count!=index)continue;
                    var title=el.CurrentName;
                    if(string.IsNullOrWhiteSpace(title)||YtDoc(h,q,out _)==null||YouTubePage(WebValue(el))!=id||!YtClick(h,el,token))return new(false,"I couldn't open that result.");
                    for(int n=0;n<22;n++){
                        await Task.Delay(220,token);
                        var active=YtDoc(h,null,out var video);
                        if(active==null||video!=id)continue;
                        var playing=await Playing();
                        if(playing is {Playing:true,Title.Length:>3} && title.Contains(playing.Value.Title,StringComparison.OrdinalIgnoreCase)){confirmed?.Invoke(id);return new(true,$"Playing {playing.Value.Title}.",true);}
                    }
                    return new(false,"I selected the result but couldn't confirm playback.");
                }
            }
            await Task.Delay(160,token);
        }
        return new(false,"I couldn't verify that result. Keep the matching YouTube search tab in front.");
    },c);

    public static bool YtLabel(string label,string quality)=>Regex.IsMatch(label.Trim(),@"^"+Regex.Escape(quality)+@"(?:50|60)?(?:\s+(?:HD|HDR|4K|8K|SD))*$",RegexOptions.IgnoreCase);
    public static Task<Outcome> YtQuality(nint h,string quality,CancellationToken c,string? expected=null)=>Bounded(async token=>{
        if(YtDoc(h,null,out var id)==null)return new(false,"Bring the YouTube video to the front. I couldn't verify the active player.");
        if(expected!=null && id!=expected)return new(false,"The active video changed. I left quality unchanged.");
        int step=0;
        for(int j=0;j<36;j++){
            token.ThrowIfCancellationRequested();
            var doc=YtDoc(h,null,out var current);
            if(doc==null||current!=id)return new(false,"The active video changed. I stopped.");
            var menu=Items(doc,Prop(UIA_PropertyIds.UIA_ControlTypePropertyId,UIA_ControlTypeIds.UIA_MenuItemControlTypeId))
                .Where(e=>e.CurrentIsOffscreen==0).ToList();
            var row=menu.FirstOrDefault(e=>Regex.IsMatch(e.CurrentName.Trim(),@"^(Quality|क्वालिटी)(?:\s|,|$)",RegexOptions.IgnoreCase));
            var item=menu.FirstOrDefault(e=>YtLabel(e.CurrentName,quality));
            if(item!=null){
                bool selected=(item.GetCurrentPattern(UIA_PatternIds.UIA_TogglePatternId) as IUIAutomationTogglePattern)?.CurrentToggleState==ToggleState.ToggleState_On
                   || (item.GetCurrentPattern(UIA_PatternIds.UIA_SelectionItemPatternId) as IUIAutomationSelectionItemPattern)?.CurrentIsSelected==1
                   || Regex.IsMatch(item.CurrentAriaProperties??"",@"(?:^|;)checked=true(?:;|$)",RegexOptions.IgnoreCase);
                if(selected)return new(true,$"YouTube quality is set to {quality}.",true);
                if(step<3 && YtDoc(h,null,out var before)!=null && before==id && YtLabel(item.CurrentName,quality) && YtClick(h,item,token))step=3;
            } else if(row!=null){
                if(step>=3 && !row.CurrentName.Contains("Auto",StringComparison.OrdinalIgnoreCase) && YtLabel(Regex.Replace(row.CurrentName,@"^(?:Quality|क्वालिटी)[,\s]*","",RegexOptions.IgnoreCase),quality))
                    return new(true,$"YouTube quality is set to {quality}.",true);
                if(step is 0 or 1 or 3 or 4 && YtClick(h,row,token))step=step>=3?5:2;
            } else if(step==2 && menu.Any(e=>Regex.IsMatch(e.CurrentName,@"^\d{3,4}p"))){
                var choices=menu.Select(e=>Regex.Match(e.CurrentName,@"^\d{3,4}p").Value).Where(v=>v.Length>0).Distinct();
                return new(false,$"{quality} isn't listed. Available resolutions include {string.Join(", ",choices)}.");
            } else if(step is 0 or 3 && menu.Count==0){
                var gear=Items(doc,Prop(UIA_PropertyIds.UIA_ControlTypePropertyId,UIA_ControlTypeIds.UIA_ButtonControlTypeId)).FirstOrDefault(e=>
                    e.CurrentClassName?.Contains("ytp-settings-button")==true || e.CurrentName is "Settings" or "सेटिंग" or "सेटिंग्स");
                if(gear!=null && YtClick(h,gear,token))step++;
            }
            await Task.Delay(175,token);
        }
        return new(false,$"I couldn't confirm {quality}. The option may be unavailable or hidden.");
    },c);
}
