using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.ViewModels;
using static HongxueCompanion.Core.Coach.Route;

internal static class ReversalCases
{
    internal static void Run(RunCoach c,BanViewModel bans,Action<bool,string> check)
    {
        Turn Turn(int round,string held,string shop="",int miracle=200,int money=9)
        {
            var pool=new DeployPoolState();
            foreach(var s in held.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                string n=s.TrimEnd('*');
                pool.SetCount(n,pool.CountOf(n)+1);
                if(n!=s) pool.SetEliteCount(n,pool.EliteCount(n)+1);
            }
            return new(round,2,money,5,pool,shop.Split(' ',StringSplitOptions.RemoveEmptyEntries)
                .Select(s=>new ShopItem{Name=s,Price=3}).ToArray(),Live:new(Stacks:new Dictionary<string,int>{{"奇迹",miracle}}));
        }
        var pair=Turn(7,"云迹* 星源");
        check(c.Follow(pair,null,Route.Quintus)==Dusk,"infer reversal from evidence");
        check(c.Follow(pair,Muelsyse)==Muelsyse,"respect direct promotion strategy");
        check(c.Evaluate(Dusk,pair).Cast=="云迹","Dusk after threshold");
        check(c.Evaluate(Dusk,pair with {Round=5}).Cast==null,"wait for letter");
        check(c.Evaluate(Dusk,pair with {Used=true}).Cast==null,"one cast per match");
        check(c.Evaluate(Dusk,pair with {Live=pair.Live! with {Vacancies=0}}).Cast==null,"no deployment space");
        check(c.Evaluate(Dusk,pair with {Round=5,Live=pair.Live! with {CloudLetter=true}}).Cast=="云迹","letter ready");
        check(c.Evaluate(Muelsyse,Turn(4,"云迹 星源")).Cast=="云迹","promote early");
        check(c.Evaluate(Muelsyse,Turn(5,"云迹 云迹 星源","云迹")).Cast==null,"natural promotion");
        var asleep=c.Evaluate(Dusk,Turn(6,"云迹* 云迹","星源 云迹"));
        check(asleep.Purchase=="星源" && asleep.Power.Contains("战斗奇迹 +0"),"two kinds required");
        var letter=c.Evaluate(Dusk,Turn(7,"云迹* 星源","卫戍推荐信"));
        check(letter.EquipmentPurchase=="卫戍推荐信" && letter.Cast==null,"equip before copy");
        var t=Turn(11,"云迹* 云迹* 云迹 星源");
        var forecast=c.Evaluate(Dusk,t with {Live=t.Live! with {LetterBonus=2}});
        check(forecast.Formation.Contains("264") && forecast.Power.Contains("+30"),"2 gold + 1 normal + 2 letters");
        var one=c.Evaluate(Dusk,t with {Live=t.Live! with {CloudCasts=1,CloudElitesOnField=0,
            ActiveCopies=new Dictionary<string,int>{{"云迹",1}}}});
        check(one.Power.Contains("战斗奇迹 +3 "),"bench copies cannot cast");
        check(c.Evaluate(Dusk,pair with {Live=pair.Live! with {Activation=new Dictionary<string,bool>{{"奇迹",false}}}}).Power.Contains("战斗奇迹 +0"),"HUD inactive");
        check(c.Evaluate(Dusk,Turn(11,"云迹 星源","",300)).Progress.Contains("93%"),"300 is not guaranteed");
        check(c.Evaluate(Dusk,Turn(11,"云迹 星源","",328)).Progress.Contains("100%"),"328 guarantee");
        var profit=Turn(10,"云迹 星源 山 锡人 可露希尔","诗怀雅");
        check(c.Evaluate(Dusk,profit with {Live=profit.Live! with {Investment=100}}).ShopImpact.Contains("净赚 1"),"profitable coin");
        check(!c.Evaluate(Dusk,profit with {Live=profit.Live! with {Investment=99}}).ShopImpact.Contains("净赚"),"no profit until 100");
        var rebate=Turn(8,"云迹 星源 渡桥 寒檀","黍");
        check(c.Evaluate(Dusk,rebate with {Live=rebate.Live! with {Vision=78}}).ShopImpact.Contains("首次折价"),"foresight 78 to 82");
        check(!c.Evaluate(Dusk,rebate with {Live=rebate.Live! with {Vision=78,VisionCapped=true}}).ShopImpact.Contains("折价"),"capped rebate");
        check(c.Evaluate(Dusk,Turn(4,"星源","复奏")).Purchase==null,"save for cloud");
        var poor=Turn(5,"星源 慕斯","云迹",0,2);
        var raised=c.Evaluate(Dusk,poor with {Live=poor.Live! with {Locations=new Dictionary<string,bool>{{"慕斯",false}}}});
        check(raised.Sale=="慕斯" && raised.Purchase=="云迹","raise funds without breaking miracle");
        var reward=c.Evaluate(Dusk,Turn(5,"星源","云迹 星极 安哲拉",0,0) with {Reward=true});
        check(reward.Purchase=="云迹" && reward.Steps.Length==1 && reward.Sale==null,"reward is free");
        bans.SetCovenantBans(["奇迹"]);
        check(!c.Rank().Any(r=>(r.Route is Dusk or Muelsyse)&&r.Viable),"ban invalidates both");
        bans.ClearBans();

        var reader=new CoachFeed();
        FeedFrame f=new("ArkACT","a",2,5,10000,[new("云迹"),new("云迹")],[new(1,"星源",3)],19);
        bool Accept(FeedFrame frame,long now=10100)=>reader.Accept(frame,"ArkACT",2,5,now,["云迹","星源"],[]);
        check(Accept(f) && !Accept(f) && reader.Refreshes==0,"first observation is baseline");
        check(!Accept(f with {At=10001,Seat=1}) && !Accept(f with {At=10002,Round=4}),"seat and round");
        check(!Accept(f with {At=10003,Seq=18}) && !Accept(f with {At=10004,Shop=[new(1,"星源",3),new(1,"星源",3)]}),"rollback and duplicate slots");
        check(Accept(f with {At=10010,Seq=22,Gained=4}) && reader.Refreshes==3 && reader.Gap,"sequence jump");
        check(Accept(f with {At=10030,Seq=22,Units=[new("云迹",true)]}) && !reader.Change.Contains("卖"),"merge is not sale");
        check(!Accept(f with {At=10060},15000),"expired snapshot");
        check(Accept(f with {Match="b",At=10070}) && !Accept(f with {At=10080}) && reader.Refreshes==0,"new match rejects old callbacks");
        var mixed=CoachFeed.Pool([new("云迹",true,true),new("云迹",false,false)],new());
        check(mixed.CountOf("云迹")==2 && mixed.EliteCount("云迹")==1,"copy count vs grade");
        string file=Path.GetTempFileName();
        try
        {
            File.WriteAllText(file,"{");
            check(CoachFeed.Parse(file)==null,"partial json");
            File.WriteAllText(file,System.Text.Json.JsonSerializer.Serialize(f));
            check(CoachFeed.Parse(file)?.Shop?[0].Price==3,"roundtrip");
        }
        finally {File.Delete(file);}
    }
}
