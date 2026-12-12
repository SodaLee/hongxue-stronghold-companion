// QuinCoach · Regulation 1.0.1 · 2026-12-12
namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed partial class Situation
    {
        int Tin => 4*Grade("锡人")*Times;
        int Closure(int extra) => On("可露希尔") && Active ? Math.Min(8,Hires+extra)*2*Grade("可露希尔") : 0;
        bool TinFirst => x.Actions?.OtherTargets.Contains("锡人")!=true && Active && hand.Contains("锡人") && Invest<100 && Invest+Tin>=100 &&
            Grow && !t.Pressure && (Invest+Closure(0)<100 || shelf.Any(n=>n is "忍冬" or "黍" or "诗怀雅" or "仇白"));
        record Choice(string Name,int Value,string Effect);

        // Values determine ordering only. Effect text is the actual trigger amount.
        List<Choice> Targets(bool next=false)
        {
            var choices=new List<Choice>();
            foreach(var n in hand)
            {
                if (next && !On(n)) continue;
                int k=Grade(n)*Times;
                void Add(int priority,string effect)
                {
                    var (score,why)=Marginal(n,k);
                    choices.Add(new(n,priority+score,effect+(score>0 ? $"。{why}" : "")));
                }
                switch(n)
                {
                    case "锡人" when Active && Invest<100 && Grow && !t.Pressure:
                        if (TinFirst || Chase && Invest+Closure(0)<100)
                            Add(TinFirst ? 155 : t.Round<=9 && Invest+Tin+Closure(0)>=100 ? 118 : 45,$"投资人 +{Tin}");
                        break;
                    case "锏" or "哈洛德" when Marginal(n,k).Score>0:
                        Add(35,$"{string.Join("、",Bonds(n))}各 +{(n=="锏"?8:4)*k}（无需激活）"); break;
                    case "逻各斯" when Enabled("奥术") && Current("奥术")!=null:
                        Add(42,$"奥术 +{10*k}，远见 +{5*k}"); break;
                    case "霜叶" when Enabled("灵巧") && Current("灵巧")!=null: Add(28,$"灵巧 +{2*k}"); break;
                    case "雪猎" when Enabled("精准") && Current("精准")!=null: Add(40,$"谢拉格、精准各 +{4*k}"); break;
                    case "灰喉" when Enabled("精准") && Current("精准")!=null: Add(26,$"精准 +{2*k}"); break;
                    case "摆渡人" when Enabled("坚守") || Enabled("不屈"): Add(25,$"坚守、不屈各 +{k}"); break;
                    case "忍冬" when !Sir && Marginal(n,k).Score>0:
                        Add(32,$"{string.Join("、",Bonds(n))}各 +{6*k}"); break;
                    case "仇白" when Sir && Enabled("灵巧") && Current("灵巧")!=null: Add(35,$"炎、灵巧各 +{6*k}"); break;
                    case "拜松" when Sir && Enabled("坚守") && Current("坚守")!=null: Add(36,$"炎、坚守各 +{2*k}"); break;
                    case "忍冬" when Sir:
                        Add(90+6*k+(Current("迅捷")+Passive("迅捷")<40?12:0)+(jobs.ContainsKey(n)?12:0),
                            $"{string.Join("、",Bonds(n))}各 +{6*k}（无需激活）");
                        break;
                    case "拉普兰德" when Sir: Add(46+3*k,$"叙拉古 +{3*k}"); break;
                    case "奥斯塔" when Sir && Grow && x.Free==0:
                        Add(t.Money<=1 && !t.Pressure ? 120 : 52,$"免费刷新，按当前档位每次 1–3 刷");
                        break;
                    case "诗怀雅" when Grow:
                        Add(t.Money<3 && !next ? 135 : t.Round<10 && !t.Pressure ? 64+2*k : 30,$"盟约之币 ×{k}，使用后重算");
                        break;
                    case "黍" when !Sir: Add(68+8*k,$"炎 +{8*k}，远见 +{4*k}"); break;
                    case "仇白" when !Sir: Add(66+6*k+(Enabled("灵巧") && Current("灵巧")==null ? 10:0),$"炎、灵巧各 +{6*k}"); break;
                    case "截云" when !Sir:
                        Add(61+t.Level*k,t.Level>0?$"炎 +{t.Level*k}":$"炎 +当前本数 ×{k}，本数待识别");
                        break;
                    case "角峰" when Grow:
                        Add(!Sir && Count("炎")==0 && t.Round<=4 ? 60 : 16,"谢拉格按当前档位递增，每次至多 +8");
                        break;
                    case "拜松" when !Sir: Add(50+2*k+(t.Pressure && Enabled("坚守")?21:0),$"炎、坚守各 +{2*k}"); break;
                }
            }
            if (choices.Count==0)
                foreach(var n in hand)
                {
                    var traits=(Grade(n)==2?c._ops[n].Elite:c._ops[n].Normal).Traits;
                    var gain=traits.FirstOrDefault(y=>y.TraitDescription.StartsWith("<获得时>"));
                    if (gain==null || n=="锡人" && (!Grow || Invest>=100) ||
                        !Grow && n is "诗怀雅" or "角峰" or "奥斯塔") continue;
                    choices.Add(new(n,Grade(n),"按单次效果结算 · "+gain.TraitDescription.Replace("<获得时>","").Split('；',(char)10)[0]));
                }
            return choices.Where(y=>next || x.Actions?.OtherTargets.Contains(y.Name)!=true).OrderByDescending(y=>y.Value).ThenBy(y=>y.Name,StringComparer.Ordinal).ToList();
        }

        (string,string?) Charm(string? purchase,string? frozen)
        {
            var list=Targets();
            string face="";
            if (On("铃兰") && Grow)
            {
                var next=Targets(true);
                if (next.Count>0)
                {
                    face=$"铃兰身前一格放{next[0].Name}，下次进入休整时触发。";
                    Face("铃兰",next[0].Name);
                    if (Grade("铃兰")==2 && next.Count>1)
                        positions.Add($"精锐铃兰同一直线第二格放{next[1].Name}。");
                }
                else positions.Add("铃兰前方先上场一名有获得时特质的干员。");
            }
            if (purchase!=null && ClosingInvestor && Thirds.Contains(purchase))
                return ($"先买{purchase}开三投资人，再按新倍率选御守。"+face,null);
            if (purchase=="可露希尔" && Active && Invest<100 && Hires>0 && !TinFirst)
                return ("先上可露希尔，再看休整结束能否过百。"+face,null);
            if (list.Count==0) return (purchase is "忍冬" or "黍" or "仇白" or "截云" or "诗怀雅" or "拉普兰德" or "拜松" ?
                $"买入{purchase}后再给御守，先检查精锐与投资人。" : "等待可用的获得时目标。"+face,null);
            var pick=list[0];
            if (frozen!=null && list.Any(y=>y.Name=="诗怀雅") && Grow && !TinFirst && pick.Value<120)
                pick=list.First(y=>y.Name=="诗怀雅");
            if (purchase is "忍冬" or "黍" or "仇白" or "截云" && !hand.Contains(purchase)
                && pick.Name is "拜松" or "角峰" or "拉普兰德" or "奥斯塔" && pick.Value<100)
                return ($"先拿{purchase}，再比较御守目标。"+face,null);
            string multiple=Times==3?"三次":Times==2?"两次":"一次";
            var spare=list.FirstOrDefault(y=>y.Name!=pick.Name);
            if (spare!=null) notes.Add($"御守备选 · {spare.Name}，{spare.Effect}。");
            string timing=pick.Name=="锡人" && TinFirst ? "先用再买获得时干员，过百后重算。" : "";
            return ($"御守给{pick.Name}，{multiple}合计{pick.Effect}。{timing}{face}",pick.Name);
        }

        // Extra hires are counterfactual, e.g. a single purchase of Saria.
        (string? Name,string Effect,bool Worth) Copy(int extra)
        {
            int end=Closure(extra);
            if (end>0 && Invest+end<100 && (Invest+end*2>=100 || Chase && end>=8))
                return ("可露希尔",$"投资人再 +{end}",Invest+end*2>=100 || t.Round<=9);
            if (Sir && On("安洁莉娜") && Enabled("叙拉古") && Rolls>0)
                return ("安洁莉娜",$"叙拉古再 +{2*Math.Min(4,Rolls)*Grade("安洁莉娜")}",Rolls>=3);
            if (Sir && On("W") && Enabled("迅捷") && Current("迅捷") is <40)
                return ("W",$"迅捷再 +{12*Grade("W")}",Current("迅捷")+Passive("迅捷")<40);
            if (!Sir && Enabled("炎"))
            {
                int Gain(string n,int cap)=>On(n)?Math.Min(cap,Hires+extra)*2*Grade(n):0;
                int dusk=Gain("夕",12),breeze=Gain("风絮",8);
                if (dusk+breeze>0)
                    return (dusk>breeze?"夕":"风絮",$"炎再 +{Math.Max(dusk,breeze)}",Math.Max(dusk,breeze)>=8);
            }
            if (end>0 && Invest+end<100) return ("可露希尔",$"投资人再 +{end}",false);
            return (null,"没有值得复制的休整结束效果",false);
        }

        void Economy(string? purchase)
        {
            string source=x.Recruits.HasValue ? $"本轮获得 {Hires} 人" : $"识别购买 {Hires} 人，按此估算";
            if (Active)
            {
                string current=Layers.HasValue ? $"{Invest} 层" : "层数待填，暂按百层前";
                notes.Add($"投资人 {current} · 获得时 ×{Times}。");
                if (Invest<100)
                {
                    int end=Closure(0);
                    if (end>0) notes.Add($"{source}，可露希尔休整结束 +{end}"+(Layers.HasValue ? $" → {Invest+end} 层。" : "。"));
                    else if (hand.Contains("可露希尔") && !On("可露希尔")) positions.Add("可露希尔需在场才能按本轮获得数叠层。");
                    if (end>0 && Invest+end>=100 && !TinFirst) notes.Add("单靠可露希尔已够百层，御守可留给主线。");
                    else if (Layers.HasValue && end+Invest<100 && On("可露希尔"))
                        notes.Add($"算入单份可露希尔后还差 {100-end-Invest} 层。"+(hand.Contains("锡人")?$"御守点锡人可加 {Tin}。":""));
                }
            }
            else if (Chase) notes.Add($"还缺 {3-Count("投资人")} 名不同投资人，整备区可计。未激活时获得时只计一次。");
            else if (!t.Pressure && !Active) notes.Add("本局不再为凑三投资人花钱。");
            if (hand.Contains("塞雷娅") || shelf.Contains("塞雷娅"))
            {
                bool buy=!hand.Contains("塞雷娅");
                int extra=buy ? 1 : 0;
                var copy=Copy(extra);
                if (buy && Active && Invest<100 && Closure(0)+Invest<100 && Closure(1)+Invest>=100)
                    notes.Add("再获得一人，单份可露希尔就能过百，优先买更便宜的目标。");
                if (copy.Name!=null)
                {
                    string tag=buy ? copy.Worth ? purchase=="塞雷娅"?"建议买":"可考虑" : "暂缓买" : "已持有";
                    notes.Add($"{tag}塞雷娅。{source}"+(buy?"，含新购另加 1 人":"")+$"，复制{copy.Name}可使{copy.Effect}。");
                    if (copy.Name=="可露希尔" && Layers.HasValue)
                        notes.Add($"同样获得数下，单份 {Invest+Closure(extra)} 层，复制后 {Invest+2*Closure(extra)} 层，休整结束结算。");
                    if (!buy || copy.Worth) Face("塞雷娅",copy.Name);
                }
                else notes.Add("塞雷娅无优先复制目标，"+(t.Pressure?"仅按前排需求考虑。":"暂不为叠层购入。"));
            }
            if (Active && Invest<100 && hand.Contains("锡人") && !On("可露希尔"))
                notes.Add($"御守点锡人 +{Tin}，"+(Layers.HasValue ? $"至 {Invest+Tin} 层。" : "补填当前层数判断是否过百。"));
            if (Sir && hand.Contains("忍冬") && jobs.ContainsKey("忍冬"))
                notes.Add("转职计入忍冬自身所属盟约。");
        }
    }
}
