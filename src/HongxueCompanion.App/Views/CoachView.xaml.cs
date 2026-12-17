// QuinCoach · 0.9 · 2026-12-13
using System.Windows;
using System.Windows.Controls;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Services;
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.ViewModels;

namespace HongxueCompanion.App.Views;

public partial class CoachView : UserControl
{
    private LiveRoster? _board;
    private RunTracker _tracker=null!;
    private long _promotedUntil;
    private Route? _followed;
    private Decisions _actions=Decisions.Empty(), _trial=Decisions.Empty();
    private Advice? _lastAdvice;
    private readonly Dictionary<string,(string Preferred,long At)> _alternatives=[];
    private readonly List<(string Name,int Old,int After,bool Elite)> _undoSales=[];
    private bool _preview;

    private readonly Dictionary<string,bool> _locations=[];
    private readonly CoachPurchases _journal=new();
    private readonly CoachRoster _stable=new();
    private HashSet<string> _gear=[];
    internal event Action<IReadOnlyList<string>,DateTimeOffset?,int?>? Purchases;
    internal void ConfirmShop(IReadOnlyList<string> names,DateTimeOffset? at,int? round)
    {
        if(round.HasValue && _lastRound.HasValue && round<_lastRound) return;
        var unique=_journal.Credit(round,names.Where(_names.Contains),false);
        var all=unique.Concat(names.Where(_gear.Contains)).ToArray();
        if (all.Length==0) return;
        Purchases?.Invoke(all,at,round);
        if(all.Length>unique.Length) Record("购入装备 "+string.Join("、",all.Where(_gear.Contains)),true);
        Bought(unique,round);
    }
    private void ConfirmBoard(LiveRoster board)
    {
        if (!PurchaseEnabled() || board.Observations.LastOrDefault() is not {PersonalBoard:true} f ||
            board.Round!=f.Round || board.Map!=f.Map || _lastRound!=null && _lastRound!=board.Round) return;
        var extra=_journal.Credit(board.Round,board.Bought.Where(_names.Contains),true);
        if (extra.Length==0) return;
        Purchases?.Invoke(extra,f.Frame.Time,board.Round);
        Bought(extra,board.Round);
    }
    private void Bought(IReadOnlyList<string> names,int? round)
    {
        if (round.HasValue && _lastRound.HasValue && round!=_lastRound) return;
        foreach(var name in names.Where(_names.Contains))
        {
            _stable.Purchased(name,hireTiers.GetValueOrDefault(name),DateTimeOffset.UtcNow);
            var prior=_alternatives.GetValueOrDefault(name);
            _actions.Purchase(name,Environment.TickCount64-prior.At<=5500?prior.Preferred:null);
            _undoSales.RemoveAll(a=>a.Name==name);
        }
        if (names.Count>0)
        {
            InventoryHint.Text="本轮购入  "+string.Join("、",names.Select(n=>n+" ×"+_pool.CountOf(n)));
            _alternatives.Clear();
            Record(InventoryHint.Text,true);
        }
        Render();
    }
    private void Skip(object sender,RoutedEventArgs e)
    {
        if (_lastAdvice is not { } a) return;
        var decisions=_preview?_trial:_actions;
        if (a.Liquidate.Length>0) decisions.Keep.UnionWith(a.Liquidate);
        else if (a.Offer!=null) decisions.Passed.Add(a.Offer);
        else if (a.Cast!=null) decisions.OtherTargets.Add(a.Cast);
        else if (a.WillLevel)
        {
            if (_preview) _trial=_trial with {Stay=true};
            else _actions=_actions with {Stay=true};
        }
        Render();
    }
    private void Rethink(object sender,RoutedEventArgs e)
    {
        if (_preview) _trial=Decisions.Empty();
        else _actions=Decisions.Empty();
        _alternatives.Clear();
        Render();
    }
    private void UndoSale(object sender,RoutedEventArgs e)
    {
        foreach(var entry in _undoSales.ToArray())
        {
            if (_pool.CountOf(entry.Name)!=entry.After) continue;
            _actions.Sold.Remove(entry.Name);
            _actions.Keep.Add(entry.Name);
            Correction?.Invoke(entry.Name,entry.Old,entry.Elite);
        }
        _undoSales.Clear();
        _tracker.CancelSale();
        Record("撤销售出推断",true);
        InventoryHint.Text="已撤销上次售出推断。";
        Render();
    }
    private bool _free,_fallback,_onlyOperators;

