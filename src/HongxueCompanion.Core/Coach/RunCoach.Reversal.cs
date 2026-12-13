using HongxueCompanion.Core.Models;

namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed partial class Situation
    {
        // Count different operators for activation, individual field copies for skill procs.
        public Advice Reversal(List<ShopItem> offers)
        {
            const string cloud="云迹",letter="卫戍推荐信",miracle="奇迹";
            bool dusk=route==Route.Dusk, active=Enabled(miracle);
            int copies=t.Pool.CountOf(cloud),gold=t.Pool.EliteCount(cloud);
            int placed=x.ActiveCopies?.GetValueOrDefault(cloud,-1)??-1;
            if(placed<0) placed=!On(cloud)?0:!BoardKnown || x.Locations?.ContainsKey(cloud)==true
                ?copies:units.Count(u=>u.Name==cloud && !u.Mark.Slot.Bench);
            placed=Math.Clamp(placed,0,copies);
            int lower=Math.Max(0,placed-(copies-gold)),upper=Math.Min(placed,gold);
            int elite=Math.Clamp(x.CloudElitesOnField??lower,lower,upper);
            bool uncertain=lower!=upper && x.CloudElitesOnField==null;
            int casts=Math.Clamp(x.CloudCasts,0,2);
            int combat=active?3*(placed+elite)*casts:0;
            int maxCombat=uncertain && active?3*(placed+upper)*casts:combat;
            int? layers=x.Stacks?.TryGetValue(miracle,out var read)==true?read:null;
            bool infinite=active && layers>=328;
            int assist=Count("助力") switch {>=3=>4,2=>2,_=>0};
            int angel=On("安洁莉娜") ? Math.Clamp(Rolls,0,4)*Grade("安洁莉娜"):0;
            int end=active?Math.Max(0,x.LetterBonus)+assist+angel+(Mirror?1:0):0;
            int left=Math.Max(0,13-t.Round);
            string rate=!active?"未激活":layers is int k?$"{k} 层 · 下次免费概率 {Math.Min(100,18+.25*k):0.##}%":"已激活 · 层数待识别";
            string forecast=active && layers is int current && left>0 && !infinite
                ? $"照当前云迹和信件再结算 {left} 轮，R13 开始约 {current+left*(combat+x.LetterBonus)} 层（未计其他来源）。":"";
            string star=hand.Contains(cloud) && placed==0?"云迹未确认上场，整备区不会触发战斗叠层。":"";
            if(hand.Contains("星源"))
            {
                var leader=x.Stacks?.Where(p=>Enabled(p.Key)).OrderByDescending(p=>p.Value).FirstOrDefault();
                star+=leader?.Key!=null && leader.Value.Value>layers ?
                    $"星源优先叠{leader.Value.Key}，暂不计入奇迹。"+(leader.Value.Key=="灵巧"&&!t.Pressure?"若能守住，可暂撤灵巧搭档。":"保留战力。")
                    :$"星源给最高已激活盟约 +{2*Grade("星源")}，请核对领先项。";
            }
            string growth=$"云迹上场 {placed}/{copies} · 按每张开技 {casts} 次，战斗奇迹 +{combat}"+
                (uncertain?$"～{maxCombat}，混合品质待核":"")+$" · 休整 +{end}（信、助力、安洁、镜匠）";
            if(!BoardKnown && copies>0) growth+=" · 暂按全部上场";
            if(active && layers is int known && !infinite)
                growth+=known<100?$" · 距同本保底 {100-known} 层":$" · 距必免 {328-known} 层";
            if(Enabled("灵巧") && x.Stacks?.TryGetValue("灵巧",out int dex)==true)
                growth+=dex>=40?" · 灵巧已扩范围，仍每层 +1 攻速":$" · 灵巧距扩范围 {40-dex} 层";
            string status=active?infinite?"免费循环已达标，转终端战力":layers>=100?"同本保底已开，兼顾资金和战力":"先冲 100 层同本保底，再冲 328 层"
                :copies==0?"找云迹和第二种奇迹":"缺第二种奇迹，重复云迹不能激活";
            bool late=t.Round>=12 || infinite;
            bool space=x.Vacancies!=0;
            bool canWait=Grow && !late && !t.Pressure;
            bool firstCloud=copies==0;
            bool ready=dusk?gold>0:copies>gold && gold==0;
            var item=t.Shop.FirstOrDefault(o=>o.Name==letter && x.Actions?.Passed.Contains(letter)!=true);
            bool wantLetter=!t.Reward && item!=null && !late && !x.CloudLetter && (copies>0 || t.Level==2);
            bool waitLetter=dusk && !x.CloudLetter && t.Round<7 && canWait;
            bool use=ready && !t.Used && !infinite && active && (!dusk || space && !waitLetter)
                && (dusk || copies-gold<2 || !offers.Any(o=>o.Name==cloud)) &&
                x.Actions?.OtherTargets.Contains(cloud)!=true;
            string skill=t.Used?"本局指令已用":infinite?"奇迹已成型，指令留给终端输出":
                firstCloud?"留指令等云迹":!active?"先开奇迹，再交指令":
                dusk && gold==0?"夕留给精锐云迹，先自然晋升":
                !dusk && gold>0?"已有精锐，缪缪留给后期主力":
                dusk && !space?"先腾上场位，再复制精锐云迹":
                waitLetter?"先给精锐云迹装推荐信，至 R7 再权衡裸复制":
                !use?"暂留指令，先核对自然合成":
                dusk?$"夕复制{(x.CloudLetter?"带信的":"")}精锐云迹，复制体上场后每轮最多再加 12 层"+(x.CloudLetter?"，另算复制的信":""):
                "缪缪点普通云迹，单张开满两次由 +6 提至 +12";
            int Price(ShopItem o) => t.Reward?0:o.Price>0?o.Price:o.Name==letter?0:
                c._ops[o.Name].Normal.Traits.Any(z=>z.TraitDescription=="购买价格为1")?1:
                Math.Max(1,(c._ops[o.Name].Tier switch {1=>2,<=4=>3,_=>4})-(Has(o.Name,"远见")?Discount:0));
            bool needsBlock=!Tanks.Any(On);
            bool needDps=!Ranged.Any(On);
            bool oneOff(string n)=>!hand.Contains(n) || t.Pool.OneFromPromotion(n);
            var notesByName=new Dictionary<string,string>();
            int Score(ShopItem o)
            {
                string n=o.Name;
                int Put(int score,string why) {notesByName[n]=why;return score;}
                if(n==cloud && !late && (gold==0 || space || t.Pool.OneFromPromotion(n))) return Put(firstCloud?230:!active?113:gold==0?204:space?137:35,
                    firstCloud?"首张云迹，上场开技才叠层":t.Pool.OneFromPromotion(n)?"合精锐并腾格，先领取晋升奖励":
                    !space?"先核对上场空间":"普通云迹上场开满可再叠 6 层");
                if(!active && Has(n,miracle) && !hand.Contains(n) && !late && (copies>0 || Count(miracle)==0))
                    return Put((copies>0?205:119)+(n=="星源"?8:0),Count(miracle)==1?"开 2 奇迹，搭档可留整备区":"预留一种奇迹搭档");
                if(n=="诗怀雅" && !hand.Contains(n) && Active && !t.Reward && space)
                {
                    int net=Times+c.SaleValue(n)-Price(o);
                    if(net>0) return Put(184,$"留空格，先用 {Times} 枚币再卖，估计净赚 {net} 金");
                    if(net==0 && Grow && On("可露希尔")) return Put(79,"用币后卖回本，补一次获得计数");
                }
                if(!x.VisionCapped && Enabled("远见") && x.Vision is int v && n is "黍" or "逻各斯")
                {
                    int gain=(n=="黍"?4:5)*Times;
                    int refund=2*((v+gain)/10-v/10);
                    if(refund>0) return Put(135,$"远见 {v} → {v+gain}，未封顶时返 {refund} 金"+
                        (v<80 && v+gain>=80?"，解锁首次折价":v<150 && v+gain>=150?"，解锁二次折价":""));
                }
                if(!oneOff(n)) return 0;
                if(n=="镜匠" && (t.Round<=5 || t.Pressure)) return Put(needsBlock?176:99,"补阻挡，休整结算叠已激活小盟约");
                if(Tanks.Contains(n) && needsBlock) return Put(t.Pressure?240:112,"补前排，优先保住本轮悬赏");
                if(late && c._ops[n].Tier>=5 && n is "凛御银灰" or "维娜·维多利亚" or "迷迭香" or "鸿雪" or "逻各斯" or "遥")
                    return Put(202+(Has(n,"精准")&&Count("精准") is 1 or 2?6:0),"补终端输出，按当前战力换下过渡牌");
                if(Has(n,"奇迹") && n!=cloud && copies==0 && Count(miracle)>0 && !t.Pressure && !t.Reward && t.Level<=2) return 0;
                if(Has(n,"助力") && Count("助力") is 1 or 2 && !hand.Contains(n) && !late)
                    return Put(131,$"上场开 {Count("助力")+1} 助力，休整给已激活盟约 +{(Count("助力")==2?4:2)}");
                if(n is "阿米娅" or "佩佩" or "安洁莉娜" && active && !late)
                    return Put(124,n=="阿米娅"?"放大云迹每次战斗叠层":n=="佩佩"?"确认有沉睡或眩晕再计额外触发":"本轮刷新可补奇迹，普通最多 +4");
                if(Has(n,"投资人") && !hand.Contains(n) && !Active && Grow)
                    return Put(Count("投资人")==2?139:63,$"投资人 {Count("投资人")+1}/3，三投增强获得效果");
                if(Has(n,"精准") && !hand.Contains(n) && Count("精准") is 1 or 2)
                    return Put(117,$"上场开 {Count("精准")+1} 精准，补输出");
                if(Has(n,"灵巧") && !hand.Contains(n) && Count("灵巧")==1)
                    return Put(108,"上场开 2 灵巧，云迹同时叠攻速");
                if(t.Pool.OneFromPromotion(n)) return Put(87,"补齐普通卡晋升");
                if(needDps && Ranged.Contains(n)) return Put(102,"补远程输出");
                if(t.Round<=3 && !hand.Contains(n) && (Has(n,"灵巧")||Has(n,"助力"))) return Put(72,"一本过渡，留灵巧或助力搭档");
                return t.Reward?Put(c._ops[n].Tier,"免费补战力"):0;
            }
            var candidates=offers.Select(o=>(Card:o,Rank:Score(o))).Where(p=>p.Rank>0 || t.Reward)
                .OrderByDescending(p=>p.Rank).ThenBy(p=>Price(p.Card)).ToList();
            var best=candidates.FirstOrDefault().Card;
            bool buyLetter=wantLetter && (best==null || active && gold>0 && dusk && !t.Used && best.Name!=cloud ||
                candidates[0].Rank<123);
            if(buyLetter) best=item;
            string? target=best?.Name;
            int cost=best==null?0:Price(best);
            bool merge=target!=null && t.Pool.OneFromPromotion(target);
            bool leaveTwo=infinite || t.Round>=9 || t.Pressure && t.Round>=6 || active && gold>0 && (layers>=100 || t.Used || !dusk);
            int goal=t.Round<=3?1:!leaveTwo?2:
                Math.Min(6,t.Round>=11 || infinite?6:t.Round>=9?5:4);
            bool level=t.Level>0 && t.Level<goal && !t.Maxed && x.Actions?.Stay!=true && !t.Reward;
            bool levelFirst=level && (best==null || !t.Pressure && !buyLetter && target!=cloud &&
                (late && candidates[0].Rank<150 || t.Level==1 && t.Round>=4 && candidates[0].Rank<120));
            if(levelFirst) {target=null;cost=0;merge=false;}
            int bill=levelFirst?t.Upgrade??0:cost;
            int gap=bill-(t.Money??bill);
            var spare=hand.Where(n=>BoardKnown && !On(n) && t.Pool.IsOwned(n) && n!=target && n!=cloud &&
                !t.Pool.IsElite(n) && !t.Pool.OneFromPromotion(n) && x.Actions?.Keep.Contains(n)!=true &&
                x.Actions?.Bought.Contains(n)!=true && !jobs.ContainsKey(n) && n is not ("星源" or "安洁莉娜" or "镜匠")
                && !new[]{miracle,"远见","投资人"}.Any(b=>Has(n,b) && Count(b)<=(b=="投资人"?3:2))
                && (x.Locations?.GetValueOrDefault(n)==false || units.Any(u=>u.Name==n && u.Mark.Slot.Bench)));
            string[] sales=!t.Reward && gap>0 && (levelFirst || buyLetter || candidates[0].Rank>=130)?c.Raise(gap,spare):[];
            int income=sales.Sum(c.SaleValue);
            bool funded=t.Money.HasValue && gap<=income;
            var steps=new List<string>();
            if(sales.Length>0) steps.Add($"确认闲置后卖{string.Join("、",sales)}，到账 {income} 金");
            string gear=wantLetter?(dusk?"卫戍推荐信优先给待复制的精锐云迹，休整时加层。":"卫戍推荐信给云迹，休整时补已激活盟约。"):"";
            string upgrade=level?$"目标 {goal} 本，当前升本费 {t.Upgrade?.ToString()??"待确认"}":
                t.Level==2 && !leaveTwo?"留二本找云迹和推荐信":"当前留本";
            bool willLevel=levelFirst && t.Upgrade!=null && funded;
            bool take=target!=null && (t.Reward || funded && cost>0);
            if(t.Reward) steps.Add(target==null?"等待三选一识别":$"免费选{target}，领完重算");
            else if(levelFirst) steps.Add(willLevel?$"升至 {t.Level+1} 本，余 {t.Money+income-bill} 金，重看商店":upgrade+"，先留钱");
            else if(target!=null)
            {
                steps.Add(take?$"买{target}，约 {cost} 金，余 {t.Money+income-cost} 金":
                    cost==0 || !t.Money.HasValue?$"先核价再买{target}":$"冻结{target}，还差 {gap-income} 金");
                if(take && merge) steps.Add("先领晋升三选一，再核对精锐数");
                if(take && buyLetter && copies>0) steps.Add(t.Used?"把信给云迹，核对休整加层":"把信给云迹，确认装备后再交指令");
            }
            if(t.Reward || merge || buyLetter && !x.CloudLetter) use=false;
            if(use) steps.Add(skill);
            if(!t.Reward && !take && !willLevel && !use && copies>0 && placed==0 && BoardKnown)
                steps.Insert(0,"先让云迹上场，整备区只能参与激活");
            if(!t.Reward && !take && best==null && !willLevel && !use && infinite && x.Free>0)
                steps.Insert(0,"先用免费刷新找终端输出，留足买入本金");
            if(steps.Count==0) steps.Add(x.Free>0?"用一次免费刷新，再看新店":t.Money>=4 && t.Level>=2 && Grow?
                "刷一次，留足下张牌本金，刷新后核对 FREE":"留钱保战力，等下一轮商店");
            if(!use && (t.Reward || merge || buyLetter)) skill=t.Used?"本局指令已用":"完成当前选择后再判断指令";
            string reason=target==null || buyLetter?"":notesByName.GetValueOrDefault(target,"免费补战力");
            return new Advice(status,$"奇迹 {Count(miracle)}/2 · {rate} · 助力 {Count("助力")}/3 · 投资人 {Count("投资人")}/3",
                target==null?"暂不买牌":target+" · "+(buyLetter?gear:reason),sales.Length>0?steps[0]:"保留核心和激活搭档",
                upgrade,skill,"云迹 + 第二种奇迹 → 100 同本保底 → 328 免费刷新 → 补输出和本金",
                take&&!buyLetter?target:null,sales.FirstOrDefault(),use?cloud:null,Comparison:star)
                {Offer=target,Liquidate=sales,WillLevel=willLevel,Steps=steps.ToArray(),Power=growth,Formation=forecast,
                 Gear=gear,EquipmentPurchase=take&&buyLetter?target:null,
                 ShopImpact=string.Join("  ",new[]{reason,star,active && !infinite && layers>=280?"仍可能断刷，保留刷新费。":""}.Where(z=>z.Length>0))};
        }
    }
}
