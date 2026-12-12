// QuinCoach 0.5. Keep the last verified identity through brief OCR gaps.
// Never invent an occupied slot or use a corrected display frame to confirm a transaction.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed class CoachRoster
{
    private LiveRoster? last;
    public void Reset()=>last=null;
    public LiveRoster? Display(LiveRoster board,DeployPoolState pool)
    {
        var frame=board.Observations.LastOrDefault();
        if (frame is not {PersonalBoard:true} || frame.Round!=board.Round || frame.Map!=board.Map) return null;
        var old=last;
        var prior=old?.Observations.LastOrDefault();
        if (prior!=null && prior.Game==frame.Game && prior.Round==frame.Round && prior.Map==frame.Map &&
            prior.Frame.Time>frame.Frame.Time) return old;
        if (board.Units.All(u=>u.Name!=null && !u.NeedsReview))
        {
            last=board;
            return board;
        }
        if (prior==null || prior.Game!=frame.Game || prior.Round!=frame.Round || prior.Map!=frame.Map ||
            (frame.Frame.Time-prior.Frame.Time).TotalMilliseconds>1800) return board;
        var units=board.Units.ToArray();
        for (int i=0;i<units.Length;i++)
        {
            var u=units[i];
            if (u.Name!=null && !u.NeedsReview || u.Manual) continue;
            var known=old!.Units.FirstOrDefault(p=>p.Id==u.Id && p.Mark.Slot==u.Mark.Slot && p.Name!=null && !p.NeedsReview);
            if (known?.Name is not string name || units.Count(p=>p.Name==name && !p.NeedsReview)>=pool.CountOf(name)) continue;
            units[i]=u with {Name=name,NeedsReview=false};
        }
        return board with {Units=units};
    }
}
