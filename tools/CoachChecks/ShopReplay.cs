using System.Diagnostics;
using System.Text.Json;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

// Replay one preparation round. Feed FFmpeg only a local clip, keep no frame dump.
internal static class ShopReplay
{
    private record TeachingFrame(int Frame,double Left,double Pitch,string[] Names,double[] Button);
    public static async Task Run(string[] args,string[] operators)
    {
        var video=Path.GetFullPath(args[2]);
        if(!File.Exists(video)) throw new FileNotFoundException(video);
        var calibrated=args.Length>=4 && args[3].EndsWith(".json",StringComparison.OrdinalIgnoreCase);
        if(!calibrated && !OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows 原生读店或传入标注 JSON 进行纯卡面测试");
        var labels=calibrated ? JsonSerializer.Deserialize<TeachingFrame[]>(File.ReadAllText(args[3]))!
            .ToDictionary(t=>t.Frame) : [];
        var catalog=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[0],"equipment.json")));
        var names=operators.Concat(catalog.RootElement.GetProperty("equipment").EnumerateArray()
            .Select(e=>e.GetProperty("name").GetString()!)).Distinct().ToArray();
        using var engine=calibrated ? null : new MaaOcrEngine(Path.GetFullPath(args[0]));
        var reader=engine==null ? null : new ShopReader(engine,names)
            {Theme=args.Length>=4?Enum.Parse<GameShopTheme>(args[3],true):GameShopTheme.Terminal};
        var library=new PortraitShelf();
        var badges=new RefreshBadge(args[0]);
        var counter=new RefreshMonitor();
        var start=new ProcessStartInfo("ffmpeg"){RedirectStandardOutput=true,UseShellExecute=false};
        foreach(var arg in new[]{"-nostdin","-loglevel","error","-i",video,"-an","-vf","fps=10","-pix_fmt","bgr24",
            "-c:v","bmp","-f","image2pipe","pipe:1"}) start.ArgumentList.Add(arg);
        using var process=Process.Start(start)!;
        using var stream=process.StandardOutput.BaseStream;
        var header=new byte[6];
        int index=0,visual=0,unknown=0,trained=0;
        double pitch=0;
        try
        {
            while(stream.Read(header,0,1)!=0)
            {
                stream.ReadExactly(header,1,5);
                int size=BitConverter.ToInt32(header,2);
                if(size is <54 or >100_000_000) throw new InvalidDataException("Bad video frame size");
                var frame=new byte[size];header.CopyTo(frame,0);stream.ReadExactly(frame.AsSpan(6));
                var bmp=BmpPixels.TryRead(frame)??throw new InvalidDataException("Bad video BMP");
                var watch=Stopwatch.StartNew();
                string source;
                IReadOnlyList<ShopItem> offers;
                if(reader!=null)
                {
                    offers=await reader.ReadVisualAsync(frame,bmp,bmp.Width,bmp.Height,names);
                    source=reader.VisualHit?"portrait":"ocr";pitch=reader.CoachCardPitch;
                }
                else if(labels.TryGetValue(index,out var label))
                {
                    if(label.Button.Length!=4 || label.Names.Length is <3 or >8) throw new InvalidDataException("Bad annotation");
                    pitch=label.Pitch;
                    var grid=label.Names.Select((n,i)=>(label.Left+i*label.Pitch,label.Pitch)).ToArray();
                    offers=label.Names.Select((n,i)=>new ShopItem{Name=n,
                        OcrRegion=(grid[i].Item1+.14*label.Pitch,.93,.05,.03)}).Where(c=>c.Name.Length>0).ToArray();
                    var b=label.Button;
                    library.Learn(bmp,"clip",grid,(b[0],b[1],b[2],b[3]),offers);
                    source="label";trained++;
                }
                else { offers=library.Read(bmp,"clip")??[];source="portrait"; }
                if(offers.Count==0) { source="unknown";unknown++; }
                if(source=="portrait") visual++;
                bool open=offers.Count>0 && (reader?.RegularShop??true);
                var free=open?badges.Read(bmp):null;
                counter.Observe(new(1,0,index*100,offers.ToArray(),free,open,Pitch:pitch),1);
                Console.WriteLine(JsonSerializer.Serialize(new {frame=index,ms=index*100,source,
                    cards=offers.Select(o=>o.Name),free,rolls=counter.Count,readMs=watch.Elapsed.TotalMilliseconds}));
                index++;
            }
            await process.WaitForExitAsync();
            if(process.ExitCode!=0 || index==0 || trained!=labels.Count) throw new InvalidDataException("Incomplete clip");
            Console.Error.WriteLine($"frames={index} labeled={trained} visual={visual} unknown={unknown} rolls={counter.Count}");
        }
        finally {if(!process.HasExited) process.Kill();}
    }
}
