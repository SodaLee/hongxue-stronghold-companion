using HongxueCompanion.Core.Services;
using HongxueCompanion.Core.Models;

namespace HongxueCompanion.Core.Coach;

public record ShopPulse(int Round,int Level,long Tick,ShopItem[] Cards,int? Free,bool Open,
    string Reader="",int Known=0,long Delay=0,double Pitch=0);

public sealed class RefreshMonitor
{
    private ShopPulse? stable,pending;
    private int round;
    private long last=-1,connection=-1;
    private int? freeCandidate;
    public int Count {get;private set;}
    public int? Free {get;private set;}
    public void Reset()
    {
        Count=0; round=0; last=-1;
        BreakSequence();
    }
    private void BreakSequence()
    {
        stable=pending=null;
        Free=freeCandidate=null;
    }

    // Compare the surviving named slots, not the length of the OCR result.
    // A deletion, sale, purchase, reorder in OCR or a briefly hidden card is not a refresh.
    private static bool Subset(ShopPulse a,ShopPulse b) =>
        a.Cards.All(c=>b.Cards.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c)));
    private static bool Same(ShopPulse a,ShopPulse b) =>
        a.Cards.Length==b.Cards.Length && Subset(a,b) && Subset(b,a);

    public bool Observe(ShopPulse next,long capture)
    {
        if(next.Round<1 || next.Round<round || next.Tick<=last) return false;
        if(next.Round!=round) { Reset();round=next.Round; }
        if(capture!=connection || next.Tick-last>2400) BreakSequence();
        connection=capture;last=next.Tick;
        if(!next.Open) { BreakSequence(); return false; }
        Free=next.Free==freeCandidate ? next.Free : null;
        freeCandidate=next.Free;
        if(next.Cards.Length==0) {pending=null;return false;}
        if(stable!=null && (stable.Level!=next.Level || Math.Abs(stable.Pitch-next.Pitch)>.01 ||
            next.Tick-stable.Tick>3500)) stable=pending=null;
        if(stable!=null && Subset(next,stable)) {pending=null;stable=next;return false;}
        if(pending==null || pending.Level!=next.Level || Math.Abs(pending.Pitch-next.Pitch)>.01 ||
            !(Same(pending,next) || pending.Cards.Length==next.Cards.Length+1 && Subset(next,pending)))
        {
            pending=next;
            return false;
        }
        if(next.Tick-pending.Tick<55) return false;
        var old=stable;
        stable=next; pending=null;
        if(old==null || next.Cards.Length<3 || Subset(old,next)) return false;
        int changed=next.Cards.Count(c=>!old.Cards.Any(o=>ShopPurchaseDetector.SameNamedSlot(o,c)));
        if(changed<2 && !(old.Free>next.Free)) return false;
        Count++;
        return true;
    }
}

// The cyan lozenge contains green FREE followed by a white x and one or two
// white digits. Never infer "one" just because the lozenge is visible.
public sealed class RefreshBadge(string dataDirectory)
{
    private readonly CovenantDigits digits=new(dataDirectory);
    // Only use clearly legible gold digits. A disabled gray card may be discounted
    // before purchase, so it must not contribute an assumed price to sale evidence.
    public int Price(BmpPixels p,double left,double width)
    {
        double pitch=p.Width*width;
        if(pitch<100 || pitch>p.Height*.26) return 0;
        int cx=(int)Math.Round(left*p.Width+.71*pitch), cy=(int)Math.Round(p.Height-1.18*pitch);
        int r=(int)Math.Round(.095*pitch);
        if(cx-r<0 || cy-r<0 || cx+r>=p.Width || cy+r>=p.Height) return 0;
        bool Ink(int x,int y)
        {
            int rgb=p.Color(x,y);
            return (rgb>>16)>157 && (rgb>>8&255)>119 && (rgb&255)<84;
        }
        var seen=new bool[2*r+1,2*r+1];
        int? result=null;
        for(int x=cx-r;x<=cx+r;x++)
        for(int y=cy-r;y<=cy+r;y++)
        {
            if(seen[x-cx+r,y-cy+r] || !Ink(x,y)) continue;
            List<(int,int)> group=[(x,y)];
            int end=x,top=y,bottom=y;
            seen[x-cx+r,y-cy+r]=true;
            for(int k=0;k<group.Count;k++)
            {
                var (u,v)=group[k];
                end=Math.Max(u,end);top=Math.Min(v,top);bottom=Math.Max(bottom,v);
                for(int i=Math.Max(u-1,cx-r);i<=Math.Min(u+1,cx+r);i++)
                for(int j=Math.Max(v-1,cy-r);j<=Math.Min(v+1,cy+r);j++)
                    if(!seen[i-cx+r,j-cy+r] && Ink(i,j)) {seen[i-cx+r,j-cy+r]=true;group.Add((i,j));}
            }
            int h=bottom-top+1,w=end-x+1;
            if(h<.072*pitch || h>.105*pitch || w<.025*pitch || w>.083*pitch ||
                Math.Abs((x+end)/2-cx)>.045*pitch || Math.Abs((top+bottom)/2-cy)>.045*pitch) continue;
            if(result!=null) return 0;
            var mask=new bool[57,20];
            int span=(int)Math.Round(17d*w/h);
            for(int i=0;i<span;i++)
            for(int j=0;j<17;j++) mask[i,j]=Ink(x+(int)((i+.5)*w/span),top+(int)((j+.5)*h/17));
            result=digits.RecognizeMask(mask);
            if(result==null && span<=9 && Enumerable.Range(0,span).Any(i=>
                Enumerable.Range(0,17).Count(j=>mask[i,j])>=16)) result=1;
        }
        return result is >=1 and <=4 ? result.Value:0;
    }

