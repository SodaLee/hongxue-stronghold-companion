// QuinCoach · separate corrections to the list from actual in-game transactions.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public readonly record struct InventoryEntry(string Name,int Count,bool Elite)
{
    public int ExtraStars { get; init; }
    public int Stars => Elite ? Math.Min(Count,1+ExtraStars) : 0;
    public static InventoryEntry Create(string name,int count,int stars) =>
        new(name,count,count>0 && stars>0){ExtraStars=Math.Max(0,Math.Min(count,stars)-1)};
    public static InventoryEntry Read(DeployPoolState pool,string name) =>
        Create(name,pool.CountOf(name),pool.EliteCount(name));

    public InventoryEntry Adjust(int delta)
    {
        if(delta==0) return WithStars(Stars>=Count ? 0 : Stars+1);
        int count=Count+delta;
        int need=DeployPoolState.MergeSize(Name);
        if(delta>0 && count-Stars>=need) return Create(Name,count-need+1,Stars+1);
        return Create(Name,Math.Clamp(count,0,9),Stars);
    }
    public InventoryEntry WithStars(int stars) => Create(Name,Count,stars);
    public InventoryEntry Remove(bool elite) => Create(Name,Math.Max(0,Count-1),Stars-(elite?1:0));
    public InventoryEntry Copy(bool elite) => elite ? Create(Name,Math.Min(9,Count+1),Stars+1) : Adjust(1);
}

public sealed class CoachInventory
{
    private sealed record Change(InventoryEntry Before,InventoryEntry After,bool? Location);
    private readonly Stack<Change[]> undo=[];
    private InventoryEntry[] saved=[];
    public bool HasUndo=>undo.Count!=0;
    public int SavedCount=>saved.Length;

    // A saved pool has no proof that this is the same run. Offer explicit recovery.
    public void BeginSession(DeployPoolState pool)
    {
        saved=pool.Owned.Distinct().Select(n=>InventoryEntry.Read(pool,n)).ToArray();
        new DeployOwnership(pool).Clear(DateTimeOffset.UtcNow);
        undo.Clear();
    }
    public InventoryEntry[] Resume(DeployPoolState pool)
    {
        if(pool.Owned.Count!=0) return [];
        var entries=saved;
        saved=[];
        return entries;
    }
    public void NewRun() {saved=[];undo.Clear();}
    public void NewRound()=>undo.Clear();

    public void Remember(DeployPoolState pool,IEnumerable<InventoryEntry> after,IReadOnlyDictionary<string,bool> locations)
    {
        var changes=after.Select(a=>new Change(InventoryEntry.Read(pool,a.Name),a,
            locations.TryGetValue(a.Name,out var active)?active:null)).Where(c=>c.Before!=c.After).ToArray();
        if(changes.Length>0) undo.Push(changes);
    }

    public InventoryEntry[] Undo(DeployPoolState pool,Dictionary<string,bool> locations)
    {
        if(!undo.TryPop(out var batch)) return [];
        var restored=new List<InventoryEntry>();
        foreach(var change in batch)
        {
            var name=change.Before.Name;
            if(InventoryEntry.Read(pool,name)!=change.After) continue;
            if(change.Location is bool active) locations[name]=active;
            else locations.Remove(name);
            restored.Add(change.Before);
        }
        return restored.ToArray();
    }
}
