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
if(args.Length>=3 && args[1]=="--video")
{
    await ShopReplay.Run(args,valid);
    return;
}
// Optional real OCR fixture run. Use 24-bit BMP copies of the three single_player screenshots.
if (args.Length == 3 && args[1] == "--solo")
{
    var dataDir=Path.GetFullPath(args[0]);
    var labels=JsonDocument.Parse(File.ReadAllText(Path.Combine(dataDir,"covenants.json")))
        .RootElement.GetProperty("covenants").EnumerateArray().ToArray();
    List<string> Names(bool core)=>labels.Where(c=>(c.GetProperty("bondType").GetString()=="SEASON")==core)
        .Select(c=>c.GetProperty("name").GetString()!).ToList();
    using var engine=new MaaOcrEngine(dataDir);
    var strategy=new HongxueCompanion.Core.GameModes.GarrisonProtocol.GarrisonOcrStrategy();
    var detector=new InformationScreenDetector(engine,strategy);
    byte[] Frame(string file)=>File.ReadAllBytes(Path.Combine(args[2],file+".bmp"));
    foreach (var (file,n,expected,clipped) in new[] {
        ("single_player1.png",8,10,false),("single_player2.png",10,10,true),
        ("single_player2_scrolled.png",10,16,false),("image.webp",10,10,true)})
    {
        if (file=="image.webp" && !File.Exists(Path.Combine(args[2],file+".bmp"))) continue;
        var data=Frame(file);
        using var pix=BanScreenPixels.Load(data)!;
        int w=pix.Width,h=pix.Height;
        Check(await detector.IsOpeningScreenAsync(data,w,h),file+" title");
        var scan=await BanCovenantReader.ReadAsync(engine,strategy,data,w,h,Names(true),Names(false));
        var side=SoloOpening.VisibleSide(pix);
        Console.WriteLine($"{file} {side} core={scan.Core.Count} additional={scan.Additional.Count} scroll={scan.NeedsScroll}");
        Check(scan.Core.Count==n && scan.Additional.Count==expected && scan.NeedsScroll==clipped,file+" labels");
        Check(side==SoloSide.Left && side==SoloOpening.Selection(scan.Core,w),file+" group");
        // Mirror only the core panel in memory to test actual right-side pixel detection.
        int pitch = (w*3+3)&~3, start = BitConverter.ToInt32(data,10);
        var flipped = data.ToArray();
        for(int y=h*13/100;y<h*65/100;y++)
        {
            int row = start + (h-1-y)*pitch;
            for(int x=0;x<w*70/100;x++)
                Buffer.BlockCopy(data,row+3*(w*70/100-1-x),flipped,row+3*x,3);
        }
        using var mirror=BanScreenPixels.Load(flipped)!;
        Check(SoloOpening.VisibleSide(mirror)==SoloSide.Right,file+" right-side highlight");
        if (file=="image.webp")
            Check(scan.Core.Where(c=>!c.IsBanned).Select(c=>c.Name).ToHashSet()
                .SetEquals(["维多利亚","伊比利亚","卡西米尔","萨尔贡","叙拉古"]),"user opening");
    }

    if (File.Exists(Path.Combine(args[2],"coop.bmp")))
    {
        var data=Frame("coop");
        using var pix=BanScreenPixels.Load(data)!;
        var scan=await BanCovenantReader.ReadAsync(engine,strategy,data,pix.Width,pix.Height,Names(true),Names(false));
        Check(!SoloOpening.Grouped(scan.Core,pix.Width) && scan.Core.Count==8 && scan.Core.All(c=>!c.IsBanned)
            && scan.Additional.Where(c=>c.IsBanned).Select(c=>c.Name).ToHashSet().SetEquals(["迅捷","不屈"]),
            "co-op is not a solo choice");
    }

    // Mask the lower row of the same game for the first capture. The upstream top
    // and scrolled fixture files come from different games and must never be fused.
    var lower=Frame("single_player2_scrolled.png");
    var upper=lower.ToArray();
    int stride=(BitConverter.ToInt32(upper,18)*3+3)&~3;
    Check(BitConverter.ToInt16(upper,28)==24 && BitConverter.ToInt32(upper,22)==1080,"fixture format");
    Array.Clear(upper,BitConverter.ToInt32(upper,10),stride*220);
    var analyzer=new BanScreenAnalyzer(()=>Task.FromResult<byte[]?>(upper),engine,strategy,
        new EnemyRecognizer(engine,strategy,new BossDataService()),ops,Names(true),Names(false));
    int scrolls=0;
    BanScreenResult? saved=null;
    string? failure=null;
    analyzer.AnalysisCompleted+=v=>saved=v;
    analyzer.AnalysisFailed+=v=>failure=v;
    analyzer.ScrollInformationPanelAsync=()=>{scrolls++;return Task.FromResult<(byte[]?,bool)>((lower,true));};
    await analyzer.RunAnalysisAsync(false);
    Check(failure==null && saved?.SelectedGroup==SoloSide.Left && saved.AdditionalCovenants.Count==16 &&
        scrolls==1,"two-frame OCR "+failure);
    var before=saved!;
    Check(analyzer.SwitchSoloGroup(SoloSide.Right) && saved!.SelectedGroup==SoloSide.Right &&
        saved.CoreCovenants.All(c=>before.CoreCovenants.Single(b=>b.Name==c.Name).IsBanned!=c.IsBanned)
        && saved.AdditionalCovenants.SequenceEqual(before.AdditionalCovenants) && scrolls==1,"flip without re-scroll");
    Check(analyzer.SwitchSoloGroup(SoloSide.Left) && !analyzer.SwitchSoloGroup(SoloSide.Left),"return to original");
    Console.WriteLine($"PASS: {total} solo OCR assertions");
    return;
}
Turn Sample(int round,int level,string hand="",string shelf="",int? money=9,int? cost=5)
{
    DeployPoolState pool = new();
    foreach(var n in hand.Split(' ',StringSplitOptions.RemoveEmptyEntries)) pool.SetCount(n,pool.CountOf(n)+1);
    return new(round,level,money,cost,pool,shelf.Split(' ',StringSplitOptions.RemoveEmptyEntries)
        .Select(n=>new ShopItem{Name=n}).ToArray());
}
Fit Rank(Route id) => coach.Rank().Single(f=>f.Route==id);
{
    var first = Sample(4,2,"镜匠 镜匠","镜匠",7,5);
    var up = coach.Evaluate(Reprise,first);
    Check(up.WillLevel && up.Purchase=="镜匠" && up.Steps[0].Contains("升到"),"double reward budget");
    var tight = coach.Evaluate(Reprise,first with {Money=6});
    Check(!tight.WillLevel && tight.Purchase=="镜匠","reserve last copy");
    var later = coach.Evaluate(Reprise,first with {Used=true});
    Check(later.Purchase==null && later.Steps.First().Contains("冻结"),"save second merge");
    Check(coach.Evaluate(Reprise,first with {Used=true,Pressure=true}).Purchase=="镜匠","survival override");
    Check(coach.Evaluate(Reprise,first with {Used=true,Reward=true,Money=0}).Purchase=="镜匠","free offer");
    Check(coach.Evaluate(Reprise,Sample(3,2,"星极","星极",3)).Purchase=="星极","two copy operator");
    Check(coach.Follow(Sample(2,2,"复奏"),null)!=Reprise,"operator is not a strategy");
    var snapshot=new AlphaSnapshot("band_bonus",3,2,4,7,0,1,false,null,
        [new("镜匠",false,true),new("镜匠",false,false),new("角峰",true,true)],
        [new("镜匠",2),new("奥斯塔",3),new("复奏",3)],new Dictionary<string,int>{{"精准",6}},[],[],[],[],false);
    Check(AlphaBridge.Describe(snapshot,new("sell",1,0))=="","protect pair");
    Check(AlphaBridge.Describe(snapshot,new("sell",2,0))=="","protect elite");
    Check(AlphaBridge.Describe(snapshot,new("buy",4,1))=="","ignore bad slot");
    Check(AlphaBridge.Describe(snapshot,new("level",-1,1))=="","reject unaffordable level");
    if(args is ["--alpha",var folder])
    {
        var answer=await AlphaBridge.Query(folder,snapshot,CancellationToken.None);
        Console.WriteLine(answer);
        Check(answer.Contains("买镜匠"),"live Alpha-Ark base inference");
        string reward=await AlphaBridge.Query(folder,snapshot with {Reward=true,Money=0},CancellationToken.None);
        Console.WriteLine(reward);
        Check(reward.Contains("免费选") && !reward.Contains("买镜匠"),"discard earlier reply");
        return;
    }
}
ReversalCases.Run(coach,bans,Check);
Check(coach.Rank().Length==8 && coach.Rank().All(x=>x.Viable),"all available");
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
// Adaptive play and per-round overrides.
{
    Check(coach.Follow(Sample(6,4,"车尔尼 折光 黑键"),null,DurNar)==Quintus,"follow a distinct Quintus branch");
    var yanRun=Sample(5,3,"拜松 截云 诗怀雅");
    Check(coach.Follow(yanRun,null,DurNar)==Suzuran,"follow actual Yan cards");
    Check(coach.Follow(yanRun,DurNar)==DurNar,"keep explicit lock");
    Check(coach.Follow(Sample(2,1,"镜匠"),null,DurNar)==DurNar,"no route switch from one flex pick");
    Check(coach.Follow(Sample(7,4,"忍冬 拉普兰德 奥斯塔"),null,Suzuran,true)==Siracusa,"switch between charm builds");
    foreach(var r in Enum.GetValues<Route>())
    {
        var first=coach.Evaluate(r,Sample(1,1,"","镜匠 卡达"));
        Check(first.Offer=="镜匠","early blocker "+r+" got "+first.Offer);
    }
    Check(coach.Evaluate(Suzuran,Sample(2,2,"拜松","镜匠 截云")).Offer=="截云","ranged behind frontline");
    var decisions=Decisions.Empty();
    decisions.Purchase("截云","镜匠");
    var changed=coach.Evaluate(Suzuran,Sample(2,2,"截云","镜匠 角峰") with {Live=new(Actions:decisions)});
    Check(changed.Offer!="镜匠" && !changed.Targets.Contains("镜匠") && changed.Cast=="截云","change shop and keep current charm");
    decisions.Sale("锡人");
    var abandon=coach.Evaluate(Suzuran,Sample(6,4,"截云 山 可露希尔","锡人") with {Live=new(Actions:decisions)});
    Check(abandon.Offer==null && !abandon.Targets.Contains("锡人") && abandon.Direction.Contains("暂停"),"no buyback after abandoning investment");
    decisions.OtherTargets.Add("截云");
    Check(coach.Evaluate(Suzuran,Sample(3,2,"截云 拜松") with {Live=new(Actions:decisions)}).Cast=="拜松","alternate target");
    Check(coach.Evaluate(Suzuran,Sample(3,2,"截云 拜松","镜匠") with {Live=new(Actions:Decisions.Empty())}).Offer=="镜匠","fresh round releases passes");
}
// Compare identical cards before and after a passive breakpoint.
{
    var stacks=new Dictionary<string,int>{{"灵巧",39}};
    var t39=Sample(8,5,"黍 仇白 华法琳 拜松 镜匠") with {Live=new(Stacks:stacks)};
    var lineup=new LiveRoster("m",8,[Unit("黍",0,0),Unit("仇白",1,0),Unit("华法琳",2,0),Unit("拜松",3,0),Unit("镜匠",1,-1)]);
    var bench39=t39 with {Live=new(Stacks:stacks,Board:lineup)};
    var low=coach.Evaluate(Suzuran,bench39);
    Check(low.Cast=="仇白" && low.Skill.Contains("跨 40"),"normal mirror on bench "+low.Skill);
    var capped=coach.Evaluate(Suzuran,t39 with {Live=new(Stacks:new Dictionary<string,int>{{"灵巧",40}},Board:lineup)});
    Check(capped.Cast=="黍","after haste threshold "+capped.Skill);
    var onField=coach.Evaluate(Suzuran,t39 with {Live=new(Stacks:stacks,Board:lineup with {Units=[..lineup.Units.Take(4),Unit("镜匠",4,0)]})});
    Check(onField.Cast=="黍" && onField.Power.Contains("39 → 40"),"deployed mirror "+onField.Skill+onField.Power);
    t39.Pool.SetElite("镜匠",true);
    var elite39=coach.Evaluate(Suzuran,bench39);
    Check(elite39.Cast=="黍" && elite39.Power.Contains("39 → 40"),"elite mirror works from bench, only once");
    var swiftOffer=coach.Evaluate(Siracusa,Sample(8,5,"忍冬","W") with {Live=new(Speed:28)});
    Check(swiftOffer.Offer=="W" && swiftOffer.Power.Contains("迅捷 +12"),"complete swift through shop");
    var swiftEnd=coach.Evaluate(Siracusa,Sample(8,5,"忍冬 W") with {Live=new(Speed:28)});
    Check(swiftEnd.Power.Contains("28 → 40") && !swiftEnd.Skill.Contains("跨 40"),"no duplicate credit for swift");
    // At 33, Qiu Bai gives six (39) while the transferred Degenbrecher gives eight (41).
    var trans=coach.Evaluate(Suzuran,Sample(8,5,"黍 锏 仇白") with {Live=new(Stacks:new Dictionary<string,int>{{"灵巧",33}},Transfers:new Dictionary<string,string>{{"锏","灵巧"}})});
    Check(trans.Cast=="锏" && trans.Skill.Contains("跨 40"),"job adds effective combat layers "+trans.Skill);
    var partner=coach.Evaluate(Suzuran,Sample(8,5,"截云","灰喉") with {Live=new(Stacks:new Dictionary<string,int>{{"精准",50}})});
    Check(partner.Offer=="灰喉" && partner.Power.Contains("开 2精准"),"activate accumulated precision "+partner.Power);
}
// Board history with unlocated members, duplicate samples, delayed wallet and merges.
{
    var ledger=new RunTracker(ops);
    var sp=Sample(4,2,"慕斯 渡桥").Pool;
    LiveRoster Scene(long tick,bool missing=true,bool own=true)
    {
        LiveUnit[] units=missing?[Unit("渡桥",1,0)]:[Unit("渡桥",1,0),Unit("慕斯",0,-1)];
        return new LiveRoster("m",4,units){
            Unlocated=missing?[new FieldMemoryLocation(1,"慕斯",new FieldSlot(0,-1))]:[],
            Observations=[new FieldObservation(Guid.Empty,new SampleFrame(DateTimeOffset.FromUnixTimeMilliseconds(tick),"",[]),"m",4,units,[]){PersonalBoard=own}]};
    }
    int Seen(long tick,int? money,bool missing=true,bool own=true)=>ledger.ObserveBoard(Scene(tick,missing,own),money,sp,coach.SaleValue).Count;
    Check(Seen(1,3,false)==0 && Seen(500,3)==0 && Seen(900,4)==0 && Seen(900,4)==0 && Seen(1200,4)==1,"unlocated sale with late credit");
    ledger.Reset();
    Check(Seen(1,3,false)==0 && Seen(500,4)==0 && Seen(800,4,false)==0 && Seen(1300,4,true,false)==0 && Seen(2000,4)==0,"transient missing or enemy");
    ledger.Reset();
    Check(Seen(1,null,false)==0 && Seen(500,null)==0 && Seen(1200,null)==0 && Seen(1800,null)==0 && Seen(2300,null)==0 && Seen(3000,null)==0 && ledger.Missing.Contains("慕斯"),"lost without wallet stays pending");
    ledger.Reset();
    IReadOnlyList<RunTracker.Sold> Observe(long tick,int funds,params string[] names)=>ledger.ObserveSales(4,"m",funds,names,tick,sp,coach.SaleValue);
    Observe(1,2,"慕斯","渡桥"); Observe(401,3,"渡桥");
    Check(Observe(1000,0,"渡桥","截云") is [{Name:"慕斯"}],"confirmed credit spent immediately");
    ledger.Reset();
    Check(Seen(1,3,false)==0 && Seen(500,4)==0 && Seen(700,4,true,false)==0 && Seen(1000,4)==1,"count only personal observations");
    ledger.Reset();
    sp.SetCount("慕斯",2);
    Observe(1,2,"慕斯","慕斯","渡桥"); Observe(501,3,"慕斯","渡桥");
    Check(Observe(801,3,"慕斯","渡桥") is [{Name:"慕斯",Count:1}],"sell one of two");
    ledger.Reset();
    Observe(1,2,"慕斯","慕斯","渡桥"); Observe(501,2,"慕斯","渡桥");
    Check(Observe(801,2,"慕斯","渡桥").Count==0,"merge is not a sale");
    ledger.Reset();
    sp.SetCount("慕斯",1); sp.SetCount("铸铁",1);
    Observe(1,2,"慕斯","渡桥","铸铁"); Observe(500,3,"渡桥","铸铁"); Observe(900,5,"渡桥");
    Check(Observe(1400,5,"渡桥").Count==2,"two sales with different prices");
}
// QuinCoach 0.5. Equipment uses the same catalogue and money as the sidebar.
{
    var equipment=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"equipment.json")))
        .RootElement.GetProperty("equipment").Deserialize<Equipment[]>()!;
    var bot=new RunCoach(ops,bans,equipment);
    Turn Store(Turn turn,string name,int price)=>turn with {Shop=[..turn.Shop,new ShopItem{Name=name,Price=price}]};
    var second=bot.Evaluate(Suzuran,Sample(5,3,"截云","折光"));
    Check(second.Purchase=="折光" && second.ShopImpact.Contains("开 2精准") && second.ShopImpact.Contains("精准 +3"),"two without OCR "+second.ShopImpact);
    var third=bot.Evaluate(Suzuran,Sample(6,4,"截云 折光","伺夜"));
    Check(third.Purchase=="伺夜" && third.ShopImpact.Contains("开 3精准") && third.ShopImpact.Contains("30%") && third.ShopImpact.Contains("上限"),"third with production "+third.ShopImpact);
    var ongoing=bot.Evaluate(Suzuran,Sample(8,5,"截云 折光 伺夜","迷迭香"));
    Check(ongoing.Purchase=="迷迭香" && ongoing.ShopImpact.Contains("精准 +10") && !ongoing.ShopImpact.Contains("开 4精准"),"farm existing bond");
    var noShop=bot.Evaluate(Suzuran,Sample(4,2,"截云"));
    Check(noShop.Formation.Contains("开 2精准") && noShop.Formation.Contains("折光"),"find sources without shelf");
    var held=Sample(7,4,"截云 折光 华法琳","灰喉") with {Live=new(Board:new LiveRoster("m",7,[Unit("截云",0,0),Unit("折光",0,-1)]))};
    var here=bot.Evaluate(Suzuran,held);
    Check(here.Formation.Contains("已有折光") && !here.ShopImpact.Contains("开 2精准"),"use bench first");
    var moved=bot.Evaluate(Suzuran,held with {Live=held.Live! with {Locations=new Dictionary<string,bool>{{"折光",true}}}});
    Check(moved.ShopImpact.Contains("开 3精准"),"manual deployment overrides bench "+moved.ShopImpact);
    var reversed=bot.Evaluate(Suzuran,held with {Live=held.Live! with {Locations=new Dictionary<string,bool>{{"截云",false}}}});
    Check(!reversed.ShopImpact.Contains("开 2精准"),"manual bench overrides field");
    var duplicate=bot.Evaluate(Suzuran,Sample(5,3,"截云 截云","折光"));
    Check(duplicate.ShopImpact.Contains("开 2精准") && !duplicate.ShopImpact.Contains("开 3精准"),"different names only");
    var transfer=bot.Evaluate(Suzuran,Sample(6,4,"截云 拜松","折光") with {Live=new(Transfers:new Dictionary<string,string>{{"拜松","精准"}})});
    Check(transfer.ShopImpact.Contains("开 3精准"),"transfer changes next count");
    var weight=Sample(8,5,"华法琳 卡达 渡桥 寒檀","仇白 黍") with {Live=new(Vision:78,Stacks:new Dictionary<string,int>{{"灵巧",46}})};
    var economy=bot.Evaluate(Suzuran,weight);
    var tempo=bot.Evaluate(Suzuran,weight with {Pressure=true});
    Console.WriteLine("vs "+economy.Offer+" / "+tempo.Offer+" "+economy.ShopImpact);
    Check(economy.ShopImpact.Contains("每层仍加 1 攻速") && economy.ShopImpact.Contains("整十可得 2 金"),"ongoing speed versus economy");
    Check(economy.Offer=="黍" && tempo.Offer=="仇白","pressure favors fight over next discount");
    Check(bot.Evaluate(DurNar,Sample(11,6,"蕾缪安 空弦 华法琳")).Formation.Contains("蕾缪安 · 精准、迅捷"),"late scaling");
    var gearCase=Store(Sample(8,5,"空弦 华法琳","",5),"萨尔贡浓茶",2);
    var tea=bot.Evaluate(DurNar,gearCase);
    Check(tea.EquipmentPurchase=="萨尔贡浓茶" && tea.Gear.Contains("空弦") && tea.Steps.Any(s=>s.Contains("余 3 金")),"sp equipment "+tea.Gear);
    var unknown=bot.Evaluate(DurNar,Store(Sample(8,5,"空弦 华法琳"),"萨尔贡浓茶",0));
    Check(unknown.EquipmentPurchase==null && unknown.Gear.Contains("核价"),"zero price unknown");
    var preserve=bot.Evaluate(Suzuran,Store(Sample(6,3,"截云","折光",8,5),"精准狙击镜",3));
    Check(preserve.Purchase=="折光" && preserve.WillLevel && preserve.EquipmentPurchase==null,"upgrade budget");
    var skip=bot.Evaluate(Chiave,Store(Sample(5,2,"伺夜","",4),"动能单手弩",2));
    Check(skip.EquipmentPurchase==null,"low roll budget");
    var defense=bot.Evaluate(Suzuran,Store(Store(Sample(5,3,"拜松 截云","",4) with {Pressure=true},"精准狙击镜",2),"坚守盾牌",2));
    Check(defense.EquipmentPurchase=="坚守盾牌" && defense.Gear.Contains("拜松"),"pressure tank");
    Check(bot.Evaluate(Suzuran,Store(Sample(11,5,"夕 截云"),"精打细算玩偶",2)).EquipmentPurchase==null,"late economy");
    Check(bot.Evaluate(Siracusa,Store(Sample(10,5,"伺夜 伺夜"),"拟态物质",3)).Gear.Contains("伺夜"),"merge gear");
    Check(bot.Evaluate(Siracusa,Store(Sample(10,5,"伺夜"),"变形同构体",3)).EquipmentPurchase==null,"no assumed transfer");
    Check(bot.Evaluate(DurNar,Store(gearCase with {Reward=true},"博士投影",1)).Gear=="","reward gate");
    // A missing name on an occupied slot can be recovered briefly. Never add a missing slot.
    var stabilizer=new CoachRoster();
    LiveRoster ReadScene(int ms,LiveUnit[] units,bool own=true)
    {
        var snap=new FieldObservation(Guid.Empty,new SampleFrame(DateTimeOffset.FromUnixTimeMilliseconds(ms),"",[]),"m",7,units,[]){PersonalBoard=own};
        return new("m",7,units){Observations=[snap]};
    }
    var knownUnit=Unit("截云",1,1);
    var unidentified=knownUnit with {Name=null,Final=false};
    stabilizer.Display(ReadScene(100,[knownUnit]),held.Pool);
    Check(stabilizer.Display(ReadScene(800,[unidentified]),held.Pool)!.Units[0].Name=="截云","short flicker");
    Check(stabilizer.Display(ReadScene(900,[unidentified],false),held.Pool)==null,"no enemy board");
    Check(stabilizer.Display(ReadScene(1100,[unidentified with {Id=7}]),held.Pool)!.Units[0].Name==null,"same slot different unit");
    Check(stabilizer.Display(ReadScene(1200,[unidentified]),new DeployPoolState())!.Units[0].Name==null,"manual removal wins");
    Check(stabilizer.Display(ReadScene(2900,[unidentified]),held.Pool)!.Units[0].Name==null,"expire previous identity");
    Check(stabilizer.Display(ReadScene(3000,[]),held.Pool)!.Units.Count==0,"never fabricate occupancy");
    var repeat=bot.Evaluate(Suzuran,Sample(6,4,"截云 雪猎","雪猎"));
    Check(repeat.Purchase=="雪猎" && repeat.ShopImpact.Contains("精准 +4") && !repeat.ShopImpact.Contains("开 3精准"),"repeat procurement");
    var faced=bot.Evaluate(Suzuran,Sample(6,4,"截云 折光","灰喉") with {Live=new(Locations:new Dictionary<string,bool>{{"截云",true}})});
    Check(faced.Formation.Contains("已有折光"),"only manual card deployed");
    var home=bot.Evaluate(Suzuran,Sample(6,4,"截云 折光","灰喉") with {Live=new(Locations:new Dictionary<string,bool>{{"截云",false},{"折光",false}})});
    Check(!home.ShopImpact.Contains("开 3精准"),"zero deployed");
    var missingPrice=bot.Evaluate(DurNar,Store(Sample(7,4,"空弦 华法琳","",null),"可靠怀表",2));
    Check(missingPrice.EquipmentPurchase==null && missingPrice.Gear.Contains("余额"),"no spend for missing wallet");
    var sameBudget=bot.Evaluate(DurNar,Store(Sample(7,4,"空弦 华法琳","折光",5,5),"萨尔贡浓茶",2));
    Check(sameBudget.Purchase=="折光" && sameBudget.EquipmentPurchase=="萨尔贡浓茶" && sameBudget.Steps.Last().Contains("余 0"),"integrated debit");
    var matching=bot.Evaluate(Suzuran,Store(Sample(11,6,"夕","",4) with {Live=new(GearPairs:new Dictionary<string,string>{{"夕","精准"}})},"变形同构体",3));
    Check(matching.EquipmentPurchase=="变形同构体" && matching.Gear.Contains("转精准"),"matching partner gear");
    var book=new CoachPurchases();
    Check(book.Credit(4,["截云"],true).Length==1 && book.Credit(4,["截云"],false).Length==0 && book.Total==1,"board first");
    Check(book.Credit(4,["截云","拜松"],false).Length==2 && book.Credit(4,["截云","截云","拜松"],true).Length==0 && book.Total==3,"two sources with copies");
    Check(book.Credit(4,["截云","截云","拜松"],true).Length==0,"same frame");
    Check(book.Credit(5,["截云"],true).Length==1 && book.Total==1 && book.Credit(4,["拜松"],true).Length==0,"reset and old events");
    book.Reset();
    Check(book.Total==0,"purchase journal reset");
}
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


