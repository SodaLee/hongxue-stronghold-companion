using System.Text.Json;

namespace HongxueCompanion.Core.Coach;

// Version 1 exchanges a single state and an indexed ranking. Never execute returned text.
public sealed record AlphaUnit(string Name, bool Elite, bool? On);
public sealed record AlphaCard(string Name,int Price);
public sealed record AlphaSnapshot(string Band,int Round,int Level,int Money,int? Upgrade,int? Free,int Rolls,
    bool Reward,bool? Frozen,AlphaUnit[] Units,AlphaCard[] Shop,IReadOnlyDictionary<string,int> Stacks,
    string[] Disabled,string[] Banned,string[] Skip,string[] Keep,bool Stay,bool Estimated=false);
public sealed record AlphaMove(string Kind,int Index,double Score);
public sealed record AlphaResult(string Id,string? Model,AlphaMove[]? Actions,int Ms,string? Error);

public static class AlphaBridge
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Describe(AlphaSnapshot s,AlphaMove a)
    {
        if(!double.IsFinite(a.Score)) return "";
        int i=a.Index;
        if(s.Reward != (a.Kind=="offer")) return "";
        switch(a.Kind)
        {
            case "offer" when i>=0 && i<s.Shop.Length: return "免费选"+s.Shop[i].Name;
            case "buy" when i>=0 && i<s.Shop.Length:
                var card=s.Shop[i];
                return card.Price>0 && card.Price<=s.Money && !s.Skip.Contains(card.Name)
                    ? $"买{card.Name}，余 {s.Money-card.Price} 金" : "";
            case "field" when i>=0 && i<s.Units.Length && s.Units[i].On==false:
                return "上场"+s.Units[i].Name+(s.Units[i].Elite?"★":"");
            case "sell" when i>=0 && i<s.Units.Length:
                var u=s.Units[i];
                return u.On==false && !u.Elite && !s.Keep.Contains(u.Name) && s.Units.Count(p=>p.Name==u.Name)==1
                    ? "核对后卖整备区的"+u.Name : "";
            case "level" when s.Upgrade is int cost && s.Money>=cost && s.Level<6 && !s.Stay:
                return $"升到 {s.Level+1} 本，余 {s.Money-cost} 金";
            case "refresh" when s.Free>0 || s.Money>0: return s.Free>0 ? "免费刷新" : "刷新商店";
            case "freeze" when s.Frozen==false: return "冻结商店";
            case "end": return "结束整备";
            default: return "";
        }
    }

    public static async Task<string> Query(string folder,AlphaSnapshot state,CancellationToken stop)
    {
        Directory.CreateDirectory(folder);
        string id=Guid.NewGuid().ToString("N");
        string input=Path.Combine(folder,"request.json"), output=Path.Combine(folder,"reply.json");
        string temp=input+"."+id;
        var body=new {id,at=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),state};
        try
        {
            await File.WriteAllTextAsync(temp,JsonSerializer.Serialize(body,Json),stop);
            stop.ThrowIfCancellationRequested();
            File.Move(temp,input,true);
        }
        finally { File.Delete(temp); }
        for(int attempt=0;attempt<30;attempt++)
        {
            await Task.Delay(65,stop);
            if(!File.Exists(output) || new FileInfo(output).Length>8192) continue;
            var r=JsonSerializer.Deserialize<AlphaResult>(await File.ReadAllTextAsync(output,stop),Json);
            if(r?.Id!=id) continue;
            if(r.Error!=null || r.Actions is not {Length:>0 and <=3}) return "模型跳过 · 请核对卡名、卡价与场备位置";
            var moves=r.Actions.Where(a=>a!=null).Select(a=>Describe(state,a)).Where(v=>v!="").Distinct().Take(2).ToArray();
            if(moves.Length==0) return "模型无有效候选";
            return (r.Model=="cur" ? "微调" : "基础") + $"模型 · 推理 {r.Ms} ms\n"+string.Join("\n备选 · ",moves);
        }
        return "模型未响应 · 请启动本地 serve";
    }
}
