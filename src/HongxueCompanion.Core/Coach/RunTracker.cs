// QuinCoach 0.6 · session-local evidence, with the persisted deploy pool as the source of truth.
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
    private readonly Dictionary<string,int> pendingTiers=[], activeTiers=[];
    private readonly HashSet<string> current=[];
    private int lastRound;
    private bool blocked;
    public Dictionary<string,int> Tiers(int round)=>round==lastRound ? new(activeTiers) : [];
    public string Display(int round)
    {
        string Format(string name)
        {
            var tier=round==lastRound ? activeTiers.GetValueOrDefault(name) : 0;
            string label=name+(tier>0?new string('Ⅰ',tier):"");
            if (!stacks.TryGetValue(name,out var entry)) return label+" —";
            return label+" "+entry.Value+(entry.Round!=round?$"（R{entry.Round}）":current.Contains(name)?"":"（上次）");
        }
        return (blocked ? "联防暂停  ":"")+string.Join("  ",activeTiers.Keys.Union(stacks.Keys).Select(Format));
    }
    public void Read(int round,IReadOnlyDictionary<string,int> seen)=>Update(round,new(new(seen),[]));
    public void Update(int round,CovenantScan scan)
    {
        if (round is <1 or >15 || round<lastRound) return;
        current.Clear();
        activeTiers.Clear();
        blocked=scan.Blocked;
        if (lastRound!=round || blocked) {pending.Clear();pendingTiers.Clear();}
        lastRound=round;
        if(blocked) return;
        foreach(var (name,v) in scan.Tiers)
            if(v is >=1 and <=3 && pendingTiers.GetValueOrDefault(name)==v) activeTiers[name]=v;
        pendingTiers.Clear();
        foreach(var (name,v) in scan.Tiers) pendingTiers[name]=v;
        foreach(var (n,k) in scan.Layers)
        {
            if (k is <0 or >9999) continue;
            if (pending.TryGetValue(n,out int previous) && previous==k)
            {
                stacks[n]=(k,round);
                current.Add(n);
            }
            pending[n]=k;
        }
        foreach(var n in pending.Keys.Except(scan.Layers.Keys).ToArray()) pending.Remove(n);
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
        var initial=InventoryEntry.Create(n,before,pool.EliteCount(n));
        var result=initial.Adjust(1);
        pool.SetCount(n,result.Count);
        pool.SetEliteCount(n,result.Stars);
        if(result.Stars<=initial.Stars) return false;
        pool.FieldCopies.Remove(n);
        return true;
    }

    public Dictionary<string,int> Levels()=>stacks.ToDictionary(p=>p.Key,p=>p.Value.Value);

    // Keep the baseline across transient unknown slots and independent wallet/board refreshes.
    // A member in Unlocated is a missing observation, not evidence against a sale.
    private sealed record Sample(int Round,string Map,int? Wallet,Dictionary<string,int> Counts,long At,ShopItem[] Cards);
    private readonly Queue<Sample> recent=[];
    private string? pendingDelta;
    private int confirmations;
    private Sold[] awaitingPurchase=[];
    private Sample? paidFrame;
    private long lastFrame,firstMissing;
    private readonly BoardEvidence evidence=new();
    public IReadOnlyList<string> BoardChanges=>evidence.Changes;
    public IReadOnlySet<string> Missing=>evidence.Missing;
    public string SaleProof { get; private set; }="";
    public void ResetBoard() { evidence.Reset(); CancelSale(); lastFrame=0; }
    public void Forget(string name)=>evidence.Forget(name);
    public sealed record Sold(string Name,int Count);
    public IReadOnlyList<Sold> ObserveBoard(LiveRoster board,int? funds,DeployPoolState pool,Func<string,int> price,IReadOnlyList<ShopItem>? offers=null)
    {
        evidence.Changes.Clear();
        var f=board.Observations.LastOrDefault();
        if (f==null || f.Round!=board.Round || f.Map!=board.Map)
        {
            CancelSale(); return [];
        }
        // A funds-only HUD update may have no fresh mode evidence.
        // Never accept it as a confirmation. Only compare personal frames.
        if (!f.PersonalBoard) return [];
        if (!evidence.Observe(f,board.Units)) return [];
        if (evidence.ContextChanged) { CancelSale(); lastFrame=0; }
        if (board.Units.Any(u=>u.Name==null || u.NeedsReview) || f.UncertainSlots.Length>0)
        {
            // Do not throw away the last clean baseline during animation.
            pendingDelta=null; paidFrame=null;
            return [];
        }
        var sales=ObserveSales(f.Round,f.Map,funds,board.Units.Select(u=>u.Name!).ToArray(),
            f.Frame.Time.ToUnixTimeMilliseconds(),pool,price,evidence.Retained,offers);
        if (sales.Count>0)
        {
            SaleProof=sales.All(s=>evidence.Cleared.Contains(s.Name)) ? "到账与原格图像复核" : "到账与连续棋盘复核";
            foreach(var sold in sales) evidence.Forget(sold.Name);
        }
        return sales;
    }
    public string? ObserveSale(int round,string map,int funds,string[] names,long tick,
        DeployPoolState pool,Func<string,int> price) =>
        ObserveSales(round,map,funds,names,tick,pool,price).FirstOrDefault()?.Name;

    public IReadOnlyList<Sold> ObserveSales(int round,string map,int? funds,string[] names,long tick,
        DeployPoolState pool,Func<string,int> price,IReadOnlySet<string>? retained=null,IReadOnlyList<ShopItem>? offers=null)
    {
        if (tick<=lastFrame) return [];
        lastFrame=tick;
        if (recent.TryPeek(out var first) && (first.Round!=round || first.Map!=map)) CancelSale();
        while(recent.TryPeek(out var old) && tick-old.At>9000) recent.Dequeue();
        var now=names.GroupBy(n=>n).ToDictionary(g=>g.Key,g=>g.Count());
        Sold[] candidates=[];
        bool paid=false;

        foreach(var before in recent)
        {
            // Sale and a new purchase can land in the same capture. Require a priced
            // disappearing offer, a new matching unit and the exact net balance.
            int spent=0;
            if(now.Any(p=>p.Value>before.Counts.GetValueOrDefault(p.Key)))
            {
                if(offers==null || offers.Count==0 || before.Cards.Length!=offers.Count+1 ||
                   tick-before.At>2200 || offers.Any(c=>!before.Cards.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c)))) continue;
                var lost=before.Cards.Where(c=>!offers.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c))).ToArray();
                if(lost is not [{Price:>0} buy] || now.GetValueOrDefault(buy.Name)!=1 || before.Counts.ContainsKey(buy.Name) ||
                    !pool.IsOwned(buy.Name) || now.Any(p=>p.Key!=buy.Name && p.Value>before.Counts.GetValueOrDefault(p.Key))) continue;
                spent=buy.Price;
            }
            var removed=before.Counts.Where(p=>p.Value>now.GetValueOrDefault(p.Key))
                .Select(p=>new Sold(p.Key,p.Value-now.GetValueOrDefault(p.Key))).OrderBy(p=>p.Name,StringComparer.Ordinal).ToArray();
            if (removed.Length==0 || removed.Any(p=>pool.CountOf(p.Name)!=before.Counts[p.Name] ||
                pool.IsElite(p.Name) && before.Counts[p.Name]>1)) continue;
            // A pair becoming one can also be a merge. Require matching payment.
            int expected=removed.Sum(p=>price(p.Name)*p.Count);
            if (funds-before.Wallet!=expected-spent) continue;
            if (!paid || removed.Sum(p=>p.Count)>candidates.Sum(p=>p.Count))
            {
                candidates=removed;
                paid=true;
            }
        }
        var current=new Sample(round,map,funds,now,tick,offers?.ToArray()??[]);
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
        if(candidates.Any(c=>retained?.Contains(c.Name)==true))
        {
            pendingDelta=null; paidFrame=null; awaitingPurchase=[]; return [];
        }
        paidFrame=paid ? current : null;
        awaitingPurchase=paid ? candidates : [];
        if (candidates.Length==0) {pendingDelta=null; return [];}
        string delta=string.Join("|",candidates.Select(p=>p.Name+"#"+p.Count));
        if (pendingDelta!=delta) {pendingDelta=delta; confirmations=0;firstMissing=tick;}
        confirmations++;
        if (confirmations<2 || tick-firstMissing<120) return [];
        CancelSale();
        recent.Enqueue(current);
        return candidates;
    }
    public void CancelSale() { recent.Clear(); pendingDelta=null; paidFrame=null; awaitingPurchase=[]; }
    public void Reset() { pending.Clear(); stacks.Clear(); pendingTiers.Clear(); activeTiers.Clear(); current.Clear(); blocked=false; lastRound=0; ResetBoard(); }
}
