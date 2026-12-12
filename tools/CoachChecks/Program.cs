// Run with dotnet run --project tools/CoachChecks. No WPF or OCR runtime needed.
using System.Text.Json;
using HongxueCompanion.Core.Services;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.ViewModels;
using static HongxueCompanion.Core.Coach.Route;

var ops = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"operators.json")))
    .RootElement.GetProperty("operators").Deserialize<Operator[]>()!;
var bans = new BanViewModel();
var coach = new RunCoach(ops,bans);
var valid = ops.Where(o=>!o.IsRotatedOut && o.RequiredStrategyId.Length==0).Select(o=>o.Name).ToArray();
int total = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
    total++;
}
Turn Sample(int round,int level,string hand="",string shelf="",int? money=9,int? cost=5)
{
    DeployPoolState pool = new();
    foreach(var n in hand.Split(' ',StringSplitOptions.RemoveEmptyEntries)) pool.SetCount(n,pool.CountOf(n)+1);
    return new(round,level,money,cost,pool,shelf.Split(' ',StringSplitOptions.RemoveEmptyEntries)
        .Select(n=>new ShopItem{Name=n}).ToArray());
}
Fit Rank(Route id) => coach.Rank().Single(f=>f.Route==id);
Check(coach.Rank().Length==5 && coach.Rank().All(x=>x.Viable),"all available");
Check(Rank(Quintus).Reason.Contains("13 条"),"growth branches");
Check(!valid.Contains("乌有")&&!valid.Contains("矩")&&valid.Contains("诗怀雅")&&valid.Contains("截云"),"rotation");
string rules = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"strategies.json"));
foreach(string term in new[]{"第4回合解锁","主动刷新4次","正直教官","御守之力"})
    Check(rules.Contains(term),term);
bans.SetCovenantBans(["叙拉古"]);
Check(!Rank(Chiave).Viable && !Rank(Siracusa).Viable && Rank(Quintus).Viable,"no Siracusa");
bans.SetCovenantBans(["投资人"]);
Check(!Rank(Suzuran).Viable && Rank(Siracusa).Viable,"investment not required for basic 6");
bans.SetCovenantBans(["远见"]);
Check(!Rank(DurNar).Viable && coach.Rank().First().Route!=DurNar,"no vision");
bans.SetCovenantBans(["莱塔尼亚"]);
Check(coach.Evaluate(Chiave,Sample(3,2,"","复奏")).Purchase=="复奏","dual origin");
bans.SetCovenantBans([],new HashSet<string>{"莱塔尼亚"});
Check(!Rank(Chiave).Viable,"missing differs from banned");
bans.ClearBans();
bans.SetBans(["忍冬","华法琳","诗怀雅"]);
Check(!Rank(Siracusa).Viable && !Rank(DurNar).Viable && !Rank(Suzuran).Viable && Rank(Chiave).Viable,"individual bans");
bans.ClearBans();
var q = Sample(4,3,"车尔尼 折光 黑键");
Check(coach.Evaluate(Quintus,q with {Round=3}).Cast==null,"locked");
Check(coach.Evaluate(Quintus,Sample(4,3,"吉星")).Cast=="吉星","transform");
Check(coach.Evaluate(Quintus,Sample(6,4,"冻河")).Direction.Contains("乌萨斯"),"pivot");
Check(coach.Evaluate(Quintus,Sample(6,4,"冻河") with {Focus="黑键"}).Direction.Contains("莱塔尼亚"),"focus");
var chi = Sample(5,2,"复奏 复奏 拉普兰德","复奏 奥斯塔");
var a = coach.Evaluate(Chiave,chi);
Check(a.Purchase=="复奏" && a.Buy.Contains("第三张") && a.Upgrade.Contains("留在 2"),"low roll");
Check(coach.Evaluate(Chiave,chi with {Refreshes=3}).Skill.Contains("刷 1 次"),"passive progress");
Check(coach.Evaluate(Chiave,chi with {Refreshes=4}).Skill.Contains("已触发"),"one proc");
Check(coach.Evaluate(Chiave,chi with {Money=1}).Buy.Contains("冻结"),"budget");
Check(coach.Evaluate(Chiave,chi with {Reward=true,Money=0}).Purchase=="复奏","reward");
Check(coach.Evaluate(Quintus,Sample(4,2,"真理 真理","真理",6,5) with {Focus="冻河"}).Buy.Contains("先升本再买真理"),"cheap pair pivot");
Check(coach.Evaluate(Chiave,chi with {Money=4}).Skill.Contains("还缺 3 次"),"four refreshes after purchase");
Check(coach.Evaluate(Chiave,chi with {Level=2,Round=6}).Buy.Contains("先买复奏"),"stay low for three-star reward");
var s = Sample(8,3,"铃兰 忍冬 锡人 山 可露希尔","安洁莉娜",7,5);
var su = coach.Evaluate(Siracusa,s);
Check(su.Cast=="忍冬" && su.Skill.Contains("身前一格") && su.Skill.Contains("两次"),"suzuran");
Check(su.Upgrade.Contains("差 1"),"one shared budget");
Check(coach.Evaluate(Siracusa,s with {Money=null}).Upgrade.Contains("等待"),"unknown funds");
Check(coach.Evaluate(Siracusa,s with {Used=true}).Cast==null,"used");
Check(coach.Evaluate(Siracusa,s with {Investment100=true}).Skill.Contains("三次"),"hundred");
var d = Sample(7,4,"渡桥 空弦 华法琳");
Check(coach.Evaluate(DurNar,d).Cast=="空弦","warfarin");
Check(coach.Evaluate(DurNar,d with {Round=14}).Cast==null,"final");
Check(coach.Evaluate(DurNar,Sample(7,4,"空弦 华法琳")).Cast==null,"missing second");
Check(coach.Evaluate(Suzuran,Sample(5,3,"诗怀雅","乌有 矩 截云",2)).Cast=="诗怀雅","coin");
Check(coach.Evaluate(Suzuran,Sample(5,3,"","乌有 矩 截云")).Purchase=="截云","rotation offers");
Check(coach.Evaluate(DurNar,Sample(10,4,"慕斯")).Sale=="慕斯","loose single");
var elite = Sample(10,4,"慕斯");
elite.Pool.SetElite("慕斯",true);
Check(coach.Evaluate(DurNar,elite).Sale==null,"elite");
Check(coach.Evaluate(DurNar,Sample(10,4,"慕斯 慕斯")).Sale==null,"pair");
var dual=Sample(10,5,"渡桥 空弦 华法琳 华法琳 佩佩");
dual.Pool.SetElite("华法琳",true);
Advice Compare(int casts,int events,int elite=1) => coach.Evaluate(DurNar,dual with
    { Live=new(Vision:60,Casts:casts,Controls:events,EliteWarfarins:elite) });