    internal Func<bool> PurchaseEnabled {get;set;}=()=>true;
    internal event Action? ScanRequested;
    internal event Action<string,int,bool>? Correction;
    private void Scan(object sender,RoutedEventArgs e)=>ScanRequested?.Invoke();
    private void RemoveOne(object sender,RoutedEventArgs e)=>Correct(-1);
    private void AddOne(object sender,RoutedEventArgs e)=>Correct(1);
    private void ToggleElite(object sender,RoutedEventArgs e)=>Correct(0);
    private void PickMember(object sender,SelectionChangedEventArgs args)
    {
        if (AllMembers.SelectedIndex<=0 || AllMembers.SelectedItem is not string name) return;
        ChooseName(name);
        AllMembers.SelectedIndex=0;
    }
    private void SetField(object sender,RoutedEventArgs e)=>Place(true);
    private void SetReserve(object sender,RoutedEventArgs e)=>Place(false);
    private void RestoreBoard(object sender,RoutedEventArgs e)
    {
        pieces.ResetLocations();
        _locations.Clear();
        Record("恢复位置识别");
        InventoryHint.Text="已恢复自动判断上场名单。";
        Render();
    }
    private void Place(bool deployed)
    {
        var name=Member.Text.Trim();
        if (!_names.Contains(name)) { InventoryHint.Text="请先选择搜索结果。";return; }
        if (!_pool.IsOwned(name)) Correct(1);
        foreach(var copy in pieces.Items.Where(p=>p.Name==name)) copy.Manual=deployed;
        _locations[name]=deployed;
        Record(name+(deployed?" 手动上场":" 手动整备"));
        InventoryHint.Text=name+(deployed?"已计入上场":"已计入整备区")+"，本轮优先使用校正。";
        Render();
    }
    private void Correct(int delta)
    {
        string name=Member.Text.Trim();
        if (!_names.Contains(name) || delta<=0 && !_pool.IsOwned(name))
        {
            InventoryHint.Text="请点击头像，或输入部分姓名、首字母后选中干员。";
            return;
        }
        var entry=InventoryEntry.Read(_pool,name).Adjust(delta);
        if(delta==-1) _actions.Sale(name);
        if(delta==1)
        {
            RememberCard(name);
            _actions.Purchase(name,null);
            if(entry.Stars>_pool.EliteCount(name)) { BonusUsed.IsChecked=true; _promotedUntil=Environment.TickCount64+20000; }
        }
        ApplyEdits([entry],$"已校正 {name} ×{entry.Count}",remember:delta!=-1);
    }
    internal void Reconcile(LiveRoster board,int? money,IReadOnlyList<ShopItem> offers)
    {
        if (_lastRound!=null && board.Round!=_lastRound) return;
        if (board.Observations.LastOrDefault() is not {PersonalBoard:true} observed ||
            observed.Round!=board.Round || observed.Map!=board.Map ||
            raw?.Observations.LastOrDefault()?.Frame.Time>observed.Frame.Time) return;
        ConfirmBoard(board);
        if(PurchaseEnabled() && _journal.WitnessBatch(board,offers,money) is {} proof && proof.Names.All(_names.Contains))
        {
            Purchases?.Invoke(proof.Names,proof.At,board.Round);
            Bought(proof.Names,board.Round);
            InventoryHint.Text+=" · 商店与新增整备格复核";
        }
        var displayed=_stable.Display(board,_pool);
        if (displayed!=null)
        {
            bool different=_board==null || !_board.Units.Select(u=>(u.Id,u.Name,u.Mark.Slot,u.NeedsReview))
                .SequenceEqual(displayed.Units.Select(u=>(u.Id,u.Name,u.Mark.Slot,u.NeedsReview)));
            raw=board;
            _board=displayed;
            RefreshSlots();
            if (different) Render();
        }
        var sales=_tracker.ObserveBoard(board,money,_pool,_coach!.SaleValue,offers);
        string changes=string.Join("、",_tracker.BoardChanges.Where(n=>sales.All(s=>!n.StartsWith("待核对 "+s.Name+" "))));
        if(changes.Length>0 || sales.Count==0)
            Record(changes.Length>0?changes:"棋盘与余额",changes.Length>0,money);
        if (sales.Count==0)
        {
            if(changes.Length>0) Render();
            return;
        }
        _board=board;
        _undoSales.Clear();
        foreach(var sold in sales)
        {
            int before=_pool.CountOf(sold.Name),after=before-sold.Count;
            if (after<0) continue;
            _undoSales.Add((sold.Name,before,after,_pool.IsElite(sold.Name)));
            if (after==0) _locations.Remove(sold.Name);
            _actions.Sale(sold.Name);
            Correction?.Invoke(sold.Name,after,false);
        }
        InventoryHint.Text="推断已卖 "+string.Join("、",sales.Select(a=>a.Name+" ×"+a.Count))+" · "+_tracker.SaleProof;
        Record(InventoryHint.Text,true,money);
        Render();
    }
    internal void InventoryChanged(bool promoted)
    {
        if (promoted)
        {
            BonusUsed.IsChecked=true;
            _tracker.ResetBoard();
            Record("合成精锐 · "+string.Join("、",_pool.Owned.Where(_pool.IsElite)),true);
        }
        if (promoted) _promotedUntil=Environment.TickCount64+20000;
        if (promoted && !_tracker.Reward(_tracking.TerminalLevel,_shop,true,_free)) _shop=[];
        Render();
    }
    internal void UpdateLayers(int round,CovenantScan counts)
    {
        if (_lastRound.HasValue && round!=_lastRound) return;
        _tracker.Update(round,counts);
        Record(counts.Blocked?"联防暂停":"盟约更新");
        Render();
    }
    private Dictionary<string,string> _jobMap = [];
    internal void SetBoard(LiveRoster board)
    {
        if(board.Round!=null && _lastRound!=null && board.Round!=_lastRound) return;
        ConfirmBoard(board);
        var shown=_stable.Display(board,_pool);
        raw=shown==null?null:board;
        if(shown!=null) _board=shown;
        RefreshSlots();
        Render();
    }
    private RunCoach? _coach;
    private BanViewModel _ban = null!;
    private TrackingViewModel _tracking = null!;
    private DeployPoolState _pool = null!;
    private HashSet<string> _names = [];
    private ShopItem[] _shop = [];
    private Fit[] _ranked = [];
    private int? _lastRound;
    private bool _busy, _recorded;
    private long _shopAt;
    private readonly System.Windows.Threading.DispatcherTimer _expiry = new() { Interval = TimeSpan.FromSeconds(5) };
    internal event Action<string>? OpeningChanged;

