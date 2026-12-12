// QuinCoach 0.6. Keep identity, location and local image evidence separate.
using HongxueCompanion.Core.Services;
namespace HongxueCompanion.Core.Coach;

public enum SlotEvidence { Unknown, Present, Cleared }

// Compare the strongest non-overlapping changes at a unit's feet, body and badge.
// An unchanged occupant vetoes a sale. A cleared tile alone cannot prove a sale.
public sealed class SlotSignature
{
    private sealed record Patch(int X,int Y,int Size,int[] Empty,int[] Occupied,long Contrast);
    private readonly List<Patch> patches=[];
    private readonly int width,height;

    public SlotSignature(BmpPixels empty,BmpPixels occupied,int x,int y,double tile)
    {
        width=empty.Width; height=empty.Height;
        if(width!=occupied.Width || height!=occupied.Height || tile<12) return;
        int size=Math.Clamp((int)Math.Round(tile*.22),6,42);
        List<Patch> options=[];
        for(int j=-7;j<=0;j++)
        for(int i=-4;i<=1;i++)
        {
            int left=x+i*size,top=y+j*size;
            if(left<0 || top<0 || left+size>width || top+size>height) continue;
            var a=Read(empty,left,top,size);
            var b=Read(occupied,left,top,size);
            long sum=0;
            for(int k=0;k<a.Length;k++) sum+=Distance(a[k],b[k]);
            if(sum>=size*size*3*18) options.Add(new(left,top,size,a,b,sum));
        }
        patches=options.OrderByDescending(o=>o.Contrast).Take(3).ToList();
    }
    private static int[] Read(BmpPixels p,int x,int y,int size)
    {
        var block=new int[size*size];
        for(int i=0;i<block.Length;i++) block[i]=p.Color(x+i%size,y+i/size);
        return block;
    }
    private static int Distance(int a,int b)=>Math.Abs((a&255)-(b&255))+
        Math.Abs(((a>>8)&255)-((b>>8)&255))+Math.Abs((a>>16)-(b>>16));

    public SlotEvidence Check(BmpPixels frame)
    {
        if(frame.Width!=width || frame.Height!=height) return SlotEvidence.Unknown;
        int absent=0,visible=0;
        foreach(var p in patches)
        {
            var now=Read(frame,p.X,p.Y,p.Size);
            int changed=0,gone=0,kept=0;
            for(int i=0;i<now.Length;i++)
            {
                if(Distance(p.Empty[i],p.Occupied[i])<54) continue;
                changed++;
                int a=Distance(now[i],p.Empty[i]),b=Distance(now[i],p.Occupied[i]);
                if(a*4<b*3) gone++;
                if(b*4<a*3) kept++;
            }
            if(changed<now.Length/4) continue;
            if(gone>=.65*changed && kept<=.25*changed) absent++;
            if(kept>=.65*changed && gone<=.25*changed) visible++;
        }
        return visible>=2 ? SlotEvidence.Present : absent>=2 ? SlotEvidence.Cleared : SlotEvidence.Unknown;
    }
}

internal sealed class BoardEvidence
{
    private sealed record Anchor(LiveUnit Unit,SlotSignature? Signature,long LastSeen);
    private readonly Dictionary<FieldSlot,Anchor> anchors=[];
    private readonly HashSet<FieldSlot> occupied=[];
    private BmpPixels? previous;
    private (Guid Game,int Round,string Map,long Capture,int Revision)? context;
    public readonly HashSet<string> Retained=[],Cleared=[],Missing=[];
    public readonly List<string> Changes=[];
    public bool ContextChanged {get;private set;}
    private long last;
    public void Reset()
    {
        anchors.Clear(); occupied.Clear(); previous=null; last=0; context=null;
        Retained.Clear();Cleared.Clear();Missing.Clear();Changes.Clear();
    }
    public bool Observe(FieldObservation f,IReadOnlyList<LiveUnit> units)
    {
        var key=(f.Game,f.Round,f.Map,f.CaptureRevision,f.BoardRevision);
        ContextChanged=context!=key;
        if (ContextChanged) Reset();
        context=key;
        long tick=f.Frame.Time.ToUnixTimeMilliseconds();
        if (tick<=last) return false;
        var image=f.CoachPixels??BmpPixels.TryRead(f.Frame.Image);
        if (last!=0 && (tick-last>9000 || previous!=null && image!=null &&
            (previous.Width!=image.Width || previous.Height!=image.Height)))
        {
            Reset(); context=key; ContextChanged=true;
        }
        last=tick;
        Retained.Clear();Cleared.Clear();Changes.Clear();
        var arrived=units.Where(u=>u.Name!=null && !u.NeedsReview).ToArray();
        var next=new Dictionary<FieldSlot,Anchor>();
        foreach(var u in arrived)
        {
            var slot=u.Mark.Slot;
            anchors.TryGetValue(slot,out var prior);
            var same=prior!=null && prior.Unit.Name==u.Name && prior.Unit.Id==u.Id &&
                prior.Unit.Mark.Foot==u.Mark.Foot && prior.Unit.Mark.Camera==u.Mark.Camera;
            SlotSignature? signature=same ? prior!.Signature : null;
            if(!same)
            {
                var from=anchors.Values.FirstOrDefault(a=>a.Unit.Name==u.Name &&
                    (a.Unit.Id==u.Id || u.MemberId!=null && a.Unit.MemberId==u.MemberId));
                if (from!=null && from.Unit.Mark.Slot!=slot)
                    Changes.Add($"移动 {u.Name}  {from.Unit.Mark.Slot} → {slot}");
                if(previous!=null && image!=null && !occupied.Contains(slot) && prior==null)
                    signature=new(previous,image,u.Mark.Foot.X,u.Mark.Foot.Y,u.Mark.Tile);
            }
            next[slot]=new(u,signature,tick);
        }
        var missing=new HashSet<string>();
        foreach(var (slot,old) in anchors)
        {
            if(tick-old.LastSeen>9000) continue;
            string name=old.Unit.Name!;
            if(arrived.Any(u=>u.Name==name && (u.Id==old.Unit.Id ||
                u.MemberId!=null && u.MemberId==old.Unit.MemberId))) continue;
            if (arrived.Count(u=>u.Name==name)>=anchors.Values.Count(a=>a.Unit.Name==name)) continue;
            missing.Add(name);
            if(!next.TryAdd(slot,old) || image==null || f.UncertainSlots.Contains(slot)) continue;
            switch(old.Signature?.Check(image))
            {
                case SlotEvidence.Present: Retained.Add(name);break;
                case SlotEvidence.Cleared: Cleared.Add(name);break;
            }
        }
        foreach(var name in missing.Except(Missing)) Changes.Add("待核对 "+name+" · 原位置未识别");
        foreach(var name in Missing.Except(missing).Where(n=>arrived.Any(u=>u.Name==n))) Changes.Add("重新定位 "+name);
        Missing.Clear();Missing.UnionWith(missing);
        anchors.Clear();foreach(var pair in next) anchors.Add(pair.Key,pair.Value);
        occupied.Clear();occupied.UnionWith(units.Select(u=>u.Mark.Slot));occupied.UnionWith(f.UncertainSlots);
        previous=image;
        return true;
    }
    public void Forget(string name)
    {
        Missing.Remove(name);
        foreach(var slot in anchors.Where(a=>a.Value.Unit.Name==name && a.Value.LastSeen!=last).Select(a=>a.Key).ToArray())
            anchors.Remove(slot);
    }
}
