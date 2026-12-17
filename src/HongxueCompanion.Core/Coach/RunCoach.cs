// QuinCoach · Regulation 1.0.1 · 2026-12-12
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;
using HongxueCompanion.Core.ViewModels;

namespace HongxueCompanion.Core.Coach;

public enum Route { Quintus, Chiave, Siracusa, DurNar, Suzuran, Dusk, Muelsyse, Reprise }
public sealed record Fit(Route Route, string Name, string Strategy, int Score, string Reason)
{
    public bool Viable => Score > 0;
    public string Label => $"{Name} · {Strategy}";
}
public sealed record Turn(int Round, int Level, int? Money, int? Upgrade, DeployPoolState Pool,
    IReadOnlyList<ShopItem> Shop, bool Used = false, int Refreshes = 0, bool Pressure = false,
    bool Reward = false, bool Maxed = false, bool Investment100 = false, int ForesightDiscount = 0,
    string? Focus = null, LiveInputs? Live = null);
public sealed record Advice(string Direction, string Progress, string Buy, string Sell, string Upgrade,
    string Skill, string Targets, string? Purchase = null, string? Sale = null, string? Cast = null,
    string Placement = "", string Comparison = "")
{
    public string Gear {get;init;}="";
    public string? EquipmentPurchase {get;init;}
    public string Formation {get;init;}="";
    public string ShopImpact {get;init;}="";
    public string Power {get;init;}="";
    public string? Offer {get;init;}
    public string[] Liquidate {get;init;}=[];
    public bool WillLevel {get;init;}
    public string[] Steps { get; init; } = [];
}

/// <summary>Read-only evaluation of the same catalogue, bans and inventory as the sidebar.</summary>
public sealed partial class RunCoach
{
    private readonly Dictionary<string, Operator> _ops;
    private readonly Dictionary<string,Equipment> _gear;
    private readonly BanViewModel _ban;
    public RunCoach(IEnumerable<Operator> operators, BanViewModel bans,IEnumerable<Equipment>? equipment=null)
    {
        _gear=(equipment??[]).DistinctBy(e=>e.Name).ToDictionary(e=>e.Name);
        _ops = operators.Where(o => !o.IsRotatedOut && !o.IsCustom && o.RequiredStrategyId.Length == 0)
            .DistinctBy(o => o.Name).ToDictionary(o => o.Name);
        _ban = bans;
    }

    private bool Ok(string n) => _ops.TryGetValue(n, out var op) && !_ban.IsBanned(n)
        && !CovenantBanRules.HasMissingCovenant(op, _ban.MissingCovenants)
        && !CovenantBanRules.IsExcluded(op, _ban.BannedCovenants);
    private bool Has(string n, string bond) => _ops.TryGetValue(n, out var op)
        && (op.CoreCovenants.Contains(bond) || op.AdditionalCovenants.Contains(bond));
    private int Supply(string bond, int level = 6) =>
        _ops.Keys.Count(n => Ok(n) && _ops[n].Tier <= level && Has(n, bond));
    private IEnumerable<Branch> OpenBranches() => Branches.Where(b =>
        !_ban.IsCovenantBanned(b.Bond) && b.Carries.Any(Ok) && b.Start.Any(Ok)
        && Supply(b.Bond) >= (b.Bond is "精准" or "坚守" or "突袭" ? 2 : 3));
    public string[] FocusChoices() => OpenBranches().SelectMany(b => b.Carries).Where(Ok).Distinct().ToArray();

    public Fit GroupPick(BanScreenResult result, SoloSide side)
    {
        var bans = new BanViewModel();
        var core = SoloOpening.Select(result.CoreCovenants, side);
        bans.SetCovenantBans(core.Concat(result.AdditionalCovenants)
            .Where(c => c.IsBanned).Select(c => c.Name), result.MissingCovenants);
        return new RunCoach(_ops.Values, bans, _gear.Values).Rank()[0];
    }

