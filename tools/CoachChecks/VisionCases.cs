using HongxueCompanion.Core.Coach;
using HongxueCompanion.Core.Models;
using HongxueCompanion.Core.Services;

internal static class VisionCases
{
    internal static void Run(string[] args,Action<bool,string> check)
    {
        var bag=new DeployPoolState();
        var ledger=new DeployOwnership(bag);
        void Buy(string name,int n)
        {
            for(int i=0;i<n;i++) ledger.CoachPurchase(name,DateTimeOffset.UtcNow,4,Guid.Empty);
        }
        Buy("星极",1);
        check(bag.OneFromPromotion("星极"),"one more Astesia triggers promotion");
        Buy("星极",1);
        check(bag.EliteCount("星极")==1 && bag.Ordinary("星极")==0,"two-copy elite");
        Buy("云迹",7);
        check(bag.EliteCount("云迹")==2 && bag.Ordinary("云迹")==1,"two elites and ordinary");
        check(!bag.OneFromPromotion("云迹"),"two elites and one ordinary must not promote");
        var row=InventoryEntry.Read(bag,"云迹");
        check(row.Remove(true).Stars==1 && row.Remove(false).Stars==2 && row.Copy(true).Stars==3,"individual grade");
        var pieces=new RosterPieces();
        LiveUnit Cell(int x,long id)=>new(new(new(x,-1),2,default,[],null),id,"云迹",null,true,false);
        pieces.Update(bag,new("map",4,[Cell(1,15),Cell(2,17),Cell(3,16)]));
        var held=pieces.Items.Single(p=>p.Track==17);
        pieces.Update(bag,new("map",4,[Cell(4,17),Cell(3,16),Cell(1,15)]));
        check(held.Slot==new FieldSlot(4,-1),"track independent from name/order");
        ledger.Clear(DateTimeOffset.UtcNow);
        pieces.Update(bag,null);
        check(!pieces.Items.Any() && bag.ExtraElites.Count==0,"reset clears identity and grade");
        var counter=new RefreshMonitor();
        ShopItem Card(string name,double x)=>new(){Name=name,OcrRegion=(x,.93,.05,.03),Price=3};
        ShopItem[] first=[Card("云迹",.2),Card("云迹",.32),Card("忍冬",.44),Card("复奏",.56)];
        ShopItem[] next=[Card("铃兰",.2),Card("云迹",.32),Card("锡人",.44),Card("山",.56)];
        long at=0;
        void See(ShopItem[] items,int? free=1,int round=1,int level=2,bool open=true)
            =>counter.Observe(new(round,level,at+=100,items,free,open),1);
        See(first);See(first);See(first[1..]);See(first[1..]);
        check(counter.Count==0 && counter.Free==1,"purchase is not reroll");
        See(next);See(first[1..]);See(next,null);See(next,null);
        check(counter.Count==1 && counter.Free==null,"transient frame, then real reroll");
        See(first,level:3);See(first,level:3);See([],open:false);See(next);See(next);
        check(counter.Count==1,"level and close");
        See(first,round:2);See(first,round:2);
        check(counter.Count==0,"reset refresh count");
        See(next,round:2);See(next[1..],round:2);
        check(counter.Count==1,"purchase on the confirming frame");
        var tracker=new RunTracker([]);
        bag.SetCount("云迹",1);bag.SetCount("锡人",1);
        ShopItem[] old=[next[2],next[3]];
        tracker.ObserveSales(3,"map",5,["云迹"],100,bag,_=>1,null,old);
        tracker.ObserveSales(3,"map",3,["锡人"],400,bag,_=>1,null,[next[3]]);
        check(tracker.ObserveSales(3,"map",3,["锡人"],700,bag,_=>1,null,[next[3]]) is [{Name:"云迹"}],"net sale plus buy");
        if(args.Length==0) return;
        SearchMatch.LoadFile(Path.Combine(args[0],"search_keys.json"));
        string[] names=["铃兰","奥斯塔","缪尔赛思","荒芜拉普兰德","华法琳"];
        foreach(var(q,n) in new[]{("ll","铃兰"),("异拉","荒芜拉普兰德"),("HFL","华法琳"),("缪缪","缪尔赛思"),("斯塔","奥斯塔")})
            check(RosterSearch.Find(names,q,[]).FirstOrDefault()==n,"search "+q);
        foreach(var dir in args.Skip(1))
        {
            BmpPixels Frame(string file)=>BmpPixels.TryRead(File.ReadAllBytes(Path.Combine(dir,file+".bmp")))!;
            foreach(var id in new[]{"ark","hud"})
            {
                var file=Path.Combine(dir,id+".json");
                if(!File.Exists(file)) continue;
                var f=CoachFeed.Parse(file)!;
                var live=new CoachFeed();
                check(live.Accept(f,id=="ark"?"ArkACT":"HUD",2,4,f.At,["云迹","星源"],[]),"adapter "+id);
                check(id=="ark"?f.Seq==20 && f.Shop?[0].Price==3 && f.Units?.Length==2:
                    f.Bonds?[0].Total==239 && f.Units?[0].Letter==2 && f.Units[1].On==false,"typed data "+id);
            }
            if(File.Exists(Path.Combine(dir,"free_with_button.bmp")))
            {
                var p=Frame("free_with_button");
                var badge=new RefreshBadge(args[0]);
                int? value=badge.Find(p,0,0,p.Width-1,p.Height-1,1);
                Console.WriteLine("FREE fixture: "+value);
                check(value==1,"real free badge");
            }
            if(!File.Exists(Path.Combine(dir,"shop-tier6-glow-a.bmp"))) continue;
            var book=new PortraitShelf();
            var slots=Enumerable.Range(0,6).Select(i=>((362+i*218.5)/1920,218.5/1920)).ToArray();
            var data=new[]{"突袭手雷","可露希尔","奥斯塔","拉普兰德","斥罪","鸿雪"};
            var offers=data.Select((n,i)=>Card(n,slots[i].Item1+.016)).ToArray();
            var sample=Frame("shop-tier6-glow-a");
            var prices=new RefreshBadge(args[0]);
            var receipt=slots.Select(s=>prices.Price(sample,s.Item1,s.Item2)).ToArray();
            Console.WriteLine("Card prices "+string.Join(",",receipt));
            check(receipt.Zip(new[]{1,4,3,2,3,4}).All(t=>t.First==0 || t.First==t.Second)
                && receipt.Count(n=>n>0)>=5,"gold price or explicitly unconfirmed");
            var heldOut=Frame("shop-tier6-glow-b");
            book.Learn(sample,"A",slots,(.91,.92,.054,.032),offers);
            var a=book.Read(sample,"A");
            var b=book.Read(heldOut,"A");
            Console.WriteLine($"Portraits {book.Known} same={a?.Count} other={b?.Count}");
            check(a!=null && a.Select(c=>c.Name).SequenceEqual(data),"same portraits");
            check(b!=null && b.Select(c=>c.Name).SequenceEqual(data),"second sweep");
            foreach(var n in new[]{"shop-terminal-tier2-duplicates","shop-frontier-tier2-frozen-gray",
                    "shop-frontier-tier1-color","shop-ursus-two-sold-1280x720","shop-tier4-gray"})
            {
                var other=Frame(n);
                check(book.Read(other,"A")==null,"unseen layout rejected "+n);
                check(prices.Read(other)==null,"no false FREE "+n);
            }
            check(book.Read(heldOut,"B")==null && book.Read(Frame("shop-tier2-color"),"A")==null,"reject another theme/level");
        }
    }
}
