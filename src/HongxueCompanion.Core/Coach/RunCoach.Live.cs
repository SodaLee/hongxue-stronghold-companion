// QuinCoach · Regulation 1.0.1 · 2026-12-12
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed record LiveInputs(int? Investment = null, int? Vision = null, int? Speed = null,
    int? Recruits = null, int Free = 0, int? Casts = null, int? Controls = null,
    int? EliteWarfarins = null, IReadOnlyDictionary<string,string>? Transfers = null,
    LiveRoster? Board = null, int? Rolls = null,
    IReadOnlyDictionary<string,int>? Stacks=null, Decisions? Actions=null,
    IReadOnlyDictionary<string,string>? GearPairs=null, IReadOnlyDictionary<string,bool>? Locations=null)
{
    public IReadOnlyDictionary<string,int>? HudTiers {get;init;}
    public IReadOnlyDictionary<string,int>? ActiveCopies {get;init;}
    public IReadOnlyDictionary<string,bool>? Activation {get;init;}
    public int? CloudElitesOnField { get; init; }
    public int CloudCasts { get; init; } = 2;
    public int LetterBonus {get;init;}
    public bool VisionCapped {get;init;}
    public bool CloudLetter {get;init;}
    public int? Vacancies {get;init;}
    public int ConfirmedHires {get;init;}
}

