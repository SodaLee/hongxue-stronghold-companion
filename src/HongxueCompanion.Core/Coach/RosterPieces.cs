using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public static class RosterSearch
{
    private static readonly Dictionary<string,string> Aliases=new(StringComparer.OrdinalIgnoreCase)
    {
        ["异拉"]="荒芜拉普兰德", ["杰哥"]="安洁莉娜", ["缪缪"]="缪尔赛思", ["贝贝"]="贝洛内",
        ["异银"]="凛御银灰",["四爷"]="伺夜",["华法林"]="华法琳",
        ["镜酱"]="镜匠",["小羊"]="艾雅法拉",["白面"]="白面鸮",["水陈"]="假日威龙陈"
    };
    public static string[] Find(IEnumerable<string> names,string input,IEnumerable<string> recent)
    {
        string q=input.Trim().Replace(" ","");
        if(q.Length==0) return [];
        var priority=recent.Distinct().ToList();
        int Score(string name)
        {
            if(name.Equals(q,StringComparison.OrdinalIgnoreCase) || Aliases.GetValueOrDefault(q)==name) return 0;
            if(SearchMatch.InitialsOf(name).Equals(q,StringComparison.OrdinalIgnoreCase)) return 1;
            if(name.StartsWith(q,StringComparison.OrdinalIgnoreCase)) return 2;
            if(name.Contains(q,StringComparison.OrdinalIgnoreCase)) return 3;
            if(SearchMatch.Matches(q,name) || Aliases.Any(p=>p.Value==name && p.Key.StartsWith(q,StringComparison.OrdinalIgnoreCase))) return 4;
            return 5;
        }
        return names.Select(n=>(Name:n,Rank:Score(n),Recent:priority.IndexOf(n))).Where(t=>t.Rank<5)
            .OrderBy(t=>t.Rank).ThenBy(t=>t.Recent<0?int.MaxValue:t.Recent)
            .ThenBy(t=>t.Name.Length).ThenBy(t=>t.Name,StringComparer.Ordinal).Take(8).Select(t=>t.Name).ToArray();
    }
}

// Persistent identity for each copy in a match. A board track is evidence for location,
// not for grade. Keep mixed-grade assignments uncertain until explicitly confirmed.
public sealed class RosterPieces
{
    public sealed class Piece(long id,string name,bool star)
    {
        public long Id {get;}=id;
        public string Name {get;}=name;
        public bool Elite {get;internal set;}=star;
        public long? Track {get;internal set;}
        public FieldSlot? Slot {get;internal set;}
        public bool? Manual {get;set;}
        public bool GradeBound {get;set;}
        public bool? Active=>Manual??(Slot is {} pos ? !pos.Bench : null);
    }
    private long next;
    private readonly List<Piece> pieces=[];
    public IReadOnlyList<Piece> Items=>pieces;
    public void Reset()=>pieces.Clear();
    public void ResetLocations()
    {
        foreach(var p in pieces) {p.Track=null;p.Slot=null;p.Manual=null;p.GradeBound=false;}
    }
    public void Remove(Piece p)=>pieces.Remove(p);
    public void Flip(Piece p) {p.Elite=!p.Elite;p.GradeBound=true;}
    public void Update(DeployPoolState pool,LiveRoster? board)
    {
        pieces.RemoveAll(p=>!pool.IsOwned(p.Name));
        var units=board?.Units.Where(u=>u.Name!=null && !u.NeedsReview).ToArray()??[];
        foreach(var name in pool.Owned.Distinct())
        {
            var known=units.Where(u=>u.Name==name).ToList();
            foreach(bool star in new[]{true,false})
            {
                int count=star?pool.EliteCount(name):pool.Ordinary(name);
                var group=pieces.Where(p=>p.Name==name && p.Elite==star).OrderByDescending(p=>p.Manual.HasValue)
                    .ThenByDescending(p=>known.Any(u=>u.Id==p.Track)).ToArray();
                foreach(var removed in group.Skip(count)) pieces.Remove(removed);
                for(int i=group.Length;i<count;i++) pieces.Add(new(++next,name,star));
            }
            var cards=pieces.Where(p=>p.Name==name).ToArray();
            foreach(var p in cards)
            {
                p.Slot=null;
                if(known.Find(u=>u.Id==p.Track) is {} hit) {p.Slot=hit.Mark.Slot;known.Remove(hit);}
            }
            foreach(var p in cards.Where(p=>p.Slot==null))
            {
                if(known.Count==0) break;
                var hit=known[0];known.RemoveAt(0);
                p.Track=hit.Id;p.Slot=hit.Mark.Slot;p.GradeBound=false;
            }
        }
    }
}