// QuinCoach 0.6: replay transaction order independently of WPF event scheduling.
{
    var timeline=new RunHistory();
    var t6=new RunTracker(ops);
    var bag=new DeployPoolState();
    var ownership=new DeployOwnership(bag);
    var origin=DateTimeOffset.FromUnixTimeMilliseconds(10_000);
    LiveRoster At(int tick,params LiveUnit[] units)
    {
        var frame=new FieldObservation(Guid.Empty,new SampleFrame(origin.AddMilliseconds(tick),"",[]),"map",4,units,[]){PersonalBoard=true};
        return new("map",4,units){Observations=[frame]};
    }
    var one=Unit("截云",0,-1);
    var two=Unit("截云",1,-1);
    var witness=new CoachPurchases();
    var named=new ShopItem{Name="截云",Price=3,OcrRegion=(.1,.7,.08,.04)};
    var kept=new ShopItem{Name="拜松",Price=3,OcrRegion=(.25,.7,.08,.04)};
    Check(witness.Witness(At(1),[named,kept],8)==null &&
        witness.Witness(At(400,one),[kept],5)==null && witness.Witness(At(400,one),[kept],5)==null &&
        witness.Witness(At(800,one),[kept],5)?.Name=="截云","recover shop miss from stable bench and debit");
    Check(witness.Credit(4,["截云"],false).Length==0 && witness.Credit(4,["截云"],true).Length==0 &&
        witness.Total==1,"deduplicate late receipts from both sources");
    witness.Reset();
    witness.Witness(At(1),[named,kept],8);
    witness.Witness(At(400,one),[kept],7);
    Check(witness.Witness(At(800,one),[kept],7)==null && witness.Total==0,"wrong debit is not a purchase");
    witness.Reset();
    witness.Witness(At(1),[named,kept],8);
    witness.Witness(At(400,one),[kept],5);
    Check(witness.Witness(At(800),[kept],5)==null && witness.Total==0,"transient unit rejected");
    witness.Reset();
    var otherCard=new ShopItem{Name="铃兰",Price=3,OcrRegion=(.4,.7,.08,.04)};
    var otherUnit=Unit("铃兰",1,-1);
    witness.WitnessBatch(At(1),[named,kept,otherCard],8);
    witness.WitnessBatch(At(400,one,otherUnit),[kept],2);
    Check(witness.WitnessBatch(At(800,one,otherUnit),[kept],2)?.Names.Length==2 &&
        witness.Credit(4,["截云","铃兰"],false).Length==0,"batch purchase no late duplicates");
    witness.Reset();
    witness.WitnessBatch(At(1),[named,kept,otherCard],8);
    witness.WitnessBatch(At(200,one),[kept,otherCard],5);
    witness.WitnessBatch(At(280,one,otherUnit),[kept],2);
    Check(witness.WitnessBatch(At(480,one,otherUnit),[kept],2)?.Names.Length==2 &&
        witness.Total==2,"a second transaction within 80ms preserves both purchases");
    var solo=At(100,one);
    ownership.Observe(new(solo.Observations[0],solo.Units));
    Check(ownership.CoachPurchase("截云",origin,4,Guid.Empty).Changed && bag.CountOf("截云")==1,"field before debit");
    var pair=At(600,one,two);
    ownership.Observe(new(pair.Observations[0],pair.Units));
    ownership.CoachPurchase("截云",origin.AddMilliseconds(450),4,Guid.Empty);
    Check(bag.CountOf("截云")==2 && !bag.FieldCopies.ContainsKey("截云"),"late second acknowledgement");
    timeline.Record("买入",4,6,bag,pair,t6,new Dictionary<string,bool>());
    Check(ownership.CoachPurchase("截云",origin.AddSeconds(2),4,Guid.Empty).Promoted &&
        bag.CountOf("截云")==1 && bag.IsElite("截云"),"third purchase merges once");
    timeline.Record("晋升",4,3,bag,solo,t6,new Dictionary<string,bool>());
    Check(!timeline.Record("无变化",4,3,bag,solo,t6,new Dictionary<string,bool>()),"deduplicate frames");
    var loaded6=RunHistory.Load(timeline.Export());
    Check(loaded6.Length==2 && loaded6[0].State.Counts["截云"]==2 && loaded6[1].State.Counts["截云"]==1 &&
        loaded6[1].State.Elite.Contains("截云") && loaded6[0].State.Cells[0].Reserve,"snapshot playback immutable");
    Check(!timeline.Export().Contains("Image"),"no image data");
    timeline.Clear();
    Check(timeline.Entries.Count==0,"history cleared");
    var stable6=new CoachRoster();
    stable6.Display(At(10),bag);
    stable6.Purchased("截云",3,origin.AddMilliseconds(50));
    var blank=one with {Name=null,Final=false};
    Check(stable6.Display(At(200,blank),bag)!.Units[0].Name=="截云","unique new bench from purchase");
    Check(stable6.Display(At(300,one with {Manual=true,Name="慕斯"}),bag)!.Units[0].Name=="慕斯","manual wins");
    stable6.Reset();stable6.Display(At(10),bag);stable6.Purchased("截云",3,origin);
    Check(stable6.Display(At(200,blank,two with {Name=null,Final=false}),bag)!.Units.All(u=>u.Name==null),"ambiguous batch stays unknown");
    t6.ObserveBoard(solo,2,bag,coach.SaleValue);
    var moved=one with {Mark=one.Mark with { Slot=new(1,1) }};
    Check(t6.ObserveBoard(At(350,moved),3,bag,coach.SaleValue).Count==0 &&
        t6.BoardChanges.Any(a=>a.Contains("移动")) && t6.Missing.Count==0,"move is not sale");
    var missing=At(550);
    t6.ObserveBoard(missing,3,bag,coach.SaleValue);
    Check(t6.Missing.Contains("截云"),"missing review");
    t6.ObserveBoard(At(700,moved),3,bag,coach.SaleValue);
    Check(t6.Missing.Count==0 && t6.BoardChanges.Any(a=>a.Contains("重新定位")),"recovered");
    t6.ResetBoard();
    t6.ObserveSales(4,"map",1,["截云"],100,bag,coach.SaleValue);
    t6.ObserveSales(4,"map",2,[],300,bag,coach.SaleValue,new HashSet<string>{"截云"});
    Check(t6.ObserveSales(4,"map",2,[],600,bag,coach.SaleValue,new HashSet<string>{"截云"}).Count==0,"visual veto");
    var hud6=new CovenantScan(new(){{"精准",0}},new(){{"精准",2}});
    t6.Update(4,hud6);
    Check(t6.Value("精准")==null && t6.Tiers(4).Count==0,"wait for stable zero");
    t6.Update(4,hud6);
    Check(t6.Value("精准")==0 && t6.Tiers(4)["精准"]==2 && t6.Tiers(5).Count==0,"confirm zero & tier");
    var now6=coach.Evaluate(Suzuran,Sample(6,4,"截云","折光") with {Live=new(){HudTiers=t6.Tiers(4)}});
    Check(!now6.ShopImpact.Contains("开 2精准") && !now6.ShopImpact.Contains("开 3精准"),"HUD already activated");
    t6.Update(4,new([],[],true));
    Check(t6.Tiers(4).Count==0 && t6.Display(4).Contains("上次") && t6.Display(4).Contains("联防"),"blocked invalidates tier");
    t6.Update(5,hud6);t6.Update(4,hud6);
    Check(t6.Tiers(5).Count==0,"no stale cross-round vote");
}

