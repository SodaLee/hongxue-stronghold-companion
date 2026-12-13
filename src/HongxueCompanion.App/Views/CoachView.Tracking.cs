// QuinCoach 0.6 · review the captured piece, not a name inferred for display.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Services;
using Microsoft.Win32;

namespace HongxueCompanion.App.Views;

public partial class CoachView
{
    internal OcrScannerService? Scanner {get;set;}
    private LiveRoster? raw;
    private readonly Dictionary<string,int> hireTiers=[];
    private sealed record Choice(FieldSlot Slot,long? Id,string? Name,string Label)
    {
        public override string ToString()=>Label;
    }
    private void RefreshSlots()
    {
        if(!CellPanel.IsExpanded || SlotPicker.IsDropDownOpen) return;
        var previous=SlotPicker.SelectedItem as Choice;
        var snapshot=raw?.Observations.LastOrDefault();
        var picks=new List<Choice>();
        if(raw!=null && snapshot is {PersonalBoard:true} && raw.Round==_lastRound)
        {
            foreach(var u in raw.Units.OrderBy(u=>u.Name!=null && !u.NeedsReview).ThenBy(u=>u.Mark.Slot.Row).ThenBy(u=>u.Mark.Slot.Col))
                picks.Add(new(u.Mark.Slot,u.Id,u.Name,$"{u.Mark.Slot}  {u.Name??"待认人"}"+(u.Manual?" · 已校正":u.NeedsReview?" · 待核对":"")));
            foreach(var slot in snapshot.ScannedSlots.Where(s=>!raw.Units.Any(u=>u.Mark.Slot==s)).OrderBy(s=>s.Row).ThenBy(s=>s.Col))
                picks.Add(new(slot,null,null,$"{slot}  "+(snapshot.UncertainSlots.Contains(slot)?"遮挡":"空格")));
        }
        if(SlotPicker.ItemsSource is List<Choice> list && picks.SequenceEqual(list)) return;
        SlotPicker.ItemsSource=picks;
        SlotPicker.SelectedItem=picks.FirstOrDefault(p=>p==previous);
        if(picks.Count==0) CellHint.Text="等待本人休整棋盘。";
        else if(SlotPicker.SelectedItem==null) CellHint.Text="请先选格子，再确认姓名。";
    }
    private void OpenCells(object sender,RoutedEventArgs e)=>RefreshSlots();
    private void PickCell(object sender,SelectionChangedEventArgs e)
    {
        if(CellHint==null) return;
        Candidate.ItemsSource=null;
        if(SlotPicker.SelectedItem is not Choice choice) return;
        CellHint.Text="在上方选姓名，或点「候选」查找。";
        ChooseName(choice.Name??"");
    }
    private LiveUnit? FindUnit(Choice choice)=>raw?.Units.FirstOrDefault(u=>u.Id==choice.Id &&
        u.Mark.Slot==choice.Slot && u.Name==choice.Name);
    private async void Candidates(object sender,RoutedEventArgs e)
    {
        if(Scanner is not {} scanner || SlotPicker.SelectedItem is not Choice choice || FindUnit(choice) is not {} unit) return;
        CellHint.Text="正在核对本局外观…";
        try
        {
            var result=await Task.Run(()=>scanner.GetLiveReviewCandidates(unit));
            if(SlotPicker.SelectedItem as Choice!=choice || FindUnit(choice)==null) return;
            Candidate.ItemsSource=result.Where(_names.Contains).ToArray();
            CellHint.Text=Candidate.Items.Count>0?"选择候选后点「确认身份」。":"无可靠候选，可用上方全部干员。";
            if(Candidate.Items.Count>0) Candidate.IsDropDownOpen=true;
        }
        catch(Exception) { CellHint.Text="本帧不可用，请用上方全部干员。"; }
    }
    private void SelectCandidate(object sender,SelectionChangedEventArgs e)
    {
        if(Candidate.SelectedItem is string name) ChooseName(name);
    }
    private void ConfirmCell(object sender,RoutedEventArgs e)=>EditCell(false);
    private void EmptyCell(object sender,RoutedEventArgs e)=>EditCell(true);
    private void EditCell(bool clear)
    {
        if(Scanner is not {} scanner || raw is not {} board || board.Round!=_lastRound ||
            SlotPicker.SelectedItem is not Choice choice || board.Observations.LastOrDefault() is not {PersonalBoard:true} snap)
        {CellHint.Text="请先选择当前本人棋盘格。";return;}
        var name=Member.Text.Trim();
        if(!clear && !_names.Contains(name)) {CellHint.Text="请先选择完整姓名。";return;}
        var unit=FindUnit(choice);
        bool success=clear ? unit!=null && scanner.MarkLiveSlotEmpty(snap,unit) :
            choice.Id==null ? scanner.PlaceMissedUnit(board,choice.Slot,name) :
            unit!=null && scanner.ConfirmMapUnit(board,unit,name);
        if(!success) {CellHint.Text="画面已变化或无法确认，请重选格子。";return;}
        if(unit?.Name!=null) _locations.Remove(unit.Name);
        if(!clear) _locations.Remove(name);
        _stable.Reset();_tracker.ResetBoard();_journal.ClearWitness();
        SetBoard(scanner.LiveRoster);
        CellHint.Text=clear?"已标为空格，如已售出请核对持有。":"已按本局棋子记录身份。";
        Record($"校正 {choice.Slot} → "+(clear?"空格":name),true);
    }

