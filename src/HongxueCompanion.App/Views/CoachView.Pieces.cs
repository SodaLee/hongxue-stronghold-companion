using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;

namespace HongxueCompanion.App.Views;

public partial class CoachView
{
    private readonly RosterPieces pieces=new();
    private readonly RefreshMonitor rolls=new();
    private readonly List<string> recentCards=[];
    private long? lastCapture;
    private string pulseSource="";
    private string[] matches=[];
    private bool editingSearch;
    private int RollGuess=>Refresh.SelectedIndex>0?Refresh.SelectedIndex-1:rolls.Count;
    private void RememberCard(string name)
    {
        if(!_names.Contains(name)) return;
        recentCards.Remove(name); recentCards.Insert(0,name);
        if(recentCards.Count>20) recentCards.RemoveAt(recentCards.Count-1);
    }
    internal void ObserveShop(ShopPulse pulse,long capture)
    {
        if(_lastRound!=pulse.Round || _pool==null) return;
        if(lastCapture!=capture)
        {
            if(lastCapture.HasValue)
            {
                _locations.Clear();pieces.ResetLocations();_stable.Reset();
                _board=raw=null;_tracker.ResetBoard();_journal.ClearWitness();
                RefreshSlots();
            }
            lastCapture=capture;
        }
        var prior=rolls.Free;
        var changed=rolls.Observe(pulse,capture);
        pulseSource=pulse.Open?$"{pulse.Reader} · {pulse.Known} 个样本 · 采集至读店 {pulse.Delay} ms":"商店未展开";
        if(changed || prior!=rolls.Free)
        {
            Record(changed?"换店 +1":"免费余次更新",true);
            Render();
        }
        else ShowRolls();
    }
    private void ShowRolls()
    {
        string free=Free.Text.Length>0?Free.Text+"*":rolls.Free?.ToString()??"—";
        RollStatus.Text=$"本轮换店约 {rolls.Count} 次   免费余次 {free}   "+pulseSource;
    }
    private void SearchChanged(object sender,TextChangedEventArgs e)
    {
        if(Matches==null || editingSearch) return;
        matches=RosterSearch.Find(_names,Member.Text,recentCards);
        Matches.ItemsSource=matches;
        Matches.Visibility=matches.Length>0 ? Visibility.Visible:Visibility.Collapsed;
    }
    private void ChooseName(string name)
    {
        editingSearch=true;
        Member.Text=name;matches=[];Matches.Visibility=Visibility.Collapsed;
        editingSearch=false;
    }
    private void SelectMatch(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:string name}) return;
        ChooseName(name);
        if(CellPanel.IsExpanded && SlotPicker.SelectedIndex>=0) { CellHint.Text="已选 "+name+"，点击确认身份。";return; }
        Correct(1);Member.SelectAll();
    }
    private RosterPieces.Piece? PieceOf(object sender) =>
        sender is Button {DataContext:MemberButton item} ? pieces.Items.FirstOrDefault(p=>p.Id==item.Id && p.Name==item.Name) : null;
    private void StarPiece(object sender,RoutedEventArgs e)
    {
        if(PieceOf(sender) is not {} p) return;
        var old=InventoryEntry.Read(_pool,p.Name);
        pieces.Flip(p);
        ApplyEdits([old.WithStars(old.Stars+(p.Elite?1:-1))],p.Name+(p.Elite?" 已标精锐":" 已标普通"));
    }
    private void CopyPiece(object sender,RoutedEventArgs e)
    {
        if(PieceOf(sender) is not {} p) return;
        var old=InventoryEntry.Read(_pool,p.Name);
        if(old.Count>=9) return;
        ApplyEdits([old.Copy(p.Elite)],"已复制 "+p.Name+(p.Elite?"★":""));
    }
    private void MovePiece(object sender,RoutedEventArgs e)
    {
        if(PieceOf(sender) is not {} p) return;
        p.Manual=p.Active!=true;
        p.GradeBound=true;
        SyncPosition(p.Name);
        Record(p.Name+" #"+p.Id+(p.Manual==true?" 上场":" 整备"),true);
        Render();
    }
    private void SyncPosition(string name)
    {
        var group=pieces.Items.Where(p=>p.Name==name).ToArray();
        if(group.Any(p=>p.Manual!=null)) _locations[name]=group.Any(p=>p.Active==true);
        else _locations.Remove(name);
    }
    private void ResolvePieces()
    {
        pieces.Update(_pool,_board?.Round==_lastRound?_board:null);
        foreach(var n in pieces.Items.Where(p=>p.Manual!=null).Select(p=>p.Name).Distinct()) SyncPosition(n);
    }
    private int? FieldStars(string name)
    {
        var group=pieces.Items.Where(p=>p.Name==name).ToArray();
        if(group.Length==0 || group.All(p=>p.Manual==null) && group.Any(p=>p.Active==null)) return null;
        if(group.Any(p=>p.Elite) && group.Any(p=>!p.Elite) && group.Any(p=>p.Active!=true) &&
            group.Any(p=>p.Active==true && !p.GradeBound && p.Manual==null)) return null;
        return group.Count(p=>p.Elite && p.Active==true);
    }
}
