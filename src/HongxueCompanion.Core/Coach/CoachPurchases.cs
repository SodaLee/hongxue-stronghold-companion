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
    private (string Name,long Id,DateTimeOffset Offer,DateTimeOffset Seen)? waiting;

    public void ClearWitness() { previous=null;waiting=null; }

    // Recovery when the shop detector missed the empty-card animation. Only accept
    // a stable new named bench piece, a matching debit and the SAME surviving slots.
    public (string Name,DateTimeOffset At)? Witness(LiveRoster roster,IReadOnlyList<ShopItem> cards,int? money)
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
        if(waiting is {} proof)
        {
            if(time-proof.Seen<=TimeSpan.FromSeconds(2) && before.Wallet==wallet &&
                roster.Units.Any(u=>u.Id==proof.Id && u.Name==proof.Name && u.Mark.Slot.Bench && !u.Manual) &&
                cards.Count==before.Offers.Length && cards.All(c=>before.Offers.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c))))
            {
                if(time-proof.Seen<TimeSpan.FromMilliseconds(120)) return null;
                waiting=null;
                int prior=Credited(proof.Name);
                witnessed[proof.Name]=witnessed.GetValueOrDefault(proof.Name)+1;
                if(Credited(proof.Name)>prior) return (proof.Name,proof.Offer);
                return null;
            }
            waiting=null;
        }
        if(before.Offers.Length!=cards.Count+1 || wallet>=before.Wallet ||
            cards.Any(c=>!before.Offers.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c))) ||
            previous.Cells.Count!=before.Cells.Count+1 ||
            before.Cells.Any(p=>!previous.Cells.TryGetValue(p.Key,out var position) || p.Value!=position)) return null;
        if(before.Offers.Where(o=>!cards.Any(c=>ShopPurchaseDetector.SameNamedSlot(o,c))).ToArray() is not [var lost] ||
            lost.Price>0 && before.Wallet-wallet!=lost.Price) return null;
        var added=roster.Units.Single(u=>!before.Cells.ContainsKey(u.Id));
        if(added.Mark.Slot.Bench && !added.Manual && added.Name==lost.Name)
            waiting=(lost.Name,added.Id,before.At,time);
        return null;
    }
}