    public int? Read(BmpPixels p)
    {
        double s=Math.Min(p.Width/1920d,p.Height/1080d);
        if(s<.36) return null;
        return Find(p,p.Width-(int)(325*s),p.Height-(int)(460*s),p.Width-1,p.Height-(int)(290*s),s);
    }

    public int? Find(BmpPixels p,int left,int top,int right,int bottom,double scale)
    {
        if(left<0 || right>=p.Width || top<0 || bottom>=p.Height || scale<.35) return null;
        bool Cyan(int x,int y)
        {
            int c=p.Color(x,y),r=c>>16,g=c>>8&255,b=c&255;
            return g>130 && b>100 && g>r+75 && b>r+60;
        }
        bool White(int x,int y)
        {
            int c=p.Color(x,y);
            return (c>>16)>143 && (c>>8&255)>143 && (c&255)>143;
        }
        List<(int Left,int Right,int Y)> lines=[];
        for(int y=top;y<=bottom;y++)
        {
            int start=-1;
            for(int x=left;x<=right+1;x++)
            {
                if(x<=right && Cyan(x,y)) {if(start<0) start=x;continue;}
                if(start<0) continue;
                int a=start,b=x-1;
                start=-1;
                if(b-a<48*scale || b-a>150*scale) continue;
                foreach(var line in lines)
                {
                    int height=y-line.Y;
                    if(height<21*scale || height>53*scale || Math.Abs(a-line.Left)>10*scale ||
                        Math.Abs(b-line.Right)>10*scale || b-a<1.8*height || b-a>4.6*height) continue;
                    int mid=(a+b)/2;
                    int green=0;
                    for(int u=a;u<mid;u++)
                    for(int v=line.Y+height/4;v<y-height/4;v++) if(Cyan(u,v)) green++;
                    if(green<height*height*.065) continue;
                    // Find the gap after the multiplication sign using projection.
                    List<(int Start,int End)> runs=[];
                    int begin=-1;
                    for(int u=mid;u<=b+1;u++)
                    {
                        bool ink=false;
                        for(int v=line.Y+height/6;v<y-height/6;v++)
                            if(u<=b && White(u,v)) {ink=true;break;}
                        if(ink) { if(begin<0) begin=u; }
                        else if(begin>=0) {if(u-begin>=height*.13) runs.Add((begin,u));begin=-1;}
                    }
                    if(runs.Count is <2 or >3) continue;
                    int value=0;
                    foreach(var (l,r) in runs.Skip(1))
                    {
                        int t=y,d=line.Y;
                        for(int u=l;u<r;u++)
                        for(int v=line.Y+height/6;v<y-height/6;v++)
                            if(White(u,v)) {t=Math.Min(t,v);d=Math.Max(d,v);}
                        int h=d-t+1,w=r-l;
                        if(h<height*.36 || w>h || h>height*.72) return null;
                        var mask=new bool[57,20];
                        int span=(int)Math.Round(17d*w/h);
                        for(int i=0;i<span;i++)
                        for(int j=0;j<17;j++) mask[i,j]=White(l+(int)((i+.5)*w/span),t+(int)((j+.5)*h/17));
                        int? n=digits.RecognizeMask(mask);
                        if(n==null && span<=11 && Enumerable.Range(0,span).Any(i=>
                            Enumerable.Range(0,17).Count(j=>mask[i,j])>=15)) n=1;
                        if(n is not(>=0 and <=9)) return null;
                        value=value*10+n.Value;
                    }
                    return value>0 ? value : null;
                }
                lines.Add((a,b,y));
            }
        }
        return null;
    }
}
