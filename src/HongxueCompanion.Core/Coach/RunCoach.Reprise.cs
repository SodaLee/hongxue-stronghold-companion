using HongxueCompanion.Core.Models;

namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    public int ReprisePrice(Turn turn,ShopItem item)
    {
        if (turn.Reward) return 0;
        if (item.Price>0 || !_ops.TryGetValue(item.Name,out var op)) return item.Price;
        if (op.Normal.Traits.Any(a=>a.TraitDescription=="购买价格为1")) return 1;
        int price = op.Tier switch {1=>2, <=4=>3, _=>4};
        int discount=turn.Live?.Vision is int v ? v>=150 ? 2 : v>=80 ? 1 : 0 : turn.ForesightDiscount;
        return Has(item.Name,"远见") ? Math.Max(1,price-Math.Clamp(discount,0,2)) : price;
    }

    private sealed partial class Situation
    {
        // Independent fallback for missing, stale or incomplete model observations.
        public Advice Reprise(List<ShopItem> offers)
        {
            int Cost(ShopItem o) => c.ReprisePrice(t,o);
            SetGoals(new Plan("",t.Level,[],[],hand.Where(n=>c._ops[n].Tier>=4).Order().ToArray(),[]));
            bool Merge(string n) => t.Pool.OneFromPromotion(n);
            int Weight(string n) => (Merge(n) ? (t.Used ? 55 : 170) : 0)
                + (t.Pool.Ordinary(n)==1 ? 20 : 0) - (t.Pool.IsElite(n) && !Merge(n) ? 40 : 0)
                + BattleWeight(n) + c._ops[n].Tier * 4;
            var candidates = offers.OrderByDescending(o=>!t.Used && Merge(o.Name))
                .ThenByDescending(o=>Weight(o.Name)).ThenBy(Cost).ToList();
            var pick = candidates.FirstOrDefault(o=>t.Reward || t.Money>=Cost(o)) ?? candidates.FirstOrDefault();
            var pairs = t.Pool.Owned.Where(c.Ok).Where(Merge).ToArray();
            string skill = t.Used ? "本轮额外奖励已触发，下一次晋升只领常规奖励" :
                "每回合首次晋升精锐额外领一次奖励";
            string progress = pairs.Length==0 ? "尚无差一张晋升的干员" : "再拿一张可晋升 · "+string.Join("、",pairs);
            string direction = t.Reward ? "先领完晋升奖励" : t.Used ? "本轮已触发二重奏" : "优先争取本轮首次晋升";
            var steps = new List<string>();
            string? buy = null, offer = null;
            bool level = false;
            if (pick==null)
                steps.Add(t.Reward ? "请核对奖励候选" : "展开商店或核对已跳过的候选");
            else
            {
                string n=pick.Name;
                int cost=Cost(pick);
                bool canLevel = !t.Reward && !t.Maxed && t.Level is >0 and <6 && t.Upgrade is >=0 &&
                    t.Money>=cost+t.Upgrade && !t.Pressure && x.Actions?.Stay!=true;
                bool defer = t.Used && Merge(n) && t.Round<14 && !t.Pressure && !t.Reward;
                string why = Merge(n) ? t.Used ? "可晋升精锐" : "晋升并触发二重奏" :
                    BattleReason(n) ?? (t.Pool.Ordinary(n)==1 ? "留对子" : "补充战力");
                if (t.Reward)
                {
                    steps.Add($"免费选{n} · {why}");
                    steps.Add("确认下一组奖励或商店后重算");
                    buy=n;
                }
                else if (defer)
                {
                    steps.Add($"战力足够时冻结{n}，下轮再晋升争取额外奖励");
                    steps.Add("若本轮承压，可立即买入补强");
                    offer=n;
                }
                else if (t.Money is not int money) steps.Add($"先核对资金，{n}预计 {cost} 金");
                else if (money<cost) steps.Add($"暂缺 {cost-money} 金，考虑冻结{n}");
                else
                {
                    if (canLevel && Merge(n) && !t.Used && t.Level<5)
                    {
                        level=true;
                        money-=t.Upgrade!.Value;
                        steps.Add($"先升到 {t.Level+1} 本，余 {money} 金，提高晋升奖励阶数");
                    }
                    steps.Add($"买{n} · {why}，预计余 {money-cost} 金");
                    if (Merge(n)) steps.Add(t.Used ? "领取常规晋升奖励" : "依次领取常规和额外奖励");
                    buy=offer=n;
                }
            }
            var result=new Advice(direction,progress,steps[0],"保留对子和场上主力",level ? steps[0] : "预留晋升资金",
                skill,progress,Purchase:buy){ Steps=steps.ToArray(), Offer=offer, WillLevel=level };
            return EquipmentAdvice(result,buy!=null && pick!=null ? Cost(pick) : 0,
                pick!=null && (Merge(pick.Name) || buy==null));
        }
    }
}
