// QuinCoach · 2026-12-12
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
    private bool _free,_fallback,_onlyOperators;
    private string _lastSuggestion="";
    internal Func<bool> PurchaseEnabled {get;set;}=()=>true;
    internal event Action? ScanRequested;
    internal event Action<string,int,bool>? Correction;
    private void Scan(object sender,RoutedEventArgs e)=>ScanRequested?.Invoke();
    private void RemoveOne(object sender,RoutedEventArgs e)=>Correct(-1);
    private void AddOne(object sender,RoutedEventArgs e)=>Correct(1);
    private void ToggleElite(object sender,RoutedEventArgs e)=>Correct(0);
    private void Correct(int delta)
    {
        string name=Member.Text.Trim();
        if (!_names.Contains(name) || delta<=0 && !_pool.IsOwned(name))
        {
            InventoryHint.Text="请先选中持有的干员，补记可输入完整姓名。";
            return;
        }
        bool elite=_pool.IsElite(name);
        int count=_pool.CountOf(name)+delta;
        if (delta>0 && count-(elite?1:0)>=3) { count-=2; elite=true; _promotedUntil=Environment.TickCount64+20000; }
        _board=null;
        Correction?.Invoke(name,count,delta==0?!elite:elite);
        InventoryHint.Text=$"已校正 {name} ×{count}，仅修改助手记录。";
        Render();
    }
    internal void Reconcile(LiveRoster board,int? money)
    {
        var frame=board.Observations.LastOrDefault();
        if (frame is not {PersonalBoard:true} || money is not int funds ||
            board.Round!=frame.Round || board.Unlocated.Count>0 || frame.UncertainSlots.Length>0 ||
            board.Units.Any(u=>u.Name==null || u.NeedsReview))
        {
            _tracker.CancelSale();
            return;
        }
        string? sold=_tracker.ObserveSale(frame.Round,frame.Map,funds,board.Units.Select(u=>u.Name!).ToArray(),
            frame.Frame.Time.ToUnixTimeMilliseconds(),_pool,_coach!.SaleValue);
        if (sold==null) return;
        Correction?.Invoke(sold,0,false);
        InventoryHint.Text=$"按棋盘和资金推断已卖 {sold}。若有误可补记。";
        Render();
    }
    internal void InventoryChanged(bool promoted)
    {
        _tracker.CancelSale();
        if (promoted) _promotedUntil=Environment.TickCount64+20000;
        if (promoted && !_tracker.Reward(_tracking.TerminalLevel,_shop,true,_free)) _shop=[];
        Render();
    }
    internal void UpdateLayers(int round,IReadOnlyDictionary<string,int> counts)
    {
        if (_lastRound.HasValue && round!=_lastRound) return;
        _tracker.Read(round,counts);
        Render();
    }
    private Dictionary<string,string> _jobMap = [];
    internal void SetBoard(LiveRoster board)
    {
        _board=board.Observations.LastOrDefault() is {PersonalBoard:true} ? board : null;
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
        Reward.ItemsSource=new[]{"自动判断三选一","强制普通商店","强制晋升三选一"};
        Reward.SelectedIndex=0;
        Refresh.ItemsSource = Enumerable.Range(0,5).Select(i=>$"已主动刷 {i} 次").ToArray();
        Discount.ItemsSource = new[] { "远见未满 80", "远见 80+", "远见 150+" };
        Refresh.SelectedIndex = Discount.SelectedIndex = 0;
        _expiry.Tick += (_,_) => { _expiry.Stop(); _shop = []; Render(); };
        IsVisibleChanged += (_,_) => { if (IsVisible) Render(); };
    }

    internal void Connect(IEnumerable<Operator> ops, BanViewModel ban, TrackingViewModel tracking, DeployPoolState pool, Dictionary<string,string> jobs)
    {
        _jobMap=jobs;
        _ban = ban;
        _pool = pool;
        _tracking = tracking;
        _names = ops.Where(x=> !x.IsRotatedOut && !x.IsCustom && x.RequiredStrategyId.Length == 0)
            .Select(x=>x.Name).ToHashSet();
        _tracker=new(ops);
        _coach = new(ops,ban);
        Mode.ItemsSource = new[] { "按开局推荐", "昆图斯 · 不稳定要素", "二本叙拉古 · 贾维",
            "铃兰叙拉古 · 御守之力", "坚雷 · 远见", "铃兰 · 大炎投资人" };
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

    internal void SetRecorded(bool recorded)
    {
        _recorded = recorded;
        UpdateRanks();
    }

    internal void NewRun()
    {
        _recorded = false;
        _tracker.Reset();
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
        _expiry.Stop();
        _shop = [];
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
        var incoming = original.Where(x=>_names.Contains(x.Name))
            .Select(x=>new ShopItem { Name=x.Name, Price=x.Price }).ToArray();
        _shopAt = Environment.TickCount64;
        _expiry.Stop();
        if (incoming.Length > 0) _expiry.Start();
        bool stateChanged=free!=_free || _fallback!=fallback || _onlyOperators!=(original.Length==incoming.Length);
        _onlyOperators=original.Length==incoming.Length;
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
        var focus = FocusBox.SelectedItem as string;
        var names = new[]{"按持有池判断变形分支"}.Concat(_coach.FocusChoices()).ToArray();
        FocusBox.ItemsSource = names;
        FocusBox.SelectedIndex = Math.Max(0,Array.IndexOf(names,focus));
        var first = _ranked.First();
        bool known = _recorded || _ban.BannedNames.Count + _ban.BannedCovenants.Count > 0;
        string head = known ? (_recorded ? "推荐" : "按手动禁用") : "未录入 · 预览";
        Opening.Text = first.Viable ? $"{head}  {first.Label}\n{first.Reason}" : "五条路线均受限，请核对禁用。";
        OpeningChanged?.Invoke(known ? first.Viable ? $"推荐 {first.Label}  ›" : "路线受限 · 查看原因  ›" : "录入后查看策略推荐  ›");
        Ranking.Text = string.Join("\n",_ranked.Select((x,i)=> $"{(x.Viable ? (i+1).ToString() : "×")}  {x.Label}\n    {x.Reason}"));
        _busy = false;
        Render();
    }

    private void Changed(object sender, RoutedEventArgs e) => Render();
    private void ClearFields() => Round.Text = Level.Text = Money.Text = Cost.Text = Cards.Text = Hand.Text =
        Inv.Text = Vision.Text = Speed.Text = Recruits.Text = Free.Text = Rolls.Text =
        Archetto.Text = Pepe.Text = Warfarin.Text = Transfers.Text = "";
    private void ClearManual(object sender, RoutedEventArgs e)
    {
        _busy = true;
        ClearFields();
        Reward.SelectedIndex=Discount.SelectedIndex=0;
        Hundred.IsChecked=false;
        _busy = false;
        Render();
    }
    private static string[] Parse(string text) => text.Split([' ', '、', ',', '，','\t','\n','\r'],StringSplitOptions.RemoveEmptyEntries);

    private void Render()
    {
        if (_busy || _coach == null || _ranked.Length == 0 || !IsVisible) return;
        var fit = Mode.SelectedIndex <= 0 ? _ranked[0] : _ranked.Single(x=>(int)x.Route == Mode.SelectedIndex-1);
        bool chiave = fit.Route == Route.Chiave;
        Refresh.Visibility = chiave ? Visibility.Visible : Visibility.Collapsed;
        Used.Visibility = chiave ? Visibility.Collapsed : Visibility.Visible;
        FocusBox.Visibility = fit.Route == Route.Quintus ? Visibility.Visible : Visibility.Collapsed;
        var warnings = new List<string>();
        int? Read(TextBox box, int? auto, int min,int max,string name)
        {
            if (string.IsNullOrWhiteSpace(box.Text)) return auto;
            if (int.TryParse(box.Text,out int value) && value>=min && value<=max) return value;
            warnings.Add($"{name}应为 {min}–{max}");
            return null;
        }
        var hud = _tracking.Economy;
        int round = Read(Round,hud?.Round,1,15,"回合") ?? 0;
        bool replay = Round.Text.Length > 0 && hud?.Round != round;
        int level = Read(Level,replay || (_tracking.IsTerminalLevelRestored && _tracking.ManualTerminalLevel == null)
            ? null : _tracking.TerminalLevel,1,6,"本数") ?? 0;
        int? money = Read(Money,replay ? null : hud?.Money,0,999,"资金");
        int? cost = Read(Cost,replay || Level.Text.Length > 0 && level != _tracking.TerminalLevel ? null : hud?.UpgradeCost,0,999,"升级价");
        var pool = _pool;
        if (!string.IsNullOrWhiteSpace(Hand.Text))
        {
            pool = new();
            foreach (var entry in Parse(Hand.Text))
            {
                if (entry == "-") continue;
                string n = entry.TrimEnd('*');
                if (!_names.Contains(n)) { warnings.Add("未收录 " + n); continue; }
                pool.SetCount(n,pool.CountOf(n)+1);
                if (entry.EndsWith('*')) pool.SetElite(n,true);
            }
        }
        ShopItem[] shop = replay || Environment.TickCount64 - _shopAt >= 5000 ? [] : _shop;
        if (!string.IsNullOrWhiteSpace(Cards.Text))
            shop = Parse(Cards.Text).Where(n=>n!="-").Select(n=>new ShopItem {Name=n}).ToArray();
        foreach (var n in shop.Select(x=>x.Name).Concat(pool.Owned).Distinct())
            if (!_names.Contains(n) || _ban.IsBanned(n)) warnings.Add("请核对 " + n);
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
        int? Auto(string n)=>replay || simulate ? null : _tracker.Value(n);
        var live=new LiveInputs(Read(Inv,Hundred.IsChecked==true?null:Auto("投资人"),0,9999,"投资人"),
            Read(Vision,Discount.SelectedIndex>0?null:Auto("远见"),0,9999,"远见"),
            Read(Speed,Auto("迅捷"),0,9999,"迅捷"),Read(Recruits,null,0,999,"获得数"),Read(Free,null,0,99,"免费刷新")??0,
            Read(Archetto,null,0,999,"开技"),Read(Pepe,null,0,999,"触发"),elites,jobs,
            simulate || replay ? null : _board,Read(Rolls,null,0,999,"总刷新数"));
        var t = new Turn(round,level,money,cost,pool,shop,Used.IsChecked == true,Refresh.SelectedIndex,
            Pressure.IsChecked == true,reward,!replay && Level.Text.Length == 0 && hud?.UpgradeMaxed == true,
            Hundred.IsChecked == true,Discount.SelectedIndex,FocusBox.SelectedIndex > 0 ? FocusBox.SelectedItem as string : null,live);
        var a = _coach.Evaluate(fit.Route,t);
        bool manual = new[]{Round,Level,Money,Cost,Cards,Hand}.Any(x=>x.Text.Length>0);
        string stage = round switch { 0=>"待识别", 14=>"首领战",15=>"隐藏战",_=>$"第 {round} 回合" };
        Hud.Text = $"{stage}   ·   {(level == 0 ? "?" : level)} 本   ·   {money?.ToString() ?? "?"} 金" + (manual ? "   ·   手动" : "");
        Opening.Visibility=Mode.SelectedIndex<=0 ? Visibility.Visible : Visibility.Collapsed;
        Direction.Text = a.Direction;
        Goals.Text = a.Progress;
        Shelf.Text = shop.Length==0 ? "商店待识别" : (reward?"晋升三选一 · 免费  ":"商店  ")+string.Join("、",shop.Select(x=>x.Name));
        var layers=replay || simulate ? "" : _tracker.Display(round);
        Layers.Text=layers.Length==0 ? "层数 · 等待顶部盟约栏连续可见" : "层数  "+layers;
        if (manual || Inv.Text.Length+Vision.Text.Length+Speed.Text.Length>0)
            Layers.Text+=(Inv.Text.Length>0?"  手动投资 "+Inv.Text:"")+(Vision.Text.Length>0?"  手动远见 "+Vision.Text:"")+
                (Speed.Text.Length>0?"  手动迅捷 "+Speed.Text:"");
        string Format(string n)=>n+(pool.IsElite(n)?"★":"")+(pool.CountOf(n)>1?"×"+pool.CountOf(n):"");
        Held.Text=(simulate?"推演持有  ":"持有  ")+(pool.Owned.Count==0?"暂无记录":string.Join("、",pool.Owned.Select(Format)));
        if (!Member.IsKeyboardFocusWithin && !Member.IsDropDownOpen)
        {
            var previous=Member.Text;
            var current=_pool.Owned.ToArray();
            if (Member.ItemsSource is not string[] old || !old.SequenceEqual(current))
            {
                Member.ItemsSource=current;
                Member.Text=previous;
            }
            if (a.Sale!=null && a.Sale!=_lastSuggestion && _pool.IsOwned(a.Sale)) Member.Text=a.Sale;
            _lastSuggestion=a.Sale??"";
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
        Member.IsEnabled=!simulate;
        EditControls.IsEnabled=!simulate;
        Warnings.Text = string.Join(" · ",warnings.Distinct());
    }
}