public sealed partial class RunCoach
{
    // One evaluation uses one snapshot. Never mutate the shared tracked roster.
    private sealed partial class Situation
    {
        readonly RunCoach c;
        readonly Route route;
        readonly Turn t;
        readonly LiveInputs x;
        readonly HashSet<string> hand, shelf, field;
        readonly List<LiveUnit> units;
        readonly List<string> notes = [], positions = [];
        readonly Dictionary<string,string> jobs = [];
        readonly int observed;
        public string Placement => string.Join("\n",positions.Distinct());
        public string Comparison => string.Join("\n",notes.Distinct());
        public bool BoardKnown => units.Count>0 || x.Locations?.Count>0;
        bool Sir => route is Route.Chiave or Route.Siracusa;
        bool Bell => route is Route.Siracusa or Route.Suzuran;
        bool Grow => t.Round<14;
        bool Chase => Bell && x.Actions?.Sold.Any(n=>c.Has(n,"投资人"))!=true && !t.Pressure && t.Round<=10 && Invest<100 && c.Supply("投资人")>=3
            && !c._ban.IsCovenantBanned("投资人");
        int? Layers => x.Investment ?? (t.Investment100 ? 100 : null);
        int Invest => Layers ?? 0;
        bool Active => Count("投资人")>=3;
        public int GainTimes=>Times;
        int Times => Active ? Invest>=100 ? 3 : 2 : 1;
        int Hires => x.Recruits ?? observed;
        int Rolls => x.Rolls ?? t.Refreshes;
        public int Discount => x.Vision is int v ? v>=150 ? 2 : v>=80 ? 1 : 0 : t.ForesightDiscount;
        int Grade(string name) => t.Pool.IsElite(name) ? 2 : 1;
        bool On(string name) => field.Contains(name);
        bool Offered(string name) => shelf.Contains(name) && !hand.Contains(name);
        string[] Thirds => shelf.Where(n=>Offered(n) && c.Has(n,"投资人")).OrderBy(n=>n=="可露希尔"?0:1).ThenBy(n=>c._ops[n].Tier).ToArray();
        bool ClosingInvestor => Chase && Count("投资人")==2 && Thirds.Length>0;
        bool Has(string n,string b) => c.Has(n,b) || jobs.GetValueOrDefault(n)==b;
        IEnumerable<string> Bonds(string n) => c._ops[n].CoreCovenants.Concat(c._ops[n].AdditionalCovenants)
            .Concat(jobs.TryGetValue(n,out var job) ? new[]{job} : []).Distinct();
        bool Enabled(string b) => Count(b)>=(b=="投资人" || c._ops.Values.Any(o=>o.CoreCovenants.Contains(b)) ? 3 :
            b is "独行" or "调和" ? 1 : 2);
        public int Count(string b)
        {
            if (c._ban.IsCovenantBanned(b)) return 0;
            int count=(b is "远见" or "投资人" or "奇迹" ? hand : field).Count(n=>Has(n,b));
            // A visible tier establishes a lower bound. Never invent a specific operator.
            int tier=x.HudTiers?.GetValueOrDefault(b)??0;
            if(x.Activation?.TryGetValue(b,out bool activated)==true)
            {
                int threshold=b=="投资人" || c._ops.Values.Any(o=>o.CoreCovenants.Contains(b)) ? 3 :
                    b is "独行" or "调和" ? 1 : 2;
                return activated?Math.Max(count,threshold):Math.Min(count,threshold-1);
            }
            if (tier==0) return count;
            int minimum=b=="投资人" || c._ops.Values.Any(o=>o.CoreCovenants.Contains(b)) ? 3 :
                b is "独行" or "调和" ? 1 : 2;
            if (tier>=2 && Third.Contains(b)) minimum=3;
            return Math.Max(count,minimum);
        }
        public IEnumerable<string> Owned => hand;
        public bool BeforeShop(string n) => Bell && !t.Used && TinFirst && n is "忍冬" or "黍" or "仇白" or "诗怀雅" or "截云" or "拜松" or "拉普兰德";
        public bool Protect(string n) => jobs.ContainsKey(n) || BoardKnown && On(n);
        public Situation(RunCoach coach,Route id,Turn turn,HashSet<string> owned,List<ShopItem> offers)
        {
            c=coach; route=id; t=turn; x=t.Live ?? new();
            hand=new(owned); shelf=offers.Select(o=>o.Name).Where(n=>t.Reward || x.Actions?.Passed.Contains(n)!=true && x.Actions?.Sold.Contains(n)!=true).ToHashSet();
            var board=x.Board?.Round==t.Round ? x.Board : null;
            units=board?.Units.Where(u=>!u.NeedsReview && u.Name!=null && c.Ok(u.Name) && (!t.Pool.ManualLimits.ContainsKey(u.Name) || t.Pool.IsOwned(u.Name))).ToList() ?? [];
            observed=Math.Max(board?.Bought.Count ?? 0,x.ConfirmedHires);
            hand.UnionWith(units.Select(u=>u.Name!));
            field=units.Count>0 ? units.Where(u=>!u.Mark.Slot.Bench).Select(u=>u.Name!).ToHashSet() : x.Locations?.Count>0 ? [] : new(hand);
            if (x.Locations!=null)
                foreach(var (name,deployed) in x.Locations.Where(e=>hand.Contains(e.Key)))
                    if (deployed) field.Add(name); else field.Remove(name);
            if (board?.Units.Count>units.Count || board?.Unlocated.Count>0)
                notes.Add("棋盘有待确认位置，请先核对人数。");
            if (x.Transfers!=null)
                foreach(var (name,bond) in x.Transfers)
                {
                    if (!hand.Contains(name) || c.Has(name,bond) || c._ban.IsCovenantBanned(bond)
                        || bond is "投资人" or "远见" or "奇迹" || !c._ops.Keys.Any(n=>c.Has(n,bond)))
                        notes.Add($"未采用转职 {name}→{bond}，请核对。");
                    else jobs[name]=bond;
                }
        }

