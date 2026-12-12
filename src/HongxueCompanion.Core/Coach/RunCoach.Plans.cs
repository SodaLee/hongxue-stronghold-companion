// QuinCoach · Regulation 1.0.1 · 2026-12-12
using HongxueCompanion.Core.Models;

namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed record Plan(string Direction, int Level, (string Bond, int Need)[] Goals,
        string[] Order, string[] Core, string[] Keep);

    private Plan Build(Route route, Turn t, HashSet<string> owned, List<ShopItem> offers)
    {
        int r = t.Round;
        int curve = r switch { 1 => 1, <= 3 => 2, <= 5 => 3, <= 8 => 4, <= 11 => 5, _ => 6 };
        string tip = route==Route.Quintus ? Tips[r-1] : "";
        int Count(string b) => owned.Count(n => Has(n,b));
        bool invest = !_ban.IsCovenantBanned("投资人") && Supply("投资人") >= 3;
        string[] investors = invest ? ["锡人","山","可露希尔","老鲤","凛御银灰"] : [];
        Plan p;
        if (route == Route.Quintus)
        {
            int Value(Branch b) => (t.Focus != null && b.Carries.Contains(t.Focus) ? 1000 : 0)
                + b.Carries.Where(owned.Contains).Sum(n => _ops[n].Tier * 4)
                + owned.Count(n => Has(n,b.Bond)) * (r >= 8 ? 8 : 4)
                + b.Finish.Count(owned.Contains) * 2 + b.Start.Count(Ok)
                + (t.Pressure && b.Bond == "坚守" ? 12 : 0)
                + (r <= 4 ? b.Start.Count(n => offers.Any(x => x.Name == n)) * 4 : 0);
            var b = OpenBranches().OrderByDescending(Value).First();
            bool small = b.Bond is "精准" or "坚守" or "突袭";
            var order = r <= 3 ? b.Start.Concat(b.Middle).Concat(b.Carries) :
                r <= 7 ? b.Carries.Concat(b.Middle).Concat(b.Start).Concat(b.Finish) :
                b.Carries.Concat(b.Finish).Concat(b.Middle);
            string tag = t.Focus != null && b.Carries.Contains(t.Focus) ? "指定" :
                b.Carries.Any(owned.Contains) ? "已命中" : "候选";
            var needed = new[] { (b.Bond, small ? 2 : 3) };
            if (!small && Count(b.Bond) >= 3 && Supply(b.Bond) >= 6 && b.Finish.Count(n=>Ok(n) && Has(n,b.Bond)) >= 6)
                needed = [(b.Bond,6)];
            var branchName = b.Name.Split(" · ");
            string title = branchName.Length == 2 && _ops.ContainsKey(branchName[0]) && !Ok(branchName[0])
                ? branchName[1] : b.Name;
            p = new($"{tag} · {title}\n{tip}",curve,needed,order.ToArray(),b.Carries,b.Finish);
        }
        else if (route is Route.Chiave or Route.Siracusa)
        {
            bool low = route == Route.Chiave;
            int level = low ? r switch { 1 => 1, <= 6 => 2, 7 => 3, <= 9 => 4, <= 11 => 5, _ => 6 } : curve;
            if (low && r is >= 5 and <= 7 && (t.Pressure || (owned.Contains("忍冬") && owned.Contains("伺夜"))))
            {
                level = 3;
                tip = t.Pressure ? "二本战力不足，优先补前排，站稳后转三本。" : "两张三阶关键牌已到，可提前转三本。";
            }
            string[] early = low ? ["复奏","奥斯塔","拉普兰德","云迹","摆渡人","卡达"] :
                ["奥斯塔","拉普兰德","复奏","锡人","摆渡人","陨星"];
            string[] mid = ["忍冬","伺夜","安洁莉娜","斥罪","空弦","W"];
            string[] late = ["铃兰","贝洛内","荒芜拉普兰德","蕾缪安","溯光星源","缪尔赛思"];
            bool chase = invest && (!low || r >= 8) && r < 13;
            string[] economy = chase ? investors : [];
            string[] order = r <= (low ? 6 : 3) ? [..early,..mid,..economy,..late] :
                r <= 9 ? [..mid,..early.Take(3),..economy,..late] :
                [..late,..mid,..economy,"复奏","奥斯塔","拉普兰德"];
            p = new(tip,level,[("叙拉古",r < 6 && Count("叙拉古")<3 ? 3 : 6),
                ("迅捷",2),..(chase ? new[]{("投资人",3)} : [])],order,
                low ? ["复奏","奥斯塔","忍冬","伺夜","安洁莉娜","荒芜拉普兰德"] :
                    ["忍冬","伺夜","铃兰","奥斯塔","荒芜拉普兰德"],
                ["复奏","铃兰","贝洛内","斥罪",..investors]);
        }
        else if (route == Route.DurNar)
        {
            string[] early = ["渡桥","承曦格雷伊","陨星","卡达","云迹","摆渡人","折光"];
            string[] mid = ["空弦","华法琳","寒檀","历阵锐枪芬","霍尔海雅","W","青枳"];
            string[] late = ["凛御银灰","阿米娅","Mon3tr","蕾缪安","逻各斯","妮芙"];
            int level = r is >= 9 and <= 10 && !owned.Contains("华法琳") ? 4 : curve;
            p = new(tip,level,[("远见",2),("精准",2),("迅捷",2)],
                r <= 3 ? [..early,..mid,..late] : r <= 8 ? [..mid,..late,..early] :
                    ["华法琳","空弦",..late,..mid,"渡桥"],
                ["空弦","华法琳","凛御银灰","阿米娅"],["渡桥","寒檀","W"]);
        }
        else
        {
            string[] early = ["拜松","截云","锡人","卡达","褐果","摆渡人"];
            string[] mid = ["诗怀雅","风絮","山","仇白","余","华法琳"];
            string[] late = ["可露希尔","黍","老鲤","夕","烛煌","凛御银灰"];
            bool active = Count("投资人") >= 3;
            string[] order = r < 4 ? [..early,..mid,..late] : r < 9 ?
                [..mid,..investors,..early.Take(2),..late] :
                ["夕","烛煌","黍","风絮","诗怀雅","仇白","余",..late,"截云","拜松"];
            if (!active && r >= 11) order = order.Where(n=>!Has(n,"投资人")).ToArray();
            p = new(tip,curve,[("炎",Count("炎")>=3 && Supply("炎")>=6 && r>=9 ? 6 : 3),("投资人",3),("聚合",2)],
                order,["诗怀雅","风絮","夕","黍","烛煌"],investors);
        }
        if (r >= 14)
            p = p with { Order = p.Order.Where(n => n is not ("锡人" or "可露希尔" or "老鲤" or "奥斯塔" or "诗怀雅" or "夏栎")).ToArray() };
        else if (t.Pressure)
            p = p with { Direction = "先稳场，保住阻挡和治疗。\n" + p.Direction,
                Order = ["摆渡人","泡泡","蛇屠箱","褐果","莎草","夜莺","塞雷娅",..p.Order] };
        return p;
    }

    private (string Text, string? Target) Skill(Route route, Turn t, HashSet<string> owned, HashSet<string> keep)
    {
        int r = t.Round;
        if (t.Reward) return ("先选免费奖励，再按持有池重算。",null);
        if (route == Route.Chiave)
        {
            int need = 4 - Math.Clamp(t.Refreshes,0,4);
            if (need == 0) return ("团伙行动本轮已触发，停止为被动刷新。",null);
            string start = t.Refreshes == 0 && owned.Contains("复奏") ? "先开三叙再首刷，复奏在整备区也生效。" : "";
            return ($"{start}团伙行动还需主动刷 {need} 次。先留买牌钱，用免费次数，缺钱就放弃本轮被动。",null);
        }
        if (t.Used) return ("本轮已用，确认下一回合后重置。",null);
        if (route == Route.Quintus)
        {
            if (r < 4) return ("第 4 回合解锁。留一张可替换的高阶单卡。",null);
            var target = owned.Where(n => _ops[n].Tier < 6 && !keep.Contains(n)
                && !t.Pool.IsElite(n) && t.Pool.CountOf(n) == 1 && n != t.Focus
                && !_ops[n].CoreCovenants.Concat(_ops[n].AdditionalCovenants).Any(b =>
                    owned.Count(x=>Has(x,b)) is 2 or 3 or 6))
                .OrderByDescending(n=>_ops[n].Tier).ThenBy(n=>n,StringComparer.Ordinal).FirstOrDefault();
            return target == null ? ("暂无安全变形位。保留核心、对子和精锐，补闲牌再变。",null) :
                ($"确认{target}可替换后使用，{_ops[target].Tier}→{_ops[target].Tier+1} 阶随机。变形后更新持有池。",target);
        }
        throw new ArgumentOutOfRangeException(nameof(route));
    }
}
