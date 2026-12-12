// QuinCoach 0.3 · local HUD recognition. No screenshots leave the scanner.
using HongxueCompanion.Core.Services;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace HongxueCompanion.Core.Coach;

public sealed class StackReader : IDisposable
{
    private readonly InferenceSession model;
    private readonly string[] keys;
    private readonly HashSet<string> names;
    private bool disposed;

    public StackReader(string data,IEnumerable<string> bonds)
    {
        string dir=Path.Combine(data,"model","ocr");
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

    public Dictionary<string,int> Read(BmpPixels p)
    {
        lock(model)
        {
            Dictionary<string,int> result=[];
            if (disposed) return result;
            var points=Centers(p);
            if (points.Count==0) return result;
            var labels=Decode(111,131,76);
            var values=Decode(97,114,44);
            for(int i=0;i<points.Count;i++)
            {
                string key=labels[i].Replace("不届","不屈").Replace("叙拉占","叙拉古");
                if (names.Contains(key) && values[i].Length is >=1 and <=4 &&
                    values[i].All(char.IsAsciiDigit) && int.TryParse(values[i],out var n))
                    result.TryAdd(key,n);
            }
            return result;

            string[] Decode(int top,int bottom,int width)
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
