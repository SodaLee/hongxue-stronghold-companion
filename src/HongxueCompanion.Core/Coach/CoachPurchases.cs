// QuinCoach 0.6 · independent detectors report overlapping transactions.
// Shop events are deltas, the board reader publishes cumulative purchases within one round.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;
namespace HongxueCompanion.Core.Coach;

public sealed class CoachPurchases
{
    private int? current;
    private readonly Dictionary<string,int> shop=[], board=[], witnessed=[];
    public int Total=>shop.Keys.Union(board.Keys).Union(witnessed.Keys).Sum(Credited);
    private int Credited(string key)=>Math.Max(witnessed.GetValueOrDefault(key),Math.Max(shop.GetValueOrDefault(key),board.GetValueOrDefault(key)));
    public void Reset() {current=null;shop.Clear();board.Clear();witnessed.Clear();ClearWitness();}
    public string[] Credit(int? round,IEnumerable<string> names,bool cumulative)
    {
        if (round<current) return [];
        if (round!=null && current!=round)
        {
            if (current!=null) Reset();
            current=round;
        }
        var fresh=new List<string>();
        foreach(var g in names.GroupBy(n=>n))
        {
            int before=Credited(g.Key);
            if (cumulative) board[g.Key]=Math.Max(board.GetValueOrDefault(g.Key),g.Count());
            else shop[g.Key]=shop.GetValueOrDefault(g.Key)+g.Count();
            for(int i=before;i<Credited(g.Key);i++) fresh.Add(g.Key);
        }
        return fresh.ToArray();
    }

    private sealed record View(Guid Game,int Round,string Map,long Capture,int Revision,DateTimeOffset At,
        ShopItem[] Offers,int Wallet,Dictionary<long,FieldSlot> Cells);
    private View? previous;
    private (Dictionary<long,string> Added,DateTimeOffset Offer,DateTimeOffset Seen)? waiting;

    public void ClearWitness() { previous=null;waiting=null; }

    // Compatibility helper for a single receipt.
    public (string Name,DateTimeOffset At)? Witness(LiveRoster roster,IReadOnlyList<ShopItem> cards,int? money) =>
        WitnessBatch(roster,cards,money) is {Names.Length:1} one ? (one.Names[0],one.At):null;

    // Recovery when the shop detector missed the empty-card animation. Only accept
    // a stable new named bench piece, a matching debit and the SAME surviving slots.
    public (string[] Names,DateTimeOffset At)? WitnessBatch(LiveRoster roster,IReadOnlyList<ShopItem> cards,int? money)
    {
        if(roster.Observations.LastOrDefault() is not {PersonalBoard:true} f ||
           f.Round!=roster.Round || f.Map!=roster.Map || f.UncertainSlots.Length!=0 ||
           money is not int wallet || cards.Count==0 || roster.Units.Any(u=>u.NeedsReview || u.Name==null))
        {ClearWitness();return null;}
        if(current>f.Round) return null;
        Credit(f.Round,[],true);
        var time=f.Frame.Time;
        if(previous!=null && time<=previous.At) return null;
        var before=previous;
        previous=new(f.Game,f.Round,f.Map,f.CaptureRevision,f.BoardRevision,time,cards.ToArray(),wallet,
            roster.Units.ToDictionary(u=>u.Id,u=>u.Mark.Slot));
        if(before==null || f.Game!=before.Game || f.Round!=before.Round || f.Map!=before.Map ||
            before.Capture!=f.CaptureRevision || before.Revision!=f.BoardRevision ||
            time-before.At>TimeSpan.FromSeconds(3))
        {waiting=null;return null;}
        var carry=waiting;
        if(waiting is {} proof)
        {
            if(time-proof.Seen<=TimeSpan.FromSeconds(2) && before.Wallet==wallet &&
                proof.Added.All(pair=>roster.Units.Any(u=>u.Id==pair.Key && u.Name==pair.Value && !u.Manual)) &&
                cards.Count==before.Offers.Length && cards.All(c=>before.Offers.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c))))
            {
                if(time-proof.Seen<TimeSpan.FromMilliseconds(120)) return null;
                waiting=null;
                List<string> receipts=[];
                foreach(var name in proof.Added.Values)
                {
                    int prior=Credited(name);
                    witnessed[name]=witnessed.GetValueOrDefault(name)+1;
                    if(Credited(name)>prior) receipts.Add(name);
                }
                return receipts.Count>0 ? (receipts.ToArray(),proof.Offer):null;
            }
            waiting=null;
        }
        int count=before.Offers.Length-cards.Count;
        if(count is <1 or >5 || wallet>=before.Wallet ||
            cards.Any(c=>!before.Offers.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c))) ||
            previous.Cells.Count!=before.Cells.Count+count ||
            before.Cells.Any(p=>!previous.Cells.TryGetValue(p.Key,out var position) || p.Value!=position)) return null;
        var lost=before.Offers.Where(o=>!cards.Any(c=>ShopPurchaseDetector.SameNamedSlot(o,c))).ToArray();
        var added=roster.Units.Where(u=>!before.Cells.ContainsKey(u.Id)).ToArray();
        if(lost.Length!=count || added.Any(u=>!u.Mark.Slot.Bench || u.Manual) ||
            before.Wallet-wallet<lost.Sum(o=>Math.Max(1,o.Price)) ||
            lost.All(o=>o.Price>0) && before.Wallet-wallet!=lost.Sum(o=>o.Price) ||
            !lost.Select(o=>o.Name).Order().SequenceEqual(added.Select(u=>u.Name!).Order())) return null;
        var batch=added.ToDictionary(u=>u.Id,u=>u.Name!);
        var first=before.At;
        // A second purchase can arrive during confirmation of the first.
        // Extend the receipt only if the earlier units still occupy their slots.
        if(carry is {} priorBatch && time-priorBatch.Offer<=TimeSpan.FromSeconds(3)
            && priorBatch.Added.All(p=>roster.Units.Any(u=>u.Id==p.Key && u.Name==p.Value && !u.Manual)))
        {
            foreach(var p in priorBatch.Added) batch.TryAdd(p.Key,p.Value);
            first=priorBatch.Offer;
        }
        waiting=(batch,first,time);
        return null;
    }
}