var full=Compare(17,19);
Check(full.Cast=="空弦" && full.Comparison.Contains("不用 +30") && full.Comparison.Contains("给空弦 +50") &&
      full.Comparison.Contains("给佩佩 +40") && full.Comparison.Contains("灵巧各多 10") &&
      full.Comparison.Contains("至少 11 次"),"mixed grants and Pepe");
Check(Compare(7,19).Cast=="佩佩" && Compare(7,19).Comparison.Contains("给空弦 +30"),"limited casts");
Check(Compare(10,19).Cast=="佩佩" && Compare(11,19).Cast=="空弦","break even");
Check(Compare(10,9).Cast=="空弦" && Compare(7,9).Cast==null,"no wasted cap");
Check(Compare(17,19,0).Comparison.Contains("不用 +16") && Compare(17,19,2).Comparison.Contains("不用 +23"),"same grade");
Check(coach.Evaluate(DurNar,dual).Comparison.Contains("上限试算"),"no false precision");
Check(Compare(17,19).Comparison.Contains("产 10 金") && full.Placement.Contains("背对"),"cash and facing");
Check(coach.Evaluate(DurNar,dual with {Used=true}).Cast==null,"cast once");
Check(coach.Evaluate(Chiave,chi with {Money=4,Live=new(Free:3)}).Skill.Contains("可触发"),"use free rolls");
var tin=Sample(8,5,"锡人 山 可露希尔 忍冬 铃兰 奥斯塔","拉普兰德");
tin.Pool.SetElite("铃兰",true);
var cross=coach.Evaluate(Siracusa,tin with {Live=new(Investment:92,Recruits:0)});
Check(cross.Cast=="锡人" && cross.Skill.Contains("+8") && cross.Placement.Contains("第二格"),"cross then recruit");
var hundred=coach.Evaluate(Siracusa,tin with {Live=new(Investment:100,Transfers:new Dictionary<string,string>{{"忍冬","谢拉格"}})});
Check(hundred.Cast=="忍冬" && hundred.Skill.Contains("谢拉格") && hundred.Skill.Contains("+18"),"triple and job");
var almost=Sample(8,5,"锡人 山 忍冬","可露希尔 拉普兰德");
Check(coach.Evaluate(Siracusa,almost).Purchase=="可露希尔" && coach.Evaluate(Siracusa,almost).Cast==null,"enable before charm");
var sar=Sample(9,5,"可露希尔 锡人 山 黍 诗怀雅 拜松","塞雷娅");
var yes=coach.Evaluate(Suzuran,sar with {Live=new(Investment:84,Recruits:3)});
Check(yes.Purchase=="塞雷娅" && yes.Comparison.Contains("单份 92 层，复制后 100") && yes.Placement.Contains("可露希尔"),"copy crosses");
Check(coach.Evaluate(Suzuran,sar with {Live=new(Investment:94,Recruits:3)}).Purchase==null,"solo enough");
Check(coach.Evaluate(Suzuran,sar with {Live=new(Investment:100,Recruits:3)}).Cast=="黍","convert after 100");
Check(coach.Evaluate(Suzuran,sar with {Live=new(Investment:100,Recruits:3),Money=1}).Cast=="诗怀雅","low funds");
Check(coach.Evaluate(Suzuran,Sample(8,5,"诗怀雅 拜松 黍","塞雷娅")).Purchase==null,"no end trigger");
var wind=Sample(8,5,"风絮 诗怀雅 拜松 黍","塞雷娅");
Check(coach.Evaluate(Suzuran,wind with {Live=new(Recruits:5)}).Purchase=="塞雷娅","recruit synergy");
Check(coach.Evaluate(Suzuran,wind with {Live=new(Recruits:0)}).Purchase==null,"low marginal value");
var off=Sample(9,5,"锡人 山 可露希尔 黍 仇白 诗怀雅");
off.Pool.SetElite("仇白",true);
Check(coach.Evaluate(Suzuran,off with { Live=new(Investment:100) }).Cast=="仇白","grade matters");
LiveUnit Unit(string n,int col,int row) => new(new(new(col,row),3,default,[],null),col+10*row,n,null,true,false);
var board=new LiveRoster("test",10,[Unit("空弦",1,1),Unit("华法琳",0,1),Unit("华法琳",2,1),Unit("佩佩",1,0),Unit("渡桥",1,-1)]);
var placed=coach.Evaluate(DurNar,dual with {Live=new(Casts:17,Controls:19,EliteWarfarins:1,Board:board)});
Check(placed.Cast=="空弦" && placed.Placement.Contains("朝左") && placed.Placement.Contains("朝右") &&
    placed.Placement.Contains("朝上"),"facing and bench vision");
