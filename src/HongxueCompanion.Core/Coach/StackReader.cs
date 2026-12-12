// QuinCoach 0.6 · local HUD recognition. No screenshots leave the scanner.
using HongxueCompanion.Core.Services;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace HongxueCompanion.Core.Coach;

public sealed class StackReader : IDisposable
{
    private readonly InferenceSession model;
    private readonly string[] keys;
    private readonly HashSet<string> names;
    private readonly CovenantDigits digits;
    private bool disposed;

    public StackReader(string data,IEnumerable<string> bonds)
    {
        string dir=Path.Combine(data,"model","ocr");
        digits=new(data);
        names=bonds.ToHashSet();
        keys=["",..File.ReadAllLines(Path.Combine(dir,"keys.txt"))," "];
        using var options=new SessionOptions { IntraOpNumThreads=2, InterOpNumThreads=1 };
        model=new InferenceSession(Path.Combine(dir,"rec.onnx"),options);
    }

    // Fit the two side arcs of each medallion. The row can shift horizontally
    // with the number of covenants, so positions are never inferred from order.
    private static List<(int X,double Scale)> Centers(BmpPixels p)
    {
        var peaks=new List<(int X,double Scale,double Score)>();
        double basis=Math.Min(p.Width/1280d,p.Height/720d);
        if (basis<.4) return [];
        for (int step=15;step<=23;step++)
        {
            double s=basis*step/20;
            int Y(int row)=>(int)Math.Round(row*s);
            for (int x=p.Width/6;x<p.Width*5/6;x++)
            {
                double score=0;
                for (int side=-1;side<=1;side+=2)
                {
                    for (int dy=-18;dy<=8;dy+=2)
                    {
                        int y=Y(87+dy);
                        double dx=Math.Sqrt(23.5*23.5-dy*dy);
                        int Sample(double offset)=>p.Gray(x+(int)Math.Round(side*(dx+offset)*s),y);
                        int middle=Sample(0);
                        double contrast=middle-(Sample(5)+Sample(-5))*.5;
                        score+=Math.Clamp(contrast,-45,120);
                    }
                }
                if (score>1420) peaks.Add((x,s,score));
            }
        }
        var selected=new List<(int X,double Scale)>();
        foreach(var peak in peaks.OrderByDescending(c=>c.Score))
        {
            if (selected.Any(c=>Math.Abs(c.X-peak.X)<53*basis)) continue;
            selected.Add((peak.X,peak.Scale));
            if (selected.Count==10) break;
        }
        return selected;
    }

