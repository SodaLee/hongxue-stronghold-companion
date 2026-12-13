// QuinCoach 0.5: distinguish deploy thresholds, ongoing production and carry demand.
namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed partial class Situation
    {
        private string[] finishers=[];
        private string[] goals=[];
        private string carry="";
        private static readonly string[] Third=["精准","奥术","聚合","坚守","助力","不屈"];
        private bool Available(string b)=>!c._ban.IsCovenantBanned(b) && c.Supply(b)>=2;
        private static string Benefit(string b,int count)=> (b,count) switch
        {
            ("精准",3)=>"覆盖所有远程，忽视 30% 防御与法抗",
            ("奥术",3)=>"叠减法抗并破隐",("坚守",3)=>"分摊伤害并附加脆弱",
            ("聚合",3)=>"治疗范围增加庇护",("助力",3)=>"休整加层从 2 到 4",
            ("不屈",3)=>"地面被击倒时全队回技",
            ("精准",_)=>"精准干员加攻击",("奥术",_)=>"追加法伤",("灵巧",_)=>"范围攻速",
            ("迅捷",_)=>"技能结束概率回技",("坚守",_)=>"全队加生命",("聚合",_)=>"持续治疗",
            ("助力",_)=>"全队防御与休整叠层",("突袭",_)=>"切入与攻血增益",
            ("远见",_)=>"每 10 层产 2 金，整备区也计入",_=>"地面再部署"
        };
        private void SetGoals(Plan plan)
        {
            string[] choices=route switch {
                Route.Suzuran=>["夕","烛煌","仇白","余","截云"],
                Route.Siracusa or Route.Chiave=>["荒芜拉普兰德","蕾缪安","贝洛内","伺夜"],
                Route.DurNar=>["蕾缪安","逻各斯","妮芙","空弦"],
                _=>plan.Core
            };
            finishers=choices.Where(c.Ok).ToArray();
            var late=finishers.Where(n=>c._ops[n].Tier>=5).ToArray();
            carry=(late.Length>0 ? late : finishers).OrderByDescending(n=>n==t.Focus?1000:
                (hand.Contains(n)?14:0)+(t.Pool.IsElite(n)?5:0)+(shelf.Contains(n)?7:0)
                +Bonds(n).Where(Small.Contains).Sum(b=>Math.Min(6,(Current(b)??0)/12)+(Enabled(b)?3:0))
                -Array.IndexOf(finishers,n)*2).FirstOrDefault()??"";
            string[] preferred=route switch {
                Route.Suzuran=>["精准","灵巧","奥术","迅捷","聚合"],
                Route.Siracusa or Route.Chiave=>["精准","迅捷","奥术","灵巧"],
                Route.DurNar=>["精准","迅捷","灵巧","远见"],
                _=>["精准","灵巧","迅捷","奥术"]
            };
            goals=(carry==""?Array.Empty<string>():Bonds(carry).Where(Small.Contains))
                .Concat(preferred).Concat(Small.Where(b=>Count(b)>0))
                .Append("远见").Distinct().Where(Available).ToArray();
        }

        // A production estimate is not a forecast of actual casts, kills or board placement.
        private (int Units,string Text) Production(string n,string b)
        {
            int k=hand.Contains(n)?Grade(n):1;
            int hire=Math.Max(0,Hires+(hand.Contains(n)?0:1));
            (int value,string when)=(n,b) switch
            {
                ("折光","精准") or ("Miss.Christine","奥术")=> (3,"休整结束"),
                ("迷迭香","精准" or "助力")=>(10,"休整结束"),
                ("卡达","灵巧" or "奥术")=>(1,"休整结束"),
                ("W","迅捷")=>(12,"休整结束"),
                ("引星棘刺","迅捷")=>(16,"休整结束"),
                ("隐德来希","灵巧" or "不屈")=>(12,"休整结束"),
                ("蛇屠箱","坚守")=>(4,"休整结束"),
                ("夕","奥术")=>(2*Math.Min(12,hire),"休整结束按获得数"),
                ("风絮","聚合")=>(2*Math.Min(8,hire),"休整结束按获得数"),
                ("空弦","精准" or "远见") or ("青枳","坚守" or "迅捷")=>(3,"进入休整"),
                ("渡桥","远见")=>(2,"休整结束"), ("寒檀","远见")=>(3,"每次休整首尾各"),
                ("伺夜","精准")=>(8,"击倒每次 +"+2*k+"，每回合上限"),
                ("霍尔海雅","精准" or "奥术")=>(8,"开技每次 +"+4*k+"，每战上限"),
                ("鸿雪","精准")=>(16,"开技每次 +"+4*k+"，每战上限"),
                ("云迹","灵巧" or "奇迹")=>(6,"开技每次 +"+3*k+"，每回合上限"),
                ("陨星","灵巧" or "迅捷")=>(2,"开技每次 +"+k+"，每回合上限"),
                ("妮芙","迅捷")=>(20,"恐惧每次 +"+4*k+"，每回合上限"),
                ("黍","远见")=>(4*Times,"获得时"),
                ("逻各斯","远见")=>(5*Times,"获得时"),
                _=>(0,"")
            };
            if (value==0)
            {
                value=Gains(n,Times).FirstOrDefault(y=>y.Bond==b).Gain;
                when="获得时";
            }
            if (value==0) return (0,"");
            // The buying trigger happens before deployment. Never assume it activates its own bond.
            if (when=="获得时" && (!Enabled(b) && n is not ("忍冬" or "锏" or "哈洛德") || hand.Contains(n)))
                return (0,"");
            if (!Grow && when=="进入休整") return (0,"");
            int rate=value*k;
            int weight=when.Contains("上限")?Math.Max(1,rate/2):rate;
            if (when!="获得时" && Grow) weight*=Math.Clamp(14-t.Round,1,3);
            return (weight,$"{when}{b} +{rate}");
        }

        private readonly Dictionary<string,(int Score,string? Why)> values=[];
        private (int Score,string? Why) Partner(string n)
        {
            if (values.TryGetValue(n,out var old)) return old;
            var reasons=new List<string>();
            int total=0;
            if (hand.Contains(n))
            {
                if (!RepeatGain(n)) return (0,null);
                var gains=Gains(n,Times).Where(g=>Enabled(g.Bond) && goals.Contains(g.Bond)).ToArray();
                return values[n]=(Math.Min(38,gains.Sum(g=>g.Gain*3)),"再买触发"+string.Join("、",gains.Select(g=>g.Bond+" +"+g.Gain))+"，同名不增加盟约人数");
            }
            foreach(var b in goals.Where(b=>c.Has(n,b)))
            {
                int count=Count(b);
                int? known=b=="远见"?x.Vision:Current(b);
                bool direct=carry!="" && Has(carry,b);
                bool third=count==2 && Third.Contains(b);
                var (weight,text)=Production(n,b);
                bool need=count==1 || third;
                if (!need && (weight==0 || count==0)) continue;
                bool spare=need && b!="远见" && hand.Any(m=>!On(m) && Has(m,b));
                int baseScore=need && !spare ? (third?44:32)+Math.Min(28,(known??0)/2):0;
                if (need && !spare)
                {
                    string layers=known is int v?$"，已有 {v} 层":"";
                    reasons.Add((b=="远见"?"买入":"上场")+$"开 {count+1}{b}{layers}，{Benefit(b,count+1)}");
                }
                if (weight>0)
                {
                    reasons.Add(text);
                    baseScore+=10+Math.Min(32,weight*2);
                    if (b=="灵巧" && known>=40) reasons.Add("40 层后每层仍加 1 攻速");
                }
                if (baseScore==0) continue;
                if (b=="远见")
                {
                    if (x.Vision is int v)
                    {
                        int gap=10-v%10;
                        int immediate=n=="黍"?4*Times:n=="逻各斯"?5*Times:0;
                        if (count>=2 && immediate>=gap)
                        {
                            reasons.Add($"跨整十可得 {(v%10+immediate)/10*2} 金");
                            baseScore+=22;
                            if (v<80 && v+immediate>=80 || v<150 && v+immediate>=150)
                            {
                                baseScore+=16;
                                reasons.Add("远见干员再减 1 金");
                            }
                        }
                        if (v is >=70 and <80 or >=140 and <150) baseScore+=15;
                    }
                    if (t.Pressure || t.Round>=12) baseScore/=3;
                }
                else if (t.Pressure && b is "坚守" or "聚合") baseScore+=26;
                if (direct && b!="远见") baseScore+=16;
                else if (goals.Take(4).Contains(b)) baseScore+=8;
                total+=baseScore;
            }
            return values[n]=(total,reasons.Count==0?null:string.Join("，",reasons));
        }

        public bool RepeatGain(string n)
        {
            if (!hand.Contains(n) || t.Pool.IsElite(n) || t.Pool.CountOf(n)!=1 || t.Round>=14) return false;
            return Gains(n,Times).Any(g=>Enabled(g.Bond) && goals.Contains(g.Bond) &&
                (g.Gain>=4 || Bell && Active || Current(g.Bond)+g.Gain>=Threshold(g.Bond) && Current(g.Bond)<Threshold(g.Bond)));
        }

        private string CarryRole()=>carry switch
        {
            "蕾缪安"=>"精准、迅捷每 5 层加攻击，三精准兼顾远程穿透",
            "夕"=>"按本轮获得人数叠炎和奥术，三奥术补减抗",
            "烛煌"=>"用炎的元素爆发叠层，迅捷补回技",
            "荒芜拉普兰德"=>"精锐后全体叙拉古击倒叠层，三奥术补减抗",
            "贝洛内"=>"叙拉古、突袭每 2 层加攻击",
            "逻各斯"=>"奥术、远见每 3 层加攻速",
            "妮芙"=>"恐惧触发迅捷叠层，远见兼顾资金",
            _=>""
        };
        public string Formation()
        {
            var lines=new List<string>();
            if (carry!="")
            {
                string links=string.Join("、",Bonds(carry).Where(b=>!c._ban.IsCovenantBanned(b)));
                string transition=finishers.FirstOrDefault(n=>hand.Contains(n) && c._ops[n].Tier<5)??"";
                string next=finishers.FirstOrDefault(n=>n!=carry && c._ops[n].Tier>=5)??"";
                lines.Add((transition!=""&&!hand.Contains(carry)?$"{transition}过渡 → ":"")+$"后期核心  {carry} · {links}"+(next!=""?$"  /  备选 {next}":""));
            }
            string role=CarryRole();
            if (role.Length>0) lines.Add(role);
            foreach(var bond in goals.Where(b=>Count(b)>0 || carry!="" && Has(carry,b)).OrderByDescending(b=>
                (b=="精准"?6:0)+(carry!="" && Has(carry,b)?4:0)+(Count(b)==1?2:0)).Take(3))
            {
                int count=Count(bond);
                int target=count<=1?2:count==2 && Third.Contains(bond)?3:0;
                var reserves=hand.Where(n=>!On(n) && Has(n,bond)).ToArray();
                var bench=reserves.FirstOrDefault();
                if (count==0 && reserves.Length>=2 && bond!="远见")
                {
                    lines.Add($"已有{reserves[0]}、{reserves[1]}，上场开 2{bond}");
                    continue;
                }
                if (count>0 && target>0 && bench!=null && bond!="远见")
                {
                    lines.Add($"已有{bench}，上场开 {target}{bond} · {Benefit(bond,target)}");
                    continue;
                }
                var candidates=c._ops.Keys.Where(n=>c.Ok(n) && !hand.Contains(n) && c.Has(n,bond)
                    && x.Actions?.Passed.Contains(n)!=true && x.Actions?.Sold.Contains(n)!=true)
                    .Select(n=>(Name:n,Source:Production(n,bond),Tier:c._ops[n].Tier))
                    .Where(a=>target>0 || a.Source.Units>0)
                    .OrderByDescending(a=>a.Tier<=t.Level).ThenByDescending(a=>a.Source.Units)
                    .ThenBy(a=>a.Tier).ThenBy(a=>a.Name,StringComparer.Ordinal).Take(2).ToArray();
                if (candidates.Length==0) continue;
                string ListName(string name)=>c._ops[name].Tier>t.Level?$"{name}（{c._ops[name].Tier}本）":name;
                var first=candidates.First();
                lines.Add((count==0?bench!=null?$"上场{bench}再补 1{bond}":$"筹备{bond}（缺 2 人）":target==0?$"叠{bond}":$"开 {target}{bond}")+"  找 "+
                    string.Join("、",candidates.Select(a=>ListName(a.Name)))+
                    (first.Source.Text!=""?$" · {first.Name}{first.Source.Text}":$" · {Benefit(bond,target)}"));
            }
            if (Enabled("远见") && x.Vision is int v)
                lines.Add($"远见 {v}，差 {10-v%10} 层获 2 金"+(v<150?$"，差 {(v<80?80:150)-v} 层再减价":"，折扣已满"));
            return string.Join("\n",lines);
        }

        public string ShopImpact(IEnumerable<string> ordered)=>string.Join("\n",ordered.Distinct()
            .Where(n=>BattleReason(n)!=null).Take(3).Select(n=>$"{n} · {BattleReason(n)}"));
    }
}