        public Plan Adapt(Plan p)
        {
            var order=p.Order.ToList();
            var goals=p.Goals.ToList();
            if (Sir)
            {
                goals[0]=("叙拉古",Count("叙拉古")<3 ? 3 : 6);
                if (Count("叙拉古")<6) order.AddRange(shelf.Where(n=>c.Has(n,"叙拉古")));
            }
            if (route==Route.DurNar && Grow) order.AddRange(["佩佩","薇薇安娜","Mon3tr"]);
            if (Bell && Grow)
            {
                order.AddRange(["铃兰","塞雷娅"]);
                if (!Sir && t.Round<=3 && Count("炎")==0 && !hand.Contains("角峰") &&
                    !shelf.Any(n=>c.Has(n,"炎"))) order.Add("角峰");
                if (Chase || Active) order.AddRange(["锡人","山","可露希尔","老鲤","凛御银灰"]);
                if (route==Route.Suzuran && Count("炎")<3) order.AddRange(shelf.Where(n=>c.Has(n,"炎")));
            }
            if (!Chase && !Active && route!=Route.Chiave) goals.RemoveAll(g=>g.Bond=="投资人");
            int level=p.Level;
            if (Chase && Count("投资人")==2 && !ClosingInvestor && t.Level>=3 && t.Level<5 &&
                !c._ops.Keys.Any(n=>c.Ok(n) && c.Has(n,"投资人") && !hand.Contains(n) && c._ops[n].Tier<=t.Level))
            {
                level=Math.Max(level,t.Level+1);
                notes.Add("本级已无新的投资人可出，留升本费，别在本级追第三名。");
            }
            if (Bell && t.Level==5 && Active && Invest<100 && t.Round<=11 && !t.Pressure &&
                !hand.Contains("可露希尔") && c.Ok("可露希尔")) level=5;
            if (route==Route.Suzuran) goals[0]=("炎",Count("炎")>=3 && c.Supply("炎")>=6 && t.Round>=9 ? 6 : 3);
            if (route==Route.DurNar && t.Level==4 && !t.Pressure && Grow && Discount==2) level=Math.Max(level,5);
            string goal=Goal();
            if (x.Actions?.Sold.Any(n=>c.Has(n,"投资人"))==true && Bell && !Active)
                goal="本轮已卖投资人，暂停追三投资人，优先当前战力。";
            if (x.Actions is { } choices && choices.Passed.Concat(choices.Sold).Any(n=>goal.Contains(n)))
                goal="已按本轮买卖调整，先用现有阵容补战力。";
            if (t.Pressure) goal="先稳阻挡与治疗。"+goal;
            if (TinFirst && !t.Used && Grow) goal="锡人可立即过百。先给御守，再买有获得时效果的干员。";
            if (ClosingInvestor) goal=$"先看第三名投资人（{string.Join("、",Thirds)}），凑齐后再触发获得时。";
            if (!Grow) goal="首领战只看即时战力。"+(Sir ? $"当前叙拉古 {Count("叙拉古")} 人。" : "换下仅在战斗后产层的干员。");
            return p with {Direction=goal,Level=level,Order=order.Distinct().ToArray(),Goals=goals.ToArray()};
        }
        string Goal()
        {
            if (route==Route.DurNar)
            {
                if (!Enabled("远见")) return $"远见还缺 {2-Count("远见")} 人，先补不同名，整备区也计数。";
                if (!On("空弦") || !On("华法琳"))
                    return "远见已开，优先"+string.Join("、",new[]{"空弦","华法琳"}.Where(n=>!On(n)).Select(n=>
                        (hand.Contains(n)?"上场":Offered(n)?"本店拿":"找")+n))+"。";
                return Discount==2 ? "远见折扣已满，转向精准和迅捷，保留叠层产金。" :
                    $"主叠远见，下一档 { (Discount==0 ? 80 : 150) } 层。先对齐空弦的转授位。";
            }
            if (Sir && Count("叙拉古")<3)
                return $"先凑三叙，还缺 {3-Count("叙拉古")} 人。"+(hand.Contains("复奏") && t.Refreshes==0 ?
                    $"激活后再首刷，复奏可叠 {3*Grade("复奏")} 层。" : "先补不同名。");
            if (route==Route.Chiave && t.Refreshes<4 && t.Level<=2)
                return $"二本四刷还需 {4-t.Refreshes} 次，扣掉免费次数至少留 {Math.Max(0,4-t.Refreshes-x.Free)} 金。";
            if (!Sir && Count("炎")<3) return $"补三炎，还差 {3-Count("炎")} 人。优先能立刻给炎叠层的干员。";

            if (Sir && Current("迅捷") is int speed && speed+Passive("迅捷")<40 && hand.Contains("忍冬"))
                return $"迅捷算上休整还差 {40-speed-Passive("迅捷")} 层，检查是否已激活。";
            if (Sir) return Count("叙拉古")<6 ? $"主叠叙拉古，六叙还差 {6-Count("叙拉古")} 人，先上不同名。" :
                "六叙齐，保住人数，补精锐和输出。";
            if (Chase && !Active) return $"炎已开，找 {3-Count("投资人")} 名不同投资人，先留整备区。";
            return Active && Invest>=100 ? "百层已到，御守转叠炎，缺钱再取币。" :
                "主叠炎，按获得次数比较风絮与夕，停止为远期收益拆阵。";
        }