// Session boundaries and the same batch edits used by the roster buttons.
{
    var bag=new DeployPoolState { FieldCount=6 };
    var inventory=new CoachInventory();
    var ownership=new DeployOwnership(bag);
    var positions=new Dictionary<string,bool>();
    void ApplyRows(InventoryEntry[] rows)
    {
        foreach(var row in rows)
        {
            ownership.SetManualCount(row.Name,row.Count);
            bag.SetElite(row.Name,row.Elite);
            if(row.Count==0) positions.Remove(row.Name);
        }
    }
    void EditRows(params InventoryEntry[] rows)
    {
        inventory.Remember(bag,rows,positions);
        ApplyRows(rows);
    }
    InventoryEntry ReadRow()=>InventoryEntry.Read(bag,"截云");
    var oldOffer=DateTimeOffset.UtcNow.AddMinutes(-1);
    bag.SetCount("截云",2);
    bag.SetElite("截云",true);
    bag.FieldCopies["截云"]=1;
    ownership.SetManualCount("拜松",2);
    ownership.SetManualCount("拜松",1);
    inventory.BeginSession(bag);
    Check(bag.Owned.Count==0 && bag.FieldCopies.Count==0 && bag.ManualLimits.Count==0 &&
        bag.Elite.Count==0 && bag.FieldCount==6 && inventory.SavedCount==2,"startup isolates saved roster");
    Check(!ownership.CoachPurchase("截云",oldOffer,7,Guid.Empty).Changed,"stale receipt after new session");
    ApplyRows(inventory.Resume(bag));
    Check(ReadRow()==new InventoryEntry("截云",2,true) && bag.IsOwned("拜松") && inventory.SavedCount==0,"explicit resume");
    positions["截云"]=true;
    EditRows(ReadRow().Adjust(-1));
    Check(ReadRow()==new InventoryEntry("截云",1,true),"remove one copy before elite");
    var preEditOffer=DateTimeOffset.UtcNow;
    EditRows(ReadRow().Adjust(-1));
    Check(ReadRow()==new InventoryEntry("截云",0,false) && !positions.ContainsKey("截云"),"remove last copy");
    LiveUnit[] seenAgain=[Unit("截云",1,0)];
    var sighting=new FieldObservation(Guid.Empty,new SampleFrame(DateTimeOffset.UtcNow.AddSeconds(1),"",[]),
        "map",1,seenAgain,[]){PersonalBoard=true};
    ownership.Observe(new FieldOwnership(sighting,seenAgain));
    Check(!ownership.CoachPurchase("截云",preEditOffer,1,Guid.Empty).Changed && !bag.IsOwned("截云"),"stale sightings cannot re-add");
    ApplyRows(inventory.Undo(bag,positions));
    Check(positions["截云"] && bag.IsElite("截云"),"undo restores position and elite");
    ApplyRows(inventory.Undo(bag,positions));
    Check(bag.CountOf("截云")==2 && !inventory.HasUndo,"undo restores second copy");
    EditRows(new InventoryEntry("截云",0,false),new InventoryEntry("拜松",0,false));
    Check(bag.Owned.Count==0,"clear whole roster");
    ownership.CoachPurchase("截云",DateTimeOffset.UtcNow.AddSeconds(2),1,Guid.Empty);
    ApplyRows(inventory.Undo(bag,positions));
    Check(ReadRow()==new InventoryEntry("截云",1,false) && bag.IsOwned("拜松"),"undo respects subsequent purchase");
    EditRows(ReadRow().Adjust(1));
    EditRows(ReadRow().Adjust(1));
    Check(ReadRow()==new InventoryEntry("截云",1,true),"plus merges three copies");
    ApplyRows(inventory.Undo(bag,positions));
    Check(ReadRow()==new InventoryEntry("截云",2,false),"undo manual merge");
    inventory.NewRound();
    Check(!inventory.HasUndo && bag.CountOf("截云")==2,"turn change retains holdings only");
    inventory.BeginSession(bag);
    inventory.NewRun();
    Check(inventory.Resume(bag).Length==0,"no recovery across confirmed opening");
    var opening=new InformationScreenState();
    Check(!opening.Observe(true,false) && opening.Observe(true,false) && opening.TryStartNewRun(false)
        && !opening.TryStartNewRun(false),"one reset before scrolling");
    opening.Observe(false,true);
    opening.Observe(false,true);
    Check(!opening.Observe(true,false) && opening.Observe(true,false) && opening.TryStartNewRun(false),"same bans on next run");
}