    public CoachView()
    {
        InitializeComponent();
        InitFeeds();
        Reward.ItemsSource=new[]{"自动判断三选一","强制普通商店","强制晋升三选一"};
        Reward.SelectedIndex=0;
        Refresh.ItemsSource = new[]{"自动计刷"}.Concat(Enumerable.Range(0,5).Select(i=>$"手动已刷 {i} 次")).ToArray();
        Discount.ItemsSource = new[] { "远见未满 80", "远见 80+", "远见 150+" };
        Refresh.SelectedIndex = Discount.SelectedIndex = 0;
        _expiry.Tick += (_,_) => { _expiry.Stop(); _shop = []; Render(); };
        IsVisibleChanged += (_,_) => { if (IsVisible) Render(); else StopAlpha(); };
    }

    internal void Connect(IEnumerable<Operator> ops, BanViewModel ban, TrackingViewModel tracking, DeployPoolState pool, Dictionary<string,string> jobs,IEnumerable<Equipment> equipment)
    {
        _jobMap=jobs;
        _ban = ban;
        _pool = pool;
        _tracking = tracking;
        _names = ops.Where(x=> !x.IsRotatedOut && !x.IsCustom && x.RequiredStrategyId.Length == 0)
            .Select(x=>x.Name).ToHashSet();
        foreach(var op in ops.Where(o=>_names.Contains(o.Name))) hireTiers[op.Name]=op.Tier;
        _tracker=new(ops);
        _gear=equipment.Select(g=>g.Name).ToHashSet();
        AllMembers.ItemsSource=new[]{"全部干员"}.Concat(_names.OrderBy(n=>n,StringComparer.CurrentCulture)).ToArray();
        AllMembers.SelectedIndex=0;
        _coach = new(ops,ban,equipment);
        Mode.ItemsSource = new[] { "自动 · 跟随实战", "昆图斯 · 不稳定要素", "二本叙拉古 · 贾维",
            "铃兰叙拉古 · 御守之力", "坚雷 · 远见", "铃兰 · 大炎投资人", "云迹倒转 · 夕（幻画为真）", "云迹倒转 · 缪缪（至纯凝结）", "铃兰 · 自动分流", "复奏 · 二重奏" };
        Mode.SelectedIndex = 0;
        ban.BansChanged += UpdateRanks;
        tracking.PropertyChanged += (_,e) =>
        {
            if (e.PropertyName == nameof(TrackingViewModel.Economy))
            {
                var next = tracking.Economy?.Round;
                if (next.HasValue && _lastRound != next)
                {
                    _lastRound = next;
                    ResetTurn();
                }
                Render();
            }
            if (e.PropertyName is nameof(TrackingViewModel.TerminalLevel) or nameof(TrackingViewModel.OperatorProgress)
                or nameof(TrackingViewModel.IsTerminalLevelRestored)) Render();
        };
        UpdateRanks();
    }

    internal void OpeningFailed(string message)
    {
        if (_lastRound > 0) return;
        SoloSummary.Text = message;
        SoloSummary.Visibility = Visibility.Visible;
    }

    internal void SetRecorded(bool recorded, BanScreenResult? result = null)
    {
        SoloSummary.Text = "";
        if (_coach is { } advisor && result is { SelectedGroup: not SoloSide.None })
        {
            string Line(SoloSide side)
            {
                var pick = advisor.GroupPick(result, side);
                string label = side == SoloSide.Left ? "左组" : "右组";
                return (side == result.SelectedGroup ? "已选" : "可选") + label + "  " +
                    (pick.Viable ? pick.Label : "可选路线均受限");
            }
            var grey = string.Join("、", result.AdditionalCovenants.Where(c => c.IsBanned).Select(c => c.Name));
            SoloSummary.Text = Line(SoloSide.Left) + "\n" + Line(SoloSide.Right) + "\n小盟约 " +
                result.AdditionalCovenants.Count + " 项" + (grey.Length > 0 ? " · 禁用 " + grey : "");
        }
        _recorded = recorded;
        UpdateRanks();
    }

