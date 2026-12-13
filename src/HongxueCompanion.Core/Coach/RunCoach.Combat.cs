// QuinCoach · Regulation 1.0.1 · 2026-12-12
namespace HongxueCompanion.Core.Coach;

public sealed partial class RunCoach
{
    private sealed partial class Situation
    {
        public (string,string?) Select(string? purchase,string? frozen)
        {
            if (t.Reward) return ("先领取免费奖励，更新持有后再算。",null);
            var result=route==Route.DurNar ? Combat() : Charm(purchase,frozen);
            return t.Used ? ("本轮已用，下面仅比较收益。",null) : result;
        }

        (string,string?) Combat()
        {
            if (!Grow) return ("首领战停止追战后层数，优先输出站位。",null);
            if (!On("空弦") || !Enabled("远见") || !On("华法琳") && !On("佩佩"))
            {
                if (hand.Contains("空弦") && hand.Contains("华法琳")) Face("华法琳","空弦");
                foreach(var n in new[]{"霍尔海雅","陨星","云迹","地灵","砾","冻河","鸿雪"})
                    if (On(n) && Bonds(n).Any(Enabled))
                        return ($"远见组合未就绪。若{n}本轮能触顶，备选给{n}，上限 +{t.Round}。",n);
                return ("等两远见与在场转授位就绪。休整期叠层不吃战斗上限。",null);
            }
            int w=!On("华法琳") ? 0 : x.ActiveCopies?.TryGetValue("华法琳",out int placed)==true ? placed : units.Count>0 && x.Locations?.ContainsKey("华法琳")!=true ?
                units.Count(u=>!u.Mark.Slot.Bench && u.Name=="华法琳") : t.Pool.CountOf("华法琳");
            int elite=Math.Clamp(x.EliteWarfarins ?? t.Pool.EliteCount("华法琳"),0,w);
            bool uncertain=w<t.Pool.CountOf("华法琳") && x.EliteWarfarins==null && t.Pool.EliteCount("华法琳")>0 && t.Pool.Ordinary("华法琳")>0;
            if (uncertain) notes.Add("多张华法琳品质待核，暂按精锐优先上场。");
            if (w>0) Face("华法琳","空弦");
            if (w>1) positions.Add(elite>0 && w>elite ? "一普一精分别占空弦两侧。" : "同品质转授只计一份，空出重复位。");
            bool pepe=On("佩佩");
            if (pepe) Face("佩佩","空弦",true);
            if (pepe) positions.Add("佩佩周围八格覆盖眩晕或沉睡区。");
            if (On("渡桥")) positions.Add("空弦可面向相邻渡桥，另算下轮休整叠层。");
            int Percent(string name)
            {
                int bonus=On("Mon3tr") ? 30*Grade("Mon3tr") : 0;
                if (On("凛御银灰") && (Has(name,"谢拉格") || Has(name,"灵巧")))
                {
                    // Only one square in front. Prefer the multi-grant recipient.
                    if (name=="空弦" || !Has("空弦","灵巧") && !Has("空弦","谢拉格"))
                    {
                        Face("凛御银灰",name);
                        bonus+=75*Grade("凛御银灰");
                    }
                }
                return 100+bonus;
            }
            int aPct=Percent("空弦"),pPct=pepe ? Percent("佩佩") : 100;
            if (On("Mon3tr")) positions.Add("Mon3tr 放在空弦斜角"+(pepe?"，兼顾佩佩":"")+"。");
            int Fixed(string name) => On("薇薇安娜") && Bonds(name).Any(b=>Has("薇薇安娜",b)) ? 7*Grade("薇薇安娜") : 0;
            static int Gain(int rate,int limit,int pct,int flat,int? events)
            {
                int raw=limit*rate*pct;
                int cap=(raw+99)/100+flat;
                if (raw%100==0) cap-=cap%rate;
                return events.HasValue ? Math.Min(cap,events.Value*rate) : cap;
            }
            int neighbors=(w>elite?1:0)+(elite>0?1:0)+(pepe?1:0)
                +(On("凛御银灰") && (Has("空弦","灵巧") || Has("空弦","谢拉格")) ? 1 : 0);
            int amiya=On("阿米娅") && neighbors<4 ? Grade("阿米娅") : 0;
            if (amiya>0 && w>0) Face("阿米娅","空弦");
            if (On("阿米娅") && neighbors==4) notes.Add("空弦四邻已满，未计阿米娅。");
            int W(int boost,int? casts)
            {
                int Part(int rate)
                {
                    int baseGain=Gain(rate,7,aPct,Fixed("空弦")+boost,casts);
                    return baseGain+amiya*((baseGain+rate-1)/rate);
                }
                return (w>elite ? Part(1) : 0)+(elite>0 ? Part(2) : 0);
            }
            int P(int boost)=>pepe ? Gain(Grade("佩佩"),9,pPct,Fixed("佩佩")+boost,x.Controls) : 0;
            int r=t.Round, regular=W(0,x.Casts)+P(0);
            int a=W(r,x.Casts)-W(0,x.Casts),p=P(r)-P(0);
            bool ceiling=w>0 && x.Casts==null || pepe && x.Controls==null;
            var other=pepe ? Bonds("佩佩").Where(Enabled).ToArray() : [];
            var shared=Bonds("空弦").Where(Enabled).Where(b=>b!="远见").ToArray();
            string Forecast(int total)
            {
                if (x.Vision is not int v) return "";
                int end=v+total;
                return $" → {end} 层，产 {(end/10-v/10)*2} 金"+(v<150 && end>=150?"，达 150":v<80 && end>=80?"，达 80":"");
            }
            notes.Add((ceiling?"未填次数按上限试算":"按输入次数试算")+" · 调位后战斗远见（仅转授与佩佩）");
            notes.Add($"不用 +{regular}{Forecast(regular)}\n给空弦 +{regular+a}（多 {a}）{Forecast(regular+a)}"
                +(pepe ? $"\n给佩佩 +{regular+p}（多 {p}）{Forecast(regular+p)}" : ""));
            if (shared.Length>0) notes.Add("空弦的"+string.Join("、",shared)+"同步获得上述层数。");
            if (other.Length>0) notes.Add("给佩佩还可让自身"+string.Join("、",other)+$"各多 {p} 层。");
            if (pepe && w>0)
            {
                int hit=Enumerable.Range(0,150).FirstOrDefault(k=>W(r,k)-W(0,k)>p,-1);
                if (hit>=0) notes.Add($"固定佩佩触发数，空弦开技至少 {hit} 次，远见收益才严格更高。");
            }
            if (amiya>0 && w>0) notes.Add($"已计阿米娅对每笔有效转授 +{amiya}，不加成佩佩。");
            if (aPct>100 || pPct>100 || Fixed("空弦")>0 || pepe && Fixed("佩佩")>0)
                notes.Add($"按建议覆盖计上限 · 空弦 {aPct}% +{Fixed("空弦")}"+
                    (pepe?$"，佩佩 {pPct}% +{Fixed("佩佩")}":"")+"，另加坚雷。");
            if (a==0 && p==0) return ("预计都未突破原上限，保留指令或改给其他触顶位。",null);
            string name=p>a || p==a && other.Length>0 ? "佩佩" : "空弦";
            string qualifier=ceiling || uncertain ? "按假设优先" : "优先";
            return ($"{qualifier}给{name}，远见多 {Math.Max(a,p)} 层。"+(ceiling?"补填开技和控场次数可重算。":""),name);
        }
    }
}