    private readonly RunHistory history=new();
    private ReplayEntry[]? loaded;
    private int cursor=-1;
    private void Record(string action,bool force=false,int? wallet=null)
    {
        if(_pool==null || _tracker==null) return;
        if(history.Record(action,_lastRound??0,wallet??_tracking.Economy?.Money,_pool,_board,_tracker,_locations,force,rolls.Count,rolls.Free) && loaded==null)
            ShowStep();
    }
    private void ShowStep()
    {
        var list=loaded??history.Entries;
        if(list.Count==0) {ReplayText.Text="等待本局记录。";return;}
        int i=cursor<0 ? list.Count-1 : Math.Min(cursor,list.Count-1);
        var e=list[i];var s=e.State;
        var cells=s.Cells.Select(c=>c.Slot+" "+(c.Name??"?")+(c.Manual?"*":c.Pending?"?":""));
        string held=string.Join("、",s.Counts.Select(p=>p.Key+(s.Elite.Contains(p.Key)?"★"+(s.EliteCounts?.GetValueOrDefault(p.Key)??1):"")+(p.Value==1?"":"×"+p.Value)));
        string layers=string.Join("  ",s.Layers.Keys.Union(s.Tiers.Keys).Select(n=>n+new string('Ⅰ',Math.Clamp(s.Tiers.GetValueOrDefault(n),0,3))+
            (s.Layers.TryGetValue(n,out int v)?v.ToString():"—")));
        ReplayText.Text=$"{(loaded!=null?"文件":cursor<0?"实时":"回看")} {i+1}/{list.Count}   {e.Time:HH:mm:ss}   R{s.Round}   {s.Money?.ToString()??"?"} 金\n{e.Action} · 换店 {s.RefreshCount?.ToString()??"—"} · 免费 {s.FreeRemaining?.ToString()??"—"}\n持有  {held}\n"+
            string.Join("、",cells)+"\n"+layers+(s.Missing.Length==0?"":"\n待核对  "+string.Join("、",s.Missing))+
            (s.Overrides.Count==0?"":"\n手动  "+string.Join("、",s.Overrides.Select(p=>p.Key+(p.Value?"上场":"整备"))));
    }
    private void Previous(object sender,RoutedEventArgs e)
    {
        int count=loaded?.Length??history.Entries.Count;
        cursor=Math.Max(0,(cursor<0?count-1:cursor)-1); ShowStep();
    }
    private void Forward(object sender,RoutedEventArgs e)
    {
        int last=(loaded?.Length??history.Entries.Count)-1;
        if(cursor>=0) cursor=Math.Min(cursor+1,last);
        ShowStep();
    }
    private void FollowNow(object sender,RoutedEventArgs e) {loaded=null;cursor=-1;ShowStep();}
    private void ExportRun(object sender,RoutedEventArgs e)
    {
        if(history.Entries.Count==0) {ReplayText.Text="本局暂无事件。";return;}
        var dlg=new SaveFileDialog {FileName=$"QuinCoach-{DateTime.Now:yyyyMMdd-HHmmss}.json",Filter="对局记录|*.json"};
        if(dlg.ShowDialog()!=true) return;
        try {File.WriteAllText(dlg.FileName,history.Export());ReplayText.Text="已导出本局记录。";}
        catch(Exception ex){ReplayText.Text="保存失败 "+ex.Message;}
    }
    private void ImportRun(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFileDialog {Filter="对局记录|*.json"};
        if(dlg.ShowDialog()!=true) return;
        try
        {
            if(new FileInfo(dlg.FileName).Length>16_000_000) throw new InvalidDataException("文件过大");
            loaded=RunHistory.Load(File.ReadAllText(dlg.FileName));
            cursor=0;ShowStep();
        }
        catch(Exception ex) {ReplayText.Text="读取失败 "+ex.Message;}
    }
}
