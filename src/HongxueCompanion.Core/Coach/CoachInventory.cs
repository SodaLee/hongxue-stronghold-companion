// QuinCoach · separate corrections to the list from actual in-game transactions.
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

namespace HongxueCompanion.Core.Coach;

public readonly record struct InventoryEntry(string Name,int Count,bool Elite)
{
    public static InventoryEntry Read(DeployPoolState pool,string name) =>
        new(name,pool.CountOf(name),pool.IsElite(name));

    public InventoryEntry Adjust(int delta)
    {
        if(delta==0) return this with {Elite=Count>0 && !Elite};
        int count=Math.Clamp(Count+delta,0,9);
        if(delta>0 && count-(Elite?1:0)>=3) return new(Name,count-2,true);
        return new(Name,count,count>0 && Elite);
    }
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
