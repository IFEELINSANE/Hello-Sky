using Itachi.Voice;
using System.Reflection;
using System.Diagnostics;
try {
    Environment.SetEnvironmentVariable("HELLOSKYPUBLIC_MODELS", Path.GetFullPath("models"));
    var names=(string)typeof(Ears).GetMethod("Names",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,null)!;
    if(!names.Contains("\u2581HE Y \u2581S K Y @HELLO_SKY") ||
       !Conversation.Called("Hey Sky!") || !Conversation.Called("Hey Skye") ||
       !Conversation.Called("Hello Sky") || !Conversation.Called("Hi Sky") ||
       !Conversation.Called("हे स्काई") || Conversation.Called("Hey there")) throw new Exception("Wake phrase check failed");
    using var ears=new Ears(true);
    ears.EnableWake(true);
    int hits=0;
    ears.Woken+=()=>hits++;
    for(int i=0;i<70;i++) ears.Hear(new float[Mic.Frame]);
    if(hits!=0) throw new Exception("Fired during silence");
    Console.WriteLine("Wake model loaded, token and transcript checks passed, silence ignored.");
    return 0;
} catch(Exception e){Console.Error.WriteLine(e);return 1;}
