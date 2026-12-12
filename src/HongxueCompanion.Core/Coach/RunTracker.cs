// QuinCoach 0.4 · session-local evidence, with the persisted deploy pool as the source of truth.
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

    public Dictionary<string,int> Levels()=>stacks.ToDictionary(p=>p.Key,p=>p.Value.Value);

    // Keep the baseline across transient unknown slots and independent wallet/board refreshes.
    // A member in Unlocated is a missing observation, not evidence against a sale.
    private sealed record Sample(int Round,string Map,int? Wallet,Dictionary<string,int> Counts,long At);
    private readonly Queue<Sample> recent=[];
    private string? pendingDelta;
    private int confirmations;
    private Sold[] awaitingPurchase=[];
    private Sample? paidFrame;
    private long lastFrame,firstMissing;
    public sealed record Sold(string Name,int Count);
    public IReadOnlyList<Sold> ObserveBoard(LiveRoster board,int? funds,DeployPoolState pool,Func<string,int> price)
    {
        var f=board.Observations.LastOrDefault();
        if (f==null || f.Round!=board.Round || f.Map!=board.Map)
        {
            CancelSale(); return [];
        }
        // A funds-only HUD update may have no fresh mode evidence.
        // Never accept it as a confirmation. Only compare personal frames.
        if (!f.PersonalBoard) return [];
        if (board.Units.Any(u=>u.Name==null || u.NeedsReview) || f.UncertainSlots.Length>0)
        {
            // Do not throw away the last clean baseline during animation.
            pendingDelta=null; paidFrame=null;
            return [];
        }
        return ObserveSales(f.Round,f.Map,funds,board.Units.Select(u=>u.Name!).ToArray(),
            f.Frame.Time.ToUnixTimeMilliseconds(),pool,price,board.Unlocated.Select(m=>m.Name).ToHashSet());
    }
    public string? ObserveSale(int round,string map,int funds,string[] names,long tick,
        DeployPoolState pool,Func<string,int> price) =>
        ObserveSales(round,map,funds,names,tick,pool,price).FirstOrDefault()?.Name;

    public IReadOnlyList<Sold> ObserveSales(int round,string map,int? funds,string[] names,long tick,
        DeployPoolState pool,Func<string,int> price,IReadOnlySet<string>? absent=null)
    {
        if (tick<=lastFrame) return [];
        lastFrame=tick;
        if (recent.TryPeek(out var first) && (first.Round!=round || first.Map!=map)) CancelSale();
        while(recent.TryPeek(out var old) && tick-old.At>9000) recent.Dequeue();
        var now=names.GroupBy(n=>n).ToDictionary(g=>g.Key,g=>g.Count());
        Sold[] candidates=[];
        bool paid=false;
        var contradicted=new HashSet<string>();
        foreach(var before in recent)
        {
            if (now.Any(p=>p.Value>before.Counts.GetValueOrDefault(p.Key))) continue;
            var removed=before.Counts.Where(p=>p.Value>now.GetValueOrDefault(p.Key))
                .Select(p=>new Sold(p.Key,p.Value-now.GetValueOrDefault(p.Key))).OrderBy(p=>p.Name,StringComparer.Ordinal).ToArray();
            if (removed.Length==0 || removed.Any(p=>pool.CountOf(p.Name)!=before.Counts[p.Name] ||
                pool.IsElite(p.Name) && before.Counts[p.Name]>1)) continue;
            // A pair becoming one can also be a merge. Require matching payment.
            int expected=removed.Sum(p=>price(p.Name)*p.Count);
            bool credit=funds-before.Wallet==expected;
            bool noWallet=(funds==null || before.Wallet==null) && removed.Length==1 && removed[0].Count==1 &&
                before.Counts[removed[0].Name]==1 && !pool.IsElite(removed[0].Name) &&
                absent?.Contains(removed[0].Name)==true && now.Count>0;
            if (!credit && !noWallet)
            {
                if (funds!=null && before.Wallet!=null && removed.Length==1)
                    contradicted.Add(removed[0].Name);
                continue;
            }
            if (!paid || credit && removed.Sum(p=>p.Count)>candidates.Sum(p=>p.Count))
            {
                candidates=removed;
                paid=credit;
            }
        }
        var current=new Sample(round,map,funds,now,tick);
        recent.Enqueue(current);
        // A shopper can spend the credited coins before a second screenshot.
        // Require the exact earlier credit and all remaining units plus a new, different card.
        if (!paid && paidFrame is {} last && tick-last.At<=2500 &&
            last.Counts.All(p=>now.GetValueOrDefault(p.Key)>=p.Value) &&
            now.Any(p=>last.Counts.GetValueOrDefault(p.Key)<p.Value) &&
            awaitingPurchase.All(s=>now.GetValueOrDefault(s.Name)==last.Counts.GetValueOrDefault(s.Name) &&
                pool.CountOf(s.Name)==s.Count+now.GetValueOrDefault(s.Name)))
        {
            candidates=awaitingPurchase;
            paid=true;
        }
        paidFrame=paid ? current : null;
        awaitingPurchase=paid ? candidates : [];
        if (candidates.Length==0 || !paid && contradicted.Contains(candidates[0].Name)) {pendingDelta=null; return [];}
        string delta=string.Join("|",candidates.Select(p=>p.Name+"#"+p.Count))+(paid?"$":"?");
        if (pendingDelta!=delta) {pendingDelta=delta; confirmations=0;firstMissing=tick;}
        confirmations++;
        if (confirmations<(paid?2:5) || tick-firstMissing<(paid?120:2200)) return [];
        CancelSale();
        recent.Enqueue(new(round,map,funds,now,tick));
        return candidates;
    }
    public void CancelSale() { recent.Clear(); pendingDelta=null; paidFrame=null; awaitingPurchase=[]; }
    public void Reset() { pending.Clear(); stacks.Clear(); CancelSale(); lastFrame=0; }
}