    internal void NewRun()
    {
        _recorded = false;
        SoloSummary.Text = "";
        ResetFeeds();
        Once.IsChecked=HasLetter.IsChecked=VisionCap.IsChecked=false;
        Letters.Text=CloudSkills.Text=Spaces.Text="";
        pieces.Reset(); recentCards.Clear();
        edits.NewRun();
        history.Clear(); loaded=null; cursor=-1; ShowStep();
        _tracker.Reset();
        _journal.Reset();
        _stable.Reset();
        Member.Text="";
        _followed=null;
        _promotedUntil=0;
        InventoryHint.Text="";
        _lastRound = null;
        _board = null;
        ResetTurn();
        Mode.SelectedIndex = FocusBox.SelectedIndex = Discount.SelectedIndex = 0;
        Hundred.IsChecked = Pressure.IsChecked = false;
        UpdateRanks();
    }

    private void ResetTurn()
    {
        _busy = true;
        Spaces.Text=CloudSkills.Text="";
        edits.NewRound();rolls.Reset();pieces.ResetLocations();pulseSource="";
        _actions=Decisions.Empty();
        _trial=Decisions.Empty();
        _undoSales.Clear();
        _alternatives.Clear();
        _tracker.ResetBoard();
        _stable.Reset();
        raw=null; _board=null;
        InventoryHint.Text="";
        RefreshSlots();
        _locations.Clear();
        _journal.Credit(_lastRound,[],false);
        _expiry.Stop();
        _shop = [];
        BonusUsed.IsChecked=false;
        StopAlpha();
        Used.IsChecked=false;
        Reward.SelectedIndex=0;
        _promotedUntil=0;
        _free=_fallback=false;
        Refresh.SelectedIndex = 0;
        ClearFields();
        _busy = false;
    }

    internal void UpdateShelf(IEnumerable<ShopItem> items,bool free=false,bool fallback=false)
    {
        if (_coach == null) return;
        var original=items.ToArray();
        var incoming = original.Where(x=>_names.Contains(x.Name) || _gear.Contains(x.Name))
            .Select(x=>new ShopItem { Name=x.Name, Price=x.Price }).ToArray();
        _shopAt = Environment.TickCount64;
        _expiry.Stop();
        if (incoming.Length > 0) _expiry.Start();
        bool opsOnly=original.All(i=>_names.Contains(i.Name));
        bool stateChanged=free!=_free || _fallback!=fallback || _onlyOperators!=opsOnly;
        _onlyOperators=opsOnly;
        _free=free; _fallback=fallback;
        if (!stateChanged && _shop.Select(x=>(x.Name,x.Price)).SequenceEqual(incoming.Select(x=>(x.Name,x.Price)))) return;
        if (_shop.Length==3 && incoming.Length>0 && !_shop.Select(x=>x.Name).SequenceEqual(incoming.Select(x=>x.Name)) &&
            _tracker.Reward(_tracking.TerminalLevel,_shop,_promotedUntil>Environment.TickCount64,false))
            _promotedUntil=0;
        _shop = incoming;
        Render();
    }

    private void UpdateRanks()
    {
        if (_coach == null) return;
        _busy = true;
        _ranked = _coach.Rank();
        _followed=null;
        var focus = FocusBox.SelectedItem as string;
        var names = new[]{"按持有池判断变形分支"}.Concat(_coach.FocusChoices()).ToArray();
        FocusBox.ItemsSource = names;
        FocusBox.SelectedIndex = Math.Max(0,Array.IndexOf(names,focus));
        var first = _ranked.First();
        bool known = _recorded || _ban.BannedNames.Count + _ban.BannedCovenants.Count > 0;
        string head = known ? (_recorded ? "推荐" : "按手动禁用") : "未录入 · 预览";
        Opening.Text = first.Viable ? $"{head}  {first.Label}\n{first.Reason}" : "可选路线均受限，请核对禁用。";
        OpeningChanged?.Invoke(known ? first.Viable ? $"推荐 {first.Label}  ›" : "路线受限 · 查看原因  ›" : "录入后查看策略推荐  ›");
        Ranking.Text = string.Join("\n",_ranked.Select((x,i)=> $"{(x.Viable ? (i+1).ToString() : "×")}  {x.Label}\n    {x.Reason}"));
        _busy = false;
        Render();
    }

    private void Changed(object sender, RoutedEventArgs e) => Render();
    private void ClearFields() => Round.Text = Level.Text = Money.Text = Cost.Text = Cards.Text = Hand.Text =
        Inv.Text = Vision.Text = Speed.Text = Recruits.Text = Free.Text = Rolls.Text =
        Archetto.Text = Pepe.Text = Warfarin.Text = Transfers.Text = PairGear.Text = SmallStacks.Text = "";
    private void ClearManual(object sender, RoutedEventArgs e)
    {
        _busy = true;
        ClearFields();
        Refresh.SelectedIndex=Reward.SelectedIndex=Discount.SelectedIndex=0;
        Hundred.IsChecked=false;
        _busy = false;
        Render();
    }
    private static string[] Parse(string text) => text.Split([' ', '、', ',', '，','\t','\n','\r'],StringSplitOptions.RemoveEmptyEntries);

