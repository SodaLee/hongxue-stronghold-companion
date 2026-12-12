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

    public sealed record MemberButton(string Name,int Count,bool Elite)
    {
        public string Label=>Name+(Elite?"★":"")+(Count>1?" ×"+Count:"");
        public string AddLabel=>"补记一张"+Name;
        public string RemoveLabel=>Count>1?"移除一张"+Name:"移除"+Name;
    }

    private void RenderInventory(DeployPoolState pool,ShopItem[] shop,bool preview)
    {
        var held=pool.Owned.Distinct().OrderBy(n=>n,StringComparer.CurrentCulture)
            .Select(n=>new MemberButton(n,pool.CountOf(n),pool.IsElite(n))).ToArray();
        if(Held.ItemsSource is not MemberButton[] old || !held.SequenceEqual(old)) Held.ItemsSource=held;
        HeldLabel.Text=(preview?"推演持有":"持有")+(held.Length==0?" · 暂无记录":"  "+held.Sum(m=>m.Count)+" 张");
        Held.IsEnabled=!preview;
        ClearHeld.Visibility=!preview && held.Length>0?Visibility.Visible:Visibility.Collapsed;
        UndoEdit.Visibility=!preview && edits.HasUndo?Visibility.Visible:Visibility.Collapsed;
        ResumeHeld.Visibility=!preview && held.Length==0 && edits.SavedCount>0 ? Visibility.Visible : Visibility.Collapsed;
        var offers=shop.Select(x=>x.Name).Where(n=>_names.Contains(n) && !pool.IsOwned(n)).Distinct().ToArray();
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
        if(sender is Button {DataContext:MemberButton item}) Member.Text=item.Name;
    }

    private void QuickRemove(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:MemberButton item} || !_pool.IsOwned(item.Name)) return;
        var next=InventoryEntry.Read(_pool,item.Name).Adjust(-1);
        ApplyEdits([next],next.Count==0?$"已移除 {item.Name}":$"{item.Name} 还剩 {next.Count} 张");
    }

    private void QuickAdd(object sender,RoutedEventArgs e)
    {
        var name=(sender as Button)?.DataContext switch {MemberButton m=>m.Name,string n=>n,_=>null};
        if(name==null || !_names.Contains(name)) return;
        Member.Text=name;
        Correct(1);
    }

    private void AddFromKeyboard(object sender,KeyEventArgs e)
    {
        if(e.Key!=Key.Enter || _pool==null) return;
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
