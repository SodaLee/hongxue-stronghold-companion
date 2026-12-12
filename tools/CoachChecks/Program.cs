// Run with dotnet run --project tools/CoachChecks. No WPF or OCR runtime needed.
using System.Text.Json;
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
Console.WriteLine($"PASS: {total} assertions, 75 route/round pairs, {turns} mixed states.");