var bench=board with {Units=[Unit("空弦",1,1),Unit("华法琳",0,-1),Unit("渡桥",1,-1)]};
Check(coach.Evaluate(DurNar,dual with {Live=new(Board:bench)}).Cast==null,"no bench grants");
Check(coach.Evaluate(DurNar,dual with {Live=new(Board:bench with {Round=9})}).Cast=="空弦","ignore previous round");
Check(coach.Evaluate(Siracusa,Sample(7,4,"忍冬 拉普兰德 W") with {Live=new(Transfers:new Dictionary<string,string>{{"W","叙拉古"}})}).Progress.Contains("叙拉古 3/6"),"job activates");
var amp=Sample(10,5,"空弦 华法琳 华法琳 阿米娅 渡桥 佩佩");
var withAmiya=coach.Evaluate(DurNar,amp with {Live=new(Casts:17,Controls:19,EliteWarfarins:1)});
Check(withAmiya.Comparison.Contains("不用 +44") && withAmiya.Comparison.Contains("给空弦 +79"),"amiya procs per grant");
var rush=Sample(9,5,"可露希尔 锡人 山 诗怀雅","黍");
var triple=coach.Evaluate(Suzuran,rush with {Live=new(Investment:92,Recruits:2)});
Check(triple.Cast=="锡人" && triple.Buy.Contains("先御守") && triple.Buy.Contains("炎 +24"),"tin before shop");
Check(coach.Evaluate(Suzuran,rush with {Live=new(Investment:92),Used=true}).Buy.Contains("炎 +16"),"no phantom triple");
Check(coach.Evaluate(Suzuran,Sample(6,4,"山 锡人 拜松 诗怀雅 仇白","-",10,4)).Upgrade.Contains("可升 5"),"level to unlock third investor");
Check(coach.Evaluate(DurNar,Sample(7,4,"空弦 渡桥 华法琳","华法琳",2)).Buy.Contains("冻结"),"normal cost");
var reduced=coach.Evaluate(DurNar,Sample(7,4,"渡桥","空弦",1) with {Live=new(Vision:150)});
Check(reduced.Purchase=="空弦","vision discount");
// Regression cases raised by players in 0.2.
var tracker=new RunTracker(ops);
tracker.Read(4,new Dictionary<string,int>{{"远见",79}});
Check(tracker.Value("远见")==null,"suppress transient OCR");
tracker.Read(4,new Dictionary<string,int>{{"远见",79}});
Check(tracker.Value("远见")==79 && tracker.Display(5).Contains("R4"),"carry and label");
tracker.Read(5,new Dictionary<string,int>{{"远见",159}});
Check(tracker.Value("远见")==79,"one bad read");
tracker.Reset();
Check(tracker.Value("远见")==null,"new run clears OCR");
var soldPool=Sample(4,3,"慕斯 渡桥").Pool;
Check(tracker.ObserveSale(4,"a",3,["慕斯","渡桥"],1,soldPool,coach.SaleValue)==null,"sale baseline");
Check(tracker.ObserveSale(4,"a",4,["渡桥"],501,soldPool,coach.SaleValue)==null,"one missing frame retained");
Check(tracker.ObserveSale(4,"a",4,["渡桥"],901,soldPool,coach.SaleValue)=="慕斯","two frames and credit confirm");
tracker.ObserveSale(4,"a",3,["慕斯","渡桥"],1001,soldPool,coach.SaleValue);
tracker.ObserveSale(4,"a",3,["渡桥"],1401,soldPool,coach.SaleValue);
Check(tracker.ObserveSale(4,"a",3,["渡桥"],1801,soldPool,coach.SaleValue)==null,"no credit no sale");
Check(tracker.ObserveSale(5,"a",4,["渡桥"],2001,soldPool,coach.SaleValue)==null,"round income not sale");
var promotion=Sample(4,2,"","忍冬 诗怀雅 空弦",0);
Check(tracker.Reward(2,promotion.Shop,false,false),"higher tier row");
Check(!tracker.Reward(3,promotion.Shop,false,false),"regular same tier");
Check(!tracker.Reward(2,promotion.Shop.Take(2).ToArray(),true,false),"incomplete selection");
Check(!tracker.Reward(2,Sample(3,2,"","复奏 锡人 空弦").Shop,true,false),"mixed tiers");
var six=Sample(11,6,"","夕 妮芙 烛煌");
Check(!tracker.Reward(6,six.Shop,false,false) && tracker.Reward(6,six.Shop,true,false),"six needs evidence");
var prize=coach.Evaluate(Suzuran,promotion with {Reward=true});
Check(prize.Purchase=="诗怀雅" && prize.Steps.Length==1 && prize.Steps[0].Contains("免费选"),"free recommendation");
var nolevel=coach.Evaluate(Suzuran,Sample(2,0,"截云",""));
Check(nolevel.Cast=="截云" && nolevel.Skill.Contains("当前本数"),"hold even when level missing");
var early=coach.Evaluate(Suzuran,Sample(1,1,"角峰",""));
Check(early.Cast=="角峰" && early.Steps.First().Contains("角峰"),"early fallback");
Check(coach.Evaluate(Suzuran,Sample(3,2,"角峰 截云","")).Cast=="截云","switch to Yan");
Check(coach.Evaluate(Suzuran,Sample(3,2,"截云","") with {Used=true}).Cast==null,"no second cast");
var countPool=new DeployPoolState();
countPool.SetCount("截云",1);
Check(!RunTracker.RecordCopy(countPool,"截云",1) && countPool.CountOf("截云")==2,"remember pair");
Check(RunTracker.RecordCopy(countPool,"截云",2) && countPool.CountOf("截云")==1 && countPool.IsElite("截云"),"promotion");
var funding=coach.Evaluate(DurNar,Sample(6,4,"慕斯","空弦",2,5));
Check(funding.Sale=="慕斯" && funding.Purchase=="空弦" && funding.Steps[0].Contains("卖慕斯") &&
    funding.Steps[1].Contains("买空弦") && funding.Steps[1].Contains("余 0"),"sell to buy");