// Solo group switching, partial reads and layout isolation.
{
    var groups=new[]{"维多利亚","萨尔贡","伊比利亚","叙拉古","卡西米尔","炎","莱塔尼亚","乌萨斯","阿戈尔","谢拉格"}
        .Select((n,i)=>new CovenantBanState(n,i>=5,200+75*(i%5)+650*(i/5))).ToArray();
    var small=new[]{"精准","助力","远见","投资人","不屈","调和","协防干员","独行","绝技","聚合","迅捷","坚守","奇迹","突袭","灵巧","奥术"}
        .Select((n,i)=>new CovenantBanState(n,i>=11,i*120)).ToArray();
    var top=new BanCovenantReadResult(groups,small[..10],[],[],10,10,true,true,NeedsScroll:true);
    var next=new BanCovenantReadResult(groups[2..],small[9..],[],[],8,7,false,true);
    var joined=SoloOpening.Merge(top,next);
    Check(joined.Additional.Count==16 && !joined.NeedsScroll && joined.Additional.Count(c=>c.IsBanned)==5,"merge across scroll");
    Check(SoloOpening.Merge(top,next with {Additional=small[11..]}).NeedsScroll,"missing row");
    Check(SoloOpening.Merge(top,next with {Additional=[small[9] with {IsBanned=true},..small[10..]]}).NeedsScroll,"contradictory overlap");
    Check(SoloOpening.Merge(top,next with {Core=[],Additional=small[10..]}).NeedsScroll,"unrelated captures");
    var right=SoloOpening.Select(groups,SoloSide.Right);
    Check(SoloOpening.Selection(groups,1920)==SoloSide.Left && SoloOpening.Selection(right,1920)==SoloSide.Right,"both groups");
    Check(SoloOpening.Selection(groups.Select(c=>c with {IsBanned=false}).ToArray(),1920)==SoloSide.None,"transition");
    Check(!SoloOpening.Grouped(groups.Select((c,i)=>c with {X=100+i*120}).ToArray(),1920),"continuous co-op row");
    var state=new InformationScreenState();
    state.TryStartNewRun(false);
    state.MarkRecorded(SoloSide.Left);
    Check(!state.ObserveGroup(SoloSide.Right) && !state.ObserveGroup(SoloSide.None) &&
        !state.ObserveGroup(SoloSide.Right) && state.ObserveGroup(SoloSide.Right),"two stable frames");
    state.MarkRecorded(SoloSide.Right);
    Check(!state.ObserveGroup(SoloSide.Right) && !state.TryStartNewRun(false),"switch keeps run");
    state.Observe(false,true);
    state.Observe(false,true);
    Check(!state.WatchingGroup && state.TryStartNewRun(false),"next opening discards groups");
    var both=new BanScreenResult(groups,small,null,new HashSet<string>()){SelectedGroup=SoloSide.Left};
    var leftFit=coach.GroupPick(both,SoloSide.Left);
    var rightFit=coach.GroupPick(both,SoloSide.Right);
    Check(leftFit.Route!=Suzuran && rightFit.Route is not (Chiave or Siracusa),"each preview uses own pool");
    Check(both.CoreCovenants.SequenceEqual(groups),"preview does not mutate active group");
}