    // Relative priorities are heuristics, deliberately not displayed as win probabilities.
    public Fit[] Rank()
    {
        var routes = new List<Fit>();
        int branches = OpenBranches().Count();
        int sir = Supply("叙拉古"), inv = Supply("投资人");
        bool six = !_ban.IsCovenantBanned("叙拉古") && sir >= 6;
        bool invest = inv >= 3 && !_ban.IsCovenantBanned("投资人");
        bool vision = !_ban.IsCovenantBanned("远见") && Supply("远见") >= 2;
        bool yan = !_ban.IsCovenantBanned("炎") && Supply("炎") >= 3;
        var noSir = _ban.IsCovenantBanned("叙拉古") ? "叙拉古被禁" : $"仅剩 {sir} 名原生叙拉古，难凑六人";
        void Add(Route id, string title, string strategy, bool viable, string failure,
            string strength, int basis, params string[] helpers)
        {
            var missing = helpers.Where(n => !Ok(n)).ToArray();
            string loss = missing.Length == 0 ? "" : " · 缺" + string.Join("、", missing);
            routes.Add(new(id, title, strategy, viable ? basis - 4 * missing.Length : 0,
                viable ? strength + loss : failure));
        }
        Add(Route.Quintus, "昆图斯", "不稳定要素", branches > 0, "无可用变形分支",
            $"可转 {branches} 条路线，适合看变形定阵", 54 + 2 * branches, "折光", "卡达", "砾");
        Add(Route.Chiave, "二本叙拉古", "贾维", six && Ok("复奏") && Supply("叙拉古",2) >= 2,
            !six ? noSir : !Ok("复奏") ? "缺复奏，二本收益低" : "二本叙拉古过少",
            $"二本可出 {Supply("叙拉古",2)} 种叙拉古，四刷拿牌", 84, "奥斯塔","拉普兰德","伺夜","忍冬","安洁莉娜");
        Add(Route.Siracusa, "铃兰叙拉古", "御守之力", six && Ok("忍冬"),
            !six ? noSir : "缺忍冬，无法重复叠双盟约",
            invest ? "忍冬可用，可接三投资人" : "忍冬可用，走基础六叙", invest ? 87 : 75,
            "铃兰","奥斯塔","伺夜","荒芜拉普兰德","锡人");
        Add(Route.DurNar, "坚雷", "正直教官", vision && Ok("华法琳") && Ok("空弦"),
            !vision ? "远见不足两人或被禁" : !Ok("华法琳") ? "缺华法琳，无法转授" : "缺空弦，远见主线受阻",
            "华法琳转授空弦，战斗叠远见", 90, "凛御银灰","渡桥","寒檀","W","阿米娅");
        Add(Route.Suzuran, "铃兰", "大炎投资人", yan && invest && Ok("诗怀雅"),
            !yan ? "炎被禁或不足三人" : !invest ? "无法凑齐三投资人" : "缺诗怀雅，产币循环受阻",
            $"可选 {inv} 名投资人，诗怀雅产币", 85, "锡人","山","可露希尔","风絮","夕");
        bool miracle=Ok("云迹") && !_ban.IsCovenantBanned("奇迹") && Supply("奇迹")>=2;
        string why=!Ok("云迹")?"云迹不可用":"奇迹被禁或缺第二种奇迹";
        int support=(invest?4:0)+(vision?3:0)+(Supply("奇迹",2)>=2?4:0);
        Add(Route.Dusk,"云迹倒转 · 夕","幻画为真",miracle,why,"二本追精锐云迹，带推荐信再复制",
            77+support,"星源","卡达","阿米娅","安洁莉娜");
        Add(Route.Muelsyse,"云迹倒转 · 缪缪","至纯凝结",miracle,why,"云迹直接晋升，提早启动奇迹",
            74+support,"星源","卡达","阿米娅");
        // A passive strategy cannot be inferred from owning the operator with the same name.
        Add(Route.Reprise,"复奏","二重奏",_ops.Keys.Any(Ok),"无可用干员","本轮首次晋升额外领奖，适合保留多组对子",60);
        return routes.OrderByDescending(x => x.Score).ToArray();
    }