var level=coach.Evaluate(DurNar,Sample(6,3,"慕斯","",4,5));
Check(level.Steps[0].Contains("卖慕斯") && level.Steps[1].Contains("升到 4"),"sell to level");
var twoSales=coach.Evaluate(DurNar,Sample(6,4,"慕斯 角峰","空弦",1,5));
Check(twoSales.Steps[0].Contains("收 2 金") && twoSales.Steps[1].Contains("买空弦"),"combine two sales");
var gainAfterUpgrade=coach.Evaluate(Suzuran,Sample(5,2,"截云","",5,5));
Check(gainAfterUpgrade.Steps[0].Contains("升到 3") && gainAfterUpgrade.Skill.Contains("炎 +3"),"upgrade before jieyun");
var funded=coach.Evaluate(DurNar,Sample(6,3,"慕斯 空弦 空弦","空弦",7,5));
Check(funded.Steps[0].Contains("卖") && funded.Steps[1].Contains("升到") && funded.Steps[2].Contains("买空弦") && funded.Steps[3].Contains("三选一"),"sale upgrade merge");
var dry=coach.Evaluate(DurNar,Sample(6,4,"慕斯","空弦",1,5));
Check(!dry.Steps.Any(s=>s.Contains("卖")) && dry.Steps.First().Contains("冻结"),"no partial liquidation");
var priced=coach.Evaluate(DurNar,Sample(6,4,"温蒂","空弦",0,5));
Check(priced.Steps[0].Contains("收 3 金"),"fixed resale value");
var protectedUnit=coach.Evaluate(DurNar,Sample(6,4,"慕斯","空弦",2,5) with {Live=new(Board:
    new LiveRoster("m",6,[Unit("慕斯",1,1)]))});