VisionCases.Run(args,Check);
foreach(string directory in args.Skip(1))
{
    using var defs=JsonDocument.Parse(File.ReadAllText(Path.Combine(args[0],"covenants.json")));
    var labels=defs.RootElement.GetProperty("covenants").EnumerateArray().Select(c=>c.GetProperty("name").GetString()!);
    using var reader=new StackReader(args[0],labels);
    foreach(string id in new[]{"214358","214502"})
    {
        BmpPixels Part(string label)=>BmpPixels.TryRead(File.ReadAllBytes(Path.Combine(directory,id+"_"+label+".bmp")))!;
        if(!File.Exists(Path.Combine(directory,id+"_before.bmp"))) continue;
        var sig=new SlotSignature(Part("before"),Part("bought"),90,155,90);
        Console.WriteLine(id+" "+sig.Check(Part("bought"))+" → "+sig.Check(Part("sold")));
        Check(sig.Check(Part("bought"))==SlotEvidence.Present && sig.Check(Part("sold"))==SlotEvidence.Cleared,"sale images "+id);
    }
    foreach(var path in Directory.GetFiles(directory,"*.bmp").Where(f=>!Path.GetFileName(f).StartsWith("214")))
    {
        var pixels=BmpPixels.TryRead(File.ReadAllBytes(path))!;
        var scan=reader.Scan(pixels);
        var layers=scan.Layers;
        Console.WriteLine("tiers "+string.Join(",",scan.Tiers)+" blocked="+scan.Blocked);
        switch(Path.GetFileName(path))
        {
            case "140.bmp":
                Check(layers.Count==2 && layers["聚合"]==2 && layers["突袭"]==0 && scan.Tiers.Count==0,"GXYY early HUD");break;
            case "500.bmp":
                Check(layers.Count==6 && layers["奇迹"]==3 && layers["精准"]==0 && layers["灵巧"]==0 &&
                    layers["聚合"]==2 && layers["远见"]==0 && layers["突袭"]==0 && scan.Tiers.Count==3 &&
                    scan.Tiers["奇迹"]==1 && scan.Tiers["精准"]==1 && scan.Tiers["灵巧"]==1,"GXYY three active");break;
            case "1200.bmp":
                Check(layers.Count==6 && layers["灵巧"]==8 && layers["精准"]==2 && layers["炎"]==8 &&
                    layers["坚守"]==1 && layers["不屈"]==1 && layers["奇迹"]==0 && scan.Tiers.Count==2 &&
                    scan.Tiers["灵巧"]==1 && scan.Tiers["精准"]==1,"GXYY dim rings");break;
            case "1222.bmp":
                Check(layers.Count==5 && layers["奇迹"]==48 && layers["灵巧"]==45 && layers["精准"]==41 &&
                    layers["聚合"]==18 && layers["远见"]==12 && scan.Tiers["精准"]==2 && scan.Tiers["灵巧"]==2 &&
                    scan.Tiers["聚合"]==1 && scan.Tiers["奇迹"]==1,"GXYY two-digit HUD");break;
            case "550.bmp" or "1785.bmp" or "2015.bmp":
                Check(scan.Blocked && layers.Count==0 && scan.Tiers.Count==0,"GXYY cooperative defense");break;
            case "ursus-round9-information-hud.bmp":
                Check(layers["不屈"]==4 && scan.Tiers["灵巧"]==1,"dim gray ring and tier");
                goto case "hud960.bmp";
            case "hud960.bmp":
            case "hud1600.bmp" or "hud1920.bmp" or "hud2000.bmp":
                Check(layers.GetValueOrDefault("坚守")==23 && layers.GetValueOrDefault("迅捷")==15 &&
                    layers.GetValueOrDefault("灵巧")==12 && layers.GetValueOrDefault("谢拉格")==10,"HUD round 9"); break;
            case "palace-round4-expanded-board.bmp":
                Check(layers.GetValueOrDefault("坚守")==2 && layers.GetValueOrDefault("谢拉格")==1 &&
                    layers["萨尔贡"]==0 && layers["不屈"]==1,"HUD round 4"); break;
            case "palace-round1-enemy-panel.bmp" or "shop-closure-round1-1600x1024.bmp":
                Check(layers.Count==0,"no stacks on hidden HUD"); break;
        }
        Console.WriteLine($"{Path.GetFileName(path)} {string.Join(", ",layers.Select(p=>p.Key+p.Value))}");
    }
}
Console.WriteLine($"PASS: {total} assertions, {Enum.GetValues<Route>().Length*15} route/round pairs, {turns} mixed states.");