    public Advice Evaluate(Route route, Turn t)
    {
        var fit = Rank().Single(x => x.Route == route);
        // A manually chosen Suzuran can still trigger gain traits without investors.
        if (!fit.Viable && !(route==Route.Suzuran && !_ban.IsCovenantBanned("炎") && Supply("炎")>=3))
            return new("这条路线受限", fit.Reason, "请先核对禁用或改选路线", "保留现有干员", "暂停判断", "暂停判断", "查看开局排名");
        if (t.Round is < 1 or > 15)
            return new("等待回合识别", fit.Reason, "展开商店，或手动选择回合", "暂不卖牌", "等待回合", "等待回合", fit.Label);
        var owned = t.Pool.Owned.Where(Ok).ToHashSet();
        var offers = t.Shop.Where(x => Ok(x.Name)).ToList();
        bool hadOffers=offers.Count>0;
        var actions=t.Live?.Actions;
        bool Passed(string n)=>!t.Reward && (actions?.Passed.Contains(n)==true || actions?.Sold.Contains(n)==true);
        offers.RemoveAll(item=>Passed(item.Name));
        var battle=new Situation(this,route,t,owned,offers);
        if(route==Route.Reprise) return battle.Reprise(offers);
        if(route is Route.Dusk or Route.Muelsyse) return battle.Reversal(offers);
        var live = route == Route.Quintus ? null : battle;
        owned.UnionWith(battle.Owned);
        var plan = Build(route, t, owned, offers);
        if (live != null) plan = live.Adapt(plan);
        plan=battle.BattlePlan(plan);
        var order = plan.Order.Where(n=>Ok(n) && !Passed(n)).Distinct().ToList();
        int Count(string b) => battle.Count(b);
        var progress = string.Join("  ·  ", plan.Goals.Select(g => $"{g.Bond} {Count(g.Bond)}/{g.Need}"));
        string[] skip = route switch
        {
            Route.Siracusa or Route.Chiave => ["铃兰"],
            _ => []
        };
        bool Pair(string n) => t.Pool.OneFromPromotion(n);
        bool Wants(string n) => Pair(n) || battle.RepeatGain(n) || (n=="镜匠" ? !t.Pool.IsElite(n) && (t.Round<=5 || !owned.Contains(n) || Pair(n)) : live?.Wants(n) ?? (!owned.Contains(n) || (!skip.Contains(n) && !t.Pool.IsElite(n)
            && (Pair(n) || plan.Core.Contains(n) || n is "复奏" or "奥斯塔" or "诗怀雅"))));
        bool Closing(string n) => !owned.Contains(n) && plan.Goals.Any(g =>
            Count(g.Bond) == g.Need - 1 && Has(n,g.Bond));
        int Priority(string n) => (Pair(n) ? 60 : 0) + (Closing(n) ? 32 : 0)
            + (plan.Core.Contains(n) ? 22 : 0) + (!owned.Contains(n) ? 12 : 0)
            - order.IndexOf(n) + (live?.Weight(n) ?? 0) + battle.BattleWeight(n);
        // In a reward screen a free duplicate can be worth taking even if a pair was not planned.
        var choices = order.Where(n => Wants(n) || (t.Reward && !t.Pool.IsElite(n) && !skip.Contains(n)))
            .OrderByDescending(n=>Priority(n)+(t.Pressure && !owned.Contains(n) && order.IndexOf(n)<7 ? 38 : 0)).ToList();
        var wanted = choices.Where(n => offers.Any(x => x.Name == n)).ToList();
        int Price(string n)
        {
            int price = offers.First(x => x.Name == n).Price;
            if (t.Reward) return 0;
            if (price > 0) return price;
            if (_ops[n].Normal.Traits.Any(x=>x.TraitDescription=="购买价格为1")) return 1;
            int basic = _ops[n].Tier switch { 1 => 2, <= 4 => 3, _ => 4 };
            return Has(n,"远见") ? Math.Max(1, basic - Math.Clamp(live?.Discount ?? t.ForesightDiscount,0,2)) : basic;
        }
        var best = wanted.FirstOrDefault();
        if (t.Reward && best==null)
            best=offers.OrderByDescending(o=>Pair(o.Name)).ThenByDescending(o=>Closing(o.Name))
                .ThenByDescending(o=>_ops[o.Name].Tier).Select(o=>o.Name).FirstOrDefault();
        if (live != null && t.Pressure && best != null && t.Money < Price(best))
            best = wanted.FirstOrDefault(n=>Price(n)<=t.Money) ?? best;
        int cost=best==null ? 0 : Price(best);
        var protectedNames=plan.Core.Concat(plan.Keep).ToHashSet();
        if (actions!=null)
            protectedNames.UnionWith(actions.Keep.Concat(actions.Bought).Concat(actions.OtherTargets));
        var (initialSkill,initialCast)=route is Route.Quintus or Route.Chiave
            ? Skill(route,t,owned,protectedNames) : live!.Select(best,t.Money<cost?best:null);
        bool Safe(string n) => !protectedNames.Contains(n) && n!=best && n!=initialCast && !t.Pool.IsElite(n)
            && !battle.Protect(n) && t.Live?.Transfers?.ContainsKey(n)!=true
            && t.Pool.CountOf(n)==1 && (_ops[n].Tier<=3 || SaleValue(n)>1)
            && !(t.Live?.Board is { } b && b.Round==t.Round && b.Units.Count>0 &&
                (!b.Units.Any(u=>u.Name==n && u.Mark.Slot.Bench && !u.NeedsReview) ||
                 b.Units.Any(u=>u.Name==n && !u.Mark.Slot.Bench)))
            && !plan.Goals.Any(g=>Has(n,g.Bond) && Count(g.Bond)<=g.Need)
            && !_ops[n].AdditionalCovenants.Concat(_ops[n].CoreCovenants)
                .Any(b=>_ops[n].CoreCovenants.Contains(b) ? Count(b) is 3 or 6 : Count(b) is 2 or 3);
        var spare=t.Pressure || t.Reward ? [] : owned.Where(n=>!order.Contains(n) && Safe(n))
            .OrderBy(n=>_ops[n].Tier).ThenBy(n=>n,StringComparer.Ordinal).ToArray();
        bool levelDue=actions?.Stay!=true && !t.Pressure && !t.Maxed && !t.Reward && t.Level>0 && t.Level<plan.Level &&
            t.Round<14 && t.Upgrade.HasValue && t.Money.HasValue;
        bool pair=best!=null && Pair(best);
        bool canFirst=pair && t.Level<5 && live?.BeforeShop(best!)!=true;
        int priceToLevel=levelDue && (!pair || canFirst) ? t.Upgrade!.Value : 0;
        int deficit=cost+priceToLevel-(t.Money??int.MaxValue);
        bool coin=initialCast=="诗怀雅" && deficit>0;
        bool tin=initialCast=="锡人" && best!=null && live?.BeforeShop(best)==true;
        string[] sales=coin ? [] : Raise(deficit,spare);
        if (!coin && sales.Length==0 && t.Money<cost) sales=Raise(cost-t.Money.Value,spare);
        int proceeds=sales.Sum(SaleValue);
        int? available=t.Money+proceeds;
        bool shortfall=best!=null && available<cost;
        bool upgradeNow=levelDue && (!pair || canFirst) && available>=cost+t.Upgrade;
        bool levelFirst=canFirst && upgradeNow;
        string? purchase=shortfall ? null : best;
        var reason = best == null ? "" : (battle.BattleReason(best) ?? live?.Reason(best)) is string why && !Pair(best) ? why : Pair(best) ? (best=="星极"?"第二张，晋升后先领奖":"第三张，晋升后先领奖") :
            Closing(best) ? "可补齐盟约人数" : plan.Core.Contains(best) ? "核心位" :
            owned.Contains(best) ? "留对子" : "补位";
        string buy = best == null ? (offers.Count == 0 ? hadOffers ? "已跳过本店候选，按当前持有安排" : "未读到可用干员，展开商店核对" :
            t.Reward ? "奖励中无目标，选即时战力，领完再刷新" : "本店无优先目标，按升本建议分配资金")
            : shortfall ? $"先冻结{best}，按估价差 {Price(best) - t.Money} 金"
            : t.Reward ? $"免费三选一优先{best} · {reason}" :
              $"{(levelFirst ? "先升本再买" : t.Money == null ? "核价后考虑" : "先买")}{best} · {reason} · 约 {Price(best)} 金";
        if (purchase!=null && live?.BeforeShop(purchase)==true && !t.Reward)
            buy=$"先御守锡人过百，再买{purchase} · {reason} · 约 {Price(purchase)} 金";
        if (!t.Shop.Any(o=>_gear.ContainsKey(o.Name)) && live != null && wanted.Count>1 && sales.Length==0 && !coin && purchase!=null && t.Money.HasValue && !t.Reward)
        {
            var alternative=wanted.First(n=>n!=purchase);
            int left=t.Money.Value-Price(purchase)-(levelFirst?t.Upgrade??0:0);
            buy+=$"。余 {left} 金，"+(left<Price(alternative) ? $"再拿{alternative}差 {Price(alternative)-left} 金" :
                $"可负担{alternative}，先按买后局面重算");
        }
        string? sale=sales.FirstOrDefault() ?? (deficit<=0?spare.FirstOrDefault():null);
        string skill=initialSkill;
        string? cast=initialCast;
        if (shortfall && !coin && best!=null && live!=null && route!=Route.Chiave)
            (skill,cast)=live.Select(null,best);
        if (route is Route.Siracusa or Route.Suzuran && cast=="截云" && upgradeNow)
        {
            int times=live!.GainTimes;
            skill=$"升本后御守给截云，炎 +{(t.Level+1)*times*(t.Pool.IsElite("截云")?2:1)}。";
        }
        if (sale==cast) sale=null;
        string sell=sales.Length>0 ? $"确认闲置后卖{string.Join("、",sales)}，预计收 {proceeds} 金" :
            sale==null ? "保留当前干员" : $"暂不卖，缺格时核对闲置的{sale}";
        int reserve=best==null || t.Reward || shortfall ? 0 : cost;
        string upgrade=actions?.Stay==true && !t.Reward ? "本轮留本，优先补战力" : Upgrade(t with {Money=available},plan.Level,reserve,shortfall);
        if (pair && levelDue && !levelFirst && purchase!=null && !t.Reward) upgrade="先晋升领奖，再看升本";
        if (levelFirst) upgrade += $"。先升再碰，奖励可到 {t.Level+2} 阶";
        if (route==Route.Chiave && !t.Reward && t.Refreshes<4 && t.Money.HasValue && t.Level>=plan.Level && !shortfall && t.Round<14)
        {
            int gap = 4 - t.Refreshes - (t.Live?.Free ?? 0) - (t.Money.Value+proceeds-reserve);
            skill += gap > 0 ? $"按首张预留后还缺 {gap} 次免费刷新。" : "预留首张后按每刷 1 金可触发。";
        }
        string targets = string.Join("、",choices.Where(n => t.Level == 0 || _ops[n].Tier <= t.Level)
            .Take(5));
        string future = string.Join("、",choices.Where(n => t.Level > 0 && _ops[n].Tier > t.Level).Take(3));
        targets = (targets.Length > 0 ? "优先找 " + targets : "本级优先目标已齐或需升本")
            + (future.Length > 0 ? "\n碰高阶或升本后找 " + future : "");
        if (live != null)
        {
            live.Explain(purchase);
            if (live.BoardKnown) progress = "棋盘与整备区 · " + progress;
            else progress = "按持有推演 · " + progress;
        }
        var advice=new Advice(plan.Direction, progress, buy, sell, upgrade, skill, targets, purchase, sale, cast,
            live?.Placement ?? "",live?.Comparison ?? "");
        if (!t.Reward && !hadOffers && t.Shop.Any(o=>_gear.ContainsKey(o.Name))) advice=advice with {Buy="本店只读到装备，先核对可用预算"};
        var power=battle.BattleSummary();
        if (purchase!=null && battle.BattleReason(purchase) is string worth)
            power=$"{purchase} · {worth}"+(power.Length==0?"":"\n"+power);
        advice=advice with {Formation=battle.Formation(),ShopImpact=battle.ShopImpact(wanted),Power=power,Offer=best,Liquidate=sales,WillLevel=upgradeNow,Steps=Sequence(t,route,advice,best,cost,plan.Level,levelFirst,upgradeNow,sales,proceeds,coin,tin)};
        int reserved=cost+(levelDue ? priceToLevel:0);
        if (route==Route.Chiave && t.Round<14) reserved+=Math.Max(0,4-t.Refreshes-(t.Live?.Free??0));
        return battle.EquipmentAdvice(advice,reserved,coin || tin || shortfall || pair || sales.Length!=0);
    }

    private static string Upgrade(Turn t, int goal, int reserve, bool shortfall)
    {
        if (t.Reward) return "先领取晋升奖励，再看升级价";
        if (t.Level >= 6 || t.Maxed) return "终端已满，余款补精锐与装备";
        if (t.Round >= 14) return "首领战优先即时战力，仅为关键人口升本";
        if (t.Level <= 0) return $"目标 {goal} 本，先确认当前等级";
        if (t.Level >= goal) return $"留在 {t.Level} 本，先补目标和对子";
        if (t.Pressure && t.Upgrade != 0) return "场面承压，先补前排与输出，稳住再升";
        if (t.Money == null || t.Upgrade == null) return $"目标 {goal} 本，等待资金和升本价确认";
        if (shortfall && t.Upgrade > 0) return "先留关键牌，避免升本后失去补强机会";
        int left = t.Money.Value - reserve - t.Upgrade.Value;
        string prior = reserve > 0 ? $"预留买牌 {reserve} 金后，" : "";
        return prior + (left < 0 ? $"升本差 {-left} 金，暂留 {t.Level} 本" :
            $"可升 {t.Level + 1} 本（花 {t.Upgrade}，余 {left}），目标 {goal} 本");
    }
}
