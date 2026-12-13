using System.IO;
using System.Windows;
using System.Windows.Controls;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;

namespace HongxueCompanion.App.Views;

public partial class CoachView
{
    private readonly CoachFeed arkReader=new(),hudReader=new();
    private FeedFrame? arkFrame,hudFrame;
    private readonly System.Windows.Threading.DispatcherTimer feedClock=new(){Interval=TimeSpan.FromMilliseconds(120)};
    private bool polling;
    private long feedStart;
    private static readonly string FeedRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuinCoach");
    private void InitFeeds()
    {
        Seat.ItemsSource=new[]{"本机 P1","本机 P2","本机 P3","本机 P4"};
        Seat.SelectedIndex=0;
        feedClock.Tick+=async (_,_)=>await ReadFeeds();
        if(Application.Current!=null) Application.Current.Exit+=(_,_)=>DisableFeed();
    }
    private void DisableFeed()
    {
        feedClock.Stop();
        try
        {
            foreach(var file in new[]{"seat.txt","hud.enabled"})
                if(File.Exists(Path.Combine(FeedRoot,file))) File.Delete(Path.Combine(FeedRoot,file));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {}
    }
    private void ResetFeeds()
    {
        feedStart=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        arkFrame=hudFrame=null;
        arkReader.Clear();hudReader.Clear();
    }
    private void ConfigureFeed(object sender,RoutedEventArgs args)
    {
        if(Seat==null || Seat.SelectedIndex<0 || _coach==null) return;
        DisableFeed();ResetFeeds();
        BridgeText.Text="";
        try
        {
            if(ArkInput.IsChecked==true || HudInput.IsChecked==true)
            {
                Directory.CreateDirectory(FeedRoot);
                if(ArkInput.IsChecked==true) File.WriteAllText(Path.Combine(FeedRoot,"seat.txt"),(Seat.SelectedIndex+1).ToString());
                if(HudInput.IsChecked==true) File.WriteAllText(Path.Combine(FeedRoot,"hud.enabled"),"1");
                BridgeText.Text="等待本机桥接数据，当前用画面";
                feedClock.Start();
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { DisableFeed();BridgeText.Text="桥接目录不可写，继续用画面"; }
        Render();
    }
    private async Task ReadFeeds()
    {
        if(polling || _coach==null || !IsVisible) return;
        polling=true;
        try
        {
            bool a=ArkInput.IsChecked==true,h=HudInput.IsChecked==true;
            long start=feedStart;
            int seat=Seat.SelectedIndex+1;
            var input=await Task.Run(()=>(Ark:a?CoachFeed.Parse(Path.Combine(FeedRoot,"ark.json")):null,
                Hud:h?CoachFeed.Parse(Path.Combine(FeedRoot,"hud.json")):null));
            if(start!=feedStart || !feedClock.IsEnabled) return;
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool changed=false;
            void Apply(ref FeedFrame? current,CoachFeed reader,FeedFrame? incoming,string source)
            {
                if(incoming!=null && incoming.At>=start && reader.Accept(incoming,source,seat,_lastRound,now,_names,_gear))
                {
                    changed|=current==null || (current with {At=0,Units=null,Bonds=null,Shop=null})!=
                        (incoming with {At=0,Units=null,Bonds=null,Shop=null}) ||
                        !(current.Units??[]).SequenceEqual(incoming.Units??[]) ||
                        !(current.Bonds??[]).SequenceEqual(incoming.Bonds??[]) ||
                        !(current.Shop??[]).SequenceEqual(incoming.Shop??[]);
                    current=incoming;
                }
                if(current!=null && (!CoachFeed.Fresh(current,now) || _lastRound>0 && current.Round!=_lastRound))
                {current=null;changed=true;}
            }
            Apply(ref arkFrame,arkReader,input.Ark,"ArkACT");
            Apply(ref hudFrame,hudReader,input.Hud,"HUD");
            if(changed) Render();
        }
        finally {polling=false;}
    }
    private static Dictionary<string,int>? FieldCounts(FeedUnit[]? units) =>
        units?.GroupBy(u=>u.Name).Where(g=>g.All(z=>z.On!=null)).ToDictionary(g=>g.Key,g=>g.Count(u=>u.On==true));
    private static int? FeedStars(FeedUnit[]? units,string name)
    {
        var copies=units?.Where(u=>u.Name==name).ToArray();
        if(copies==null || copies.Length==0 || copies.Any(z=>z.On==null || z.Elite==null)) return null;
        return copies.Count(z=>z.On==true && z.Elite==true);
    }
    private void AdoptFeed(object sender,RoutedEventArgs args)
    {
        var frame=hudFrame?.Units!=null?hudFrame:arkFrame;
        if(frame?.Units is not {Length:>0} units || _preview || !CoachFeed.Fresh(frame,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            || frame.Round!=_lastRound || frame.Partial) return;
        var pool=CoachFeed.Pool(units,_pool);
        var changes=pool.Owned.Union(_pool.Owned).Select(n=>InventoryEntry.Read(pool,n))
            .Where(e=>e!=InventoryEntry.Read(_pool,e.Name)).ToArray();
        ArkInput.IsChecked=HudInput.IsChecked=false;
        ConfigureFeed(sender,args);
        ApplyEdits(changes,"已采纳快照，切回画面识别，可校正名单");
    }
}
