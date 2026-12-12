// QuinCoach 0.3 · plan against a single wallet, then render in execution order.
namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    public int SaleValue(string n)
    {
        if (!_ops.ContainsKey(n)) return 1;
        foreach(var trait in _ops[n].Normal.Traits)
            if (trait.TraitDescription.StartsWith("售出价格为") &&
                int.TryParse(trait.TraitDescription["售出价格为".Length..],out int amount)) return amount;
        return 1;
    }

    private string[] Raise(int gap,IEnumerable<string> spare)
    {
        if (gap<=0) return [];
        // Bounded subset sum. Prefer fewer units, then the least excess and lowest tiers.
        var options=new Dictionary<int,string[]> { [0]=[] };
        foreach(var n in spare.OrderBy(n=>_ops[n].Tier).ThenBy(n=>n,StringComparer.Ordinal))
        {
            foreach(var (sum,chosen) in options.Where(p=>p.Key<gap).ToArray())
            {
                int next=sum+SaleValue(n);
                if (!options.TryGetValue(next,out var old) || chosen.Length+1<old.Length)
                    options[next]=[..chosen,n];
            }
        }
        return options.Where(p=>p.Key>=gap).OrderBy(p=>p.Value.Length).ThenBy(p=>p.Key)
            .Select(p=>p.Value).FirstOrDefault() ?? [];
    }

    private static string[] Sequence(Turn t,Route route,Advice a,string? best,int cost,
        int goal,bool first,bool upgradeNow,string[] sales,int proceeds,bool coin,bool tin)
    {
        if (t.Reward) return [a.Purchase==null ? a.Buy : $"免费选 {a.Purchase}，领完再看商店"];
        var steps=new List<string>();
        int? money=t.Money;
        string Balance(int delta)
        {
            money+=delta;
            return money.HasValue ? $"（余 {money} 金）" : "";
        }
        bool charm=route is Route.Suzuran or Route.Siracusa;
        string skill=charm && a.Cast!=null ? $"御守给{a.Cast}" : a.Skill;
        if (coin) return [skill+"，用币后重算余额",best!=null ? $"保留{best}，先不卖牌" : "重新核对升本费"];
        if (tin) steps.Add("御守给锡人，先过百层");
        if (sales.Length>0)
            steps.Add($"确认闲置后卖{string.Join("、",sales)}，收 {proceeds} 金"+Balance(proceeds));
        void UpgradeStep()=>steps.Add($"升到 {t.Level+1} 本，花 {t.Upgrade} 金"+Balance(-t.Upgrade!.Value));
        if (first) UpgradeStep();
        if (a.Purchase!=null)
        {
            steps.Add((money.HasValue?"买":"核价后买")+a.Purchase+$"，约 {cost} 金"+Balance(-cost));
            if (t.Pool.CountOf(a.Purchase)==2 && !t.Pool.IsElite(a.Purchase))
            {
                steps.Add("晋升后先领三选一，再重算");
                return steps.ToArray();
            }
        }
        else if (best!=null) steps.Add(a.Buy);
        if (!first && upgradeNow) UpgradeStep();
        if (!t.Used && !tin && a.Cast!=null) steps.Add(skill);
        else if (!tin && !t.Used && charm && a.Purchase!=null && a.Cast==null && a.Skill.Contains("御守"))
            steps.Add(a.Skill);
        if (route==Route.Chiave && t.Round<14 && t.Refreshes<4 && best==a.Purchase)
        {
            int need=4-t.Refreshes,free=Math.Min(need,t.Live?.Free??0);
            if (money>=need-free && t.Level>=goal) steps.Add($"主动刷新 {need} 次，先用 {free} 次免费"+Balance(free-need));
            else if (free>0) steps.Add($"先用 {free} 次免费刷新，每刷看新店");
        }
        if (steps.Count==0) steps.Add(a.Upgrade);
        return steps.ToArray();
    }
}
