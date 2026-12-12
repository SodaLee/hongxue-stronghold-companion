// QuinCoach 0.4 · separate stack arithmetic from heuristic weights used for ordering.
namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed partial class Situation
    {
        private static readonly string[] Small=["灵巧","迅捷","突袭","坚守","精准","聚合","奥术","助力","不屈"];
        private static readonly string[] Tanks=["镜匠","角峰","拜松","泡泡","蛇屠箱","摆渡人","幽灵鲨","艾丝黛尔","折桠","塞雷娅","斥罪"];
        private static readonly string[] Ranged=["蓝毒","陨星","截云","卡达","灰喉","复奏","空弦","雪猎","奥斯塔","承曦格雷伊"];
        private static readonly string[] Medics=["褐果","莎草","瑰盐","哈洛德","华法琳","夜莺"];
        private bool Mirror => On("镜匠") || hand.Contains("镜匠") && t.Pool.IsElite("镜匠");
        private bool MissingTank => !Tanks.Any(On);
        private bool NeedDamage => !Ranged.Any(On);
        private bool NeedHeal => !Medics.Any(On) && !Enabled("聚合");
        private static int? Threshold(string b)=>b switch {"迅捷" or "灵巧"=>40,"突袭"=>50,_=>null};
        private int? Current(string bond)=>bond switch
        {
            "迅捷" when x.Speed.HasValue=>x.Speed,
            _=>x.Stacks!=null && x.Stacks.TryGetValue(bond,out var value)?value:null
        };
        private int Passive(string b)
        {
            if (!Enabled(b)) return 0;
            int amount=(Mirror?1:0)+(Enabled("助力") ? Count("助力")>=3?4:2 : 0);
            if (b=="迅捷" && On("W")) amount+=12*Grade("W");
            if (b=="迅捷" && On("引星棘刺")) amount+=16*Grade("引星棘刺");
            if (b=="迅捷" && On("焰尾")) amount+=units.Count(u=>u.Mark.Slot.Bench)*Grade("焰尾");
            if (b=="精准" && On("折光")) amount+=3*Grade("折光");
            if (b=="奥术" && On("Miss.Christine")) amount+=3*Grade("Miss.Christine");
            if (b is "精准" or "助力" && On("迷迭香")) amount+=10*Grade("迷迭香");
            if (On("隐德来希") && Has("隐德来希",b)) amount+=12*Grade("隐德来希");
            if (On("淬羽赫默")) amount+=units.Count(u=>u.Mark.Slot.Bench && Has(u.Name!,b))*Grade("淬羽赫默");
            if (b=="坚守" && On("蛇屠箱")) amount+=4*Grade("蛇屠箱");
            if (b is "灵巧" or "奥术" && On("卡达")) amount+=Grade("卡达");
            if (b=="聚合" && On("风絮")) amount+=2*Grade("风絮")*Math.Min(8,Hires);
            if (b=="奥术" && On("夕")) amount+=2*Grade("夕")*Math.Min(12,Hires);
            return amount;
        }
        private static string Stat(string b,int level)=>b switch
        {
            "坚守"=>$"全队生命 +{25+level*1.2:0.#}%",
            "精准"=>$"攻击 +{10+level*1.2:0.#}%",
            "灵巧"=>$"攻速 +{10+level}",
            "迅捷"=>$"回技概率 {Math.Min(100,20+level*.35):0.##}%",
            "聚合"=>$"每秒治疗 {16+level*.12:0.##}% 攻击力",
            "奥术"=>$"附加法伤 {20+level*.4:0.#}%",
            "助力"=>$"全队防御 +{15+level*1.2:0.#}%",
            "不屈"=>$"再部署概率 {Math.Min(100,18+level*.4):0.#}%",
            "突袭"=>level>=50?"全队攻速 +50":$"攻击与生命 +{25+level}%",
            _=>""
        };
        private IEnumerable<(string Bond,int Gain)> Gains(string n,int factor)
        {
            if (n is "忍冬" or "锏" or "哈洛德")
            {
                foreach(var b in Bonds(n).Intersect(Small))
                    yield return (b,factor*(n=="忍冬"?6:n=="锏"?8:4));
            }
            if (n=="逻各斯") yield return ("奥术",10*factor);
            if (n=="仇白") yield return ("灵巧",6*factor);
            if (n=="霜叶") yield return ("灵巧",2*factor);
            if (n=="雪猎") yield return ("精准",4*factor);
            if (n=="灰喉") yield return ("精准",2*factor);
            if (n=="拜松") yield return ("坚守",2*factor);
            if (n=="摆渡人") {yield return ("坚守",factor); yield return ("不屈",factor);}
        }
        // Compare against the end-of-preparation total without the action.
        private (int Score,string Why) Marginal(string n,int k)
        {
            int bonus=0;
            var reasons=new List<string>();
            foreach(var (b,gain) in Gains(n,k))
            {
                if (!Enabled(b) || Current(b) is not int known) continue;
                int baseline=known+Passive(b),end=baseline+gain;
                int? target=Threshold(b);
                bool cross=baseline<target && end>=target;
                int points=cross ? 86 : (int)Math.Round(6d*gain/(1+baseline/35d));
                if (t.Pressure && b is "坚守" or "不屈" or "聚合") points+=32;
                if (baseline>=target) points/=6;
                bonus+=points;
                reasons.Add($"{b} {known}"+(baseline>known?$" +休整 {baseline-known}":"")+
                    $" +{gain} → {end}"+(cross?$"，跨 {target} 层":""));
            }
            return (bonus,string.Join("、",reasons));
        }

        public string BattleSummary()
        {
            var lines=new List<string>();
            foreach(var b in Small.Where(b=>Current(b)!=null && Count(b)>0))
            {
                int v=Current(b)!.Value;
                if (!Enabled(b))
                {
                    lines.Add($"{b} {v} 层，差一人激活");
                    continue;
                }
                int add=Passive(b);
                string line=$"{b} {v}"+(add>0?$" → {v+add}":"")+$" · {Stat(b,v+add)}";
                if (Threshold(b) is int limit)
                    line+=v+add<limit?$"，差 {limit-v-add} 层":v<limit?"，休整可达档":"，已达档";
                lines.Add(line);
            }
            if (Mirror)
                lines.Add("镜匠"+(Grade("镜匠")==2?"（精锐可留整备区）":"（需上场）")+"，休整结束已激活的附加盟约各 +1");
            return string.Join("\n",lines);
        }

        private int OpeningWeight(string n)
        {
            if (!Grow) return 0;
            if (n=="镜匠")
            {
                if (t.Pool.IsElite(n)) return 0;
                if (t.Pool.CountOf(n)==2) return 86;
                if (hand.Contains(n)) return t.Round<=4 ? 10:0;
                int active=Small.Count(Enabled);
                bool cross=Small.Any(b=>Enabled(b) && Current(b) is int v && v+Passive(b)==Threshold(b)-1);
                return (t.Round<=4 ? MissingTank ? 112:40 : 12)+Math.Min(30,active*8)+(cross?94:0);
            }
            if (t.Round>4 || hand.Contains(n)) return 0;
            if (MissingTank && Tanks.Contains(n)) return 28;
            if (NeedDamage && Ranged.Contains(n)) return 31;
            if (!MissingTank && !NeedDamage && NeedHeal && Medics.Contains(n)) return 38;
            return 0;
        }

        private (int Score,string? Why) Partner(string n)
        {
            if (hand.Contains(n)) return (0,null);
            int total=0;
            string? reason=null;
            foreach(var b in Small.Where(b=>c.Has(n,b) && !c._ban.IsCovenantBanned(b)))
            {
                int? value=Current(b);
                int count=Count(b);
                if (value==null || value<=0 || count==0) continue;
                bool third=count==2 && b is "精准" or "聚合" or "坚守" or "不屈" or "助力" or "奥术";
                if (count!=1 && !third) continue;
                int priority=(count==1?22:12)+Math.Min(50,value.Value);
                if (value>=Threshold(b)) priority+=42;
                if (t.Pressure && b is "坚守" or "聚合") priority+=30;
                total+=priority;
                reason=$"可补第 {count+1} 名{b}，已有 {value} 层，{Stat(b,value.Value)}";
            }
            return (total,reason);
        }

        private string? RestBreakpoint(string n)
        {
            if (hand.Contains(n) || !Grow) return null;
            (string b,int gain)=n switch
            {
                "W"=>("迅捷",12), "引星棘刺"=>("迅捷",16),
                "卡达"=>("灵巧",1), "隐德来希"=>("灵巧",12),
                _=>("",0)
            };
            if (gain==0 || Count(b)==0 || Current(b) is not int v || Threshold(b) is not int cap) return null;
            int end=v+Passive(b);
            return end<cap && end+gain>=cap ? $"上场后休整可补{b} +{gain}，达到 {cap} 层档位" : null;
        }

        public Plan BattlePlan(Plan p)
        {
            var added=new List<string>();
            if (Grow && (t.Round<=5 || Small.Count(Enabled)>=2 || t.Pool.CountOf("镜匠")==2))
                added.Add("镜匠");
            foreach(var n in shelf.Order(StringComparer.Ordinal))
            {
                if (RestBreakpoint(n)!=null || Partner(n).Score>=30 || t.Round<=4 && OpeningWeight(n)>0 ||
                    Bell && Marginal(n,Times).Score>=60) added.Add(n);
            }
            return p with {Order=[..p.Order,..added],Keep=[..p.Keep,"镜匠"]};
        }
        public int BattleWeight(string n)
        {
            int gain=Bell && !hand.Contains(n) ? Marginal(n,Times).Score : 0;
            return OpeningWeight(n)+Partner(n).Score+gain+(RestBreakpoint(n)!=null?62:0);
        }
        public string? BattleReason(string n)
        {
            if (n=="镜匠" && t.Pool.CountOf(n)==2) return "晋升后可留整备区，休整结束仍给已激活小盟约各 +1";
            if (n=="镜匠") return MissingTank?"前期补挡三与群攻，兼叠已激活小盟约":"兼顾战力和已激活小盟约";
            if (RestBreakpoint(n) is string rest) return rest;
            if (Partner(n).Why is string why) return why;
            if (Bell && Marginal(n,Times) is {Score:>0} benefit) return benefit.Why;
            return null;
        }
    }
}
