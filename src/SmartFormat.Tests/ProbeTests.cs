using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using SmartFormat.Core.Settings;
using SmartFormat.Extensions;
using SmartFormat.Pooling.SmartPools;

namespace SmartFormat.Tests;

[TestFixture, NonParallelizable]
public class ProbeTests
{
    private static void Out(string s) => System.IO.File.AppendAllText(Environment.GetEnvironmentVariable("PROBE_OUT")!, s + "\n");

    private static SmartFormatter Get()
    {
        var s = Smart.CreateDefaultSmartFormat();
        s.AddExtensions(new TimeFormatter());
        return s;
    }

    private static string Run(Func<string> f)
    {
        try { return "\"" + f().Replace("\n", "\\n").Replace("\t", "\\t") + "\""; }
        catch (Exception e) { return e.GetType().Name + ": " + e.Message.Split('\n')[0].Trim(); }
    }

    [Test]
    public void Matrix()
    {
        var l = ":list:|, | and }";
        var fs = new[]
        {
            "{0:time: {" + l + "}", "{0:time:{" + l + "}", "{0:time:abbr {" + l + "}", "{0:time:abbr{" + l + "}",
            "PRE {0:time:abbr {" + l + "} POST", "PRE {0:time:abbr {" + l + " tail} POST",
            "{0:time:abbr {" + l + " / {" + l + "}", "{0:time:{" + l + " / {" + l + "}", "{0:time:{" + l + "{" + l + "}",
            "{0:time:abbr\\n{" + l + "}", "{0:time:abbr \\t x {" + l + "}", "{0:time:\\n{" + l + "}", "{0:time:\\{{" + l + "}",
            "{0:time:abbr \\} {" + l + "\\}}", "{0:time:\\u0041 {" + l + "}",
            "{0:time(abbr): {" + l + "}", "{0:time(abbr):{" + l + "}", "{0:time(de): {" + l + "}", "{0:time(de):abbr {" + l + "}",
            "{0:time():abbr {" + l + "}", "{0:time(): {" + l + "}", "{0:time:}", "{0:time:abbr}", "{0:time: }",
            "{0,40:time:abbr {" + l + "}", "{0,-40:time:abbr {" + l + "}|",
            "{0:time:abbr {Count}}", "{0:time:abbr {}}", "{0:time:abbr {0}}", "{0:time:abbr {:list:<{}>|, }}",
            "{0:time:abbr {Count:plural:one|many}}", "{0:time:abbr {Count:cond:>2?big|small}}", "{0:time:abbr {Count:choose(1|2):one|two|more}}",
            "{0:time:abbr {:list:{:substr(0,1)}|, }}", "{0:time:abbr {:list:{:ismatch(^1):y{}|n}|, }}", "{0:time:abbr {Nope}}",
            "{0:cond:{0:time:abbr {" + l + "}|x}", "{1:cond:{0:time:abbr {" + l + "}|x}", "{1:cond:>5?no|<5?A{0:time:abbr {" + l + "}B|x}",
            "{1:choose(0|1):{0:time:abbr {" + l + "}|x}", "{1:plural:{0:time:abbr {" + l + "}|P{0:time:abbr {" + l + "}}",
            "{2:list:{:time:abbr {" + l + "}|; }", "{2:list:<{:time: {" + l + "}>|; | & }", "{2:list:{:time:{" + l + "}|; }",
            "{0:time:abbr {" + l + "} {0:time:abbr {" + l + "}"
        };
        var a = new object[] { new TimeSpan(1, 1, 1, 1), 0, new[] { new TimeSpan(1, 1, 1, 1), new TimeSpan(0, 2, 3, 4), new TimeSpan(0, 0, 5, 6) } };
        var b = new object[] { new TimeSpan(0, 2, 3, 4), 1, a[2] };
        foreach (var lang in new[] { "en", "de", "fr" })
        foreach (var f in fs)
        {
            var c = CultureInfo.GetCultureInfo(lang);
            var s = Get();
            var fresh = Run(() => s.Format(c, f, b));
            using var p = s.Parser.ParseFormat(f);
            Out($"PROBE1 {lang} {f} => {Run(() => s.Format(c, p, a))}");
            var second = Run(() => s.Format(c, p, b));
            var third = Run(() => s.Format(c, p, b));
            Out($"PROBE2 {lang} {f} => {(second == fresh && third == fresh ? "SAME" : "DIFF")} fresh={fresh} 2nd={second} 3rd={third}");
        }
    }

    [Test]
    public void PoolBalance()
    {
        var s = Get();
        var c = CultureInfo.GetCultureInfo("en");
        foreach (var f in new[] { "{0:time:abbr {:list:{}|, }}", "{0:time:abbr {:list:|, }}", "{0:time:abbr {Count}}", "{0:time:abbr}", "{1:cond:>0?a|b}", "{1:ismatch(1):a{m[0]}|b}" })
        {
            FormatPool.Instance.Pool.Clear(); LiteralTextPool.Instance.Pool.Clear();
            for (var i = 0; i < 100; i++) _ = s.Format(c, f, new TimeSpan(1, 1, 1, 1), 1);
            Out($"PROBEPOOL parse-each {f} Format active={FormatPool.Instance.Pool.CountActive} Literal active={LiteralTextPool.Instance.Pool.CountActive}");
            FormatPool.Instance.Pool.Clear(); LiteralTextPool.Instance.Pool.Clear();
            using (var p = s.Parser.ParseFormat(f))
                for (var i = 0; i < 100; i++) _ = s.Format(c, p, new TimeSpan(1, 1, 1, 1), 1);
            Out($"PROBEPOOL cached {f} Format active={FormatPool.Instance.Pool.CountActive} Literal active={LiteralTextPool.Instance.Pool.CountActive}");
        }
    }

    [Test]
    public void Threads()
    {
        var s = Get();
        var c = CultureInfo.GetCultureInfo("en");
        using var p = s.Parser.ParseFormat("{0:time:abbr {Count} parts}");
        var r = new string[20000];
        Parallel.For(0, r.Length, i => r[i] = Run(() => s.Format(c, p, new TimeSpan(1, 1, 1, 1))));
        Out("PROBETHREAD cached " + string.Join(" ; ", r.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key + " x" + g.Count())));
        Parallel.For(0, r.Length, i => r[i] = Run(() => s.Format(c, "{0:time:abbr {:list:|, | and }}", new TimeSpan(1, 1, 1, 1))));
        Out("PROBETHREAD parse-each " + string.Join(" ; ", r.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key + " x" + g.Count())));
    }
}
