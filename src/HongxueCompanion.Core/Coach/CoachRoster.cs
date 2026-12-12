// QuinCoach 0.6 · per-piece continuity across brief OCR gaps. Projected labels
// never feed back as raw sale evidence, and never create an occupied cell.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed class CoachRoster
{
    private LiveRoster? last;
    private readonly Dictionary<long,(LiveUnit Unit,DateTimeOffset Time)> known=[];
    private readonly Dictionary<long,(FieldSlot Slot,string Name)> matched=[];
    private readonly List<(string Name,int Tier,DateTimeOffset At)> incoming=[];
    private (Guid Game,int Round,string Map,long Capture,int Revision)? context;
    public void Reset() { last=null;known.Clear();matched.Clear();incoming.Clear();context=null; }
    public void Purchased(string name,int tier,DateTimeOffset time)=>incoming.Add((name,tier,time));
    public LiveRoster? Display(LiveRoster board,DeployPoolState pool)
    {
        var frame=board.Observations.LastOrDefault();
        if (frame is not {PersonalBoard:true} || frame.Round!=board.Round || frame.Map!=board.Map) return null;
        var key=(frame.Game,frame.Round,frame.Map,frame.CaptureRevision,frame.BoardRevision);
        if (context!=null && context!=key) Reset();
        context=key;
        var time=frame.Frame.Time;
        if(last?.Observations.LastOrDefault()?.Frame.Time>time) return last;
        var units=board.Units.ToArray();
        var ids=units.Select(u=>u.Id).ToHashSet();
        foreach(var id in known.Keys.Where(i=>!ids.Contains(i) || time-known[i].Time>TimeSpan.FromMilliseconds(1800)).ToArray())
            known.Remove(id);
        foreach(var id in matched.Keys.Where(i=>!ids.Contains(i)).ToArray()) matched.Remove(id);
        incoming.RemoveAll(o=>time-o.At>TimeSpan.FromSeconds(3) || !pool.IsOwned(o.Name));
        // One known purchase and one extra occupied slot with matching operator tier.
        // Never resolve a swap, merge, ambiguous batch or contradicted identity by price alone.
        if(last!=null && frame.UncertainSlots.Length==0 && last.Units.Count+1==units.Length &&
            last.Units.All(old=>units.Any(u=>u.Id==old.Id && u.Mark.Slot==old.Mark.Slot)) &&
            units.Where(u=>last.Units.All(old=>old.Id!=u.Id)).ToArray() is [var added])
        {
            var fits=incoming.Where(o=>o.Tier==added.Mark.Tier && o.At<=time.AddMilliseconds(500)).ToArray();
            if(fits is [var purchase] && (added.Name==null || added.Name==purchase.Name))
            {
                if(added.Name==null && !added.Manual && !added.NeedsReview && added.Mark.Slot.Bench &&
                    added.Suggestion==null && (string.IsNullOrEmpty(added.Mark.SpriteName) || added.Mark.SpriteName==purchase.Name))
                    matched[added.Id]=(added.Mark.Slot,purchase.Name);
                incoming.Remove(purchase);
            }
        }
        for(int i=0;i<units.Length;i++)
        {
            var u=units[i];
            if(u.Name!=null && !u.NeedsReview || u.Manual)
            {
                known[u.Id]=(u,time); matched.Remove(u.Id);
                continue;
            }
            string? name=null;
            if (known.TryGetValue(u.Id,out var old) && old.Unit.Mark.Slot==u.Mark.Slot &&
                old.Unit.Mark.Tier==u.Mark.Tier && !old.Unit.NeedsReview) name=old.Unit.Name;
            if (matched.TryGetValue(u.Id,out var match))
            {
                if(match.Slot==u.Mark.Slot && u.Name==null && !u.NeedsReview && u.Suggestion==null) name=match.Name;
                else matched.Remove(u.Id);
            }
            if(name==null || units.Count(p=>p.Name==name && !p.NeedsReview)>=pool.CountOf(name)) continue;
            units[i]=u with {Name=name,NeedsReview=false,FromPurchaseList=true};
        }
        return last=board with {Units=units};
    }
}
