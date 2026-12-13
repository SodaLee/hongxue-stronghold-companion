// QuinCoach 0.6 · event snapshots. No images, client handles, IDs or user names.
using System.Text.Json;
using System.Text.Encodings.Web;
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public sealed record ReplayPiece(string Slot,string? Name,bool Reserve,bool Manual,bool Pending);
public sealed record ReplayState(int Round,int? Money,Dictionary<string,int> Counts,string[] Elite,
    ReplayPiece[] Cells,Dictionary<string,int> Layers,Dictionary<string,int> Tiers,
    Dictionary<string,bool> Overrides,string[] Missing)
{
    public Dictionary<string,int>? EliteCounts {get;init;}
    public int? RefreshCount {get;init;}
    public int? FreeRemaining {get;init;}
}
public sealed record ReplayEntry(int Step,DateTimeOffset Time,string Action,ReplayState State);
public sealed record RunHistoryFile(int Version,ReplayEntry[] Events);
public sealed class RunHistory
{
    private readonly List<ReplayEntry> entries=[];
    private static readonly JsonSerializerOptions Options=new(){Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    public IReadOnlyList<ReplayEntry> Entries=>entries;
    public void Clear()=>entries.Clear();
    private string? last;
    public bool Record(string action,int round,int? money,DeployPoolState pool,LiveRoster? board,
        RunTracker tracker,IReadOnlyDictionary<string,bool> locations,bool force=false,int? rolls=null,int? free=null)
    {
        var cells=board?.Round==round ? board.Units.OrderBy(u=>u.Mark.Slot.Row).ThenBy(u=>u.Mark.Slot.Col)
            .Select(u=>new ReplayPiece(u.Mark.Slot.ToString(),u.Name,u.Mark.Slot.Bench,u.Manual,u.NeedsReview || u.Name==null)).ToArray():[];
        var state=new ReplayState(round,money,pool.Owned.Order().ToDictionary(n=>n,pool.CountOf),
            pool.Owned.Where(pool.IsElite).Order().ToArray(),cells,tracker.Levels(),tracker.Tiers(round),
            new(locations),tracker.Missing.Where(pool.IsOwned).Order().ToArray())
            {EliteCounts=pool.Owned.Where(pool.IsElite).Distinct().ToDictionary(n=>n,pool.EliteCount),RefreshCount=rolls,FreeRemaining=free};
        var key=JsonSerializer.Serialize(state,Options);
        if(!force && entries.Count>0 && key==last) return false;
        last=key;
        entries.Add(new(entries.Count==0?1:entries[^1].Step+1,DateTimeOffset.Now,action,state));
        if(entries.Count>3000) entries.RemoveRange(0,100);
        return true;
    }
    public string Export()=>JsonSerializer.Serialize(new RunHistoryFile(1,entries.ToArray()),Options);
    public static ReplayEntry[] Load(string json)
    {
        if (json.Length>16_000_000) throw new InvalidDataException("记录过大");
        var file=JsonSerializer.Deserialize<RunHistoryFile>(json);
        if(file is not {Version:1,Events.Length:>0 and <=3000}) throw new InvalidDataException("版本或记录数量不符");
        int step=0;
        foreach(var e in file.Events)
        {
            if(e is not {Action.Length:<=500,State:{Round:>=0 and <=15,Counts.Count:<=500,
                Elite.Length:<=500,Cells.Length:<=200,Layers.Count:<=100,Tiers.Count:<=100,
                Overrides.Count:<=500,Missing.Length:<=500}} || e.Step<=step || e.State.Cells.Any(c=>c==null) ||
                e.State.Counts.Values.Any(n=>n is <1 or >9)) throw new InvalidDataException("无效的对局事件");
            step=e.Step;
        }
        return file.Events;
    }
}
