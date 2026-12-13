using System.Text.Json;
using HongxueCompanion.Core.Models;

namespace HongxueCompanion.Core.Coach;

// Optional local companion data. This is a temporary view, never another additive
// stream of purchases. In particular a drop in the number of copies can be a merge.
public record FeedUnit(string Name,bool? Elite=null,bool? On=null,int Letter=0);
public record FeedOffer(int Slot,string Name,int Price,bool Frozen=false);
public record FeedBond(string Name,int Total,bool Active);
public record FeedFrame(string Source,string Match,int Seat,int Round,long At,
    FeedUnit[]? Units=null,FeedOffer[]? Shop=null,int? Seq=null,int? Level=null,
    FeedBond[]? Bonds=null,string? Band=null,bool Partial=false,int? Gained=null);

public sealed class CoachFeed
{
    private readonly HashSet<string> retired=[];
    private FeedFrame? last;
    private int? high;
    public int? Refreshes {get;private set;}
    public int? Hires {get;private set;}
    public bool Gap {get;private set;}
    public string Change {get;private set;}="";
    public void Clear() {retired.Clear();last=null;ResetCounts();}
    private void ResetCounts() {high=Refreshes=Hires=null;Gap=false;Change="";}
    public static FeedFrame? Parse(string file)
    {
        try
        {
            using var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(s.Length is <=0 or >65536) return null;
            var bytes=new byte[(int)s.Length];
            s.ReadExactly(bytes);
            return JsonSerializer.Deserialize<FeedFrame>(bytes);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    public static bool Fresh(FeedFrame f,long now) => f.At>=now-2200 && f.At<=now+250;
    public bool Accept(FeedFrame f,string source,int seat,int? round,long now,HashSet<string> names,HashSet<string> gear)
    {
        if(f.Source!=source || f.Seat!=seat || f.Round is <1 or >15 || round>0 && f.Round!=round ||
            !Fresh(f,now) || string.IsNullOrEmpty(f.Match) || retired.Contains(f.Match) || f.At<=last?.At ||
            f.Level is <1 or >6 || f.Seq is <0 or >1000000 || f.Gained is <0 or >10000) return false;
        if(f.Units is {} a && (a.Length>32 || a.Any(z=>z==null || !names.Contains(z.Name) || z.Letter is <0 or >12)
            || a.GroupBy(z=>z.Name).Any(g=>g.Count()>9) || a.Count(z=>z.On==true)>12)) return false;
        if(f.Shop is {} b && (b.Length>9 || b.Any(z=>z==null || z.Slot is <0 or >32 ||
            z.Price is <0 or >99 || !names.Contains(z.Name) && !gear.Contains(z.Name)) ||
            b.DistinctBy(z=>z.Slot).Count()!=b.Length)) return false;
        if(f.Bonds is {} l && (l.Length>48 || l.Any(z=>z==null || string.IsNullOrWhiteSpace(z.Name) ||
            z.Name.Length>20 || z.Total is <0 or >9999) || l.DistinctBy(z=>z.Name).Count()!=l.Length)) return false;
        if(last!=null && last.Match!=f.Match) {retired.Add(last.Match);last=null;}
        if(last!=null && f.Round<last.Round) return false;
        if(last?.Round!=f.Round) {ResetCounts();last=null;}
        if(f.Seq<high) return false;
        Gap|=f.Partial;
        if(f.Seq is int seq)
        {
            if(high!=null)
            {
                int step=seq-high.Value;
                if(step>1) Gap=true;
                Refreshes=(Refreshes??0)+step;
            }
            else Refreshes=0;
            high=seq;
        }
        if(f.Gained is int gained)
        {
            if(gained<Hires) Gap=true;
            Hires=Math.Max(Hires??0,gained);
        }
        if(last?.Units is {} before && f.Units is {} after)
        {
            var changes=new List<string>();
            foreach(var n in before.Concat(after).Select(z=>z.Name).Distinct())
            {
                int delta=after.Count(z=>z.Name==n)-before.Count(z=>z.Name==n);
                if(after.Count(z=>z.Name==n && z.Elite==true)>before.Count(z=>z.Name==n && z.Elite==true))
                    changes.Add(n+" 精锐增加");
                else if(delta>0) changes.Add(n+" +"+delta);
                else if(delta<0) changes.Add(n+" "+delta+"（持有减少）");
            }
            if(changes.Count!=0) Change=string.Join("、",changes);
        }
        last=f;
        return true;
    }

    public static DeployPoolState Pool(FeedUnit[] units,DeployPoolState fallback)
    {
        var result=new DeployPoolState();
        foreach(var group in units.GroupBy(z=>z.Name))
        {
            int count=group.Count();
            int stars=group.Count(z=>z.Elite==true);
            if(group.Any(z=>z.Elite==null)) stars=Math.Clamp(fallback.EliteCount(group.Key),stars,stars+group.Count(z=>z.Elite==null));
            result.SetCount(group.Key,count);
            result.SetEliteCount(group.Key,stars);
        }
        return result;
    }
}