Check(protectedUnit.Sale==null && protectedUnit.Purchase==null,"protect field");
var donated=coach.Evaluate(Suzuran,Sample(5,3,"诗怀雅 慕斯","风絮",2,5));
Check(donated.Steps.First().Contains("诗怀雅") && donated.Steps.All(step=>!step.Contains("卖慕斯")),"use coin before sale");
bans.SetBans(valid);
Check(coach.Rank().All(x=>!x.Viable),"no automatic fallback");
bans.ClearBans();
var rng = new Random(1212);
int turns=0;
foreach(var id in Enum.GetValues<Route>())
for(int r=1;r<=15;r++)
{
    var result=coach.Evaluate(id,Sample(r,Math.Min(6,1+r/2)));
    Check(result.Direction.Length>0 && result.Skill.Length>0 && result.Upgrade.Length>0,"turn covered");
    for(int i=0;i<12;i++)
    {
        var hand=valid.OrderBy(_=>rng.Next()).Take(9).ToArray();
        var shelf=valid.OrderBy(_=>rng.Next()).Take(6).ToArray();
        bans.SetBans(valid.OrderBy(_=>rng.Next()).Take(i).ToArray());
        var turn=Sample(r,1+rng.Next(6),string.Join(' ',hand),string.Join(' ',shelf),rng.Next(13),rng.Next(10));
        var advice=coach.Evaluate(id,turn);
        Check(advice.Purchase==null || shelf.Contains(advice.Purchase) && !bans.IsBanned(advice.Purchase),"shelf");
        Check(advice.Sale==null || hand.Contains(advice.Sale) && !bans.IsBanned(advice.Sale) && advice.Sale!=advice.Cast && advice.Sale!=advice.Purchase,"sale");
        Check(advice.Cast==null || hand.Contains(advice.Cast) && !bans.IsBanned(advice.Cast),"skill");
        turns++;
    }
    bans.ClearBans();
}


if (args.Length==2)
{
    using var reader=new StackReader(args[0],ops.SelectMany(o=>o.CoreCovenants.Concat(o.AdditionalCovenants)));
    foreach(var path in Directory.GetFiles(args[1],"*.bmp"))
    {
        var pixels=BmpPixels.TryRead(File.ReadAllBytes(path))!;
        var layers=reader.Read(pixels);
        switch(Path.GetFileName(path))
        {
            case "ursus-round9-information-hud.bmp" or "hud960.bmp" or "hud1600.bmp" or "hud1920.bmp" or "hud2000.bmp":
                Check(layers.GetValueOrDefault("坚守")==23 && layers.GetValueOrDefault("迅捷")==15 &&
                    layers.GetValueOrDefault("灵巧")==12 && layers.GetValueOrDefault("谢拉格")==10,"HUD round 9"); break;
            case "palace-round4-expanded-board.bmp":
                Check(layers.GetValueOrDefault("坚守")==2 && layers.GetValueOrDefault("谢拉格")==1,"HUD round 4"); break;
            case "palace-round1-enemy-panel.bmp" or "shop-closure-round1-1600x1024.bmp":
                Check(layers.Count==0,"no stacks on hidden HUD"); break;
        }
        Console.WriteLine($"{Path.GetFileName(path)} {string.Join(", ",layers.Select(p=>p.Key+p.Value))}");
    }
}
Console.WriteLine($"PASS: {total} assertions, 75 route/round pairs, {turns} mixed states.");
