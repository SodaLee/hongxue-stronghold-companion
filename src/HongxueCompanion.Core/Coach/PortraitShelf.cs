// QuinCoach 0.8. Session-local visual dictionary for the active shop theme.
// Names come from the full reader. Neither masks nor raw images are saved to disk.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed class PortraitShelf
{
    private record Reference(string Name,float[] Face,float[] Band,double X,double Y,double Width,double Height);
    private readonly List<Reference> library=[];
    private (int Width,int Height,string Theme) format;
    private (double Left,double Width)[] grid=[];
    private (double X,double Y,double Width,double Height) control;
    private float[] button=[],leftEdge=[];
    private int hits;
    public int Known=>library.Count;
    public void Reset() { library.Clear(); grid=[]; button=[]; hits=0; }

    // Brightness-normalized patches. Use the portrait and the entire strip independently
    // so similar alternate art, duplicates and animated light cannot win on one clue.
    static float[] Sample(BmpPixels p,double left,double top,double w,double h,int nx,int ny)
    {
        if(left<0 || top<0 || left+w>1.001 || top+h>1.001 || w<=0 || h<=0) return [];
        var a=new float[nx*ny];
        float sum=0;
        for(int y=0;y<ny;y++)
        for(int x=0;x<nx;x++)
        {
            int u=Math.Clamp((int)((left+w*(x+.5)/nx)*p.Width),0,p.Width-2);
            int v=Math.Clamp((int)((top+h*(y+.5)/ny)*p.Height),0,p.Height-2);
            float gray=(p.Gray(u,v)+p.Gray(u+1,v)+p.Gray(u,v+1)+p.Gray(u+1,v+1))*.25f;
            sum+=a[y*nx+x]=gray;
        }
        float mean=sum/a.Length,ss=0;
        for(int i=0;i<a.Length;i++) { a[i]-=mean; ss+=a[i]*a[i]; }
        if(ss<a.Length*30) return [];
        float norm=1/MathF.Sqrt(ss);
        for(int i=0;i<a.Length;i++) a[i]*=norm;
        return a;
    }

    static float Score(float[] a,float[] b)
    {
        if(a.Length!=b.Length || a.Length==0) return -1;
        float result=0;
        for(int i=0;i<a.Length;i++) result+=a[i]*b[i];
        return result;
    }

    private (float[] Face,float[] Band) Patches(BmpPixels p,double left,double pitch) =>
        (Sample(p,left+.34*pitch,.786,.57*pitch,.091,18,14),
         Sample(p,left+.07*pitch,.884,.80*pitch,.074,28,13));
    private float[] Control(BmpPixels p)=>Sample(p,control.X,control.Y,control.Width,control.Height,18,10);
    private float[] Level(BmpPixels p)=>Sample(p,grid[0].Left-.63*grid[0].Width,.795,.51*grid[0].Width,.10,14,12);

    public void Learn(BmpPixels p,string theme,(double Left,double Width)[] slots,
        (double X,double Y,double Width,double Height) anchor,IReadOnlyList<ShopItem> cards)
    {
        if(format!=(p.Width,p.Height,theme)) Reset();
        format=(p.Width,p.Height,theme);
        grid=[]; hits=0;
        if(slots.Length is <3 or >8 || slots.Any(s=>s.Width is <.045 or >.2 || s.Left<0 || s.Left+s.Width>1)
            || cards.Count==0 || anchor.Width<=0) return;
        grid=slots.ToArray(); control=anchor; button=Control(p);leftEdge=Level(p);
        foreach(var (left,pitch) in grid)
        {
            var slot=cards.Where(c=>c.OcrRegion.X+c.OcrRegion.Width/2>=left &&
                c.OcrRegion.X+c.OcrRegion.Width/2<left+pitch).ToArray();
            if(slot is not [var item] || item.OcrRegion.Y is <.85 or >.975 ||
                ShopPurchaseDetector.IsEmpty(p,item)) continue;
            var (face,band)=Patches(p,left,pitch);
            if(face.Length==0 || band.Length==0) continue;
            if(library.Any(k=>k.Name==item.Name && Score(k.Face,face)>.98 && Score(k.Band,band)>.96)) continue;
            if(library.Count>=400) library.RemoveAt(0);
            var b=item.OcrRegion;
            library.Add(new(item.Name,face,band,b.X-left,b.Y,b.Width,b.Height));
        }
    }

    public List<ShopItem>? Read(BmpPixels p,string theme)
    {
        if(format!=(p.Width,p.Height,theme) || grid.Length==0 || hits>=28 ||
            Score(Control(p),button)<.94 || Score(Level(p),leftEdge)<.88) return null;
        List<ShopItem> result=[];
        foreach(var (left,pitch) in grid)
        {
            if(ShopPurchaseDetector.IsEmpty(p,new ShopItem{OcrRegion=(left+.14*pitch,.93,.04,.02)})) continue;
            var (face,band)=Patches(p,left,pitch);
            Reference? best=null;
            float first=0,second=0;
            foreach(var item in library)
            {
                var f=Score(item.Face,face);
                if(f<.86) continue;
                var b=Score(item.Band,band);
                if(b<.65) continue;
                float score=.7f*f+.3f*b;
                if(score>first)
                {
                    if(best?.Name!=item.Name) second=first;
                    best=item; first=score;
                }
                else if(best?.Name!=item.Name) second=Math.Max(second,score);
            }
            if(best==null || first<.915 || first-second<.045) return null;
            result.Add(new ShopItem{Name=best.Name,OcrRegion=(left+best.X,best.Y,best.Width,best.Height)});
        }
        if(result.Count==0) return null;
        hits++;
        return result;
    }
}
