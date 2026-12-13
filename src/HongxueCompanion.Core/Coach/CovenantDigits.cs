// QuinCoach 0.6. Adapted from GXYY CovenantBarReader (Apache-2.0), see NOTICE.
// Read from captured pixels directly. No dependency on GDI+ or a fixed client size.
using System.Text.Json;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed record CovenantScan(Dictionary<string,int> Layers,Dictionary<string,int> Tiers,bool Blocked=false);

internal sealed class CovenantDigits
{
    private readonly (int Digit,string Shape)[] samples;
    public CovenantDigits(string directory)
    {
        var path=Path.Combine(directory,"covenant_bar_digits.json");
        if (!File.Exists(path)) { samples=[]; return; }
        using var file=JsonDocument.Parse(File.ReadAllBytes(path));
        samples=file.RootElement.EnumerateArray().Select(e=>(e.GetProperty("digit").GetInt32(),
            e.GetProperty("pixels").GetString()!)).Where(t=>t.Item2.Length==896).ToArray();
    }

    // Standard origin is (center - 420, 70) at 1080p. Verify several arcs before
    // letting the blue grid take precedence over the original grayscale detector.
    public static List<(int X,double Scale)> Grid(BmpPixels p)
    {
        bool Blue(int x,int y)
        {
            if ((uint)x>=p.Width || (uint)y>=p.Height) return false;
            int rgb=p.Color(x,y),b=rgb&255;
            return b>100 && b>(rgb>>16)*1.4 && b>((rgb>>8)&255)*1.05;
        }
        double scale=0;
        int best=0;
        foreach(int size in new[]{90,100,92,94,96,98})
        {
            double s=p.Height/1080d*size/90;
            int y=(int)Math.Round(119*s);
            for(int x=p.Width/2-(int)(380*s);x<=p.Width/2+380*s;x+=Math.Max(1,(int)s))
            {
                if (!Blue(x-(int)Math.Round(32*s),y)) continue;
                int score=0;
                for(int j=0;j<10;j++)
                {
                    double a=(174+j*8)*Math.PI/180;
                    bool At(int radius)=>Blue(x+(int)Math.Round(radius*s*Math.Cos(a)),y+(int)Math.Round(radius*s*Math.Sin(a)));
                    if (At(32) && !At(39)) score+=1+(At(31)?1:0)+(At(34)?1:0);
                }
                if (score>=24 && score>best) {best=score;scale=s;}
            }
            if (best==30) break;
        }
        if (scale==0) return [];
        int X(int i)=>(int)Math.Floor(p.Width/2d+(i-420+.5)*scale);
        var starts=new List<int>();
        int first=-1,last=-20;
        for(int i=0;i<=860;i++)
        {
            int hits=0;
            if (i<860) for(int j=92;j<131;j++) if (Blue(X(i),(int)((j+.5)*scale))) hits++;
            if (hits<5 && i<860) continue;
            if (i-last>15 || i==860)
            {
                if (last-first>=12) starts.Add(first);
                first=i;
            }
            last=i;
        }
        List<(int,double)> grid=[];
        if (starts.Count==0) return grid;
        for(int i=starts[0]+34;i<=starts[^1]+34 && i<=768;i+=108)
            if(i>=51 && X(i-52)>=0 && X(i+52)<p.Width) grid.Add((X(i),scale));
        return grid;
    }

    private static bool White(BmpPixels p,int x,int y)
    {
        if ((uint)x>=p.Width || (uint)y>=p.Height) return false;
        int rgb=p.Color(x,y),r=rgb>>16,g=(rgb>>8)&255,b=rgb&255;
        int lo=Math.Min(r,Math.Min(g,b));
        return lo>=145 && Math.Max(r,Math.Max(g,b))-lo<80;
    }

    public static int? Tier(BmpPixels p,int cx,double s)
    {
        int bars=0,width=0;
        for(int x=-12;x<=12;x++)
        {
            int hits=0;
            for(int y=80;y<92;y++)
                if(White(p,cx+(int)Math.Round(x*s),(int)((y+.5)*s))) hits++;
            if (hits<9) {width=0;continue;}
            if (++width>6) return null;
            if (width==1) bars++;
        }
        return bars is >=1 and <=3 ? bars : null;
    }

    public int? Read(BmpPixels p,int cx,double s)
    {
        if (samples.Length==0) return null;
        var mask=new bool[57,20];
        for(int y=0;y<20;y++)
        for(int x=0;x<57;x++)
            mask[x,y]=White(p,cx+(int)Math.Round((x-28)*s),(int)((134+y+.5)*s));
        return RecognizeMask(mask);
    }

    internal int? RecognizeMask(bool[,] mask)
    {
        bool[,] visited=new bool[57,20];
        int? value=null;
        for(int x=0;x<57;x++)
        for(int y=0;y<20;y++)
        {
            if(!mask[x,y] || visited[x,y]) continue;
            List<(int,int)> pixels=[(x,y)];
            visited[x,y]=true;
            int right=x,top=y,bottom=y;
            for(int k=0;k<pixels.Count;k++)
            {
                var (a,b)=pixels[k];
                right=Math.Max(right,a);top=Math.Min(top,b);bottom=Math.Max(bottom,b);
                for(int i=Math.Max(0,a-1);i<=Math.Min(56,a+1);i++)
                for(int j=Math.Max(0,b-1);j<=Math.Min(19,b+1);j++)
                    if(mask[i,j] && !visited[i,j]) {visited[i,j]=true;pixels.Add((i,j));}
            }
            int w=right-x+1,h=bottom-top+1;
            if (h<8 || pixels.Count<15) continue;
            if (w is <4 or >17 || w*24>32*h) return null;
            int scaled=(int)Math.Round(w*24d/h);
            var shape=new bool[896];
            for(int i=0;i<scaled;i++)
            for(int j=0;j<24;j++)
                shape[(j+2)*32+(32-scaled)/2+i]=mask[x+(int)((i+.5)*w/scaled),top+(int)((j+.5)*h/24)];
            int[] errors=Enumerable.Repeat(896,10).ToArray();
            foreach(var (digit,template) in samples)
            {
                int difference=0;
                for(int i=0;i<shape.Length;i++) if((template[i]=='1')!=shape[i]) difference++;
                errors[digit]=Math.Min(errors[digit],difference);
            }
            int winner=Array.IndexOf(errors,errors.Min());
            if (errors[winner]>179 || errors.Order().ElementAt(1)-errors[winner]<23) return null;
            value=(value??0)*10+winner;
        }
        return value;
    }
}
