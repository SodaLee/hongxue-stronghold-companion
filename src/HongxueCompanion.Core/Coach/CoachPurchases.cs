// QuinCoach 0.5 · the two detectors report overlapping transactions.
// Shop events are deltas, the board reader publishes cumulative purchases within one round.
namespace HongxueCompanion.Core.Coach;

public sealed class CoachPurchases
{
    private int? current;
    private readonly Dictionary<string,int> shop=[], board=[];
    public int Total=>shop.Keys.Union(board.Keys).Sum(Credited);
    private int Credited(string key)=>Math.Max(shop.GetValueOrDefault(key),board.GetValueOrDefault(key));
    public void Reset() {current=null;shop.Clear();board.Clear();}
    public string[] Credit(int? round,IEnumerable<string> names,bool cumulative)
    {
        if (round<current) return [];
        if (round!=null && current!=round)
        {
            if (current!=null) Reset();
            current=round;
        }
        var fresh=new List<string>();
        foreach(var g in names.GroupBy(n=>n))
        {
            int before=Credited(g.Key);
            if (cumulative) board[g.Key]=Math.Max(board.GetValueOrDefault(g.Key),g.Count());
            else shop[g.Key]=shop.GetValueOrDefault(g.Key)+g.Count();
            for(int i=before;i<Credited(g.Key);i++) fresh.Add(g.Key);
        }
        return fresh.ToArray();
    }
}