    public Dictionary<string,int> Read(BmpPixels p)=>Scan(p).Layers;
    public CovenantScan Scan(BmpPixels p)
    {
        lock(model)
        {
            CovenantScan result=new([],[]);
            if (disposed || p.Width<480 || p.Height<320) return result;
            var grid=CovenantDigits.Grid(p);
            double scale=grid.Count>0 ? grid[0].Scale : p.Height/1080d;
            var notice=Decode([(p.Width/2+(int)(25*scale),scale)],103,137,220)[0];
            if (notice.Contains("禁用") || notice.Contains("叠加") || notice.Contains("层数"))
                return new([],[],true);
            if (grid.Count>0)
            {
                var labels=Decode(grid,160,187,103);
                string[]? tight=null,fallback=null;
                int recognized=0;
                for(int i=0;i<grid.Count;i++)
                {
                    var key=Name(labels[i])??Name((tight??=Decode(grid,160,178,95))[i]);
                    if (key==null) continue;
                    var (x,s)=grid[i];
                    if(CovenantDigits.Tier(p,x,s) is int t) result.Tiers.TryAdd(key,t);
                    if (HasNumber(key))
                    {
                        var v=digits.Read(p,x,s)??Number((fallback??=Decode(grid,132,155,60))[i]);
                        if (v.HasValue) result.Layers.TryAdd(key,v.Value);
                        else continue;
                    }
                    recognized++;
                }
                if (recognized==grid.Count && grid.Count>=3) return result;
            }
            // Preserve the existing independent grayscale path for pale rings and partial grids.
            var points=Centers(p);
            if (points.Count==0) return result;
            var grayLabels=Decode(points,111,131,76);
            var values=Decode(points,97,114,44);
            // Dim rings can contribute a leading arc to OCR. Retry a smaller region.
            var tightNames=grid.Count==0 ? Decode(points,112,131,68) : null;
            var tightNumbers=grid.Count==0 ? Decode(points,101,115,32) : null;
            for(int i=0;i<points.Count;i++)
            {
                var key=Name(grayLabels[i])??Name(tightNames?[i]??"");
                if(key==null) continue;
                var (x,s)=points[i];
                var number=Number(values[i])??digits.Read(p,x,s*20/27)??Number(tightNumbers?[i]??"");
                if (number.HasValue && HasNumber(key)) result.Layers.TryAdd(key,number.Value);
                if (!grid.Any(g=>Math.Abs(g.X-x)<32*g.Scale) && CovenantDigits.Tier(p,x,s*20/27) is int t)
                    result.Tiers.TryAdd(key,t);
            }
            return result;

            static bool HasNumber(string key)=>key is not ("绝技" or "协防干员" or "独行" or "调和");
            string? Name(string raw)
            {
                var key=raw.Replace("不届","不屈").Replace("叙拉占","叙拉古");
                return names.Contains(key) ? key : null;
            }
            static int? Number(string value)=>value.Length is >=1 and <=4 && value.All(char.IsAsciiDigit)
                && int.TryParse(value,out var n) ? n : null;
            string[] Decode(List<(int X,double Scale)> points,int top,int bottom,int width)
            {
                int w=width*48/(bottom-top);
                var input=new DenseTensor<float>(new[]{points.Count,3,48,w});
                for(int i=0;i<points.Count;i++)
                {
                    var (cx,s)=points[i];
                    for(int y=0;y<48;y++)
                    for(int x=0;x<w;x++)
                    {
                        double a=cx+((x+.5)/w-.5)*width*s-.5,b=(top+(y+.5)*(bottom-top)/48)*s-.5;
                        int u=(int)a,v=(int)b;
                        if (u<0 || v<0 || u>=p.Width-1 || v>=p.Height-1) continue;
                        double fx=a-u,fy=b-v;
                        int c00=p.Color(u,v),c01=p.Color(u,v+1),c10=p.Color(u+1,v),c11=p.Color(u+1,v+1);
                        for(int ch=0;ch<3;ch++)
                        {
                            int Channel(int color)=>(color>>(8*ch))&255;
                            double mix=(1-fy)*((1-fx)*Channel(c00)+fx*Channel(c10))
                                +fy*((1-fx)*Channel(c01)+fx*Channel(c11));
                            input[i,ch,y,x]=(float)(mix/127.5-1);
                        }
                    }
                }
                using var output=model.Run(new[]{NamedOnnxValue.CreateFromTensor(model.InputNames[0],input)});
                var tensor=output.First().AsTensor<float>();
                var words=new string[points.Count];
                int classes=tensor.Dimensions[2];
                for(int i=0;i<words.Length;i++)
                {
                    int prev=-1;
                    words[i]="";
                    for(int j=0;j<tensor.Dimensions[1];j++)
                    {
                        int start=(i*tensor.Dimensions[1]+j)*classes;
                        int best=0;
                        float high=0;
                        for(int k=0;k<classes;k++)
                        {
                            float f=tensor.GetValue(start+k);
                            if (f>high) { best=k; high=f; }
                        }
                        if (best!=0 && best!=prev)
                            words[i]+=high>=.50f && best<keys.Length ? keys[best] : "?";
                        prev=best;
                    }
                    words[i]=words[i].Trim();
                }
                return words;
            }
        }
    }

    public void Dispose()
    {
        lock(model) { if (!disposed) model.Dispose(); disposed=true; }
    }
}
