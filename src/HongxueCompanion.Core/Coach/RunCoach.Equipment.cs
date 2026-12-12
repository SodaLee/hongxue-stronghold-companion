// QuinCoach 0.5 · advisory only. Never infer a free card from an absent price.
using HongxueCompanion.Core.Models;
namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed partial class Situation
    {
        private sealed record Gear(ShopItem Card,int Rank,string Who,string Why);
        private Gear? Rate(ShopItem item)
        {
            var gear=c._gear[item.Name];
            string? First(params string[] names)=>names.Where(hand.Contains).OrderByDescending(On).FirstOrDefault();
            string? dealer=First([carry,..finishers,"空弦","伺夜","截云","仇白","霍尔海雅","灰喉","卡达","复奏"]);
            string? caster=route==Route.DurNar ? First("空弦","霍尔海雅","妮芙","佩佩") :
                Sir ? First("伺夜","荒芜拉普兰德","忍冬","蕾缪安") : First("烛煌","夕","仇白","截云","空弦");
            string? tank=First(Tanks);
            string? engine=hand.Where(On).OrderByDescending(n=>Bonds(n).Count(Enabled))
                .ThenByDescending(n=>n==carry).ThenBy(n=>n,StringComparer.Ordinal).FirstOrDefault(n=>Bonds(n).Any(Enabled));
            Gear? Target(int rank,string? name,string why)=>name==null?null:new(item,rank,name,why);
            string effect=gear.Normal.EffectDescription.Split('；','（','。','\n')[0];
            switch(item.Name)
            {
                case "精打细算玩偶" when t.Round<=10 && !t.Pressure && item.Price<14-t.Round:
                    return new(item,76,"立即使用",$"以后每回合 +1 金，至 14 回合可收 {14-t.Round} 金");
                case "见钱眼开玩偶" when t.Round<14 && !t.Pressure && item.Price<2:
                    return new(item,48,"立即使用","下回合 +2 金");
                case "卫戍推荐信" when t.Round<=11:
                    return Target(70,engine,engine==null?"":$"休整结束 {string.Join("、",Bonds(engine).Where(Enabled))} 各 +1");
                case "随身身份牌":
                    string? receiver=hand.OrderByDescending(n=>Bonds(n).Sum(b=>
                        b=="远见" && x.Vision%10>=7 || Current(b) is int v && v<Threshold(b) && v+3>=Threshold(b)?10:Enabled(b)?2:1))
                        .ThenBy(n=>n,StringComparer.Ordinal).FirstOrDefault();
                    return Target(62,receiver,receiver==null?"":$"{string.Join("、",Bonds(receiver))} 各 +3，无需激活");
                case "拟态物质":
                    return Target(97,hand.Where(n=>t.Pool.CountOf(n)==2 && !t.Pool.IsElite(n))
                        .OrderByDescending(n=>finishers.Contains(n)).ThenByDescending(n=>c._ops[n].Tier).FirstOrDefault(),"补第三张初始干员，触发晋升");
                case "博士投影" when t.Round<14:
                    return Target(90,First(finishers.Where(n=>!t.Pool.IsElite(n)).ToArray()),"下回合晋升精锐");
                case "变形同构体" when x.GearPairs!=null:
                    foreach(var (name,bond) in x.GearPairs.Where(p=>hand.Contains(p.Key) && !Has(p.Key,p.Value)
                        && !jobs.ContainsKey(p.Key) && !c._ban.IsCovenantBanned(p.Value)))
                        return Target(85,name,$"按已填搭配转{bond}，上场后 {Count(bond)+1} 人");
                    return null;
                case "不退者力场" or "坚守盾牌" or "歌利亚头盔" or "蜂鸣器" or "M3茧甲" or "天马之盔":
                    return Target(t.Pressure?98:50,tank,effect);
                case "护盾无人机": return Target(t.Pressure?83:50,First(Medics),effect);
                case "炎国短刀" or "萨尔贡浓茶" or "迅捷作战粮" or "莱塔尼亚小鼓" or "可靠怀表":
                    return Target(route==Route.DurNar && caster=="空弦"?88:63,caster??dealer,
                        gear.Normal.EffectDescription.Split('（')[0]+(caster=="空弦" && On("华法琳")?"，争取更多开技叠层":""));
                case "精准狙击镜" or "灵巧涡轮手套":
                    return Target(68,First("蕾缪安","空弦","截云","灰喉","鸿雪","远牙","夕","荒芜拉普兰德"),gear.Normal.EffectDescription);
                case "加速维式重锤" or "叙拉古正装" or "动能加速器" or "天马之枪" or "动能单手弩" or
                     "多功能补剂" or "伊比利亚骨刺刀" or "维式重锤" or "汲取者之喙" or "佣兵名牌" or "坚固维式重锤":
                    return Target(dealer==carry?80:58,dealer,gear.Normal.EffectDescription.Split('；')[0]);
                default: return null;
            }
        }

        public Advice EquipmentAdvice(Advice a,int reserved,bool wait)
        {
            if (t.Reward) return a;
            var items=t.Shop.Where(i=>c._gear.ContainsKey(i.Name) && x.Actions?.Passed.Contains(i.Name)!=true).ToList();
            if (items.Count==0) return a;
            int? left=t.Money is int funds ? Math.Max(0,funds-reserved) : null;
            var picks=items.Select(Rate).OfType<Gear>().OrderByDescending(g=>left>=g.Card.Price && g.Card.Price>0)
                .ThenByDescending(g=>g.Rank).ThenBy(g=>g.Card.Price).ToArray();
            if (picks.Length==0) return a with {Gear="暂缓装备 · 本店缺少已确认适配的持有者或搭配"};
            var best=picks[0];
            string name=best.Card.Name;
            string to=best.Who=="立即使用"?best.Who:"给"+best.Who+(On(best.Who)?"":"（待上场）");
            string budget=left is int cash ? $"预留 {reserved} 金后可用 {cash} 金" : "余额待识别";
            int price=best.Card.Price;
            if (price==0 && name=="精打细算玩偶") left=Math.Min(left??0,13-t.Round);
            if (price==0 && name=="见钱眼开玩偶") left=Math.Min(left??0,1);
            string reason=$"{name} · {to}，{best.Why}";
            if (wait || left==0 || left<price || price==0 || left==null)
            {
                string note=wait ? "先按主步骤操作，之后重算" :
                    left==0 || left<price ? "暂缓，"+budget :
                    left==null ? budget : $"核价，≤ {left} 金再买";
                return a with {Gear=note+" · "+reason};
            }
            string buy=$"买{name}给{best.Who}，{price} 金（余 {left-price} 金）".Replace("给立即使用","并立即使用");
            var steps=a.Steps.ToList();
            if (route==Route.Chiave && a.Skill.Contains("预留首张"))
                a=a with {Skill=a.Skill.Split("预留首张")[0]};
            int roll=steps.FindIndex(s=>s.Contains("刷新"));
            if (roll>=0) steps.RemoveRange(roll,steps.Count-roll);
            if (a.Purchase==null && !a.WillLevel && a.Cast==null) steps.Clear();
            steps.Add(route==Route.Chiave && reserved>0 ? buy.Split('（')[0]+$"，另留刷新等费用后剩 {left-price} 金" : buy);
            if (route==Route.Chiave && t.Refreshes<4 && t.Round<14)
                steps.Add($"再主动刷新 {4-t.Refreshes} 次，先用免费次数，每刷重算");
            return a with {Gear=reason,EquipmentPurchase=name,Steps=steps.ToArray(),Offer=a.Offer??name};
        }
    }
}
