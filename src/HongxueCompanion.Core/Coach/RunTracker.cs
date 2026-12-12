// QuinCoach 0.3 · session-local evidence, with the persisted deploy pool as the source of truth.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed class RunTracker
{
    private readonly Dictionary<string,int> tiers;
    public RunTracker(IEnumerable<Operator> operators) =>
        tiers=operators.Where(o=>!o.IsRotatedOut).DistinctBy(o=>o.Name).ToDictionary(o=>o.Name,o=>o.Tier);

    private readonly Dictionary<string,int> pending=[];
    private readonly Dictionary<string,(int Value,int Round)> stacks=[];
    public int? Value(string name) => stacks.TryGetValue(name,out var item) ? item.Value : null;
    public string Display(int round) => string.Join("  ",stacks.OrderByDescending(p=>p.Value.Round)
        .Select(p=>$"{p.Key} {p.Value.Value}"+(p.Value.Round==round?"":$"（R{p.Value.Round}）")));
    public void Read(int round,IReadOnlyDictionary<string,int> seen)
    {
        if (round is <1 or >15) return;
        foreach(var (n,k) in seen)
        {
            if (k is <0 or >9999) continue;
            if (pending.TryGetValue(n,out int previous) && previous==k)
                stacks[n]=(k,round);
            pending[n]=k;
        }
        foreach(var n in pending.Keys.Except(seen.Keys).ToArray()) pending.Remove(n);
    }

    // Ordinary unpriced OCR cards also have Price=0. Level six therefore needs
    // actual zero-price evidence or an observed three-copy merge.
    public bool Reward(int level,IReadOnlyList<ShopItem> shop,bool promoted,bool freePrices)
    {
        if (shop.Count!=3 || shop.Any(o=>!tiers.ContainsKey(o.Name) || o.Price>0)) return false;
        int tier=tiers[shop[0].Name];
        if (shop.Any(o=>tiers[o.Name]!=tier)) return false;
        return level switch
        {
            >=1 and <6 => tier==level+1,
            6 => tier==6 && (promoted || freePrices),
            _ => promoted || freePrices
        };
    }

    public static bool RecordCopy(DeployPoolState pool,string n,int before)
    {
        // A copy that was already visible before shop confirmation must not be credited twice.
        if (before==0) return false;
        int count=before+1;
        int normals=count-(pool.IsElite(n)?1:0);
        if (normals>=3)
        {
            pool.SetCount(n,count-2);
            pool.SetElite(n,true);
            pool.FieldCopies.Remove(n);
            return true;
        }
        pool.SetCount(n,count);
        return false;
    }

    private sealed record Sample(int Round,string Map,int Wallet,string[] Names,long At);
    private readonly Queue<Sample> recent=[];
    private string? missing;
    private long lastFrame;
    // Count an inferred sale only after the same single disappearance on two
    // independent complete personal boards and a matching credit in the wallet.
    public string? ObserveSale(int round,string map,int funds,string[] names,long tick,
        DeployPoolState pool,Func<string,int> price)
    {
        if (lastFrame>=tick) return null;
        lastFrame=tick;
        while(recent.TryPeek(out var old) && (old.Round!=round || old.Map!=map || tick-old.At>4000))
            recent.Dequeue();
        var now=names.Order(StringComparer.Ordinal).ToArray();
        string? candidate=null;
        foreach(var sample in recent)
        {
            if (sample.Names.Length!=now.Length+1 || sample.Wallet>=funds) continue;
            var delta=sample.Names.Except(now).Take(2).ToArray();
            if (delta.Length!=1) continue;
            var n=delta[0];
            if (n==null || pool.CountOf(n)!=1 || pool.IsElite(n) || funds-sample.Wallet!=price(n)) continue;
            if (sample.Names.Where(a=>a!=n).SequenceEqual(now)) {candidate=n; break;}
        }
        recent.Enqueue(new(round,map,funds,now,tick));
        if (candidate!=null && missing==candidate)
        {
            recent.Clear(); missing=null;
            return candidate;
        }
        missing=candidate;
        return null;
    }
    public void CancelSale() { recent.Clear(); missing=null; }
    public void Reset() { pending.Clear(); stacks.Clear(); CancelSale(); lastFrame=0; }
}