        public bool? Wants(string n)
        {
            if (!Grow) return null;
            if (route==Route.DurNar && n=="华法琳" && t.Pool.IsElite(n) && t.Pool.CountOf(n)==1) return true;
            if (hand.Contains(n) && !t.Pool.IsOwned(n)) return false;
            if (!Bell) return null;
            if (n=="塞雷娅" && !t.Pressure) return !hand.Contains(n) && Copy(1).Worth;
            if (n=="铃兰") return t.Round<13 && !t.Pool.IsElite(n) && Targets().Any();
            if (n=="锡人") return Chase && (!Active || TinFirst || Invest<100 && t.Pool.OneFromPromotion(n));
            if (n=="可露希尔" && Active && Invest<100 && Grow && !t.Pressure) return !hand.Contains(n) || t.Pool.OneFromPromotion(n);
            if (c.Has(n,"投资人") && !c.Has(n,"炎") && !t.Pressure && (!Chase || Active)) return false;
            if (n=="诗怀雅" && t.Round>=13 && t.Money>=4 && Count("炎")>=3) return false;
            return null;
        }
        public int Weight(string n)
        {
            if (!Grow) return 0;
            if (t.Pressure && n is "泡泡" or "蛇屠箱" or "夜莺" or "塞雷娅") return 70;
            if (route==Route.DurNar)
            {
                if (n is "空弦" or "华法琳" && !hand.Contains(n)) return 94;
                if (n=="华法琳" && t.Pool.IsElite(n)) return 58;
                if (n=="佩佩" && On("空弦") && x.Controls>=10) return 64;
                if (c.Has(n,"远见") && Count("远见")==1 && !hand.Contains(n)) return 70;
            }
            if (ClosingInvestor && Thirds.Contains(n)) return n==Thirds.First() ? 145 : 95;
            if (Bell && n=="塞雷娅" && Copy(1).Worth) return Copy(1).Name=="可露希尔" ? 100 : 50;
            if (Bell && n=="铃兰" && Targets().Count()>1 && t.Round<=10) return 42;
            if (Bell && n=="可露希尔" && Active && Invest<100 && Hires>1) return 72;
            if (Bell && n=="诗怀雅" && t.Money<=3) return 45;
            if (Sir && n=="忍冬" && (Times>1 || Current("迅捷")+Passive("迅捷")<40)) return 58;
            if (Sir && n=="安洁莉娜" && Rolls>=3) return 40;
            if (route==Route.Chiave && n=="奥斯塔" && 4-t.Refreshes>x.Free) return 12;
            if (route==Route.Suzuran && n is "风絮" or "夕" && Hires>=4) return 40;
            if (route==Route.Suzuran && n=="黍" && Times>1) return 58;
            return 0;
        }
        public string? Reason(string n)
        {
            if (ClosingInvestor && Thirds.Contains(n)) return "补齐三投资人，买后再用御守";
            if (n=="塞雷娅" && Bell && !t.Pressure) return "复制"+Copy(1).Name;
            if (n=="华法琳" && t.Pool.IsElite(n)) return "普精各转授一次";
            if (n=="忍冬" && Sir) return $"获得时叙拉古、迅捷各 +{6*(BeforeShop(n)?3:Times)}";
            if (n=="奥斯塔" && Sir && t.Refreshes<4) return "补免费刷新";
            if (n=="黍" && Bell) return $"获得时炎 +{8*(BeforeShop(n)?3:Times)}，远见 +{4*(BeforeShop(n)?3:Times)}";
            return null;
        }
        public void Explain(string? purchase)
        {
            if (Sir && hand.Contains("忍冬") && !jobs.ContainsKey("忍冬") && Count("谢拉格")==2
                && !c._ban.IsCovenantBanned("谢拉格") && On("忍冬"))
                notes.Add("若有变形同构体与谢拉格不融冰，可转忍冬补三谢拉格，转后再用御守。");
            if (route==Route.DurNar && On("空弦") && On("凛御银灰") && !jobs.ContainsKey("空弦") && !c._ban.IsCovenantBanned("灵巧"))
                notes.Add("若有灵巧转职，可给空弦后让凛御银灰面向她，确认转职后重算上限。");
            if (jobs.Count>0) notes.Add("已计转职 · "+string.Join("、",jobs.Select(p=>p.Key+"→"+p.Value)));
            if (!Grow) return;
            if (Bell) Economy(purchase);
            if (Sir && hand.Contains("忍冬") && Count("迅捷")==1)
            {
                var partner=hand.Where(n=>!On(n) && Has(n,"迅捷")).OrderBy(n=>n).FirstOrDefault();
                if (partner!=null) positions.Add($"把整备区的{partner}换上场开迅捷。");
                else if (shelf.FirstOrDefault(n=>c.Has(n,"迅捷") && Offered(n)) is string partnerOffer)
                    notes.Add($"本店{partnerOffer}上场可补第二名迅捷，忍冬已叠层数随激活生效。");
            }
            if (route==Route.Chiave && purchase=="奥斯塔" && t.Refreshes<4)
                notes.Add("买到奥斯塔后先更新免费余次，再算四刷差额。");
            if (route==Route.DurNar && purchase=="空弦" && On("华法琳"))
                positions.Add("买完空弦先上场，放在华法琳身前一格，再选指令目标。");
            if (route==Route.Chiave && hand.Contains("安洁莉娜") && Rolls>0 && Enabled("叙拉古"))
                notes.Add($"安洁莉娜上场可在休整结束给叙拉古 +{Math.Min(Rolls,4)*Grade("安洁莉娜")*2}。");
        }

        // Rows increase downwards. Directions are instructions, not observed facings.
        void Face(string from,string to,bool reverse=false)
        {
            var anchor=units.FirstOrDefault(u=>u.Name==to && !u.Mark.Slot.Bench);
            var sources=units.Where(u=>u.Name==from && !u.Mark.Slot.Bench).ToArray();
            if (anchor==null || sources.Length==0)
            {
                positions.Add(reverse ? $"{from}背对{to}，身后一格留给{to}。" : $"{from}朝向相邻的{to}。");
                return;
            }
            var b=anchor.Mark.Slot;
            foreach(var u in sources)
            {
                var a=u.Mark.Slot;
                int dx=(b.Col-a.Col)*(reverse?-1:1),dy=(b.Row-a.Row)*(reverse?-1:1);
                string action=Math.Abs(dx)+Math.Abs(dy)!=1 ? $"移至{to} {b} 的相邻直格，"+(reverse?"背对":"朝向")+to :
                    dx==1?"朝右":dx==-1?"朝左":dy==1?"朝下":"朝上";
                positions.Add($"{from} {a} {action}（{to} {b}）。");
            }
        }
    }
}
