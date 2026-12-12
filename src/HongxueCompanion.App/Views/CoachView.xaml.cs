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
    private Dictionary<string,string> _jobMap = [];
    internal void SetBoard(LiveRoster board)
    {
        _board=board;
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
                if (_lastRound != next)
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
        Used.IsChecked = Reward.IsChecked = false;
        Refresh.SelectedIndex = 0;
        ClearFields();
        _busy = false;
    }

    internal void UpdateShelf(IEnumerable<ShopItem> items)
    {
        if (_coach == null) return;
        var incoming = items.Where(x=>_names.Contains(x.Name))
            .Select(x=>new ShopItem { Name=x.Name, Price=x.Price }).ToArray();
        _shopAt = Environment.TickCount64;
        _expiry.Stop();
        if (incoming.Length > 0) _expiry.Start();
        if (_shop.Select(x=>(x.Name,x.Price)).SequenceEqual(incoming.Select(x=>(x.Name,x.Price)))) return;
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

    private void ToggleRank(object sender, RoutedEventArgs e) =>
        Ranking.Visibility = Ranking.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void Changed(object sender, RoutedEventArgs e) => Render();
    private void ClearFields() => Round.Text = Level.Text = Money.Text = Cost.Text = Cards.Text = Hand.Text =
        Inv.Text = Vision.Text = Speed.Text = Recruits.Text = Free.Text = Rolls.Text =
        Archetto.Text = Pepe.Text = Warfarin.Text = Transfers.Text = "";
    private void ClearManual(object sender, RoutedEventArgs e)
    {
        _busy = true;
        ClearFields();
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
        var live=new LiveInputs(Read(Inv,null,0,9999,"投资人"),Read(Vision,null,0,9999,"远见"),
            Read(Speed,null,0,9999,"迅捷"),Read(Recruits,null,0,999,"获得数"),Read(Free,null,0,99,"免费刷新")??0,
            Read(Archetto,null,0,999,"开技"),Read(Pepe,null,0,999,"触发"),elites,jobs,
            simulate || replay ? null : _board,Read(Rolls,null,0,999,"总刷新数"));
        var t = new Turn(round,level,money,cost,pool,shop,Used.IsChecked == true,Refresh.SelectedIndex,
            Pressure.IsChecked == true,Reward.IsChecked == true,!replay && Level.Text.Length == 0 && hud?.UpgradeMaxed == true,
            Hundred.IsChecked == true,Discount.SelectedIndex,FocusBox.SelectedIndex > 0 ? FocusBox.SelectedItem as string : null,live);
        var a = _coach.Evaluate(fit.Route,t);
        bool manual = new[]{Round,Level,Money,Cost,Cards,Hand}.Any(x=>x.Text.Length>0);
        string stage = round switch { 0=>"待识别", 14=>"首领战",15=>"隐藏战",_=>$"第 {round} 回合" };
        Hud.Text = $"{stage}   ·   {(level == 0 ? "?" : level)} 本   ·   {money?.ToString() ?? "?"} 金" + (manual ? "   ·   手动" : "");
        Direction.Text = a.Direction;
        Goals.Text = a.Progress;
        Shelf.Text = shop.Length == 0 ? "商店  —" : $"商店  {string.Join("、",shop.Select(x=>x.Name))}";
        Buy.Text = a.Buy;
        LevelAdvice.Text = a.Upgrade;
        Sell.Text = a.Sell;
        Cast.Text = a.Skill;
        Targets.Text = a.Targets;
        More.Visibility=fit.Route==Route.Quintus ? Visibility.Collapsed : Visibility.Visible;
        Position.Text=a.Placement;
        PosTitle.Visibility=a.Placement.Length>0 ? Visibility.Visible : Visibility.Collapsed;
        Compare.Text=a.Comparison;
        Warnings.Text = string.Join(" · ",warnings.Distinct());
    }
}
