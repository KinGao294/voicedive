using VoiceDive;
using static VoiceDive.Lang;

/// <summary>Runs sentences against a made-up screen with the real models and prints what would be said and done. The key comes on the first line of the standard input.</summary>
static class Rehearse
{
    public static int Run(string[] lines, string? key) => Loop.Run(async () =>
    {
        var s = new Stage(); var brain = new Brain(key); Log.Aloud = false; await brain.Warm();
        var agent = new Agent(s, brain, new Settings(), null, null, () => throw new InvalidOperationException()); agent.Memory.Pretend(Zh ? "## 常用词\n- 古罗伯 = Grok Bot\n- 奥卡 = Orca\n\n## 记住的事\n" : "## Words\n- rock bot = Grok Bot\n\n## Things to remember\n");
        for (int i = 0; i < lines.Length; i++)   // a line starting with "+" cuts in half a second after the one before it, "~" is the rest of a sentence that was cut in two
        {
            var l = lines[i].TrimStart('+'); var cutIn = i + 1 < lines.Length && lines[i + 1].StartsWith('+'); var c = Clock.Now; var silent = true;
            void Note(string what) { silent = false; Console.WriteLine($"   {(Clock.Now - c) * 1000,5:0} ms  {what}"); }
            if (!lines[i].StartsWith('+')) s.Pretend(Stage.Chat());
            Console.WriteLine("听到：" + l); agent.Trace = x => Console.WriteLine("            · " + x); agent.Mouth.OnSay = x => Note("说：" + x); s.Did = a => { Note("做：" + a.Summary); s.Follow(a); };
            if (l.StartsWith('~')) Console.WriteLine("   合成一句：" + agent.GoesOn(l[1..])); else agent.Spoken(l);
            while (agent.Busy && Clock.Now - c < (cutIn ? 0.5 : 20)) await Task.Delay(10);
            Console.WriteLine($"   {(silent ? "没有任何回应 ✘" : "屏上：" + agent.Reply)}  共 {(Clock.Now - c) * 1000:0} ms");
        }
        Console.WriteLine(agent.Memory.Book.Text); Console.WriteLine($"used {brain.Used.Tokens} tokens, ${brain.Used.Cost:0.00000}"); return 0;
    });
}
