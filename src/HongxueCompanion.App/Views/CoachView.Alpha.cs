using System.IO;
using System.Text.Json;
using HongxueCompanion.Core.Coach;

namespace HongxueCompanion.App.Views;

public partial class CoachView
{
    private string? alphaKey;
    private CancellationTokenSource? alphaPending;

    private void StopAlpha()
    {
        alphaKey=null;
        alphaPending?.Cancel();
        alphaPending=null;
        AlphaText.Text="";
    }

    // Project one immutable frame. A newer frame invalidates every earlier reply.
    private void UpdateAlpha(bool active,Turn t,bool preview,FeedUnit[]? feed,bool? frozen,int? free)
    {
        if(!active || AlphaEnabled.IsChecked!=true) {StopAlpha();return;}
        var shop=t.Shop.Select(o=>new AlphaCard(o.Name,_coach!.ReprisePrice(t,o))).ToArray();
        if(t.Round is <1 or >15 || t.Level is <1 or >6 || t.Money==null ||
            t.Shop.Count==0 || (!t.Reward && shop.Any(x=>x.Price<=0)))
        {
            StopAlpha();
            AlphaText.Text="模型等待读取回合、本数、资金和卡价";
            return;
        }
        var live=t.Live!;
        var roster=new List<AlphaUnit>();
        foreach(string n in t.Pool.Owned)
        {
            int count=t.Pool.CountOf(n), stars=t.Pool.EliteCount(n);
            var ext=feed?.Where(z=>z.Name==n).ToArray();
            var group=pieces.Items.Where(p=>p.Name==n).ToArray();
            bool mixed=stars>0 && stars<count;
            for(int i=0;i<count;i++)
            {
                bool elite=i<stars;
                bool? on=null;
                if(ext!=null && ext.Length==count && ext.All(z=>z.Elite.HasValue))
                {
                    elite=ext[i].Elite==true;
                    on=ext[i].On;
                }
                else if(!preview && feed==null && group.Length==count && (!mixed || group.All(p=>p.GradeBound)))
                {
                    elite=group[i].Elite;
                    on=group[i].Active;
                }
                roster.Add(new(n,elite,on));
            }
        }
        var stacks=live.Stacks?.ToDictionary() ?? new Dictionary<string,int>();
        if(live.Vision is int vision) stacks["远见"]=vision;
        if(live.Investment is int invest) stacks["投资人"]=invest;
        if(live.Speed is int speed) stacks["迅捷"]=speed;
        var d=live.Actions!;
        var state=new AlphaSnapshot("band_bonus",t.Round,t.Level,t.Money.Value,t.Maxed?null:t.Upgrade,
            free,live.Rolls??0,t.Reward,frozen,roster.ToArray(),shop,
            stacks,_ban.BannedCovenants.ToArray(),_ban.BannedNames.ToArray(),d.Passed.Union(d.Sold).ToArray(),
            d.Keep.Union(d.Bought).Union(live.Transfers?.Keys??[]).ToArray(),d.Stay,!t.Reward && t.Shop.Any(o=>o.Price<=0));
        var key=JsonSerializer.Serialize(state,AlphaBridge.Json);
        if(key==alphaKey) return;
        StopAlpha();
        alphaKey=key;
        AlphaText.Text="等待本地模型…";
        alphaPending=new();
        _=RequestAlpha(state,alphaPending);
    }

    private async Task RequestAlpha(AlphaSnapshot state,CancellationTokenSource pending)
    {
        var token=pending.Token;
        try
        {
            await Task.Delay(100,token);
            string result=await AlphaBridge.Query(Path.Combine(FeedRoot,"alpha"),state,token);
            if(token.IsCancellationRequested) return;
            AlphaText.Text=result+(state.Estimated ? "\n含估价，购买前请核价" : "")+(state.Units.Any(u=>u.On==null) ? "\n位置未知按整备估计，已关闭卖出建议" : "");
            if(result.StartsWith("模型未响应")) alphaKey=null;
        }
        catch(OperationCanceledException) { }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException)
        {
            if(!token.IsCancellationRequested) { AlphaText.Text="本地模型读写失败，沿用规则建议"; alphaKey=null; }
        }
        finally
        {
            if(alphaPending==pending) alphaPending=null;
            pending.Dispose();
        }
    }
}
