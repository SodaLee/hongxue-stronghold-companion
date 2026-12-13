// QuinCoach · keep the buttons stable while new frames arrive.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;

namespace HongxueCompanion.App.Views;

public partial class CoachView
{
    private readonly CoachInventory edits=new();
    internal void BeginSession(DeployPoolState pool)=>edits.BeginSession(pool);
    internal event Action<IReadOnlyList<InventoryEntry>>? BatchCorrection;

    public sealed record MemberButton(string Name,long Id,bool Elite,string Place,string Detail,bool Ambiguous)
    {
        public string Label=>Name;
        public string Star=>(Elite?"★":"☆")+(Ambiguous?"?":"");
        public string? Icon
        {
            get
            {
                var path=System.IO.Path.Combine(AppContext.BaseDirectory,"data","icons","operators",Name+".png");
                return System.IO.File.Exists(path)?path:null;
            }
        }
    }

    private void RenderInventory(DeployPoolState pool,ShopItem[] shop,bool preview,FeedUnit[]? external=null)
    {
        var list=pieces;
        if(preview) {list=new();list.Update(pool,null);}
        var held=list.Items.OrderByDescending(p=>p.Active).ThenBy(p=>p.Name,StringComparer.CurrentCulture)
            .Select(p=>new MemberButton(p.Name,p.Id,p.Elite,
                (p.Active==true?"场":p.Active==false?"备":"?")+(p.Manual!=null?"*":""),
                $"#{p.Id}  {p.Name} · "+(p.Slot?.ToString()??"待定位")+" · 点击姓名选中",
                !p.GradeBound && pool.EliteCount(p.Name)>0 && pool.Ordinary(p.Name)>0)).ToArray();
        if(external!=null)
        {
            held=external.Select((u,i)=>new MemberButton(u.Name,i,u.Elite==true,
                u.On==true?"场":u.On==false?"备":"?","外部快照",u.Elite==null)).ToArray();
            preview=true;
        }
        if(Held.ItemsSource is not MemberButton[] old || !held.SequenceEqual(old)) Held.ItemsSource=held;
        HeldLabel.Text=(external!=null?"桥接持有":preview?"推演持有":"持有")+(held.Length==0?" · 暂无记录":"  "+held.Length+" 张");
        Held.IsEnabled=Matches.IsEnabled=!preview;
        ClearHeld.Visibility=!preview && held.Length>0?Visibility.Visible:Visibility.Collapsed;
        UndoEdit.Visibility=!preview && edits.HasUndo?Visibility.Visible:Visibility.Collapsed;
        ResumeHeld.Visibility=!preview && held.Length==0 && edits.SavedCount>0 ? Visibility.Visible : Visibility.Collapsed;
        if(!preview) foreach(var x in shop.Reverse()) RememberCard(x.Name);
        var offers=shop.Select(x=>x.Name).Concat(recentCards).Where(_names.Contains).Distinct().Take(8).ToArray();
        if(QuickShop.ItemsSource is not string[] previous || !offers.SequenceEqual(previous))
            QuickShop.ItemsSource=offers;
        ShopAddRow.Visibility=!preview && offers.Length>0?Visibility.Visible:Visibility.Collapsed;
    }

    private void ApplyEdits(InventoryEntry[] entries,string hint,bool remember=true)
    {
        if(entries.Length>0)
        {
            if(remember) edits.Remember(_pool,entries,_locations);
            _tracker.CancelSale();
            _journal.ClearWitness();
            foreach(var entry in entries)
            {
                _undoSales.RemoveAll(a=>a.Name==entry.Name);
                if(entry.Count==0) { _locations.Remove(entry.Name); _tracker.Forget(entry.Name); }
            }
            BatchCorrection?.Invoke(entries);
            Record(hint,true);
        }
        InventoryHint.Text=hint;
        Render();
    }

    private void SelectHeld(object sender,RoutedEventArgs e)
    {
        if(sender is Button {DataContext:MemberButton item}) ChooseName(item.Name);
    }

    private void QuickRemove(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:MemberButton item} || !_pool.IsOwned(item.Name)) return;
        if(PieceOf(sender) is not {} piece) return;
        var next=InventoryEntry.Read(_pool,item.Name).Remove(piece.Elite);
        pieces.Remove(piece);
        SyncPosition(item.Name);
        RememberCard(item.Name);
        ApplyEdits([next],next.Count==0?$"已移除 {item.Name}":$"{item.Name} 还剩 {next.Count} 张");
    }

    private void QuickAdd(object sender,RoutedEventArgs e)
    {
        var name=(sender as Button)?.DataContext switch {MemberButton m=>m.Name,string n=>n,_=>null};
        if(name==null || !_names.Contains(name)) return;
        ChooseName(name);
        Correct(1);
    }

    private void AddFromKeyboard(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape) {ChooseName("");return;}
        if(e.Key!=Key.Enter || _pool==null) return;
        if(matches.Length>0) ChooseName(matches[0]);
        if(CellPanel.IsExpanded && SlotPicker.SelectedIndex>=0) {e.Handled=true;EditCell(false);return;}
        e.Handled=true;
        Correct(1);
        Member.SelectAll();
    }

    private void ClearList(object sender,RoutedEventArgs e)
    {
        var removed=_pool.Owned.Distinct().Select(n=>new InventoryEntry(n,0,false)).ToArray();
        ApplyEdits(removed,"已清空持有，可撤销。");
    }

    private void UndoCorrection(object sender,RoutedEventArgs e)
    {
        var entries=edits.Undo(_pool,_locations);
        ApplyEdits(entries,entries.Length>0?"已撤销名单修改。":"持有已发生变化，保留最新记录。",false);
    }

    private void ResumeList(object sender,RoutedEventArgs e)
    {
        var saved=edits.Resume(_pool);
        if(saved.Length>0) ApplyEdits(saved,"已接续上次持有。");
    }
}
