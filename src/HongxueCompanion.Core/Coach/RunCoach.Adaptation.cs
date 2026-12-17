// QuinCoach 0.4 · Decisions apply to the current round, route evidence to the current run.
namespace HongxueCompanion.Core.Coach;

public sealed record Decisions(HashSet<string> Passed,HashSet<string> Bought,HashSet<string> Sold,
    HashSet<string> Keep,HashSet<string> OtherTargets,bool Stay=false)
{
    public static Decisions Empty()=>new([],[],[],[],[]);
    public void Purchase(string name,string? prior)
    {
        if(prior!=null && prior!=name) Passed.Add(prior);
        Bought.Add(name); Sold.Remove(name); Passed.Remove(name);
    }
    public void Sale(string name)
    {
        Sold.Add(name); Bought.Remove(name); Keep.Remove(name);
    }
}

public sealed partial class RunCoach
{
    // The selected strategy is immutable. Only auto mode can infer another strategy.
    public Route Follow(Turn turn,Route? selected,Route? previous=null,bool bellOnly=false)
    {
        if (selected.HasValue) return selected.Value;
        var allowed=Rank().Where(f=>f.Viable && f.Route!=Route.Reprise && (!bellOnly || f.Route is Route.Siracusa or Route.Suzuran)).ToArray();
        var hand=turn.Pool.Owned.Where(Ok).ToHashSet();
        if (turn.Live?.Board is { } b && b.Round==turn.Round)
            hand.UnionWith(b.Units.Where(u=>!u.NeedsReview && u.Name!=null && Ok(u.Name) && (!turn.Pool.ManualLimits.ContainsKey(u.Name) || turn.Pool.IsOwned(u.Name))).Select(u=>u.Name!));
        int Count(string bond)=>hand.Count(n=>Has(n,bond) || turn.Live?.Transfers?.GetValueOrDefault(n)==bond);
        int Points(params string[] core)=>core.Where(hand.Contains).Sum(n=>turn.Pool.IsElite(n)?4:2);
        int sir=Count("叙拉古"),yan=Count("炎");
        int Evidence(Route r)=>r switch
        {
            Route.Quintus => OpenBranches().Where(b=>b.Bond is not ("炎" or "叙拉古") &&
                b.Carries.Any(hand.Contains) && Count(b.Bond)>=3)
                .Select(b=>Count(b.Bond)+Points(b.Carries)).DefaultIfEmpty().Max(),
            Route.Dusk or Route.Muelsyse => !hand.Contains("云迹") || Count("奇迹")<2 ? 0 :
                4+Points("云迹","星源","阿米娅")+Math.Min(3,turn.Pool.CountOf("云迹"))+(r==previous?1:0),
            Route.DurNar => Points("空弦","华法琳")+(hand.Contains("空弦") && hand.Contains("华法琳")?6:0)+Math.Min(2,Count("远见")),
            Route.Suzuran => yan+Points("截云","诗怀雅","黍","仇白","风絮","夕","拜松")+(yan>=2?Math.Min(2,Count("投资人")):0),
            Route.Siracusa => sir+Points("忍冬","铃兰")+(sir>=2?Math.Min(2,Count("投资人")):0),
            Route.Chiave => sir+Points("复奏","奥斯塔")+(hand.Contains("复奏") && turn.Level==2 && turn.Round>=4 ? 3:0),
            _=>0
        };
        Route fallback=allowed.Any(f=>f.Route==previous)?previous!.Value:allowed.FirstOrDefault()?.Route ??
            (bellOnly?Route.Suzuran:Route.Quintus);
        var top=allowed.OrderByDescending(f=>Evidence(f.Route)).FirstOrDefault();
        if (top==null || Evidence(top.Route)<5 || Evidence(top.Route)<Evidence(fallback)+2) return fallback;
        return top.Route;
    }
}