    private void Render()
    {
        if (_busy || _coach == null || _ranked.Length == 0 || !IsVisible) return;
        ResolvePieces(); ShowRolls();
        var warnings = new List<string>();
        int? Read(TextBox box, int? auto, int min,int max,string name)
        {
            if (string.IsNullOrWhiteSpace(box.Text)) return auto;
            if (int.TryParse(box.Text,out int value) && value>=min && value<=max) return value;
            warnings.Add($"{name}应为 {min}–{max}");
            return null;
        }
        var hud = _tracking.Economy;
        bool local=Round.Text.Length==0 && Hand.Text.Length==0 && Cards.Text.Length==0 && hud?.IsPreparation!=false;
        long nowMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool Current(FeedFrame? f)=>local && f!=null && CoachFeed.Fresh(f,nowMs) && (hud?.Round==null || f.Round==hud.Round);
        var externalHud=Current(hudFrame)?hudFrame:null;
        var externalArk=Current(arkFrame) && (externalHud==null || arkFrame?.Round==externalHud.Round)?arkFrame:null;
        var externalUnits=externalHud?.Units??externalArk?.Units;
        var externalCounts=FieldCounts(externalUnits);
        var externalLayers=externalHud?.Bonds?.ToDictionary(b=>b.Name,b=>b.Total);
        int round = Read(Round,hud?.Round??externalHud?.Round??externalArk?.Round,1,15,"回合") ?? 0;
        bool replay = Round.Text.Length > 0 && hud?.Round != round;
        int level = Read(Level,externalHud?.Level??(replay || (_tracking.IsTerminalLevelRestored && _tracking.ManualTerminalLevel == null)
            ? null : _tracking.TerminalLevel),1,6,"本数") ?? 0;
        int? money = Read(Money,replay ? null : hud?.Money,0,999,"资金");
        int? cost = Read(Cost,replay || Level.Text.Length > 0 && level != _tracking.TerminalLevel ? null : hud?.UpgradeCost,0,999,"升级价");
        var pool=externalUnits!=null?CoachFeed.Pool(externalUnits,_pool):_pool;
        if(feedClock.IsEnabled)
        {
            var sources=new List<string>();
            if(externalHud?.Band is "band_copy" or "band_upgrade") sources.Add(externalHud.Band=="band_copy"?"夕":"缪尔赛思");
            if(externalHud!=null) sources.Add("HUD "+(externalHud.Units!=null?"阵容 ":"")+(externalLayers?.Count>0?"层数":""));
            if(externalArk!=null) sources.Add("ArkACT "+(externalArk.Shop!=null?"货架 ":"")+(arkReader.Refreshes is int rollsSeen?$"接入后换店 {rollsSeen} 次":"")+(arkReader.Gap?" · 有缺帧":""));
            string delta=externalHud!=null?hudReader.Change:externalArk!=null?arkReader.Change:"";
            BridgeText.Text=sources.Count==0?"未取得有效快照，按画面或手动推演":string.Join(" · ",sources)+(delta.Length>0?" · "+delta:"");
        }
        AdoptButton.Visibility=externalUnits is {Length:>0} && (externalHud?.Units!=null?externalHud:externalArk)?.Partial==false?Visibility.Visible:Visibility.Collapsed;
        if (!string.IsNullOrWhiteSpace(Hand.Text))
        {
            pool = new();
            foreach (var entry in Parse(Hand.Text))
            {
                if (entry == "-") continue;
                string n = entry.TrimEnd('*');
                if (!_names.Contains(n)) { warnings.Add("未收录 " + n); continue; }
                pool.SetCount(n,pool.CountOf(n)+1);
                if (entry.EndsWith('*')) pool.SetEliteCount(n,pool.EliteCount(n)+1);
            }
        }
        ShopItem[] shop = replay || Environment.TickCount64 - _shopAt >= 5000 ? [] : _shop;
        if (!string.IsNullOrWhiteSpace(Cards.Text))
            shop = Parse(Cards.Text).Where(n=>n!="-").Select(n=>{
                var parts=n.Replace('＝','=').Split('=');
                int price=parts.Length==2 && int.TryParse(parts[1],out int k) && k is >=1 and <=99?k:0;
                return new ShopItem {Name=parts[0],Price=price};
            }).ToArray();
        foreach (var n in shop.Select(x=>x.Name).Concat(pool.Owned).Distinct())
            if (!_gear.Contains(n) && (!_names.Contains(n) || _ban.IsBanned(n))) warnings.Add("请核对 " + n);
        bool simulate=!string.IsNullOrWhiteSpace(Hand.Text);
        var jobs=new Dictionary<string,string>();
        foreach(var raw in Parse(Transfers.Text))
        {
            var pair=raw.Replace('＝','=').Split('=');
            if (pair.Length!=2 || !_names.Contains(pair[0]) ||
                !_jobMap.ContainsValue(_jobMap.GetValueOrDefault(pair[1],pair[1])) ||
                !jobs.TryAdd(pair[0],_jobMap.GetValueOrDefault(pair[1],pair[1])))
                warnings.Add("转职未采用 "+raw);
        }
        int? elites=Read(Warfarin,simulate ? Parse(Hand.Text).Count(n=>n=="华法琳*") : null,0,9,"精锐华法琳");
        bool realShelf=!replay && string.IsNullOrWhiteSpace(Cards.Text);
        bool reward=Reward.SelectedIndex==2 || Reward.SelectedIndex==0 && (!realShelf || _onlyOperators) && shop.Length==3 && _tracker.Reward(level,shop,
            realShelf && Environment.TickCount64<_promotedUntil,realShelf && _free);
        if (_fallback && realShelf && !reward) shop=[];
        if(!reward && externalArk?.Shop is {} direct)
        {
            var extra=shop.Where(o=>_gear.Contains(o.Name) && !direct.Any(f=>f.Name==o.Name));
            shop=direct.OrderBy(f=>f.Slot).Select(f=>new ShopItem{Name=f.Name,Price=f.Price}).Concat(extra).ToArray();
        }
        int? Auto(string n)=>replay || simulate ? null : externalLayers?.TryGetValue(n,out int k)==true?k:_tracker.Value(n);
        bool preview=replay || simulate || !realShelf;
        if (_preview!=preview)
        {
            _preview=preview;
            _trial=Decisions.Empty();
            _alternatives.Clear();
        }
        var stacks=replay || simulate ? new Dictionary<string,int>() : _tracker.Levels();
        if(externalLayers!=null) foreach(var (n,value) in externalLayers) stacks[n]=value;
        foreach(var term in Parse(SmallStacks.Text))
        {
            var parts=term.Replace('＝','=').Split('=');
            if (parts.Length==2 && int.TryParse(parts[1],out int value) && value is >=0 and <=9999)
                stacks[parts[0]]=value;
            else warnings.Add("层数请写 灵巧=39");
        }
        var pairs=new Dictionary<string,string>();
        foreach(var raw in Parse(PairGear.Text))
        {
            var pair=raw.Replace('＝','=').Split('=');
            if (pair.Length==2 && _jobMap.TryGetValue(pair[1],out var bond)) pairs[pair[0]]=bond;
            else warnings.Add("搭配未采用 "+raw);
        }
        var decisions=preview?_trial:_actions;
        var positionMap=externalCounts?.Where(p=>p.Value>0 || externalUnits!.Any(u=>u.Name==p.Key && u.On==false))
            .ToDictionary(p=>p.Key,p=>p.Value>0);
        int? seenRolls=externalArk?.Seq!=null && arkReader.Refreshes.HasValue?Math.Max(rolls.Count,arkReader.Refreshes.Value):null;
        int chosenRolls=Refresh.SelectedIndex>0?RollGuess:seenRolls??RollGuess;
        var live=new LiveInputs(Read(Inv,Hundred.IsChecked==true?null:Auto("投资人"),0,9999,"投资人"),
            Read(Vision,Discount.SelectedIndex>0?null:Auto("远见"),0,9999,"远见"),
            Read(Speed,stacks.TryGetValue("迅捷",out int swift)?swift:null,0,9999,"迅捷"),Read(Recruits,null,0,999,"获得数"),Read(Free,preview?null:rolls.Free,0,99,"免费刷新")??0,
            Read(Archetto,null,0,999,"开技"),Read(Pepe,null,0,999,"触发"),elites??FeedStars(externalUnits,"华法琳")??(preview || externalUnits!=null?null:FieldStars("华法琳")),jobs,
            simulate || replay || externalUnits!=null ? null : _board,Read(Rolls,preview?null:chosenRolls,0,999,"总刷新数"),stacks,decisions,pairs,simulate || replay ? null : externalUnits!=null ? positionMap : _locations) {
                Activation=jobs.Count==0?externalHud?.Bonds?.ToDictionary(b=>b.Name,b=>b.Active):null,
                CloudElitesOnField=FeedStars(externalUnits,"云迹")??(preview || externalUnits!=null?null:FieldStars("云迹")),
                VisionCapped=VisionCap.IsChecked==true,
                CloudCasts=Read(CloudSkills,2,0,2,"云迹开技")??2,Vacancies=Read(Spaces,null,0,12,"可用上场位"),
                CloudLetter=HasLetter.IsChecked==true || externalUnits?.Any(u=>u.Name=="云迹" && u.Letter>0)==true,
                LetterBonus=Read(Letters,externalUnits?.Where(u=>u.Name=="云迹").Sum(u=>u.Letter)??(HasLetter.IsChecked==true?1:0),0,99,"信件加层")??0,
                HudTiers=simulate || replay || _locations.Count>0 || jobs.Count>0 ? null : _tracker.Tiers(round),
                ActiveCopies=preview ? null : externalCounts??pieces.Items.Where(p=>p.Manual!=null).Select(p=>p.Name).Distinct().ToDictionary(n=>n,n=>pieces.Items.Count(p=>p.Name==n && p.Active==true)),
                ConfirmedHires=simulate || replay ? 0 : externalArk!=null ? arkReader.Hires??_journal.Total:_journal.Total };
        var t = new Turn(round,level,money,cost,pool,shop,Used.IsChecked == true,preview?Math.Max(0,Refresh.SelectedIndex-1):Math.Min(4,chosenRolls),
            Pressure.IsChecked == true,reward,!replay && Level.Text.Length == 0 && hud?.UpgradeMaxed == true,
            Hundred.IsChecked == true,Discount.SelectedIndex,FocusBox.SelectedIndex > 0 ? FocusBox.SelectedItem as string : null,live);
        bool bellOnly=Mode.SelectedIndex==8;
        Route? selected=Mode.SelectedIndex==9 ? Route.Reprise : Mode.SelectedIndex is >=1 and <=7 ? (Route)(Mode.SelectedIndex-1) : null;
        if(!selected.HasValue && !bellOnly) selected=externalHud?.Band switch {"band_bonus"=>Route.Reprise,"band_copy"=>Route.Dusk,"band_upgrade"=>Route.Muelsyse,_=>null};
        var route=_coach.Follow(t,selected,preview || round==0 ? null : _followed,bellOnly);
        if (!preview && round>0) _followed=route;
        var fit=_ranked.Single(f=>f.Route==route);
        bool reverse=route is Route.Dusk or Route.Muelsyse;
        ReverseOptions.Visibility=reverse?Visibility.Visible:Visibility.Collapsed;
        if(reverse) t=t with {Used=Once.IsChecked==true};
        bool chiave=route==Route.Chiave;
        Refresh.Visibility=chiave?Visibility.Visible:Visibility.Collapsed;
        bool reprise=route==Route.Reprise;
        RepriseOptions.Visibility=reprise?Visibility.Visible:Visibility.Collapsed;
        NowLabel.Text=reprise && AlphaEnabled.IsChecked==true ? "规则建议" : "现在做";
        if(reprise) t=t with {Used=BonusUsed.IsChecked==true};
        Used.Visibility=chiave || reverse || reprise?Visibility.Collapsed:Visibility.Visible;
        FocusBox.Visibility=route==Route.Quintus?Visibility.Visible:Visibility.Collapsed;
        var a=_coach.Evaluate(route,t);
        UpdateAlpha(reprise && (preview || hud?.IsPreparation!=false),t,preview,externalUnits,
            externalArk?.Shop?.Any(z=>z.Frozen),Free.Text.Length>0 ? live.Free : preview ? null : rolls.Free);
        _lastAdvice=a;
        if (!preview && !reward && a.Offer is string offer)
            foreach(var card in shop) _alternatives[card.Name]=(offer,Environment.TickCount64);
        SoloSummary.Visibility = round == 0 && SoloSummary.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!selected.HasValue)
            Opening.Text = round == 0 && !_recorded && _ban.BannedCovenants.Count == 0 && _ban.BannedNames.Count == 0
                ? "待录入开局，以下为无禁用预览。"
                : (round == 0 ? "开局推荐 · " : "按持有推断 · ") + fit.Label + "。可在上方锁定。";
        bool changes=decisions.Passed.Count+decisions.Sold.Count+decisions.Keep.Count+decisions.OtherTargets.Count>0 || decisions.Stay;
        SkipButton.Visibility=!reward && (a.Offer!=null || a.Liquidate.Length>0 ||
            a.Cast!=null && (route is Route.Suzuran or Route.Siracusa or Route.Quintus or Route.Dusk or Route.Muelsyse) || a.WillLevel && a.Cast==null)
            ?Visibility.Visible:Visibility.Collapsed;
        SkipButton.Content=a.Liquidate.Length>0?"保留这些牌":a.Offer!=null?"本轮跳过"+a.Offer:a.Cast!=null?"换个目标":"本轮留本";
        Reconsider.Visibility=changes?Visibility.Visible:Visibility.Collapsed;
        UndoButton.Visibility=!preview && _undoSales.Count>0?Visibility.Visible:Visibility.Collapsed;
        Formation.Text=a.Formation;
        Impact.Text=a.ShopImpact;
        Gear.Text=a.Gear;
        foreach (var block in new[]{Formation,Impact,Gear})
            block.Visibility=block.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        Power.Text=a.Power;
        Power.Visibility=a.Power.Length>0?Visibility.Visible:Visibility.Collapsed;
        bool manual = new[]{Round,Level,Money,Cost,Cards,Hand}.Any(x=>x.Text.Length>0);
        string stage = round switch { 0=>"待识别", 14=>"首领战",15=>"隐藏战",_=>$"第 {round} 回合" };
        Hud.Text = $"{stage}   ·   {(level == 0 ? "?" : level)} 本   ·   {money?.ToString() ?? "?"} 金" + (manual ? "   ·   手动" : "");
        Opening.Visibility=!selected.HasValue ? Visibility.Visible : Visibility.Collapsed;
        Direction.Text = a.Direction;
        Goals.Text = a.Progress;
        Shelf.Text = shop.Length==0 ? "商店待识别" : (reward?"晋升三选一 · 免费  ":"商店  ")+string.Join("、",shop.Select(x=>x.Name+(_gear.Contains(x.Name)?x.Price>0?$"〔装 {x.Price}金〕":"〔装备〕":"")));
        var layers=replay || simulate ? "" : _tracker.Display(round);
        if(externalLayers?.Count>0) layers="HUD  "+string.Join("  ",externalHud!.Bonds!.Where(b=>b.Active || b.Total>0).Select(b=>b.Name+b.Total));
        Layers.Text=layers.Length==0 ? "层数 · 等待顶部盟约栏连续可见" : "层数  "+layers;
        if (manual || Inv.Text.Length+Vision.Text.Length+Speed.Text.Length>0)
            Layers.Text+=(Inv.Text.Length>0?"  手动投资 "+Inv.Text:"")+(Vision.Text.Length>0?"  手动远见 "+Vision.Text:"")+
                (Speed.Text.Length>0?"  手动迅捷 "+Speed.Text:"");
        RenderInventory(pool,realShelf && !reward ? shop : [],simulate || replay,externalUnits);
        if(externalUnits!=null) InventoryHint.Text="桥接名单 · 采纳并断开后可手动校正";
        else if(InventoryHint.Text.StartsWith("桥接名单")) InventoryHint.Text="";
        var currentBoard=live.Board?.Round==round ? live.Board : null;
        var seen=currentBoard?.Units.Where(u=>!u.NeedsReview && u.Name!=null &&
            (!pool.ManualLimits.ContainsKey(u.Name) || pool.IsOwned(u.Name))).ToArray()??[];
        var active=seen.Where(u=>!u.Mark.Slot.Bench).Select(u=>u.Name!).ToHashSet();
        var reserve=seen.Where(u=>u.Mark.Slot.Bench).Select(u=>u.Name!).ToHashSet();
        if (live.Locations!=null)
            foreach(var (n,on) in live.Locations.Where(p=>pool.IsOwned(p.Key)))
            {
                (on?active:reserve).Add(n);
                (on?reserve:active).Remove(n);
            }
        if(!preview)
            foreach(var group in pieces.Items.GroupBy(p=>p.Name).Where(g=>g.Any(p=>p.Manual!=null)))
            {
                if(group.Any(p=>p.Active==true)) active.Add(group.Key); else active.Remove(group.Key);
                if(group.Any(p=>p.Active==false)) reserve.Add(group.Key); else reserve.Remove(group.Key);
            }
        string Join(IEnumerable<string> names)=>string.Join("、",names.Select(n=>n+(live.Locations?.ContainsKey(n)==true?"*":"")));
        var unknown=pool.Owned.Except(active).Except(reserve).ToArray();
        bool stale=currentBoard?.Observations.LastOrDefault() is {} observation &&
            (DateTimeOffset.UtcNow-observation.Frame.Time).TotalSeconds>3;
        BoardText.Text=(stale?"棋盘超过 3 秒未更新，沿用上次位置；请切回自己的准备画面。\n":"")+(seen.Length==0 && live.Locations?.Count is not >0 && pool.Owned.Count>0?"未取得棋盘，暂按持有推演\n":"")+"上场  "+(active.Count>0?Join(active):"待确认")+"\n整备  "+(reserve.Count>0?Join(reserve):"—")+
            (unknown.Length>0?"\n待定位  "+Join(unknown):"")+(live.Locations?.Count>0?"\n* 本轮手动校正":"");
        if(externalUnits!=null)
        {
            string Group(bool? on)=>string.Join("、",externalUnits.Where(z=>z.On==on).Select(z=>z.Name+(z.Elite==true?"★":"")));
            BoardText.Text="上场  "+Group(true)+"\n整备  "+Group(false)+(Group(null).Length>0?"\n待定位  "+Group(null):"");
        }
        Next.Text=a.Steps.FirstOrDefault()??a.Buy;
        if (!PurchaseEnabled()) InventoryHint.Text="自动购买记录已关闭 · 可在设置中开启自动标记购买";
        else if (InventoryHint.Text.StartsWith("自动购买记录已关闭")) InventoryHint.Text="";
        After.Text=string.Join("\n",a.Steps.Skip(1).Select((step,i)=>$"{i+2}.  {step}"));
        After.Visibility=a.Steps.Length>1?Visibility.Visible:Visibility.Collapsed;
        Buy.Text = a.Buy;
        LevelAdvice.Text = a.Upgrade;
        Sell.Text = a.Sell;
        Cast.Text=a.Skill.Split("铃兰身前一格")[0];
        Cast.Visibility=reward || a.Steps.Contains(a.Skill) ? Visibility.Collapsed : Visibility.Visible;
        Targets.Text = a.Targets;
        Compare.Text=a.Comparison;
        if (simulate) InventoryHint.Text="当前手动推演，清除校正后恢复实时持有。";
        else if (InventoryHint.Text.StartsWith("当前手动推演")) InventoryHint.Text="";
        var lost=_tracker.Missing.Where(pool.IsOwned).ToArray();
        int uncertain=raw?.Units.Count(u=>u.Name==null || u.NeedsReview)??0;
        MissingHint.Text=simulate || replay ? "" : (lost.Length==0?"":"待核对  "+string.Join("、",lost)+" · 暂保留持有  ")+
            (uncertain==0?"":$"{uncertain} 格身份待确认");
        CellPanel.IsEnabled=!simulate && !replay && externalUnits==null;
        Member.IsEnabled=!simulate && !replay;
        EditControls.IsEnabled=!simulate && !replay && externalUnits==null;
        ExitPreview.Visibility=simulate || replay ? Visibility.Visible : Visibility.Collapsed;
        Warnings.Text = string.Join(" · ",warnings.Distinct());
    }
}
